using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FreeDance {
    // A read-only view of MMDD 2.9.4's workBoneIndexBuffer. No file parsing
    // here. Use the actual mapped tracks, adjustments, IK callbacks, transforms
    // and interpolation functions chosen by the installed VmdLib.
    public sealed class MotionBatch {
        // CharaAnime declares the container internal. Bind its public static
        // methods once, before ownership changes. A version mismatch leaves
        // the native controller untouched. No reflection inside a frame.
        static class U {
            internal delegate Quaternion Rotation(Vector3 x,Vector3 y,Vector3 z,
                Quaternion ax,bool change,int sx,int sy,int sz,Quaternion adj,float scale,Quaternion input);
            internal delegate Vector3 Position(int sx,int sy,int sz,float scale,Vector3 point,Vector3 input);
            internal delegate float Bezier(float x1,float x2,float y1,float y2,float t);
            internal delegate Vector3 Mix(Vector3 a,Vector3 b,float x,float y,float z);
            internal delegate void SetQ(Transform bone,Quaternion rot);
            internal delegate void SetP(Transform bone,Vector3 pos);
            internal delegate void LimitQ(Transform bone,Quaternion q,Vector3 reference,Vector3 axis);
            internal delegate void Pair(Transform bone,Transform source,float amount);
            internal delegate bool Test(Transform bone);
            static readonly Type Src=typeof(CharaAnime.MmddPoseController).Assembly.GetType("CharaAnime.MmddUtility",true);
            static T Method<T>(string name) where T:class {
                var mi=Src.GetMethod(name,System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static);
                if(mi==null)throw new MissingMethodException(Src.FullName,name);
                return (T)(object)Delegate.CreateDelegate(typeof(T),mi);
            }
            internal static readonly Rotation BoneAdjustment_GetAdjustedRotation=Method<Rotation>("BoneAdjustment_GetAdjustedRotation");
            internal static readonly Position BoneAdjustment_GetAdjustedPosition=Method<Position>("BoneAdjustment_GetAdjustedPosition");
            internal static readonly SetQ SetTransformLocalRotation=Method<SetQ>("SetTransformLocalRotation");
            internal static readonly SetP SetTransformLocalPosition=Method<SetP>("SetTransformLocalPosition");
            internal static readonly LimitQ SetWorkBoneIndexLocalRotation=Method<LimitQ>("SetWorkBoneIndexLocalRotation");
            internal static readonly Pair SetWorkBoneIndexTrackLocalRotation=Method<Pair>("SetWorkBoneIndexTrackLocalRotation");
            internal static readonly Pair SetWorkBoneIndexTrackLocalPosition=Method<Pair>("SetWorkBoneIndexTrackLocalPosition");
            internal static readonly Test IsLocalRotationIdentify=Method<Test>("IsLocalRotationIdentify");
            internal static readonly Pair SetTransformTwistDisperse=Method<Pair>("SetTransformTwistDisperse");
            internal static readonly Bezier VmdLib_cubicBezierInterpolate_2=Method<Bezier>("VmdLib_cubicBezierInterpolate_2");
            internal static readonly Mix Lerp3=Method<Mix>("Lerp3");
            static U() {}
            internal static void EnsureReady(){}
        }
        public MotionBatch(){ U.EnsureReady(); }

        // Numeric-only storage lets Mono skip scanning the entire key array.
        // The field names also support VmdLib's normal indexed lookup when
        // ownership needs to return to the Python controller (e.g. new shoes).
        public struct Key {
            public int frameNo;
            public Vector3 position;
            public Quaternion rotation;
            public Vector4 xCurve,yCurve,zCurve,rCurve;
        }

        public sealed class Channel {
            readonly Key[] data;
            int written;
            internal Channel(int count){
                if(count<1 || count>2000000)throw new ArgumentOutOfRangeException("count");
                data=new Key[count];
            }
            static Vector4 Curve(IList values){
                if(values==null || values.Count!=4)throw new ArgumentException("Curve");
                return new Vector4(Convert.ToSingle(values[0]),Convert.ToSingle(values[1]),
                                   Convert.ToSingle(values[2]),Convert.ToSingle(values[3]));
            }
            public void Append(int frame,Vector3 position,Quaternion rotation,
                               IList x,IList y,IList z,IList r){
                if(written>=data.Length || frame<0 || (written!=0 && data[written-1].frameNo>=frame))
                    throw new ArgumentException("Non-monotonic MMDD keys");
                data[written++]=new Key{frameNo=frame,position=position,rotation=rotation,
                    xCurve=Curve(x),yCurve=Curve(y),zCurve=Curve(z),rCurve=Curve(r)};
            }
            public int Count {get{return data.Length;}}
            public Key Get(int i){return data[i<0?data.Length+i:i];}
            internal static float Weight(Vector4 curve,float fraction){
                if(curve.x==curve.y && curve.z==curve.w)return fraction;
                return U.VmdLib_cubicBezierInterpolate_2(curve.x,curve.z,curve.y,curve.w,fraction);
            }
            internal void Sample(double frame,bool interpolate,bool rot,bool pos,
                                 ref int cursor,out Quaternion q,out Vector3 p){
                int last=data.Length-1;
                int index=cursor;
                if(frame<=data[0].frameNo)index=0;
                else if(frame>=data[last].frameNo)index=last;
                else if(index==last || frame<data[index].frameNo || frame>=data[index+1].frameNo){
                    // Walking normally, looping and jumping backwards are all common.
                    if(index+2<=last && frame>=data[index+1].frameNo && frame<data[index+2].frameNo)++index;
                    else{
                        int lo=0,hi=last;
                        while(hi>lo+1){
                            int mid=(hi+lo)/2;
                            if(data[mid].frameNo<=frame)lo=mid;else hi=mid;
                        }
                        index=lo;
                    }
                }
                cursor=index;
                q=data[index].rotation;p=data[index].position;
                if(index==last || frame<=data[index].frameNo)return;
                int length=data[index+1].frameNo-data[index].frameNo;
                if(length==1 && !interpolate)return;
                float t=(float)((frame-data[index].frameNo)/length);
                if(rot)q=Quaternion.Slerp(q,data[index+1].rotation,Weight(data[index+1].rCurve,t));
                if(pos)p=U.Lerp3(p,data[index+1].position,Weight(data[index+1].xCurve,t),
                                 Weight(data[index+1].yCurve,t),Weight(data[index+1].zCurve,t));
            }
        }

        public sealed class Binding {
            internal Channel channel;
            internal Transform bone;
            internal bool rotation,position;
            internal Quaternion initialQ;
            internal Vector3 initialP;
            Vector3 ax,ay,az,basePoint,refAxis,limitAxis;
            Quaternion axisAdjustment,adjustment;
            bool adjusted,limit,followRotation,followPosition;
            int sx,sy,sz,cursor;
            float rotationScale,positionScale,followScale;
            Transform source;
            public Action<double> Solver;
            Action fixedSolve;
            public void StaticIk(CharaAnime.CCDIKSolver solver,bool leg){
                if(solver==null)throw new ArgumentNullException("solver");
                fixedSolve=leg?new Action(solver.SolveLeg2):new Action(solver.Solve);
            }
            public void Calibrate(Vector3 x,Vector3 y,Vector3 z,Quaternion shift,bool change,
                                  int signX,int signY,int signZ,Quaternion offset,float scale,
                                  Vector3 point,float size){
                ax=x;ay=y;az=z;axisAdjustment=shift;adjusted=change;
                sx=signX;sy=signY;sz=signZ;adjustment=offset;rotationScale=scale;
                basePoint=point;positionScale=size;
            }
            public void Limit(Vector3 reference,Vector3 axis){
                limit=true;refAxis=reference;limitAxis=axis;
            }
            public void Follow(Transform from,float factor,bool rot,bool pos){
                if(!from)throw new ArgumentNullException("from");
                source=from;followScale=factor;followRotation=rot;followPosition=pos;
            }
            internal void Apply(double frame,bool interpolate){
                Quaternion q=initialQ;Vector3 p=initialP;
                if(channel!=null){
                    channel.Sample(frame,interpolate,rotation,position,ref cursor,out q,out p);
                    if(rotation)q=U.BoneAdjustment_GetAdjustedRotation(ax,ay,az,axisAdjustment,
                        adjusted,sx,sy,sz,adjustment,rotationScale,q);
                    if(position)p=U.BoneAdjustment_GetAdjustedPosition(sx,sy,sz,positionScale,basePoint,p);
                }
                if(rotation){
                    if(limit)U.SetWorkBoneIndexLocalRotation(bone,q,refAxis,limitAxis);
                    else U.SetTransformLocalRotation(bone,q);
                }
                if(position)U.SetTransformLocalPosition(bone,p);
                if(fixedSolve!=null)fixedSolve();
                else if(Solver!=null)Solver(frame);
                if(followRotation)U.SetWorkBoneIndexTrackLocalRotation(bone,source,followScale);
                if(followPosition)U.SetWorkBoneIndexTrackLocalPosition(bone,source,followScale);
            }
        }
        struct Twist {
            public Transform src,dst;
            public float rate;
        }
        readonly List<Binding> bones=new List<Binding>(100);
        readonly List<Twist> twists=new List<Twist>(8);
        public Channel NewChannel(int count){return new Channel(count);}
        public Binding Bind(Transform bone,Channel channel,bool rot,bool pos,Quaternion q,Vector3 p){
            if(!bone)throw new ArgumentNullException("bone");
            var b=new Binding{bone=bone,channel=channel,rotation=rot,position=pos,initialQ=q,initialP=p};
            bones.Add(b);
            return b;
        }
        public void AddTwist(Transform a,Transform b,float rate){
            if(!a || !b)throw new ArgumentException("twist");
            twists.Add(new Twist{src=a,dst=b,rate=rate});
        }
        public void Apply(double frame,bool interpolate){
            for(int i=0;i<bones.Count;i++)bones[i].Apply(frame,interpolate);
            for(int i=0;i<twists.Count;i++){
                Twist t=twists[i];
                if(!U.IsLocalRotationIdentify(t.src))U.SetTransformTwistDisperse(t.src,t.dst,t.rate);
            }
        }
    }
}
