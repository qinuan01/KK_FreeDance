using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeDance {
    // Calibrate a vertical placement offset from the visible soles. The offset
    // is held through airborne poses, rather than planting the feet each frame.
    internal sealed class DanceGround {
        readonly RaycastHit[] hits=new RaycastHit[24];
        readonly List<Vector3> vertices=new List<Vector3>(4096);
        readonly List<SkinnedMeshRenderer> meshes=new List<SkinnedMeshRenderer>();
        readonly Transform[] joints=new Transform[4];
        readonly Transform[] authored=new Transform[4];
        readonly float[] neutral=new float[4];
        Mesh sample;
        ChaControl actor;
        GameObject shoe;
        int footwear=-1, lastTick=-1, nextBake, nextRay, samples;
        bool ready, calibrated, hasFloor, probed;
        float ground, lift, terrain, motionScale, penetration;
        readonly float[] measured=new float[3];
        int refreshAt;
        internal void Recalibrate(){
            samples=0;penetration=0;calibrated=false;probed=false;
            nextBake=nextRay=refreshAt=0;
        }
        Vector3 lastProbe;
        internal float Correction {get;private set;}
        internal bool Calibrated {get{return calibrated;}}

        internal void Bind(ChaControl target,Transform dummy,
                           Transform footL,Transform toeL,Transform footR,Transform toeR){
            actor=target;
            if(!dummy || !footL || !toeL || !footR || !toeR || !actor || !actor.objBodyBone)return;
            authored[0]=footL;authored[1]=toeL;authored[2]=footR;authored[3]=toeR;
            for(int i=0;i<authored.Length;i++)neutral[i]=authored[i].position.y-dummy.position.y;
            foreach(var joint in actor.objBodyBone.GetComponentsInChildren<Transform>(true)){
                switch(joint.name){
                    case "cf_j_leg03_L":joints[0]=joint;break;
                    case "cf_j_toes_L":joints[1]=joint;break;
                    case "cf_j_leg03_R":joints[2]=joint;break;
                    case "cf_j_toes_R":joints[3]=joint;break;
                }
            }
            ready=joints[0] && joints[1] && joints[2] && joints[3];
        }

        void RefreshMeshes(GameObject activeShoe){
            meshes.Clear();
            foreach(var r in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
                if(!r || !r.sharedMesh)continue;
                string name=r.name;
                if((activeShoe && r.transform.IsChildOf(activeShoe.transform)) || name=="o_body_a" ||
                    name.StartsWith("o_sock",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("o_cf_sock",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("o_panst",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("o_stocking",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("o_tights",StringComparison.OrdinalIgnoreCase))meshes.Add(r);
            }
        }

        bool Floor(Vector3 origin,Vector3 reference,out float y){
            y=reference.y;
            origin.y=reference.y+.35f;
            float best=float.PositiveInfinity;
            int count=Physics.RaycastNonAlloc(origin,Vector3.down,hits,.72f,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){
                var hit=hits[i];
                var col=hit.collider;
                if(!col || hit.normal.y<.8f || col.GetComponentInParent<ChaControl>() || col.attachedRigidbody)continue;
                float dist=Mathf.Abs(hit.point.y-reference.y);
                if(dist>=best)continue;
                best=dist;y=hit.point.y;
            }
            return !float.IsPositiveInfinity(best);
        }

        bool SampleSole(float originY,out float low){
            low=float.PositiveInfinity;
            if(!sample)sample=new Mesh();
            Vector3 a=joints[0].position,b=joints[1].position,c=joints[2].position,d=joints[3].position;
            foreach(var r in meshes){
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMesh)continue;
                r.BakeMesh(sample);
                sample.GetVertices(vertices);
                var matrix=Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                for(int i=0;i<vertices.Count;i++){
                    Vector3 p=matrix.MultiplyPoint3x4(vertices[i]);
                    if(p.y>=low || p.y<originY-.45f || p.y>originY+.45f)continue;
                    if(Mathf.Min(Mathf.Min((p-a).sqrMagnitude,(p-b).sqrMagnitude),
                                 Mathf.Min((p-c).sqrMagnitude,(p-d).sqrMagnitude))>.029f)continue;
                    low=p.y;
                }
            }
            return !float.IsPositiveInfinity(low);
        }

        internal bool Update(Transform dummy,Vector3 origin,Vector3 mapOrigin,float height,float scale,bool enabled){
            int tick=Time.frameCount;
            float old=Correction;
            if(!ready || !enabled || !actor || !dummy){
                if(calibrated || samples!=0)Recalibrate();
                Correction=0;
                return old!=0;
            }
            if(tick==lastTick)return false;
            lastTick=tick;
            var status=actor.fileStatus;
            int index=status.shoesType==0?7:8;
            var clothes=actor.objClothes;
            GameObject selected=clothes!=null && index<clothes.Length && status.clothesState!=null &&
                index<status.clothesState.Length && status.clothesState[index]==0?clothes[index]:null;
            if(selected && !selected.activeInHierarchy)selected=null;
            if(index!=footwear || selected!=shoe || !Mathf.Approximately(scale,motionScale)){
                footwear=index;shoe=selected;motionScale=scale;
                Recalibrate();
            }
            float left=Mathf.Min(Elevation(0,dummy),Elevation(1,dummy));
            float right=Mathf.Min(Elevation(2,dummy),Elevation(3,dummy));
            float air=Mathf.Min(left,right);
            Vector3 point=Mathf.Abs(left-right)<.025f?
                (joints[1].position+joints[3].position)*.5f:(left<right?joints[1].position:joints[3].position);
            if(tick>=nextRay){
                nextRay=tick+8;
                if(!probed || (new Vector2(point.x-lastProbe.x,point.z-lastProbe.z)).sqrMagnitude>.0009f){
                    lastProbe=point;probed=true;
                    float found;
                    hasFloor=Floor(point,mapOrigin,out found) || Floor(origin,mapOrigin,out found);
                    ground=found;
                }
            }
            terrain=hasFloor?ground-mapOrigin.y:0;
            // Use ankle and toe together to avoid treating a planted tiptoe as
            // a jump. Hold the established correction on bent/airborne poses.
            // Separate the clip's below-neutral start from the shoe offset.
            // Positive displacement belongs to the dance, including jumps.
            if(air<.035f)penetration=Mathf.Clamp(-air-.003f,0f,.15f);
            if(tick>=nextBake && air<(samples==0?.035f:.018f) && air>-.12f){
                if(tick>=refreshAt || samples==2){
                    RefreshMeshes(shoe);
                    refreshAt=tick+600;
                }
                float sole;
                nextBake=tick+18;
                if(SampleSole(origin.y+old,out sole)){
                    // The first visible shoe may still have the pre-dance IK pose.
                    // Recheck after startup and keep the median of recent contacts.
                    float proposal=Mathf.Clamp(origin.y+Mathf.Max(0,air-.008f)-penetration-(sole-old),-.32f,.32f);
                    measured[samples%3]=proposal;
                    samples++;
                    if(!calibrated){lift=proposal;calibrated=true;}
                    if(samples>=3){
                        float a=measured[0],b=measured[1],c=measured[2];
                        float mid=Mathf.Max(Mathf.Min(a,b),Mathf.Min(Mathf.Max(a,b),c));
                        float error=Mathf.Abs(mid-lift);
                        bool agree=Mathf.Abs(mid-proposal)<.02f &&
                            (Mathf.Abs(measured[(samples-2)%3]-proposal)<.024f ||
                             Mathf.Abs(measured[samples%3]-proposal)<.024f);
                        if(agree && error>.008f)lift=mid;
                        // At steady state only probe occasionally. A large change
                        // schedules a quick second contact even on the same shoe.
                        nextBake=tick+(samples<6 || Mathf.Abs(proposal-lift)>.032f?24:240);
                    }
                }else refreshAt=0;
            }
            float desired=lift+terrain+(calibrated?penetration:0);
            Correction=Mathf.Abs(old-desired)<.001f?desired:
                Mathf.MoveTowards(old,desired,Mathf.Max(.003f,Time.unscaledDeltaTime*.55f));
            return Mathf.Abs(Correction-old)>.00001f;
        }

        float Elevation(int index,Transform dummy){
            return authored[index].position.y-dummy.position.y-neutral[index];
        }

        internal void Close(){
            if(sample)UnityEngine.Object.Destroy(sample);
            sample=null;
        }
    }
}
