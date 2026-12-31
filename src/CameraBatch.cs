using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FreeDance {
    // Filled by the VMD reader, consumed only after the import job is published.
    public sealed class CameraBatch {
        struct Key {
            internal int frame;
            internal double x,y,z,rx,ry,rz,d,fov;
            internal Vector4 cx,cy,cz,cr,cd,cv;
        }
        readonly List<Key> keys=new List<Key>();
        int cursor;
        public void Append(int frame,double x,double y,double z,double rx,double ry,double rz,double d,double fov,
                           IList cx,IList cy,IList cz,IList cr,IList cd,IList cv){
            if(keys.Count>0 && keys[keys.Count-1].frame>=frame)throw new ArgumentException("camera order");
            keys.Add(new Key{frame=frame,x=x,y=y,z=z,rx=rx,ry=ry,rz=rz,d=d,fov=fov,
                cx=Curve(cx),cy=Curve(cy),cz=Curve(cz),cr=Curve(cr),cd=Curve(cd),cv=Curve(cv)});
        }
        static Vector4 Curve(IList c){
            return new Vector4(Convert.ToSingle(c[0]),Convert.ToSingle(c[1]),Convert.ToSingle(c[2]),Convert.ToSingle(c[3]));
        }
        static double Weight(Vector4 c,double t){
            if(c.x==c.y && c.z==c.w)return t;
            return MotionBatch.Channel.Weight(c,(float)t);
        }
        public void Apply(LivePose pose,double frame,Vector3 pivot,Vector3 angle,double scale,double distance){
            int last=keys.Count-1;
            if(frame<keys[cursor].frame || (cursor<last && frame>=keys[cursor+1].frame)){
                int lo=0,hi=last;
                while(lo<hi){
                    int mid=(lo+hi+1)/2;
                    if(keys[mid].frame<=frame)lo=mid;else hi=mid-1;
                }
                cursor=lo;
            }
            Key a=keys[cursor];
            if(cursor<last && frame>a.frame && keys[cursor+1].frame>a.frame+1){
                Key b=keys[cursor+1];
                double t=(frame-a.frame)/(b.frame-a.frame),r=Weight(b.cr,t);
                a.x+=(b.x-a.x)*Weight(b.cx,t);a.y+=(b.y-a.y)*Weight(b.cy,t);a.z+=(b.z-a.z)*Weight(b.cz,t);
                a.rx+=(b.rx-a.rx)*r;a.ry+=(b.ry-a.ry)*r;a.rz+=(b.rz-a.rz)*r;
                a.d+=(b.d-a.d)*Weight(b.cd,t);a.fov+=(b.fov-a.fov)*Weight(b.cv,t);
            }
            var pos=new Vector3((float)(-a.x*scale),(float)(a.y*scale),(float)(-a.z*scale));
            var rot=new Vector3((float)-a.rx,(float)(180-a.ry),(float)-a.rz);
            if(angle!=Vector3.zero){
                var q=Quaternion.Euler(angle);
                pos=q*pos;rot=(q*Quaternion.Euler(rot)).eulerAngles;
            }
            if(pivot!=Vector3.zero)pos+=pivot;
            pose.SetCamera(pos,rot,new Vector3(0,0,(float)(a.d*distance)),(float)a.fov);
        }
    }
}
