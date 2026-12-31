using System;
using System.Collections.Generic;
using UnityEngine;
using CharaAnime;
using Object = UnityEngine.Object;

namespace FreeDance {
    // Only this short-lived adapter knows about the live characters. The installed
    // MMDD owns the dummy rig, bone math, track curves, leg solver and keyframes.
    public sealed class LivePose {
        sealed class Slot {
            public Transform target;
            public MmddPoseController.SyncSetting setting;
            public bool p, r;
            public Vector3 pos;
            public Quaternion rot;
            public void Save() {
                if (!target) return;
                if (p) pos = target.localPosition;
                if (r) rot = target.localRotation;
            }
            public void Restore() {
                if (!target) return;
                if (p) target.localPosition = pos;
                if (r) target.localRotation = rot;
            }
        }
        sealed class Face {
            public SkinnedMeshRenderer mesh;
            public Mesh shape;
            public int index;
            public float value, baseline;
            public bool captured;
            public float Read(){return value;}
            public void Write() {
                if (!mesh || !shape || mesh.sharedMesh != shape) return;
                if (!captured) {baseline = mesh.GetBlendShapeWeight(index); captured = true;}
                mesh.SetBlendShapeWeight(index,value);
            }
            public void Restore() {
                if (captured && mesh && shape && mesh.sharedMesh == shape)
                    mesh.SetBlendShapeWeight(index,baseline);
                captured=false;
            }
        }
        readonly DanceGround ground=new DanceGround();
        public bool AutoGround=true;
        internal HandCtrl InputHand;
        readonly DanceInputClock inputClock=new DanceInputClock();
        public bool NativeReaction;
        DanceNativeReaction nativeReaction;
        public float GroundOffset {get{return AutoGround?ground.Correction:0f;}}
        public bool GroundReady {get{return ground.Calibrated;}}
        public void BindGround(Transform footL,Transform toeL,Transform footR,Transform toeR){
            ground.Bind(Target,Dummy,footL,toeL,footR,toeR);
        }
        internal void RecalibrateGround(){ground.Recalibrate();}
        internal void AlignGround(){
            if(Enable && ground.Update(Dummy,Origin,basePoint,lastOffset.y,MotionScale,AutoGround))
                SyncPose(true,false);
        }
        public bool LocalMouth, AnchorMouth=true;
        public float MouthOffset, MouthRoll;
        Slot mouthAnchor;
        public bool UseMotionCache=true,CameraCached;
        public int CachedTracks,CachedBlends,FastBlends;
        public int PlacementVersion {get;private set;}
        Vector3 lastOffset;
        float lastYaw;
        public BlendBatch NewBlendBatch(){return new BlendBatch(this);}
        public MotionBatch NewMotionBatch(){return new MotionBatch();}
        public readonly ChaControl Target;
        internal readonly GameObject Rig, Body, Head;
        internal readonly int Outfit, RootId;
        internal readonly Transform Parent;
        public Transform Dummy;
        public AudioSource Sound;
        public bool Enable, EnableHeelzUpdate, Playing, Loop, Refresh;
        public bool Initialized {get { return true; }}
        public int BoneTracks, OtherTracks, BoneCount, FaceTracks, CameraKeys, Keys, IkCount;
        public float Total, Frame, RigScale, AxisScale;
        public float Speed=1f, MotionScale=1f, CamDistance=1f, Volume=0.8f;
        public Vector3 Origin {get; private set;}
        public Quaternion Heading {get; private set;}
        public string Warnings="";
        public int PairCount {get {return pairs.Count;}}
        public int BlendCount {get {return faces.Count;}}
        readonly DanceEyes eyes=new DanceEyes();
        readonly List<Slot> gaze=new List<Slot>();
        public void AddEyeKey(int id,double frame,double weight){eyes.Add(id,frame,weight);}
        public bool EyeHeld {get{return eyes.Bound;}}
        internal void FinalEyes(){
            if(!Enable || !layer || !Target || !Dummy)return;
            for(int i=0;i<gaze.Count;i++)if(gaze[i].target)gaze[i].setting.DoSync();
            eyes.Apply(Frame);
        }
        readonly DanceMouth mouth=new DanceMouth();
        public bool MouthHeld {get{return mouth.Bound;}}
        public int MouthTracks {get{return mouth.Count;}}
        readonly DancerBodyScope bodyControl=new DancerBodyScope();
        readonly DancerIkScope gameIk;
        internal bool ControllerHeld {get{return bodyControl.Bound;}}
        internal bool LimbGuard {get{return gameIk.Bound;}}
        internal void Acquire() {
            nativeReaction=new DanceNativeReaction(Rig.transform,delegate{return gameIk.Component;});
            bodyControl.Acquire(Target);
            eyes.Bind(Target);
            if(eyes.Bound)faces.RemoveAll(delegate(Face f){return eyes.Owns(f.mesh,f.index);});
            gameIk.Bind(Target);
            if(FaceTracks>0 && faces.Count>0 && mouth.Prepare(Target)){
                for(int i=0;i<faces.Count;i++){
                    Face f=faces[i];mouth.Add(f.mesh,f.index,f.Read);
                }
                if(!mouth.Start())mouth.Release();
            }
        }
        // Keep the last MMDD frame active between Unity updates; do not
        // expose one frame of native animation to cloth, skinning or hair.
        internal void PrepareFrame(){
            RestoreCamera();
            if(nativeReaction!=null){
                nativeReaction.Enabled=NativeReaction;
                if(NativeReaction)DanceNativeReaction.Active=nativeReaction;
                else nativeReaction.Release();
            }
            bool timer=!bodyControl.NativeLayers && inputClock.Update(InputHand,Target,NativeReaction);
            bodyControl.Keep(timer);
            gameIk.Bind(Target);
            if(!Solo)RestoreOthers();
        }
        internal void ReleaseControls(){
            if(nativeReaction!=null)nativeReaction.Release();
            inputClock.Release();
            eyes.Release();
            mouth.Release();
            gameIk.Release();
            bodyControl.Release();
        }
        void SyncAfterGameIK() {
            if(!layer || !Enable || !Target || !Rig || !Dummy)return;
            SyncPose(true,false);
        }
        readonly List<Slot> pairs=new List<Slot>();
        readonly Dictionary<long,Face> faceMap=new Dictionary<long,Face>();
        readonly List<Face> faces=new List<Face>();
        readonly List<Renderer> hidden=new List<Renderer>();
        readonly List<Renderer> candidates=new List<Renderer>();
        readonly Vector3 basePoint;
        readonly Quaternion baseYaw;
        Camera used;
        Vector3 oldPos, camPos;
        Quaternion oldRot, camRot;
        float oldFov, camFov;
        bool layer, camReady;
        int firstSync = -1;
        public bool Solo = true;
        public bool CameraEnabled = true;
        public bool Visible = true;
        public LivePose(ChaControl cha) {
            Target=cha;
            gameIk=new DancerIkScope(SyncAfterGameIK);
            Rig=cha.objBodyBone;
            Body=cha.objBody;
            Head=cha.objHead;
            Parent=Body.transform.parent;
            if (!Parent || Parent.Find("VmdDummyBone"))
                throw new InvalidOperationException("检测到已有的 MMD 骨骼，请停止其他播放器。");
            Outfit=cha.fileStatus.coordinateType;
            RootId=cha.GetInstanceID();
            basePoint=cha.transform.position;
            baseYaw=Quaternion.Euler(0,cha.transform.eulerAngles.y,0);
            SetPlacement(Vector3.zero,0);
        }
        public bool Matches() {
            return Target && Target.isActiveAndEnabled && Target.objBodyBone==Rig &&
                Rig && Body && Head && Target.objBody==Body && Target.objHead==Head &&
                Target.fileStatus.coordinateType==Outfit && Parent && Dummy &&
                Body.transform.parent==Parent && !bodyControl.Changed(Target);
        }
        public void AddOther(ChaControl c) {
            if(!c || c==Target) return;
            foreach(var r in c.GetComponentsInChildren<Renderer>(true)) {
                if(r && (r is SkinnedMeshRenderer || r is MeshRenderer) && !candidates.Contains(r))
                    candidates.Add(r);
            }
        }
        public void SetPlacement(Vector3 offset,float yaw) {
            if(PlacementVersion==0 || !lastOffset.Equals(offset) || lastYaw!=yaw){
                PlacementVersion++;lastOffset=offset;lastYaw=yaw;
            }
            Origin=basePoint+baseYaw*offset;
            Heading=baseYaw*Quaternion.Euler(0,yaw,0);
            if(Dummy) {Dummy.position=Origin+Vector3.up*GroundOffset;Dummy.rotation=Heading;}
        }
        public void ClearBoneSyncSetting(){ pairs.Clear();gaze.Clear();mouthAnchor=null; }
        public void AddBoneSyncSetting(GameObject to, GameObject from, int flags) {
            if (!to || !from || !to.transform.IsChildOf(Rig.transform))
                throw new InvalidOperationException("MMDD 的目标骨骼不属于所选角色。");
            Slot s=new Slot();
            s.target=to.transform;
            s.setting=new MmddPoseController.SyncSetting(to,from,flags);
            s.p=(flags & 0x70007)!=0;
            s.r=(flags & 0x700070)!=0;
            if(s.target.name=="cf_J_MouthBase_ty" && s.p && s.r)mouthAnchor=s;
            if(s.target.name=="cf_J_hitomi_tx_L" || s.target.name=="cf_J_hitomi_tx_R")gaze.Add(s);
            pairs.Add(s);
        }
        public void SetBlendShapeWeight(SkinnedMeshRenderer mesh,int index,float value) {
            if (!mesh || !mesh.sharedMesh || index<0 || index>=mesh.sharedMesh.blendShapeCount) return;
            long key=((long)mesh.GetInstanceID()<<32)|(uint)index;
            Face v;
            if (!faceMap.TryGetValue(key,out v)) {
                v=new Face{mesh=mesh,index=index,shape=mesh.sharedMesh};
                faceMap.Add(key,v);faces.Add(v);
            }
            if (Finite(value)) v.value=value;
        }
        public void ResetAll() {
            for(int i=0;i<faces.Count;i++) faces[i].Restore();
            faces.Clear();faceMap.Clear();
        }
        public void SetCamera(Vector3 pivot,Vector3 angles,Vector3 distance,float fov) {
            camRot=Quaternion.Euler(angles);
            camPos=camRot*distance+pivot;
            camFov=Mathf.Clamp(fov,1f,150f);
            camReady=Finite(camPos.sqrMagnitude)&&Finite(camFov);
        }
        public void RenderCamera(Camera output) {
            if(!output || !camReady || !CameraEnabled || !Enable)return;
            if(used && used!=output)RestoreCamera();
            if(!used) {
                used=output;oldPos=output.transform.position;oldRot=output.transform.rotation;
                oldFov=output.fieldOfView;
            }
            used.transform.position=camPos+Vector3.up*GroundOffset;
            used.transform.rotation=camRot;
            used.fieldOfView=camFov;
        }
        public void RestoreCamera(){
            if(used) {
                used.transform.position=oldPos;used.transform.rotation=oldRot;
                used.fieldOfView=oldFov;
            }
            used=null;
        }
        public void OptionalError(string kind,string detail){
            Warnings+=" "+(kind=="audio"?"音频":kind=="face"?"表情":"镜头")+"未启用";
            Debug.LogWarning("[KK_FreeDance] "+kind+" skipped: "+detail);
        }
        static bool Finite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        // MMDD normally attaches one pose controller to a Studio tree node.
        // Here its unmodified SyncSetting objects are attached for this dance session only.
        public void DoBoneSync(bool force) { SyncPose(force,true); }
        void SyncPose(bool force,bool updateSurfaces) {
            if(!Enable || !Dummy || !Rig)return;
            if(layer && firstSync==Time.frameCount && !force)return;
            if(!layer) {
                for(int i=0;i<pairs.Count;i++) pairs[i].Save();
                layer=true;
            }
            if(nativeReaction!=null)nativeReaction.Restore();
            if(updateSurfaces)firstSync=Time.frameCount;
            Dummy.position=Origin+Vector3.up*GroundOffset;Dummy.rotation=Heading;
            for(int i=0;i<pairs.Count;i++){
                Slot s=pairs[i];
                if(s!=mouthAnchor || !LocalMouth || !AnchorMouth || !mouth.Bound){
                    s.setting.DoSync();
                    continue;
                }
                // Restore the original card-relative anchor on every pass.
                // Offset and roll are absolute, never added to the previous pass.
                Vector3 local=s.pos;
                local.x-=MouthOffset*.001f;
                s.target.localPosition=local;
                s.target.localRotation=s.rot*Quaternion.Euler(0f,0f,MouthRoll);
            }
            if(nativeReaction!=null)nativeReaction.Apply();
            // Post-IK and ground correction change only the skeleton.
            if(!updateSurfaces)return;
            for(int i=0;i<faces.Count;i++) faces[i].Write();
            mouth.Apply();
            eyes.Apply(Frame);
            if(Solo) {
                for(int i=0;i<candidates.Count;i++) {
                    var r=candidates[i];
                    if(r && r.enabled && r.gameObject.activeInHierarchy){
                        if(!hidden.Contains(r))hidden.Add(r);
                        r.enabled=false;
                    }
                }
            }
        }
        void RestoreOthers(){
            for(int i=0;i<hidden.Count;i++)if(hidden[i])hidden[i].enabled=true;
            hidden.Clear();
        }
        public void RestoreFrame() {
            RestoreCamera();
            if(!layer)return;
            for(int i=pairs.Count-1;i>=0;i--)pairs[i].Restore();
            for(int i=0;i<faces.Count;i++)faces[i].Restore();
            RestoreOthers();
            layer=false;firstSync=-1;
        }
        public void UpdateSound(){
            if(!Sound)return;
            Sound.pitch=Speed;Sound.volume=Volume;
            if(Playing && Sound.clip && Sound.isPlaying && Frame/30f<Sound.clip.length &&
               Mathf.Abs(Sound.time-Frame/30f)>.12f)Sound.time=Frame/30f;
        }
        // Guard MMDD's prepare/restore phase. A live animator can already have
        // a translated root/hips when the file is opened.
        public sealed class Snapshot:IDisposable {
            readonly List<Transform> joints=new List<Transform>();
            readonly List<Vector3> pos=new List<Vector3>(),scale=new List<Vector3>();
            readonly List<Quaternion> rot=new List<Quaternion>();
            public Snapshot(LivePose p,bool prepare) {
                if(!p.Rig) return;
                foreach(var t in p.Rig.GetComponentsInChildren<Transform>(true)){
                    if (!t) continue;
                    joints.Add(t);pos.Add(t.localPosition);scale.Add(t.localScale);rot.Add(t.localRotation);
                }
                if(prepare) {
                    Transform r=p.Rig.transform;
                    r.localPosition=Vector3.zero;r.localRotation=Quaternion.identity;
                    // KK stock female skeleton's base pose (local units), before
                    // cf_n_height scales the character. Do not edit actual body sizes.
                    var h=r.Find("cf_n_height/cf_j_hips");
                    if(h && p.Target.sex==1) h.localPosition=new Vector3(0,1.1435f,0);
                }
            }
            public void Dispose() {
                for(int i=0;i<joints.Count;i++) {
                    var t=joints[i];
                    if(!t) continue;
                    if(!t.localPosition.Equals(pos[i]))t.localPosition=pos[i];
                    if(!t.localRotation.Equals(rot[i]))t.localRotation=rot[i];
                    if(!t.localScale.Equals(scale[i]))t.localScale=scale[i];
                }
            }
        }
        public void Close() {
            ReleaseControls();RestoreFrame();ResetAll();ground.Close();
            if(Sound){ Sound.Stop();Object.Destroy(Sound.gameObject); }
            Sound=null;
            Enable=Playing=false;
            if(Dummy) {
                Dummy.name="FreeDance.Ended";
                Dummy.gameObject.SetActive(false);
                Object.Destroy(Dummy.gameObject);
            }
            pairs.Clear();candidates.Clear();
        }
    }
}
