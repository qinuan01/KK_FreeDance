# -*- coding: utf-8 -*-
# This module is an environment adapter. The actual player, parser, bone definitions,
# interpolation, IK and face tracks come from the installed MMDD 2.9.4.
# Nothing is imported from the chosen VMD or music directory.
import clr
for ref in ('StdLib','UnityEngine','UnityEngine.UI','Unity.Python.Modules',
            'Assembly-CSharp','Assembly-CSharp-firstpass','InputSimulator',
            'VNHelper','NLayer','CharaAnime','KKAPI','BepInEx'):
    clr.AddReference(ref)

import os, sys, types, math, traceback
from UnityEngine import Vector3, GameObject, AudioSource, Object
from CharaAnime import MmddUtility, CCDIKSolver, MmddPoseController
import vngameengine as ve
# This interpreter is private to this plugin. Select the existing KK mappings,
# without running VNGE's studio bootstrap or modifying its files.
ve.get_engine_id = lambda: 'charastudio'
ve.get_engine_id2 = lambda: 'KK_charastudio'
import extplugins

def info(**args):
    x = ve.GData()
    x.__dict__.update(args)
    return x

class PoseManager(object):
    def GetPoseController(self, oci):
        return oci.port
    def RemovePoseController(self, oci):
        oci.port.Enable = False

class AnimeBridge(object):
    isDetected = True
    Manager = PoseManager()
    GizmosMgr = None

class FaceBridge(object):
    isDetected = True
    def GetBlendShapesEditor(self, oci):
        return oci.port

# Replace the two *Studio services*, not CharaAnime's solver or SyncSetting.
extplugins.CharaAnime = AnimeBridge
import vmdlib
import mmddirector
import vnsound
extplugins.AIPE = FaceBridge

class FreeActor(ve.HSNeoOCIChar):
    @property
    def as_actor(self):
        return self

class TimerHost(object):
    isCharaStudio = True
    isNEOV2 = False
    engine_name = "KK"
    def __init__(self, port):
        self.port = port
        self.gdata = info(mmdd_config=info(useVisibleFrameDefault=False,
                              useHeelsPluginDefault=False, fileDialog='api'))
        self.finished = self.progress = None
        self.duration = self.elapsed = 0.0
    def append_update_job(self, job, ctrl):
        job(self, ctrl)
    def set_timer(self, duration, finished, progress):
        self.duration = float(duration)
        self.elapsed = 0.0
        self.finished = finished
        self.progress = progress
        return 1
    def clear_timer(self, token, notify):
        old = self.finished
        self.finished = self.progress = None
        if old and notify:
            # IronPython's time.clock has limited precision for back-to-back calls.
            try:
                old(self)
            except ZeroDivisionError:
                if self.director.isPlaying: raise
    def advance(self, dt):
        if self.progress and dt > 0:
            self.elapsed += dt
            self.progress(self, dt, min(self.elapsed, self.duration), self.duration)
            if self.elapsed >= self.duration:
                self.clear_timer(1, True)

_OriginalSoundSource = vnsound.SoundSource
class AudioBridge(_OriginalSoundSource):
    def CreateGameObject(self, parentId, position):
        self.audioGO = GameObject('FreeDance.LocalAudio')
        self.audioGO.transform.position = position
    def CreateAudioSource(self, kind):
        self.audioSource = self.audioGO.AddComponent[AudioSource]()
        self.audioSource.playOnAwake = False
        self.audioSource.spatialBlend = 0.0
        self.audioSource.loop = False
        self.audioType = kind
    _atEnd = False
    def SetTime(self, value):
        if not self.isLoaded: return
        # In Unity 5.6 the exclusive end sample is not a valid seek position.
        # Director clamps to length when a shorter audio track has run out.
        if value >= self.length - 0.0001:
            if not self._atEnd: self.audioSource.Stop()
            self._atEnd = True
            return
        self._atEnd = False
        if value >= 0: self.audioSource.time = value
    def Play(self):
        if not self._atEnd: _OriginalSoundSource.Play(self)
    def Cleanup(self):
        clip = None
        if self.audioSource:
            self.audioSource.Stop()
            clip = self.audioSource.clip
            self.audioSource.clip = None
        if self.audioGO: Object.Destroy(self.audioGO)
        if clip: Object.Destroy(clip)
        self.audioSource = self.audioGO = None

# Don't attach audio to Studio's sound manager. Use the same controller/decoder.
vnsound.SoundSource = AudioBridge

