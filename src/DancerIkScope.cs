using System;
using RootMotion.FinalIK;
using UnityEngine;

namespace FreeDance {
    // Like kPlug MainActionOver, release the four limb effectors and bend goals.
    // Hold the edits for one solve, so both current and later settings survive.
    internal sealed class DancerIkScope {
        sealed class Constraint {
            IKEffector eff;
            IKConstraintBend bend;
            float pos,rot,weight;
            internal void Hold(IKEffector e,FBIKChain chain) {
                eff=e;
                bend=chain==null?null:chain.bendConstraint;
                if(eff!=null) {
                    pos=eff.positionWeight;rot=eff.rotationWeight;
                    eff.positionWeight=0f;eff.rotationWeight=0f;
                }
                if(bend!=null){weight=bend.weight;bend.weight=0f;}
            }
            internal void Restore(){
                if(eff!=null) {
                    if(eff.positionWeight==0f)eff.positionWeight=pos;
                    if(eff.rotationWeight==0f)eff.rotationWeight=rot;
                    eff=null;
                }
                if(bend!=null){if(bend.weight==0f)bend.weight=weight;bend=null;}
            }
        }
        readonly Constraint[] limbs={new Constraint(),new Constraint(),new Constraint(),new Constraint()};
        readonly Action resync;
        FullBodyBipedIK component;
        IKSolverFullBodyBiped solver;
        IKSolver.UpdateDelegate preStamp,postStamp;
        Animator body;
        bool guarded;
        int retry;
        internal FullBodyBipedIK Component {get{return component;}}
        internal int Bypasses {get;private set;}
        internal bool Bound {get{return component && solver!=null;}}
        internal DancerIkScope(Action resyncPose){resync=resyncPose;}
        internal void Bind(ChaControl target) {
            // Allow for scene teardown, an animator reload, and heel plugins
            // which can replace the solver's post-update delegate on a shoe swap.
            Undo();
            Animator current=target?target.animBody:null;
            if(current && current==body){
                if(component && component.solver==solver && solver!=null){EnsureCallbacks();return;}
                if(solver==null && Time.frameCount<retry)return;
            }
            Release();
            if(!target || !current)return;
            body=current;
            component=body.GetComponent<FullBodyBipedIK>();
            if(!component || component.solver==null){retry=Time.frameCount+20;return;}
            solver=component.solver;
            EnsureCallbacks();
        }
        void EnsureCallbacks(){
            if(preStamp==null || !object.ReferenceEquals(solver.OnPreUpdate,preStamp)){
                solver.OnPreUpdate-=Before;
                solver.OnPreUpdate+=Before;
                preStamp=solver.OnPreUpdate;
            }
            if(postStamp==null || !object.ReferenceEquals(solver.OnPostUpdate,postStamp)){
                solver.OnPostUpdate-=After;
                solver.OnPostUpdate+=After;
                postStamp=solver.OnPostUpdate;
            }
        }
        void Before(){
            if(guarded || !component || solver==null || !solver.initiated)return;
            if(solver.effectors==null || solver.effectors.Length<9 || solver.chain==null || solver.chain.Length<5)return;
            guarded=true;
            limbs[0].Hold(solver.leftHandEffector,solver.leftArmChain);
            limbs[1].Hold(solver.rightHandEffector,solver.rightArmChain);
            limbs[2].Hold(solver.leftFootEffector,solver.leftLegChain);
            limbs[3].Hold(solver.rightFootEffector,solver.rightLegChain);
            Bypasses++;
        }
        void Undo(){
            if(!guarded)return;
            guarded=false;
            for(int i=0;i<limbs.Length;i++)limbs[i].Restore();
        }
        void After(){
            if(!guarded)return;
            Undo();
            // MMDD has already incorporated the shoe angles. Present its final
            // skeleton before skinning, even if Stiletto adjusted it in this pass.
            if(resync!=null)resync();
        }
        internal void Release(){
            Undo();
            if(solver!=null){solver.OnPreUpdate-=Before;solver.OnPostUpdate-=After;}
            component=null;solver=null;body=null;retry=0;
            preStamp=postStamp=null;
        }
    }
}

