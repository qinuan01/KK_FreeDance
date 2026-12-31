using System;
using System.Collections.Generic;
using UnityEngine;
namespace FreeDance {
    internal sealed class DanceEyes {
        // Curves are captured before Director adds defaults for unused morphs.
        readonly BlendBatch.Blend[] tracks=new BlendBatch.Blend[10];
        readonly float[] v=new float[10], mix=new float[10];
        static readonly string[] suffix={"_def_cl","_def_op","_egao_cl","_egao_op","_winkl_op","_winkr_op","_gyul_op","_gyur_op","_keno_op","_ikari_op"};
        internal int Count;
        internal void Add(int id,double frame,double weight){
            if(id<0 || id>=tracks.Length || Double.IsNaN(weight) || Double.IsInfinity(weight))return;
            if(tracks[id]==null){tracks[id]=new BlendBatch.Blend(null);Count++;}
            tracks[id].AddKey(frame,weight);
        }
        sealed class Surface {
            internal SkinnedMeshRenderer r;
            internal Mesh mesh;
            internal int[] ids;
            internal float[] saved;
            internal int[] map;
            internal bool Valid {get{return r && mesh && r.sharedMesh==mesh;}}
            internal void Restore(){
                if(Valid)for(int i=0;i<ids.Length;i++)r.SetBlendShapeWeight(ids[i],saved[i]);
            }
        }
        readonly List<Surface> surfaces=new List<Surface>();
        FaceBlendShape host;
        FBSCtrlEyes original,quiet;
        internal bool Bound {get{return host && quiet!=null && host.EyesCtrl==quiet;}}
        internal void Bind(ChaControl actor){
            if(Count==0 || !actor.objHead)return;
            foreach(var h in actor.objHead.GetComponentsInChildren<FaceBlendShape>(true)){
                if(!h || h.EyesCtrl==null || h.EyesCtrl.FBSTarget==null)continue;
                bool found=false;
                surfaces.Clear();
                foreach(var t in h.EyesCtrl.FBSTarget){
                    if(t==null || t.PtnSet==null || t.PtnSet.Length==0 || t.PtnSet[0]==null)continue;
                    var r=t.GetSkinnedMeshRenderer();
                    if(!r || !r.sharedMesh)continue;
                    Mesh mesh=r.sharedMesh;
                    var ids=new List<int>();
                    foreach(var pair in t.PtnSet)if(pair!=null){
                        if(pair.Close>=0 && pair.Close<mesh.blendShapeCount && !ids.Contains(pair.Close))ids.Add(pair.Close);
                        if(pair.Open>=0 && pair.Open<mesh.blendShapeCount && !ids.Contains(pair.Open))ids.Add(pair.Open);
                    }
                    int close=t.PtnSet[0].Close,open=t.PtnSet[0].Open;
                    if(!ids.Contains(close)||!ids.Contains(open)||close==open)continue;
                    var map=new int[suffix.Length];
                    var saved=new float[ids.Count];
                    for(int i=0;i<map.Length;i++)map[i]=-1;
                    for(int i=0;i<ids.Count;i++){
                        saved[i]=r.GetBlendShapeWeight(ids[i]);
                        string name=mesh.GetBlendShapeName(ids[i]);
                        for(int j=0;j<map.Length;j++)if(name.EndsWith(suffix[j],StringComparison.OrdinalIgnoreCase))map[j]=ids[i];
                    }
                    map[0]=close;map[1]=open;
                    surfaces.Add(new Surface{r=r,mesh=mesh,ids=ids.ToArray(),saved=saved,map=map});
                    if(r==actor.rendFace || r.name=="cf_O_face")found=true;
                }
                if(!found)continue;
                host=h;original=h.EyesCtrl;
                quiet=new FBSCtrlEyes{FBSTarget=new FBSTargetInfo[0]};
                host.EyesCtrl=quiet;
                foreach(var s in surfaces)foreach(int i in s.ids)s.r.SetBlendShapeWeight(i,0);
                return;
            }
            surfaces.Clear();
        }
        internal bool Owns(SkinnedMeshRenderer r,int id){
            foreach(var s in surfaces)if(s.r==r && Array.IndexOf(s.ids,id)>=0)return true;
            return false;
        }
        internal void Apply(float frame){
            if(!Bound)return;
            for(int i=0;i<v.Length;i++)v[i]=tracks[i]==null?0:Mathf.Clamp01((float)tracks[i].Sample(frame));
            float blink=v[0],smile=Mathf.Max(v[1],v[2]),wide=v[7],stare=v[8];
            float w=v[3]+v[4]+v[5]+v[6];
            float wink=(1-blink)/Mathf.Max(1,w);
            float rest=1-Mathf.Min(1,w)* (1-blink);
            float grin=smile*(1-blink)*rest;
            float normal=rest-grin;
            float open=Mathf.Lerp(.92f,1,wide)*(1-blink);
            mix[0]=normal*(1-open);
            mix[1]=normal*open*(1-stare)*(1-v[9]);
            mix[2]=grin*(.34f+.66f*smile);
            mix[3]=grin-mix[2];
            for(int i=0;i<4;i++)mix[4+i]=v[i+3]*wink;
            mix[8]=normal*open*stare;
            mix[9]=normal*open*(1-stare)*v[9];
            foreach(var s in surfaces){
                if(!s.Valid)continue;
                float closed=mix[0],opened=mix[1];
                for(int i=2;i<mix.Length;i++){
                    int id=s.map[i];
                    if(id>=0 && id!=s.map[0] && id!=s.map[1])s.r.SetBlendShapeWeight(id,mix[i]*100);
                    else if(i==2)closed+=mix[i];else opened+=mix[i];
                }
                s.r.SetBlendShapeWeight(s.map[0],closed*100);
                s.r.SetBlendShapeWeight(s.map[1],opened*100);
            }
        }
        internal void Release(){
            if(Bound)host.EyesCtrl=original;
            foreach(var s in surfaces)s.Restore();
            surfaces.Clear();host=null;original=quiet=null;
        }
    }
}