def runtime_info():
    return ('Director=' + mmddirector.__file__ + ' | VmdLib=' + vmdlib.__file__ +
            ' | Utility=' + str(vmdlib.UseUtility()) + ' | Bones=' +
            vmdlib.MotionController.DefaultDefineFile())

# Worker only. Do not create or access scene objects here.
def decode_file(path, batch):
    result = vmdlib.VmdLib.loadVmd(path)
    if len(result) != 5: raise ValueError(result[0])
    frames = result[3]
    if batch is not None and frames and len(frames) <= 100000:
        try:
            for k in frames:
                batch.Append(k.frameNo,k.posX,k.posY,k.posZ,k.rotX,k.rotY,k.rotZ,k.dist,k.viewAngle,
                             k.xCurve,k.yCurve,k.zCurve,k.rCurve,k.dCurve,k.vCurve)
        except Exception:
            batch = None
    else:
        batch = None
    return result, batch

def read_files(motion, face, camera, main, facial, cam):
    m, f, c = main[0], facial[0], cam[0]
    if not m[1]: raise ValueError(u'动作文件没有骨骼帧。')
    if face and not f[2]: raise ValueError(u'所选表情文件没有表情帧。')
    if camera and not c[3]: raise ValueError(u'所选镜头文件没有镜头帧。')
    return (motion,m[1],m[4],face or motion,f[2],camera or motion,c[3],cam[1])

def cache_camera(port, cc, batch):
    if batch is None or not port.UseMotionCache or not vmdlib.UseUtility(): return
    native = cc.setFrame
    def play(frame):
        if not cc.enable: return
        if cc.useQuaternion or cc.postProcess or cc.enableMultiTarget or cc.delay or cc.playbackSpeed != 1:
            return native(frame)
        batch.Apply(port,frame,cc.offPos,cc.offRot,cc.posScale,cc.dstScale)
    cc.setFrame = play
    port.CameraCached = True

def make_camera(director, path, frames):
    # CameraController.__init__ expects a Studio camera data holder. Supply
    # only that holder while the original constructor runs in this interpreter.
    import Studio
    original = sys.modules.get('Studio')
    shim = types.ModuleType('Studio')
    shim.Studio = info(Instance=info(cameraCtrl=info(cameraData=info())))
    sys.modules['Studio'] = shim
    try:
        cc = vmdlib.CameraController(path, frames)
    finally:
        if original is None: sys.modules.pop('Studio', None)
        else: sys.modules['Studio'] = original
    director.addCameraController(cc)
    return cc

def make_audio(dd, port, path):
    if not path: return
    sc = vmdlib.SoundController()
    try:
        err = sc.loadWavFile(path)
        if err or not sc.soundSource.isLoaded:
            raise ValueError(err or 'empty audio clip')
        port.Sound = sc.soundSource.audioSource
        dd.soundControllers.append(sc)
    except:
        sc.cleanup()
        raise


# A private per-play view of VmdLib's *already imported* indexed motion.
# It never edits VmdLib on disk or other Director instances. The full
# controller is still called for a shoe switch or unsupported index modes.
class _TrackView(object):
    def __init__(self, track):
        self.track = track
    def __len__(self):
        return self.track.Count
    def __getitem__(self, i):
        if i < -self.track.Count or i >= self.track.Count: raise IndexError(i)
        return self.track.Get(i)

def _solver(mc, w):
    def solve(frame):
        if mc.getRangeIndexValue(frame, w.ikSolverIndex[2], w.ikDefaultEnable):
            w.solveFunc()
    return solve

