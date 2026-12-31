using UnityEngine;
namespace FreeDance {
    // Use the native scene's own voice processing gate. Existing subtitles
    // observe the voice AudioSource; the Director audio is a separate object.
    internal sealed class DanceFocus {
        HVoiceCtrl source;
        ChaControl dancer;
        Behaviour eyes,neck;
        bool previousVoiceStop,previousEyes,previousNeck;
        internal int Interrupted {get;private set;}
        internal bool VoiceHeld {get{return source!=null && source.isPrcoStop;}}
        internal bool HeadHeld {get{return neck && !neck.enabled;}}
        internal void Bind(HSceneProc h,ChaControl target) {
            if(!h || !target){Release();return;}
            if(dancer!=target || source!=h.voice || neck!=target.neckLookCtrl || eyes!=target.eyeLookCtrl){
                Release();
                dancer=target;
                source=h.voice;
                if(source!=null)previousVoiceStop=source.isPrcoStop;
                neck=target.neckLookCtrl;eyes=target.eyeLookCtrl;
                if(neck)previousNeck=neck.enabled;
                if(eyes)previousEyes=eyes.enabled;
            }
            Hold();
        }
        internal void Hold(){
            if(!dancer)return;
            if(source!=null && !source.isPrcoStop)source.isPrcoStop=true;
            if(neck && neck.enabled)neck.enabled=false;
            if(eyes && eyes.enabled)eyes.enabled=false;
            var speaking=dancer.asVoice;
            if(speaking && speaking.isPlaying) {
                speaking.Stop();
                Interrupted++;
            }
        }
        internal void Release(){
            if(source!=null)source.isPrcoStop=previousVoiceStop;
            if(neck)neck.enabled=previousNeck;
            if(eyes)eyes.enabled=previousEyes;
            source=null;dancer=null;neck=eyes=null;
        }
    }
}
