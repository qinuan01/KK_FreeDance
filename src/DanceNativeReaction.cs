using System;
using System.Reflection;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace FreeDance {
    // Preserve the native reaction curves and let the game own its hand UI.
    // Transfer the upper-body part of their IK offsets onto the current VMD
    // pose. Ground placement, the timeline and the lower-body remain separate.
    internal sealed class DanceNativeReaction {
        const string PatchId="local.kk.freedance.nativeReaction";
        internal static DanceNativeReaction Active;
        static Harmony patches;
        static MethodInfo target;
        static bool attempted;
        readonly Vector3[] before=new Vector3[9], offsets=new Vector3[9];
        readonly Transform chest,leftArm,rightArm,leftHand,rightHand;
        readonly Func<FullBodyBipedIK> currentIk;
        internal bool Enabled;
        bool sampled;
        int frame=-1;
        bool applied;
        Vector3 chestBefore,chestAfter;
        Quaternion leftBefore,leftAfter,rightBefore,rightAfter;

        internal DanceNativeReaction(Transform rig,Func<FullBodyBipedIK> getIk){
            currentIk=getIk;
            foreach(Transform t in rig.GetComponentsInChildren<Transform>(true)){
                switch(t.name){
                    case "cf_j_spine03":chest=t;break;
                    case "cf_j_arm00_L":leftArm=t;break;
                    case "cf_j_arm00_R":rightArm=t;break;
                    case "cf_j_hand_L":leftHand=t;break;
                    case "cf_j_hand_R":rightHand=t;break;
                }
            }
        }
        internal static bool Install(){
            if(attempted)return patches!=null;
            attempted=true;
            try{
                target=AccessTools.DeclaredMethod(typeof(HitReaction),"LateUpdate");
                var ik=AccessTools.Field(typeof(HitReaction),"ik");
                if(target==null || ik==null || ik.FieldType!=typeof(FullBodyBipedIK))return false;
                var h=new Harmony(PatchId);
                h.Patch(target,
                    prefix:new HarmonyMethod(typeof(DanceNativeReaction),"Before"),
                    postfix:new HarmonyMethod(typeof(DanceNativeReaction),"After"));
                patches=h;
                return true;
            }catch(Exception e){
                Debug.LogWarning("[KK_FreeDance] native reaction unavailable: "+e.Message);
                return false;
            }
        }
        internal static void Uninstall(){
            Active=null;
            if(patches!=null && target!=null)patches.Unpatch(target,HarmonyPatchType.All,PatchId);
            patches=null;attempted=false;
        }
        static void Before(FullBodyBipedIK ___ik,out DanceNativeReaction __state){
            __state=null;
            var a=Active;
            if(a==null || !a.Enabled || !___ik || ___ik!=a.currentIk())return;
            var solver=___ik.solver;
            if(solver==null || solver.effectors==null || solver.effectors.Length!=a.before.Length)return;
            for(int i=0;i<a.before.Length;i++)a.before[i]=solver.effectors[i].positionOffset;
            __state=a;
        }
        static void After(FullBodyBipedIK ___ik,DanceNativeReaction __state){
            if(__state==null)return;
            __state.Capture(___ik.solver);
        }
        internal void Capture(IKSolverFullBodyBiped solver){
            int now=Time.frameCount;
            if(frame!=now){
                Array.Clear(offsets,0,offsets.Length);
                sampled=false;frame=now;
            }
            for(int i=0;i<before.Length;i++){
                IKEffector effector=solver.effectors[i];
                Vector3 delta=effector.positionOffset-before[i];
                effector.positionOffset=before[i];
                if(float.IsNaN(delta.sqrMagnitude) || float.IsInfinity(delta.sqrMagnitude))continue;
                offsets[i]+=delta;
                sampled|=delta.sqrMagnitude>1e-10f;
            }
        }
        Vector3 Get(FullBodyBipedEffector effector){return offsets[(int)effector];}
        internal void Apply(){
            if(!Enabled || !sampled || Time.frameCount-frame>1 || !chest)return;
            applied=true;
            chestBefore=chest.localPosition;
            if(leftArm)leftBefore=leftArm.localRotation;
            if(rightArm)rightBefore=rightArm.localRotation;
            Vector3 upper=Get(FullBodyBipedEffector.Body);
            Vector3 l=Get(FullBodyBipedEffector.LeftShoulder);
            Vector3 r=Get(FullBodyBipedEffector.RightShoulder);
            chest.position+=Vector3.ClampMagnitude(upper+(l+r)*.5f,.045f);
            Bend(leftArm,leftHand,l+Get(FullBodyBipedEffector.LeftHand));
            Bend(rightArm,rightHand,r+Get(FullBodyBipedEffector.RightHand));
            chestAfter=chest.localPosition;
            if(leftArm)leftAfter=leftArm.localRotation;
            if(rightArm)rightAfter=rightArm.localRotation;
        }
        static void Bend(Transform arm,Transform hand,Vector3 offset){
            if(!arm || !hand || offset.sqrMagnitude<1e-10f)return;
            Vector3 span=hand.position-arm.position;
            if(span.sqrMagnitude<.003f)return;
            Quaternion delta=Quaternion.FromToRotation(span,span+Vector3.ClampMagnitude(offset,.075f));
            arm.rotation=Quaternion.RotateTowards(Quaternion.identity,delta,12f)*arm.rotation;
        }
        internal void Restore(){
            if(!applied)return;
            applied=false;
            if(chest && chest.localPosition.Equals(chestAfter))chest.localPosition=chestBefore;
            if(leftArm && leftArm.localRotation.Equals(leftAfter))leftArm.localRotation=leftBefore;
            if(rightArm && rightArm.localRotation.Equals(rightAfter))rightArm.localRotation=rightBefore;
        }
        internal void Release(){
            Restore();
            if(Active==this)Active=null;
            sampled=false;frame=-1;
        }
    }
}