class _IndexedMotion(object):
    def __init__(self, mc, batch):
        self.mc = mc
        self.batch = batch
        self.native = mc.setFrame
        self.index = mc.workBoneIndexBuffer
        self.scale = mc.charScale
        self.bindings = []
        # All preparations happen before swapping a single reference.
        by_name = {}
        by_index = {}
        for name, frames in mc.boneKeyFrames.items():
            ch = batch.NewChannel(len(frames))
            for k in frames:
                ch.Append(k.frameNo, k.position, k.rotation,
                          k.xCurve, k.yCurve, k.zCurve, k.rCurve)
            view = _TrackView(ch)
            by_name[name] = view
            by_index[id(frames)] = view
        replace = []
        for w in self.index:
            src = None
            if w.needGetFrame:
                view = by_index[id(w.keyframes)]
                src = view.track
                replace.append((w, view))
            slot = batch.Bind(w.transform, src, bool(w.needRotation), bool(w.needPosition),
                              w.wRotation, w.wPosition)
            if w.needGetFrame:
                self.bindings.append((slot, w.boneAdjust))
                if w.needLimitAxis: slot.Limit(w.referAxis, w.limitAxis)
            if w.needTrackRot or w.needTrackPos:
                slot.Follow(w.trackSrcTransform, w.trackScale, bool(w.needTrackRot), bool(w.needTrackPos))
            if w.needIK:
                spec, solver, span, callback = w.ikSolverIndex
                # A constant enable bit requires no per-frame Python callback.
                if isinstance(solver, CCDIKSolver) and (span is None or
                        (span.length == 1 and span.tempRequest is None)):
                    if mc.getRangeIndexValue(0, span, w.ikDefaultEnable):
                        slot.StaticIk(solver, getattr(spec, 'solveMethod', '') == 'SolveLeg2')
                else:
                    slot.Solver = _solver(mc, w)
        for t in mc.twistDisperse:
            if t.enable:
                batch.AddTwist(t.twistBoneTransform, t.disperseBoneTransform, t.disperseRate)
        self.calibrate()
        for w, view in replace:
            w.keyframes = view
        mc.boneKeyFrames = by_name
        mc.setFrame = self.play

    def calibrate(self):
        self.scale = self.mc.charScale
        for slot, a in self.bindings:
            slot.Calibrate(a.axisX, a.axisY, a.axisZ, a.rotAxisAdjustment, bool(a.rotAxisAdjusted),
                int(a.sign[0]), int(a.sign[1]), int(a.sign[2]), a.rotAdjustment,
                a.rotationScale, a.basePosition, a.positionScale)

    def play(self, frame):
        m = self.mc
        if self.index is not m.workBoneIndexBuffer or not m.indexMode or m.Baked or m.differentiation or m.useVisibleFrame:
            m.setFrame = self.native
            return self.native(frame)
        if m.HighHeels is not None and ((not m.HighHeels.enable and m.ShoesDetect) or m.ShoesOffset[0]):
            if m.ShoesCurrentState != m.HighHeels.IsShoesActive:
                self.native(frame)
                self.calibrate()
                return
        if self.scale != m.charScale:
            self.calibrate()
        f = frame * m.playbackSpeed
        if m.delay > 0: f -= m.delay * 30.0 * m.playbackSpeed
        self.batch.Apply(f, bool(m.interpolateConsecutive))

def try_batch(port, mc):
    if not port.UseMotionCache: return
    try:
        if not (mc.indexMode and vmdlib.UseUtility() and mc.workBoneIndexBuffer): return
        if mc.Baked or mc.differentiation or mc.useVisibleFrame: return
        _IndexedMotion(mc, port.NewMotionBatch())
        port.CachedTracks = len(mc.workBoneIndexBuffer)
    except Exception:
        # Unusual or newer rig definitions keep the original MMDD path.
        from UnityEngine import Debug
        Debug.LogWarning('[KK_FreeDance] MMDD cache skipped: ' + traceback.format_exc())


def bind_blends(port, mp):
    if not mp.blendIndexBuffer or not mp.blendResultBuffer: return
    batch = port.NewBlendBatch()
    targets = {}
    for key, entry in mp.blendResultBuffer.items():
        targets[key] = batch.OutputIndex(entry[3], entry[4], entry[2], entry[5])
    links = []
    for mi in mp.blendIndexBuffer:
        if mi.define.type != 'blend' or mi.define.range is not None: return
        channel = batch.NewBlend()
        for i, key in enumerate(mi.blendKey):
            if key:
                row = mi.define.blendList[i]
                channel.LinkTo(targets[key], row[2], row[3])
        links.append((mi, channel))

    def push(force=False):
        overwrite = mp.overwriteDefaultBlend
        for mi, channel in links:
            if mi.define.enable: channel.Accumulate(mi.weight, overwrite)
        batch.Flush(force)
    def cache_tracks():
        if mp.funcIndexBuffer: return False
        for mi, channel in links:
            if not mi.define.enable or not mi.keyframes: return False
            for k in mi.keyframes:
                if not channel.AddKey(k.frameNo, k.weight): return False
        return True

    def evaluate(frame, force=False):
        if not mp.enable or not mp.actor: return
        f = frame * mp.playbackSpeed
        if mp.delay > 0: f -= mp.delay * 30.0 * mp.playbackSpeed
        if legacy:
            mp.setMouthFrameIndexed(f, force)
            mp.setEyeFrameIndexed(f, force)
            mp.setEyebrowFrameIndexed(f, force)
        for mi in mp.boneIndexBuffer:
            if mi.define.enable:
                mp.getMorphFrameIndexed(f, mi)
                mp.setBoneFrameIndexed(mi, force)
        batch.Evaluate(f, mp.overwriteDefaultBlend, force)

    legacy = mp.HasLegacyData
    if cache_tracks():
        mp.setFrame = evaluate
        port.FastBlends = len(links)
    mp.setAllBlendFrameIndexed = push
    port.CachedBlends += len(links)

