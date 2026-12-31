using System.Collections.Generic;
using UnityEngine;

namespace FreeDance {
    // Keep MMDD's own morph interpolation, bone changes and per-key weights.
    // Reuse the resolved mesh/index list for the weighted blend aggregation.
    public sealed class BlendBatch {
        internal sealed class Output {
            internal SkinnedMeshRenderer mesh;
            internal int index, count;
            internal double fallback, previous, sum;
        }
        public sealed class Blend {
            struct Link {
                internal Output output;
                internal double start,delta;
            }
            readonly List<Link> links=new List<Link>();
            readonly BlendBatch batch;
            struct Key { internal double frame,weight; }
            readonly List<Key> keys=new List<Key>();
            int cursor;
            public bool AddKey(double frame,double weight){
                if(keys.Count!=0 && frame<=keys[keys.Count-1].frame)return false;
                keys.Add(new Key{frame=frame,weight=weight});
                return true;
            }
            internal double Sample(double frame){
                int last=keys.Count-1;
                if(frame<=keys[0].frame)return keys[0].weight;
                if(frame>=keys[last].frame)return keys[last].weight;
                if(frame>=keys[cursor+1].frame && cursor+1<last)cursor++;
                if(frame<keys[cursor].frame || frame>=keys[cursor+1].frame){
                    int lo=0,hi=last;
                    while(hi-lo>1){
                        int mid=lo+(hi-lo)/2;
                        if(keys[mid].frame<=frame)lo=mid;
                        else hi=mid;
                    }
                    cursor=lo;
                }
                Key a=keys[cursor],b=keys[cursor+1];
                return a.weight+(b.weight-a.weight)*((frame-a.frame)/(b.frame-a.frame));
            }
            internal Blend(BlendBatch owner){batch=owner;}
            public void LinkTo(int id,double left,double right){
                links.Add(new Link{output=batch.targets[id],start=left,delta=right-left});
            }
            public void Accumulate(double weight,bool useDefault){
                if(weight<=0 && !useDefault)return;
                for(int i=0;i<links.Count;i++){
                    Link l=links[i];Output v=l.output;
                    if(weight>0){v.sum+=l.start+l.delta*weight;v.count++;}
                    else v.fallback=l.start;
                }
            }
        }
        readonly List<Output> targets = new List<Output>();
        readonly LivePose pose;
        internal BlendBatch(LivePose p){pose=p;}
        public int OutputIndex(SkinnedMeshRenderer mesh,int idx,double previous,double fallback){
            int i=targets.Count;
            targets.Add(new Output{mesh=mesh,index=idx,previous=previous,fallback=fallback});
            return i;
        }
        readonly List<Blend> channels=new List<Blend>();
        public Blend NewBlend(){
            var c=new Blend(this);channels.Add(c);return c;
        }
        public void Evaluate(double frame,bool overwrite,bool force){
            for(int i=0;i<channels.Count;i++){
                var c=channels[i];c.Accumulate(c.Sample(frame),overwrite);
            }
            Flush(force);
        }
        public void Flush(bool force){
            for(int i=0;i<targets.Count;i++){
                Output target=targets[i];
                double value=target.count>0?target.sum/target.count:target.fallback;
                target.sum=0;target.count=0;
                if(force || target.previous!=value){
                    target.previous=value;
                    pose.SetBlendShapeWeight(target.mesh,target.index,(float)value);
                }
            }
        }
    }
}
