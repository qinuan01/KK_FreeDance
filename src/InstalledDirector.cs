using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Reflection;
using System.Threading;
using BepInEx;
using Microsoft.Scripting.Hosting;
using IronPython.Hosting;

namespace FreeDance {
    public sealed class Request {
        public string Motion="", Face="", Camera="", Audio="", Definition="";
        public bool Faces=true, Cameras=true;
        public Request Copy(){return (Request)MemberwiseClone();}
    }
    public sealed class ImportJob {
        internal volatile bool Finished, Canceled;
        public Request Files;
        internal object Data;
        public string Error;
        public bool Ready { get { return Finished; }}
        public void Cancel(){Canceled=true;}
    }
    public sealed class InstalledDirector {
        ScriptEngine engine;
        ScriptScope scope;
        object decode,read,mount,step,unmount,current;
        Action<object,float,int,float> advance;
        static string Plugin(string name){return Path.Combine(Paths.PluginPath,name);}
        static string ConsolePath {get{return Plugin("Console");}}
        public static string ModulePath {get{return Path.Combine(ConsolePath,"Lib");}}
        static string Require(string dir,string name){
            string file=Path.Combine(dir,name);
            if(!File.Exists(file))throw new FileNotFoundException("缺少原版组件 "+file);
            return file;
        }
        public static InstalledDirector Open(){
            string core=Require(ModulePath,"mmddirector.py");
            Require(ModulePath,"vmdlib.py");Require(ModulePath,"vmdlib_charastudio.ini");
            Require(ModulePath,"vngameengine.py");Require(ModulePath,"vnsound.py");
            using(var reader=new StreamReader(core,Encoding.UTF8,true)){
                string first=reader.ReadLine();
                if(first==null || !first.Contains("MMD Director v2.9.4"))
                    throw new InvalidOperationException("此适配版需要本机 MMD Director 2.9.4。");
            }
            foreach(string n in new[]{"Microsoft.Scripting.Metadata","Microsoft.Scripting.Core",
                "Microsoft.Scripting","Microsoft.Dynamic","IronPython","IronPython.Modules",
                "StdLib","Unity.Python.Modules","InputSimulator","VNHelper","NLayer"})
                Assembly.LoadFrom(Require(ConsolePath,n+".dll"));
            Assembly.LoadFrom(Require(Paths.PluginPath,"CharaAnime.dll"));
            var d=new InstalledDirector();
            d.Init(); return d;
        }
        void Init(){
            // Mono 2 in KK may race the DLR's background LightLambda JIT.
            // Eager compilation is scoped to our runtime and leaves Studio untouched.
            engine=Python.CreateEngine(new Dictionary<string,object>{{"PrivateBinding",true},{"NoAdaptiveCompilation",true}});
            // Do not import modules beside a user-selected motion, or run a console startup script.
            engine.SetSearchPaths(new List<string>{ModulePath,ConsolePath});
            scope=engine.CreateScope();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("DirectorBridge.py")){
                if(stream==null)throw new InvalidOperationException("缺少内嵌适配脚本。");
                using(var r=new StreamReader(stream,Encoding.UTF8,true)){
                    try{engine.Execute(r.ReadToEnd(),scope);}
                    catch(Exception e){throw Report(e);}
                }
            }
            decode=scope.GetVariable("decode_file");read=scope.GetVariable("read_files");mount=scope.GetVariable("mount");
            step=scope.GetVariable("tick");unmount=scope.GetVariable("unmount");
            try{advance=engine.Operations.ConvertTo<Action<object,float,int,float>>(step);}
            catch(Exception){advance=null;}
            UnityEngine.Debug.Log("[KK_FreeDance] "+Call(scope.GetVariable("runtime_info")));
        }
        Exception Report(Exception e){
            try{return new InvalidOperationException(engine.GetService<ExceptionOperations>().FormatException(e),e);}
            catch{return e;}
        }
        object Call(object method,params object[] data){
            try{return engine.Operations.Invoke(method,data);}
            catch(Exception e){throw Report(e);}
        }
        public ImportJob Read(Request request){
            if(current!=null)throw new InvalidOperationException("请先停止当前舞蹈。");
            var job=new ImportJob{Files=request.Copy()};
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    var f=job.Files;
                    f.Motion=CheckFile(f.Motion,false);
                    if(f.Face.Length>0 && f.Faces) f.Face=CheckFile(f.Face,false); else f.Face="";
                    if(f.Camera.Length>0 && f.Cameras) f.Camera=CheckFile(f.Camera,false); else f.Camera="";
                    if(f.Audio.Length>0)f.Audio=CheckFile(f.Audio,true);
                    if(!String.IsNullOrEmpty(f.Definition)){
                        var local=Path.GetFullPath(Path.Combine(ModulePath,"mmdd"));
                        string path=Path.GetFullPath(f.Definition);
                        if(!String.Equals(Path.GetDirectoryName(path),local,StringComparison.OrdinalIgnoreCase) ||
                           !Path.GetFileName(path).StartsWith("chara_",StringComparison.OrdinalIgnoreCase) ||
                           !String.Equals(Path.GetExtension(path),".ini",StringComparison.OrdinalIgnoreCase) ||
                           !File.Exists(path))throw new IOException("只能选择原版 mmdd 目录中的角色定义。");
                        f.Definition=path;
                    }
                    if(!job.Canceled)job.Data=DecodeFiles(f,job);
                }catch(Exception e){job.Error=e.Message;}
                finally{job.Finished=true;}
            });
            return job;
        }
        sealed class Part {
            internal string path;
            internal object data;
            internal Exception error;
            internal ManualResetEvent done;
        }
        object DecodeFiles(Request f,ImportJob job){
            var parts=new Dictionary<string,Part>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in new[]{f.Motion,f.Face,f.Camera})
                if(path.Length>0 && !parts.ContainsKey(path))parts.Add(path,new Part{path=path});
            var camera=new CameraBatch();
            string cameraPath=f.Camera.Length==0?f.Motion:f.Camera;
            Action<Part> work=delegate(Part part){
                try{
                    if(!job.Canceled)part.data=Call(decode,part.path,part==parts[cameraPath]?camera:null);
                }catch(Exception e){part.error=e;}
                finally{if(part.done!=null)part.done.Set();}
            };
            // At most two optional inputs. Never block Unity's update thread.
            foreach(Part part in parts.Values){
                if(part==parts[f.Motion])continue;
                if(Environment.ProcessorCount<3){work(part);continue;}
                part.done=new ManualResetEvent(false);
                if(!ThreadPool.QueueUserWorkItem(delegate(object state){work((Part)state);},part))work(part);
            }
            work(parts[f.Motion]);
            foreach(Part part in parts.Values)if(part.done!=null){
                part.done.WaitOne();part.done.Close();
            }
            if(job.Canceled)return null;
            foreach(Part part in parts.Values)if(part.error!=null)throw part.error;
            return Call(read,f.Motion,f.Face,f.Camera,parts[f.Motion].data,
                parts[f.Face.Length==0?f.Motion:f.Face].data,parts[cameraPath].data);
        }
        // Validate record lengths before the original Python 2 reader allocates
        // range(count). All frame decoding is delegated to VmdLib.loadVmd.
        static string CheckFile(string path,bool audio) {
            path=Path.GetFullPath(path.Trim().Trim('"'));
            if(path.StartsWith(@"\\")||!File.Exists(path))throw new FileNotFoundException("找不到本地文件 "+path);
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(audio) {
                if(ext!=".wav" && ext!=".mp3" && ext!=".ogg")throw new IOException("请选择 WAV、OGG 或 MP3 文件。");
                return path;
            }
            if(ext!=".vmd")throw new IOException("请选择 .vmd 文件。");
            using(var s=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var r=new BinaryReader(s)){
                string head=Encoding.ASCII.GetString(r.ReadBytes(30)).TrimEnd('\0');
                bool v2=head.StartsWith("Vocaloid Motion Data 0002",StringComparison.Ordinal);
                if(!v2 && !head.StartsWith("Vocaloid Motion Data file",StringComparison.Ordinal))
                    throw new IOException("不是有效的 VMD 动作文件。");
                s.Position+=v2?20:10;
                if(s.Position+4>s.Length)throw new IOException("VMD 文件头不完整。");
                foreach(int stride in new[]{111,23,61,28,9}){
                    if(s.Position==s.Length)break;
                    long count=r.ReadUInt32();
                    if(count>2000000 || count*stride>s.Length-s.Position)
                        throw new IOException("VMD 帧数据不完整或帧数异常。");
                    s.Position+=count*stride;
                }
                if(s.Position<s.Length){
                    long groups=r.ReadUInt32();
                    if(groups>2000000 || groups*9>s.Length-s.Position)
                        throw new IOException("VMD 的 IK 数据不完整。");
                    for(long i=0;i<groups;++i){
                        s.Position+=5;
                        long size=21L*r.ReadUInt32();
                        if(size>s.Length-s.Position)throw new IOException("VMD 的 IK 帧不完整。");
                        s.Position+=size;
                    }
                }
            }
            return path;
        }
        public void Attach(LivePose p,ImportJob job){
            if(current!=null || !job.Ready || job.Canceled || job.Data==null)
                throw new InvalidOperationException("动作未准备好。");
            Request f=job.Files;
            try{
                using(new LivePose.Snapshot(p,true))
                    current=Call(mount,p,job.Data,f.Audio,f.Definition,f.Faces,f.Cameras);
                if(!p.Dummy || p.PairCount==0 || p.BoneTracks==0 || !p.Playing)
                    throw new InvalidOperationException("原版 MMDD 未绑定到角色。");
                p.Acquire();
            } catch{
                if(!p.Dummy && p.Parent) p.Dummy=p.Parent.Find("VmdDummyBone");
                Detach(p);
                throw;
            } finally{job.Data=null;}
        }
        public void Advance(LivePose p,float seconds,int command,float frame) {
            if(current==null) return;
            p.PrepareFrame();
            if(p.Playing || command!=0 || p.Refresh){
                if(advance==null)Call(step,current,seconds,command,frame);
                else try{advance(current,seconds,command,frame);}
                     catch(Exception e){throw Report(e);}
            }
            p.Refresh=false;p.UpdateSound();
        }
        public void Detach(LivePose p){
            if(p==null)return;
            p.ReleaseControls();
            p.RestoreFrame();
            object old=current;current=null;
            try{
                if(old!=null)using(new LivePose.Snapshot(p,false)) Call(unmount,old);
            }catch(Exception err){UnityEngine.Debug.LogWarning("[KK_FreeDance] release: "+err.Message);}
            finally{p.Close();}
        }
    }
}