class FreeSession(object):
    def __init__(self, port, loaded, audio, definition, face_enabled, camera_enabled):
        self.port = port
        self.dd = None
        self.mc = None
        self.cc = None
        self.shape = None
        self.clock = TimerHost(port)
        self.actor = FreeActor(info(charInfo=port.Target, charFileStatus=port.Target.fileStatus,
             oiCharInfo=info(changeAmount=info(scale=Vector3.one)),
             treeNodeObject=info(textName='FreeDance', visible=True), port=port))
        self.dd = self.clock.director = mmddirector.MMDDirector(self.clock)
        self.dd.autoRegist = lambda actor: 'FreeDance'
        self.dd.playTimer = 'record'
        self.dd.loop = False
        try:
            self._load(loaded, audio, definition, face_enabled, camera_enabled)
        except:
            self.release()
            raise

    def _load(self, loaded, audio, definition, face_enabled, camera_enabled):
        fn, frames, ik, facefile, faces, camfile, cameras, camera_batch = loaded
        port, dd = self.port, self.dd
        mc = self.mc = dd.createMotionController(self.actor, definition or None)
        if not mc or mc.boneType != 'chara':
            raise ValueError(u'请选角色骨骼定义。')
        port.Dummy = mc.vmdBoneRoot.transform
        mc.useVisibleFrame = False
        mc.updateOnlyWhenVisible = False
        mapped, spare = mc.importBoneKeyframes(fn, frames, 'renew')
        mc.importIkKeyframes(ik)
        if not mapped:
            raise ValueError(u'没有匹配到任何动作骨骼。请检查 VMD 是否使用标准 MMD 骨骼名。')
        # A rig can register a global mouth binding even on vowel-only files.
        # Preserve authored motion when the VMD actually keys this anchor.
        for name in mc.weightBoneList:
            spec = mc.boneDefineMap[name]
            if spec.weightBone == 'cf_J_MouthBase_ty':
                port.LocalMouth = (spec.vmdBone not in mc.boneKeyFrames and not spec.isTrack)
                break
        port.BoneTracks = len(mapped)
        port.OtherTracks = len(spare)
        port.BoneCount = len(mc.boneNameList)
        port.IkCount = len(mc.ikSolverIndex)
        port.Keys = len(frames)
        port.RigScale = float(mc.charScale)
        port.AxisScale = float(mc.axisScale)
        if faces and face_enabled:
            ids = {u'まばたき':0,u'笑い':1,u'笑い目':2,u'ウィンク':3,u'ウィンク右':4,
                   u'ウィンク２':5,u'ウィンク右２':6,u'ｳｨﾝｸ２右':6,u'びっくり':7,u'じと目':8,u'ジト目':8,u'ｷﾘｯ':9,u'キリッ':9}
            eyes = {}
            for k in faces:
                idx = ids.get(k.name)
                if idx is not None: eyes.setdefault(idx, {})[k.frameNo] = k.weight
            for idx, curve in eyes.items():
                if any(curve.values()):
                    for t in sorted(curve): port.AddEyeKey(idx, t, curve[t])
            try:
                mp = dd.createMorphController(self.actor)
                # These two Studio controls change card parameters. Leave them
                # untouched. The normal MMDD mesh and bone tracks still run.
                safe = [x for x in faces if x.name not in mp.morphDefineMap or
                        mp.morphDefineMap[x.name].type != 'func']
                if safe:
                    mp.blendSetWeight = port.SetBlendShapeWeight
                    fm, fu = mp.importMorphKeyframes(facefile, safe, 'renew')
                    port.FaceTracks = len(fm)
                else:
                    dd.morphControllers.clear()
            except Exception as problem:
                port.OptionalError('face', traceback.format_exc())
                for morph in dd.morphControllers.values():
                    try: morph.cleanup()
                    except: pass
                dd.morphControllers.clear()
                port.ResetAll()
                port.FaceTracks = 0
        if cameras and camera_enabled:
            try:
                self.cc = make_camera(dd, camfile, cameras)
                self.cc.alignToMotionCtrl(mc)
                self.cc.applyCamera = port.SetCamera
                port.CameraKeys = len(cameras)
                cache_camera(port, self.cc, camera_batch)
            except Exception as problem:
                port.OptionalError('camera', traceback.format_exc())
                self.cc = None
                dd.clearCameraControllers()
        if audio:
            try:
                make_audio(dd, port, audio)
            except Exception as problem:
                port.OptionalError('audio', traceback.format_exc())
        dd.refreshTotalFrame()
        port.Total = float(dd.totalFrame)
        if port.Total < 1:
            raise ValueError(u'动作只有静止帧，无法播放。')
        self.configure()
        ground_bones = [mc.dummyBones.get(n) for n in ('foot_l', 'toe_l', 'foot_r', 'toe_r')]
        if all(ground_bones):
            port.BindGround(*[bone.transform for bone in ground_bones])
        dd.update(True)
        try_batch(port, mc)
        if port.CachedTracks:
            try:
                for mp in dd.morphControllers.values(): bind_blends(port, mp)
            except Exception:
                from UnityEngine import Debug
                Debug.LogWarning('[KK_FreeDance] MMDD blend cache skipped: ' + traceback.format_exc())
        # Only this private single-actor session has a fixed controller list.
        # Leave seeks, stops, and more complex directors on the original path.
        if (port.CachedTracks and len(dd.motionSequence)==1 and
            dd.motionControllers[dd.motionSequence[0]] is mc and len(dd.morphControllers)<=1 and
            not (dd.parentControllers or dd.clipControllers or dd.timelineControllers or dd.bindControllers)):
            full_update = dd.update
            morph = next(iter(dd.morphControllers.values())) if dd.morphControllers else None
            camera = self.cc
            sound = dd.soundControllers[0] if len(dd.soundControllers)==1 else None
            def compact_update(force=False):
                if force or not dd.isPlaying:
                    return full_update(force)
                frame = dd.curFrame
                mc.setFrame(frame)
                if morph is not None: morph.setFrame(frame, False)
                if camera is not None: camera.setFrame(frame)
                if sound is not None: sound.setFrame(frame)
            if len(dd.soundControllers)<=1 and len(dd.cameraControllers)<=1: dd.update = compact_update
        dd.start()
        if not dd.isPlaying:
            raise ValueError(u'原版播放器没有启动。')
        port.Playing = True
        port.Frame = 0.0

    def configure(self):
        port = self.port
        if (self.shape == port.MotionScale and self.cam_distance == port.CamDistance and
                self.placement == port.PlacementVersion): return
        self.shape = port.MotionScale
        self.cam_distance = port.CamDistance
        self.placement = port.PlacementVersion
        self.mc.setCharScale(port.RigScale * port.MotionScale)
        if self.cc:
            scale = self.mc.axisScale * self.mc.charScale * 1.05
            self.cc.alignTo(port.Origin, port.Heading.eulerAngles, scale, scale * port.CamDistance)

    def step(self, dt, command, requested):
        p, d = self.port, self.dd
        self.configure()
        if command == 2:
            playing = d.isPlaying
            if playing: d.stop()
            d.gotoFrame(float(requested))
            if playing and d.curFrame < d.totalFrame: d.start()
        elif command == 1:
            if d.isPlaying: d.stop()
            else: d.start()
        elif command == 3:
            if d.isPlaying: d.stop()
            d.gotoFrame(0)
            d.start()
        elif d.isPlaying:
            self.clock.advance(float(dt) * p.Speed)
            if not d.isPlaying and p.Loop: d.start()
        if not d.isPlaying and (p.Refresh or command):
            d.update(True)
        p.Playing = d.isPlaying
        p.Frame = float(d.curFrame)

    def release(self):
        if self.dd is None: return
        d, self.dd = self.dd, None
        d.loop = False
        self.port.Sound = None
        try:
            d.cleanup()
        finally:
            self.clock.finished = self.clock.progress = None
            self.clock.director = None
            self.mc = self.cc = self.actor = None

def mount(port, loaded, audio, definition, face_enabled, camera_enabled):
    return FreeSession(port, loaded, audio, definition, face_enabled, camera_enabled)

def tick(session, seconds, command, frame):
    session.step(seconds, command, frame)

def unmount(session):
    session.release()
