using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace FreeDance {
    // Main-game integration of the MMD pass described by DevoLutioner,
    // MmdDynamicBoneStabilizer 1.2.2 (5b1b0a0). There are no Studio controllers
    // here. The FreeDance session exclusively owns the selected actor.
    [DefaultExecutionOrder(29000)]
    internal sealed class DancePhysicsTail:MonoBehaviour {
        internal Plugin owner;
        void LateUpdate(){ if(owner && owner.isActiveAndEnabled)owner.FinishPhysics(); }
    }

    internal sealed class DancePhysics {
        const string Id="local.kk.freedance.mmdd.physics";
        static Harmony hooks;
        static DancePhysics current;
        readonly HashSet<Component> owned=new HashSet<Component>();
        readonly HashSet<Component> rejected=new HashSet<Component>();
        readonly Dictionary<DynamicBone,float> rates=new Dictionary<DynamicBone,float>();
        readonly Dictionary<DynamicBoneCollider,float> radii=new Dictionary<DynamicBoneCollider,float>();
        readonly Dictionary<Cloth,Fabric> fabrics=new Dictionary<Cloth,Fabric>();
        readonly Transform[] anchors=new Transform[3];
        readonly Vector3[] positions=new Vector3[3];
        readonly Quaternion[] rotations=new Quaternion[3];
        readonly ChaControl actor;
        readonly Action<string> log;
        DynamicBone[] normal;
        DynamicBone_Ver02[] second;
        int lastReset=-100,refreshAt,coord=-1;
        bool reset=true;
        internal int lastFrame=-1, passes, resets, compensated;
        public DancePhysics(ChaControl who,Action<string> report){actor=who;log=report;}

        static bool Automatic(Component __instance){
            return current==null || !current.owned.Contains(__instance);
        }
        static bool Compensate(Component __instance){
            var p=current;
            if(p==null || !p.owned.Contains(__instance))return true;
            var a=__instance as DynamicBone;
            if(a)Skip(a);else Skip2((DynamicBone_Ver02)__instance);
            p.compensated++;
            return false;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] static void Solve(DynamicBone instance){throw new NotSupportedException();}
        [MethodImpl(MethodImplOptions.NoInlining)] static void Solve2(DynamicBone_Ver02 instance){throw new NotSupportedException();}
        [MethodImpl(MethodImplOptions.NoInlining)] static void Skip(DynamicBone instance){throw new NotSupportedException();}
        [MethodImpl(MethodImplOptions.NoInlining)] static void Skip2(DynamicBone_Ver02 instance){throw new NotSupportedException();}
        static void InstallFor(Type t,string suffix){
            foreach(bool skip in new[]{false,true}){
                MethodInfo m=AccessTools.DeclaredMethod(t,skip?"SkipUpdateParticles":"LateUpdate",Type.EmptyTypes);
                if(m==null)throw new MissingMethodException(t.Name,"physics step");
                hooks.CreateReversePatcher(m,new HarmonyMethod(typeof(DancePhysics),(skip?"Skip":"Solve")+suffix)).Patch();
                var prefix=new HarmonyMethod(typeof(DancePhysics),skip?"Compensate":"Automatic");
                prefix.priority=Priority.First;
                hooks.Patch(m,prefix:prefix);
            }
        }
        internal static void Uninstall(){
            current=null;
            if(hooks!=null){hooks.UnpatchSelf();hooks=null;}
        }
        internal void Start(){
            if(hooks==null){
                hooks=new Harmony(Id);
                try{InstallFor(typeof(DynamicBone),"");InstallFor(typeof(DynamicBone_Ver02),"2");}
                catch{Uninstall();throw;}
            }
            Refresh();
            current=this;
            log("DynamicBone Stabilizer ON | "+actor.name+" normal="+normal.Length+" ver02="+second.Length+
                " cloth="+fabrics.Count+" skirt="+rates.Count+" owned="+owned.Count);
        }
        internal void Stop(){
            if(ReferenceEquals(current,this))current=null;
            Restore();
            log("DynamicBone Stabilizer OFF | passes="+passes+" resets="+resets+" compensated="+compensated);
        }
        // Apply only to the actor's own skirt colliders. Shared radii are
        // temporarily scaled only during the skirt step, never during hair.
        static bool Skirt(DynamicBone d){
            if(!d.m_Root)return false;
            var name=d.m_Root.name.ToLowerInvariant();
            if(name.StartsWith("cf_j_sk")||name.Contains("skirt")||name.Contains("suso")||name.Contains("sk_"))return true;
            for(Transform t=d.transform;t;t=t.parent){
                name=t.name.ToLowerInvariant();
                if(name.Contains("skirt")||name.Contains("dress")||name.Contains("ct_clothes"))return true;
            }
            return false;
        }
        sealed class Fabric {
            readonly float damping,speed,accel,contact,sleep;
            internal Fabric(Cloth c){
                damping=c.damping; speed=c.worldVelocityScale;accel=c.worldAccelerationScale;
                contact=c.useContinuousCollision;sleep=c.sleepThreshold;
            }
            internal void Apply(Cloth c,bool on){
                c.damping=on?Mathf.Max(.18f,damping):damping;
                c.worldVelocityScale=on?Mathf.Clamp(speed,0,.35f):speed;
                c.worldAccelerationScale=on?Mathf.Clamp(accel,0,.25f):accel;
                c.useContinuousCollision=on?1f:contact;
                c.sleepThreshold=on?0f:sleep;
            }
        }
        void Restore(){
            foreach(var pair in rates)if(pair.Key && pair.Key.m_UpdateRate==0)pair.Key.m_UpdateRate=pair.Value;
            foreach(var pair in fabrics)if(pair.Key)pair.Value.Apply(pair.Key,false);
            rates.Clear();fabrics.Clear();owned.Clear();rejected.Clear();
        }
        bool Belongs(Component c){return c && c.GetComponentInParent<ChaControl>()==actor;}
        void Refresh(){
            Restore();
            coord=actor.fileStatus.coordinateType;refreshAt=Time.frameCount+300;
            normal=actor.GetComponentsInChildren<DynamicBone>(true);
            second=actor.GetComponentsInChildren<DynamicBone_Ver02>(true);
            Array.Clear(anchors,0,3);
            foreach(var t in actor.objBodyBone.GetComponentsInChildren<Transform>(true)){
                int i=t.name=="cf_j_root"?0:t.name=="cf_j_hips"?1:t.name=="cf_j_head"?2:-1;
                if(i>=0)anchors[i]=t;
            }
            foreach(var d in normal)if(d && d.m_Root && Belongs(d)){
                owned.Add(d);
                if(Skirt(d)){rates[d]=d.m_UpdateRate;d.m_UpdateRate=0;}
            }
            foreach(var d in second)if(Belongs(d))owned.Add(d);
            foreach(var c in actor.GetComponentsInChildren<Cloth>(true))if(Belongs(c)){
                var f=new Fabric(c);fabrics[c]=f;f.Apply(c,true);
            }
        }
        void ScaleSpheres(DynamicBone d){
            if(d.m_Colliders==null)return;
            foreach(var c in d.m_Colliders){
                if(!c||!c.isActiveAndEnabled||c.m_Radius<=0||c.m_Height>c.m_Radius+.0001f||
                   radii.ContainsKey(c)||!c.transform.IsChildOf(actor.transform))continue;
                radii.Add(c,c.m_Radius);c.m_Radius*=.90f;
            }
        }
        static readonly FieldInfo particles=AccessTools.Field(typeof(DynamicBone),"m_Particles");
        static readonly FieldInfo particles2=AccessTools.Field(typeof(DynamicBone_Ver02),"Particles");
        static bool Valid(Component c,bool v2){
            var field=v2?particles2:particles;
            var list=field==null?null:field.GetValue(c) as IList;
            if(list==null || list.Count==0 || list[0]==null)return false;
            Type type=list[0].GetType();
            var tr=AccessTools.Field(type,v2?"Transform":"m_Transform");
            var parent=AccessTools.Field(type,v2?"ParentIndex":"m_ParentIndex");
            if(tr==null||parent==null)return false;
            for(int i=0;i<list.Count;i++){
                if(list[i]==null)return false;
                if(tr.GetValue(list[i]) as Transform)continue;
                int k=(int)parent.GetValue(list[i]);
                if(k<0||k>=i||!(tr.GetValue(list[k]) as Transform))return false;
            }
            return true;
        }
        void ResetOne(Behaviour b,bool v2){
            if(!b||!b.isActiveAndEnabled||!owned.Contains(b)||rejected.Contains(b))return;
            try{
                if(!Valid(b,v2)){rejected.Add(b);return;}
                if(v2)((DynamicBone_Ver02)b).ResetParticlesPosition();
                else ((DynamicBone)b).ResetParticlesPosition();
            }catch(Exception ex){rejected.Add(b);log("Skipped invalid particle reset "+b.name+" "+ex.Message);}
        }
        internal void RequestReset(){reset=true;}
        internal void Run(){
            int frame=Time.frameCount;
            if(lastFrame==frame||current!=this)return;
            lastFrame=frame;
            if(coord!=actor.fileStatus.coordinateType){Refresh();reset=true;}
            else if(frame>=refreshAt)Refresh();
            for(int i=0;i<3;i++){
                var t=anchors[i];if(!t)continue;
                if(frame-lastReset>=30 && ((positions[i]-t.position).sqrMagnitude>.0324f ||
                    Quaternion.Angle(t.rotation,rotations[i])>55f))reset=true;
                positions[i]=t.position;rotations[i]=t.rotation;
            }
            if(reset){
                foreach(var a in normal)ResetOne(a,false);
                foreach(var a in second)ResetOne(a,true);
                foreach(var c in fabrics.Keys)if(c&&c.enabled&&c.gameObject.activeInHierarchy)c.ClearTransformMotion();
                resets++;lastReset=frame;reset=false;
            }
            foreach(var a in normal){
                if(!a||!a.m_Root||!a.isActiveAndEnabled||!owned.Contains(a))continue;
                if(!rates.ContainsKey(a)){Solve(a);continue;}
                try{ScaleSpheres(a);Solve(a);}
                finally{foreach(var e in radii)if(e.Key)e.Key.m_Radius=e.Value;radii.Clear();}
            }
            foreach(var b in second)if(b&&b.isActiveAndEnabled&&owned.Contains(b))Solve2(b);
            passes++;
        }
    }
}
