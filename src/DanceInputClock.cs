using System;
using System.Reflection;
using UnityEngine;

namespace FreeDance {
    internal sealed class DanceInputClock {
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly FieldInfo Owner=typeof(HandCtrl).GetField("female",Fields);
        static readonly MethodInfo Finish=typeof(HandCtrl).GetMethod("FinishAction",Fields);
        static readonly FieldInfo Control=typeof(HandCtrl).GetField("ctrl",Fields);
        HandCtrl pending;
        ChaControl dancer;
        float releasedAt=-1f;
        bool attempted;

        internal bool Update(HandCtrl hand,ChaControl actor,bool feedback){
            if(!hand || !actor || !hand.IsAction() || Owner==null ||
                    (ChaControl)Owner.GetValue(hand)!=actor){
                Reset();
                return false;
            }
            if(pending!=hand || dancer!=actor){
                Reset();
                pending=hand;
                dancer=actor;
            }
            if(Input.GetMouseButton(0) || Input.GetMouseButton(1) || !Application.isFocused){
                releasedAt=-1f;
            }else{
                if(releasedAt<0)releasedAt=Time.unscaledTime;
                if(Time.unscaledTime-releasedAt>=(feedback?1.5f:.15f))TryFinish();
            }
            return hand.IsAction();
        }

        void TryFinish(){
            if(attempted || !pending || !dancer || !pending.IsAction() ||
               (ChaControl)Owner.GetValue(pending)!=dancer || Finish==null || Control==null)return;
            // Only recover a released click. The other modes own their own end transitions.
            if(Convert.ToInt32(Control.GetValue(pending))!=0)return;
            attempted=true;
            try{
                Finish.Invoke(pending,null);
            }catch(Exception e){
                Debug.LogWarning("[KK_FreeDance] click recovery: "+e.GetBaseException().Message);
            }
        }
        void Reset(){
            pending=null;
            dancer=null;
            releasedAt=-1f;
            attempted=false;
        }
        internal void Release(){
            if(pending && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))TryFinish();
            Reset();
        }
    }
}
