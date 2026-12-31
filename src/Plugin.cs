using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;
using KKAPI.Utilities;
using PickFlags=KKAPI.Utilities.OpenFileDialog.OpenSaveFileDialgueFlags;
using Object=UnityEngine.Object;
using Stopwatch=System.Diagnostics.Stopwatch;

[assembly: AssemblyVersion("1.0.13.0")]
[assembly: AssemblyFileVersion("1.0.13.0")]
[assembly: AssemblyTitle("KK_FreeDance - MMDD 2.9.4 compatibility adapter")]

namespace FreeDance {
    [BepInPlugin("local.kk.freedance.mmdd","KK FreeDance - MMDD adapter","1.0.13")]
    [BepInDependency("marco.kkapi")]
    [BepInProcess("Koikatu.exe")]
    [DefaultExecutionOrder(-4500)]
    public sealed partial class Plugin:BaseUnityPlugin {
        const BindingFlags Fields=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        static readonly FieldInfo Actors=typeof(HSceneProc).GetField("lstFemale",Fields);
        static readonly FieldInfo Man=typeof(HSceneProc).GetField("male",Fields);
        static readonly FieldInfo Man2=typeof(HSceneProc).GetField("male1",Fields);
        ConfigEntry<KeyCode> panelKey;
        ConfigEntry<KeyboardShortcut> pauseKey,cameraKey;
        ConfigEntry<bool> defaultLoop,defaultSolo,cacheMotion;
        HSceneProc scene;
        HFlag flags;
        readonly DanceFocus focus=new DanceFocus();
        HSceneProc.AnimationListInfo sceneMotion;
        InstalledDirector engine;
        LivePose pose;
        ImportJob pending;
        readonly Request selection=new Request();
        Request startRequest;
        ChaControl performer;
        int slot,stage,command;
        float wanted;
        double started, lastAdvance;
        bool visible, advanced;
        bool loop,solo;
        float speed=1, volume=.8f, motionScale=1,camScale=1;
        Vector3 offset;
        float yaw,mouthOffset,mouthRoll;
        bool anchorMouth=true, autoGround=true;
        ConfigEntry<bool> nativeHands;
        string lastFolder, message="选择动作 VMD，其他文件按需添加。";
        string toast="";
        float until;
        bool issue;
        int definition;
        readonly List<string> definitions=new List<string>{""};
        readonly object pickLock=new object();
        int pickIndex=-1,dialogId;
        string picked;
        bool Busy {get{return stage!=0 || pending!=null;}}
        static double Now {get{return (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;}}
        IList<ChaControl> Cast {
            get{return scene && Actors!=null ? Actors.GetValue(scene) as IList<ChaControl> : null;}
        }
        ChaControl Dancer {
            get{
                var cast=Cast;
                if(cast==null || cast.Count==0)return null;
                if(slot<0 || slot>=cast.Count)slot=0;
                return cast[slot];
            }
        }
        public static bool InFreeMode(HSceneProc h) {
            return h && h.flags && h.flags.isFreeH && !h.flags.isHSceneEnd && !h.isEnd;
        }
        ConfigEntry<bool> stabilize;
        DancePhysics physics;
        DancePhysicsTail tail;

        void ReleasePhysics(){
            var old=physics;physics=null;
            if(old!=null)try{old.Stop();}catch(Exception e){Logger.LogWarning(e);}
        }
        void PhysicsFailed(Exception e){
            ReleasePhysics();
            Logger.LogWarning("DynamicBone Stabilizer disabled: "+e);
            stabilize.Value=false;
            Status("防抖初始化或运行失败，已恢复原版物理。",true);
        }
        void UpdatePhysics(bool jump){
            if(!stabilize.Value||pose==null||!performer||!pose.Enable){ReleasePhysics();return;}
            try{
                if(physics==null){
                    physics=new DancePhysics(performer,delegate(string s){Logger.LogInfo(s);});
                    physics.Start();
                }
                if(jump)physics.RequestReset();
            }catch(Exception e){PhysicsFailed(e);}
        }
        internal void FinishPhysics(){
            if(physics==null||pose==null||physics.lastFrame==Time.frameCount)return;
            try{
                pose.DoBoneSync(true);
                pose.AlignGround();
                physics.Run();
            }catch(Exception e){PhysicsFailed(e);}
        }
        void Awake(){
            stabilize=Config.Bind("Player","DynamicBoneStabilizer",true,"仅为当前舞者启用头发、饰品和衣物防抖。播放中可随时切换。");
            tail=gameObject.AddComponent<DancePhysicsTail>();
            tail.owner=this;
            panelKey=Config.Bind("Controls","Panel",KeyCode.F8,"显示或隐藏自由 H 舞蹈面板。Ctrl 加此键停止。");
            pauseKey=Config.Bind("Controls","Pause",new KeyboardShortcut(panelKey.Value,KeyCode.LeftShift),"暂停或继续舞蹈。支持单键或组合键，None 禁用。");
            cameraKey=Config.Bind("Controls","VMD Camera",new KeyboardShortcut(panelKey.Value,KeyCode.LeftAlt),"切换 VMD 镜头和游戏相机。请与面板、停止和暂停键区分。");
            pauseKey.SettingChanged+=delegate{shortcut=null;};
            cameraKey.SettingChanged+=delegate{shortcut=null;};
            defaultLoop=Config.Bind("Player","Loop",true,"循环播放");
            defaultSolo=Config.Bind("Player","Solo",true,"舞蹈时临时隐藏同场的其他主角色");
            cacheMotion=Config.Bind("Player","CacheMotion",true,"载入时缓存原版 MMDD 索引，减少播放中的内存回收。修改后重新载入动作。");
            nativeHands=Config.Bind("Player","NativeHandReaction",false,"舞蹈期间叠加游戏原版的上身互动反馈。");
            loop=defaultLoop.Value;solo=defaultSolo.Value;
            lastFolder=Path.Combine(Paths.GameRootPath,@"UserData\MMDFreeDance");
            try{
                string d=Path.Combine(InstalledDirector.ModulePath,"mmdd");
                if(Directory.Exists(d)){
                    string[] files=Directory.GetFiles(d,"chara_*.ini");
                    Array.Sort(files,StringComparer.OrdinalIgnoreCase);
                    foreach(var f in files)if(f.EndsWith(".ini",StringComparison.OrdinalIgnoreCase))definitions.Add(f);
                }
            }catch(Exception ex){Logger.LogWarning(ex.Message);}
            Logger.LogInfo("Ready | "+panelKey.Value+" | free mode only | MMDD 2.9.4 lazy loader");
        }
        void OnEnable(){
            SceneManager.sceneUnloaded+=SceneGone;
            Camera.onPreCull+=BeforeCamera;
            Camera.onPreRender+=SyncEyes;
            Camera.onPostRender+=AfterCamera;
        }
        void OnDisable(){
            SceneManager.sceneUnloaded-=SceneGone;
            Camera.onPreCull-=BeforeCamera;
            Camera.onPreRender-=SyncEyes;
            Camera.onPostRender-=AfterCamera;
            EndScene();
            ReleasePhysics();DancePhysics.Uninstall();
            DanceNativeReaction.Uninstall();
        }
        void SceneGone(Scene s) {
            if(!scene || !flags || s==scene.gameObject.scene) EndScene();
        }
        void EndScene(){
            if(pose!=null||Busy) StopDance("已退出舞蹈。");
            lock(pickLock){++dialogId;pickIndex=-1;picked=null;}
            scene=null;flags=null;visible=false;slot=0;performer=null;
        }
        void Status(string text,bool error=false){message=text;issue=error;}
        void Notice(string text){toast=text;until=Time.realtimeSinceStartup+4f;}
        void Problem(Exception e) {
            Logger.LogError(e.ToString());
            string text=e.Message.Trim();
            int cut=text.LastIndexOf('\n');
            if(cut>=0)text=text.Substring(cut+1).Trim();
            if(text.Length>76)text=text.Substring(0,74)+"…";
            StopDance("加载或播放失败");
            Status(text,true);
            if(scene)visible=true;
            else Notice(text);
        }
        // No automatic character selection outside the main game's free mode.
        void Toggle(){
            if(visible) {visible=false;return;}
            if(!scene){
                HSceneProc h=Object.FindObjectOfType<HSceneProc>();
                if(!InFreeMode(h)) {Notice("MMD Director   •   请先进入自由 H，等待人物加载完成。");return;}
                scene=h;flags=h.flags;
            }
            if(!Dancer){Notice("尚未找到场景角色，请稍后再试。");return;}
            visible=true;
        }
        void Begin() {
            if(Busy)return;
            if(String.IsNullOrEmpty(selection.Motion)){Status("请先选择一份动作 VMD。",true);return;}
            var target=Dancer;
            if(!InFreeMode(scene)||!target||!target.objBodyBone||!target.objBody||!target.objHead){
                Status("角色还没准备好，请稍后再试。",true);return;
            }
            StopDance("");
            performer=target;
            selection.Definition=definitions[definition];
            startRequest=selection.Copy();
            stage=3;started=Now;
            Status(engine==null?"首次启动原版 MMD Director，可能会短暂停顿…":"正在读取动作…");
        }
        void StopDance(string status) {
            ReleasePhysics();
            stage=0;command=0;startRequest=null;performer=null;sceneMotion=null;
            if(pending!=null)pending.Cancel();
            var p=pose;pose=null;
            focus.Release();
            if(p!=null){
                try{engine.Detach(p);}
                catch(Exception e){Logger.LogWarning("release "+e);try{p.Close();}catch{}}
                Logger.LogInfo("Stopped | released temporary rig, camera and render overrides");
            }
            Status(status);
        }
        void SetOptions(){
            var p=pose;if(p==null)return;
            p.Speed=speed;p.Loop=loop;p.Solo=solo;p.Volume=volume;
            p.MotionScale=motionScale;p.CamDistance=camScale;
            p.InputHand=slot==0?scene.hand:scene.hand1;
            p.NativeReaction=nativeHands.Value && DanceNativeReaction.Install();
            p.AutoGround=autoGround;p.AnchorMouth=anchorMouth;p.MouthOffset=mouthOffset;p.MouthRoll=mouthRoll;
            p.SetPlacement(offset,yaw);
        }
        void Import(){
            if(stage>0){
                if(--stage!=0)return;
                if(engine==null)engine=InstalledDirector.Open();
                pending=engine.Read(startRequest);
                Status("原版 VmdLib 正在读取文件…");
                return;
            }
            if(pending==null || !pending.Ready)return;
            var job=pending;pending=null;
            if(job.Canceled)return;
            if(!String.IsNullOrEmpty(job.Error))throw new IOException(job.Error);
            if(!performer || performer!=Dancer || !InFreeMode(scene)){
                StopDance("场景角色已变化，取消加载。");return;
            }
            pose=new LivePose(performer){UseMotionCache=cacheMotion.Value};SetOptions();
            foreach(var c in Cast)pose.AddOther(c);
            if(Man!=null)pose.AddOther(Man.GetValue(scene) as ChaControl);
            if(Man2!=null)pose.AddOther(Man2.GetValue(scene) as ChaControl);
            engine.Attach(pose,job);
            UpdatePhysics(true);
            sceneMotion=flags.nowAnimationInfo;
            focus.Bind(scene,performer);
            Logger.LogInfo("MMDD owns dancer | body="+pose.ControllerHeld+" | limbs="+pose.LimbGuard+" | voiceHold="+focus.VoiceHeld+" | headHold="+focus.HeadHeld+" | eyeHold="+pose.EyeHeld+" | mouthHold="+pose.MouthHeld+" | mouthChannels="+pose.MouthTracks+" | localMouth="+pose.LocalMouth);
            SetOptions();pose.UpdateSound();lastAdvance=Now;
            string summary=String.Format("骨骼 {0}   ·   表情 {1}   ·   镜头 {2}   ·   共 {3:0} 帧",
                pose.BoneTracks,pose.FaceTracks,pose.CameraKeys,pose.Total);
            Status(summary+pose.Warnings,pose.Warnings.Length>0);
            Logger.LogInfo(String.Format("MMDD loaded in {0:0.00}s | keys={1} bones={2}/{3} sync={4} ik={5} morph={6} camera={7} audio={8} frames={9} cached={10} blendCache={11} cameraCache={12}",
                Now-started,pose.Keys,pose.BoneTracks,pose.BoneCount,pose.PairCount,pose.IkCount,pose.FaceTracks,pose.CameraKeys,pose.Sound!=null,pose.Total,pose.CachedTracks,pose.FastBlends,pose.CameraCached));
            startRequest=null;
            if(!visible)Notice("MMD Director   •   "+summary);
        }
        bool ShortcutDown(KeyboardShortcut key){
            if(key.MainKey==KeyCode.None || !Input.GetKeyDown(key.MainKey))return false;
            if(key.MainKey==panelKey.Value){
                bool modified=false;
                foreach(var mod in key.Modifiers)modified=true;
                if(!modified)return false;
                if(Input.GetKey(KeyCode.RightShift) && key.Equals(new KeyboardShortcut(panelKey.Value,KeyCode.LeftShift)))
                    return new KeyboardShortcut(panelKey.Value,KeyCode.RightShift).IsDown();
            }
            return key.IsDown();
        }
        void ToggleCamera(){
            string label;
            if(pose.CameraKeys==0)label="当前动作未载入镜头";
            else{
                pose.CameraEnabled=!pose.CameraEnabled;
                if(!pose.CameraEnabled)pose.RestoreCamera();
                label=pose.CameraEnabled?"VMD 镜头":"游戏相机";
            }
            if(visible)Status(label);else Notice(label);
        }
        void Update(){
            try {
                if(pose!=null)pose.RestoreCamera();
                if(pending!=null && pending.Canceled && pending.Ready)pending=null;
                if((visible || pose!=null || stage!=0 || scene!=null) &&
                    (!InFreeMode(scene) || scene.flags!=flags || !scene.isActiveAndEnabled))EndScene();
                bool panelDown=panelKey.Value!=KeyCode.None && Input.GetKeyDown(panelKey.Value);
                if(panelDown && (Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))){
                    if(pose!=null || Busy){StopDance("已停止，已交还角色控制。");Notice("舞蹈已停止");}
                }else if(pose!=null && ShortcutDown(pauseKey.Value)){
                    command=1;
                }else if(pose!=null && ShortcutDown(cameraKey.Value)){
                    ToggleCamera();
                }else if(panelDown && !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt) &&
                         !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))Toggle();
                if(!scene)return;
                FlushPicker();
                if(Busy){Import();return;}
                if(pose==null)return;
                if(!pose.Matches() || Dancer!=performer || sceneMotion!=flags.nowAnimationInfo) {StopDance("角色或场景动作已切换，已停止。");return;}
                focus.Bind(scene,performer);
                SetOptions();
                int op=command;command=0;
                bool wasPlaying=pose.Playing;
                double currentTime=Now;
                float delta=Mathf.Clamp((float)(currentTime-lastAdvance),0,.25f);
                lastAdvance=currentTime;
                float previous=pose.Frame;
                engine.Advance(pose,delta,op,wanted);
                UpdatePhysics(op==2||op==3||pose.Frame+.5f<previous);
                if(wasPlaying && op==0 && !pose.Playing && !loop && pose.Frame>=pose.Total-.01f)
                    StopDance("播放完毕，已恢复。");
            }catch(Exception ex){Problem(ex);}
        }
        void LateUpdate(){
            if(pose==null)return;
            try{focus.Hold();pose.DoBoneSync(false);}
            catch(Exception ex){Problem(ex);}
        }
        bool IsGameCamera(Camera c){
            if(!c || !flags)return false;
            Camera cam=flags.ctrlCamera ? flags.ctrlCamera.GetComponent<Camera>() : null;
            if(!cam)cam=Camera.main;
            return cam==c;
        }
        void SyncEyes(Camera c){
            if(pose==null || !IsGameCamera(c))return;
            try{pose.FinalEyes();}catch(Exception e){Problem(e);}
        }
        void BeforeCamera(Camera c){
            if(pose==null || !IsGameCamera(c))return;
            try{
                // The main game runs its own IK after the animator. Re-apply
                // the same evaluated pose for rendering, never evaluate twice.
                if(physics!=null)FinishPhysics();
                else{pose.DoBoneSync(true);pose.AlignGround();}
                pose.RenderCamera(c);
            }catch(Exception e){Problem(e);}
        }
        void AfterCamera(Camera c){if(pose!=null && IsGameCamera(c))pose.RestoreCamera();}
        string FileAt(int i){
            if(i==0)return selection.Motion;if(i==1)return selection.Face;if(i==2)return selection.Camera;return selection.Audio;
        }
        void Choose(int i,string path){
            if(i==0)selection.Motion=path;
            else if(i==1)selection.Face=path;
            else if(i==2)selection.Camera=path;
            else selection.Audio=path;
            if(pose!=null)Status("文件已选好，点击「重新载入」应用。");
            else if(i==0 && path.Length>0)Status("已选择动作。可直接载入，也可以另外选择表情、镜头和音频。");
        }
        void FlushPicker(){
            int i;string file;
            lock(pickLock){if(pickIndex<0)return;i=pickIndex;file=picked;picked=null;pickIndex=-1;}
            if(!String.IsNullOrEmpty(file)){
                Choose(i,file);
                string folder=Path.GetDirectoryName(file);
                if(!String.IsNullOrEmpty(folder))lastFolder=folder;
            }
        }
        void Pick(int i){
            try{
                // Same KKAPI picker and initial-directory convention as MMDD guiOpenFileDialog.
                string last=FileAt(i);
                string dir=File.Exists(last)?Path.GetDirectoryName(last):lastFolder;
                if(!Directory.Exists(dir))dir=Path.Combine(Paths.GameRootPath,"UserData");
                int id;lock(pickLock){id=++dialogId;}
                string filter=i==3?"本地音频|*.wav;*.ogg;*.mp3":"MMD 动作|*.vmd";
                var mask=PickFlags.OFN_FILEMUSTEXIST|PickFlags.OFN_EXPLORER|PickFlags.OFN_LONGNAMES|
                         PickFlags.OFN_NOCHANGEDIR|PickFlags.OFN_PATHMUSTEXIST;
                OpenFileDialog.Show(delegate(string[] files){
                    lock(pickLock){
                        if(dialogId!=id || files==null || files.Length==0)return;
                        picked=files[0];pickIndex=i;
                    }
                },"MMD Director  ·  选择"+FileLabels[i],dir,filter,i==3?"wav":"vmd",mask);
            }catch(Exception e){Logger.LogWarning(e.Message);Status("选择文件失败，可复制完整路径后点「粘贴」。",true);}
        }
    }
}
