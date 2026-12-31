using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeDance {
    // A dance can own the mouth without taking over blinking, gaze or eyebrows.
    // FBSTargetInfo pairs are the rig's own mapping between the face, its
    // outline, teeth, canines and tongue. Do not assume fixed shape indices.
    internal sealed class DanceMouth {
        sealed class Input {
            internal int row;
            internal bool open;
            internal Func<float> read;
            internal float value;
        }
        sealed class Surface {
            internal SkinnedMeshRenderer renderer;
            internal Mesh mesh;
            internal int[] channels, mapped, active;
            internal int neutral;
            internal float[] before, mix;
            internal bool cleared;
            internal bool Valid { get {return renderer && mesh && renderer.sharedMesh==mesh;} }
            static bool Index(int i,int count){return i>=0 && i<count;}
            internal static Surface Create(FBSTargetInfo target,List<Input> input){
                if(target==null || target.PtnSet==null || target.PtnSet.Length==0 || target.PtnSet[0]==null)return null;
                var renderer=target.GetSkinnedMeshRenderer();
                if(!renderer || !renderer.sharedMesh)return null;
                var shape=renderer.sharedMesh;int count=shape.blendShapeCount;
                int close=target.PtnSet[0].Close;
                if(!Index(close,count))return null;
                var all=new List<int>();var used=new List<int>();used.Add(close);
                foreach(var pair in target.PtnSet)if(pair!=null){
                    if(Index(pair.Close,count) && !all.Contains(pair.Close))all.Add(pair.Close);
                    if(Index(pair.Open,count) && !all.Contains(pair.Open))all.Add(pair.Open);
                }
                int[] map=new int[input.Count];
                for(int i=0;i<input.Count;i++){
                    var item=input[i];
                    var pair=item.row<target.PtnSet.Length?target.PtnSet[item.row]:null;
                    int id=pair==null?close:(item.open?pair.Open:pair.Close);
                    map[i]=Index(id,count)?id:close;
                    if(!used.Contains(map[i]))used.Add(map[i]);
                }
                float[] values=new float[all.Count];
                for(int i=0;i<all.Count;i++)values[i]=renderer.GetBlendShapeWeight(all[i]);
                return new Surface{renderer=renderer,mesh=shape,channels=all.ToArray(),neutral=close,
                    before=values,mapped=map,active=used.ToArray(),mix=new float[count]};
            }
            internal void Write(List<Input> inputs,float factor,float remainder){
                if(!Valid)return;
                if(!cleared){
                    cleared=true;
                    for(int i=0;i<channels.Length;i++)renderer.SetBlendShapeWeight(channels[i],0f);
                }
                mix[neutral]=remainder;
                for(int i=0;i<inputs.Count;i++)mix[mapped[i]]+=inputs[i].value*factor;
                for(int i=0;i<active.Length;i++){
                    int id=active[i];
                    renderer.SetBlendShapeWeight(id,mix[id]);
                    mix[id]=0;
                }
            }
            internal void Restore(){
                if(cleared && Valid)
                    for(int i=0;i<channels.Length;i++)renderer.SetBlendShapeWeight(channels[i],before[i]);
                cleared=false;
            }
        }
        readonly List<Input> inputs=new List<Input>();
        readonly List<Surface> surfaces=new List<Surface>();
        FBSCtrlMouth original,quiet;
        FBSTargetInfo face;
        FaceBlendShape host;
        SkinnedMeshRenderer primary;
        internal bool Bound {get{return host && quiet!=null && host.MouthCtrl==quiet;}}
        internal int Count {get{return inputs.Count;}}
        internal bool Prepare(ChaControl target){
            if(!target || !target.objHead || target.mouthCtrl==null)return false;
            original=target.mouthCtrl;
            if(original.FBSTarget==null)return false;
            foreach(var f in target.objHead.GetComponentsInChildren<FaceBlendShape>(true)){
                if(f && f.MouthCtrl==original){host=f;break;}
            }
            if(!host)return false;
            foreach(var t in original.FBSTarget){
                if(t==null || t.PtnSet==null || t.PtnSet.Length==0)continue;
                var r=t.GetSkinnedMeshRenderer();
                if(r && r.sharedMesh && (r.name=="cf_O_face" || r==target.rendFace)){
                    face=t;primary=r;break;
                }
            }
            return primary && face!=null;
        }
        internal void Add(SkinnedMeshRenderer renderer,int id,Func<float> read){
            if(renderer!=primary || id<0 || read==null || face==null)return;
            for(int i=0;i<face.PtnSet.Length;i++){
                var entry=face.PtnSet[i];
                if(entry!=null && (entry.Close==id || entry.Open==id)){
                    inputs.Add(new Input{row=i,open=entry.Open==id,read=read});
                    return;
                }
            }
        }
        internal bool Start(){
            if(!host || inputs.Count==0 || original==null || host.MouthCtrl!=original)return false;
            bool matched=false;
            foreach(var entry in original.FBSTarget){
                var piece=Surface.Create(entry,inputs);
                if(piece!=null){surfaces.Add(piece);if(piece.renderer==primary)matched=true;}
            }
            if(!matched)return false;
            // FaceBlendShape calls only this controller from its LateUpdate.
            // Empty targets are the native no-op path. ChaControl still owns
            // the complete original controller and its current pattern/data.
            quiet=new FBSCtrlMouth{FBSTarget=new FBSTargetInfo[0],useAjustWidthScale=false};
            host.MouthCtrl=quiet;
            return true;
        }
        internal void Apply(){
            if(!Bound)return;
            float total=0;
            for(int i=0;i<inputs.Count;i++){
                Input input=inputs[i];float x=input.read();
                input.value=Single.IsNaN(x)||Single.IsInfinity(x)?0:Mathf.Clamp(x,0,100);
                total+=input.value;
            }
            // Multiple vowels can overlap. A partial weight leaves the rest
            // in the neutral closed shape, never in the scene's smile.
            float factor=total>100?100f/total:1f,rest=Mathf.Max(0,100f-total);
            for(int i=0;i<surfaces.Count;i++)surfaces[i].Write(inputs,factor,rest);
        }
        internal void Release(){
            if(Bound)host.MouthCtrl=original;
            foreach(var s in surfaces)s.Restore();
            inputs.Clear();surfaces.Clear();
            host=null;original=quiet=null;face=null;primary=null;
        }
    }
}