namespace FreeDance {
    // Use the game's own override mechanism, as kPlug does. A fixed neutral
    // source keeps the native state machine and its parameters valid, while
    // only MMD supplies motion to the dancer. No clips or cards are saved.
    internal sealed class DancerBodyScope {
        Animator animator;
        RuntimeAnimatorController original;
        AnimatorOverrideController hold;
        float priorSpeed;
        bool bound;
        static AnimationClip neutral;
        internal bool NativeLayers {get;private set;}
        // Stock standing interaction clips have local avatar masks. Keep their
        // real durations and blend trees, including any active game overrides.
        static bool IsInteraction(string name){
            return name.StartsWith("Te_",StringComparison.Ordinal) ||
                   name.StartsWith("Yubi_",StringComparison.Ordinal) ||
                   name.StartsWith("Sita_",StringComparison.Ordinal) ||
                   name.StartsWith("Denma_",StringComparison.Ordinal) ||
                   name.StartsWith("Vibe_",StringComparison.Ordinal);
        }
        internal bool Bound {get{return bound && animator && hold && animator.runtimeAnimatorController==hold;}}
        internal bool Changed(ChaControl c) {
            return bound && (!animator || !c || c.animBody!=animator || !hold || animator.runtimeAnimatorController!=hold);
        }
        static AnimationClip FindStand(){
            if(neutral)return neutral;
            var stock=CommonLib.LoadAsset<RuntimeAnimatorController>("custom/custompose.unity3d","custom_pose",false,"");
            if(!stock)return null;
            foreach(var clip in stock.animationClips)
                if(clip && clip.name=="Stand_00_00"){neutral=clip;break;}
            return neutral;
        }
        internal void Acquire(ChaControl dancer){
            if(bound || !dancer || !dancer.animBody)return;
            animator=dancer.animBody;
            original=animator.runtimeAnimatorController;
            if(!original)return;
            var root=original;
            for(int i=0;i<6 && root is AnimatorOverrideController;i++){
                var link=((AnimatorOverrideController)root).runtimeAnimatorController;
                if(link==root || !link)break;
                root=link;
            }
            var fixedClip=FindStand();
            if(!fixedClip)throw new InvalidOperationException("未找到本体的中性站姿 Stand_00_00。");
            priorSpeed=animator.speed;
            try{
                hold=new AnimatorOverrideController(root);
                var replacements=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<AnimationClip,AnimationClip>>(hold.overridesCount);
                hold.GetOverrides(replacements);
                if(replacements.Count==0)throw new InvalidOperationException("当前人物没有可以替换的动作。");
                var active=original as AnimatorOverrideController;
                for(int i=0;i<replacements.Count;i++){
                    var key=replacements[i].Key;
                    var clip=fixedClip;
                    if(key && IsInteraction(key.name)){
                        clip=active ? active[key] : key;
                        if(!clip)clip=key;
                        NativeLayers=true;
                    }
                    replacements[i]=new System.Collections.Generic.KeyValuePair<AnimationClip,AnimationClip>(key,clip);
                }
                hold.ApplyOverrides(replacements);
                hold.name=original.name;
                animator.runtimeAnimatorController=hold;
                bound=true;
                animator.speed=NativeLayers?1f:0f;
            }catch{Release();throw;}
        }
        internal void Keep(bool timer){
            if(!Bound)return;
            // Leave native timing to the scene even between clicks and during release.
            if(NativeLayers)return;
            float speed=timer && neutral?Mathf.Clamp(neutral.length/.45f,1f,20f):0f;
            if(animator.speed!=speed)animator.speed=speed;
        }
        internal void Release(){
            if(animator && hold && animator.runtimeAnimatorController==hold){
                animator.runtimeAnimatorController=original;
                animator.speed=priorSpeed;
            }else if(animator && bound && animator.speed==0f){
                animator.speed=priorSpeed;
            }
            if(hold)UnityEngine.Object.Destroy(hold);
            NativeLayers=false;animator=null;original=null;hold=null;bound=false;
        }
    }
}
