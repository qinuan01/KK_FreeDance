using System;
using System.IO;
using UnityEngine;
using KKAPI.Utilities;

namespace FreeDance {
    public sealed partial class Plugin {
        static readonly string[] FileLabels={"动作","表情","镜头","音频"};
        static readonly string[] EmptyLabels={"选择人物动作 .vmd","使用动作文件中的表情","使用动作文件中的镜头","可选  WAV / MP3 / OGG"};
        static readonly Color Ink=new Color(.94f,.96f,.98f), Muted=new Color(.68f,.74f,.81f),
           Teal=new Color(.42f,.90f,.80f), Amber=new Color(1f,.76f,.44f),
           Paper=new Color(.077f,.094f,.137f,.986f), Edge=new Color(.175f,.208f,.267f),
           Btn=new Color(.19f,.237f,.31f), ButtonHi=new Color(.24f,.31f,.407f),
           Glow=new Color(.116f,.50f,.457f),Red=new Color(.48f,.206f,.242f);
        Rect panel=new Rect(35,65,544,480);
        GUIStyle normal, heading, hint, button, win;
        const float W=544;
        GUI.WindowFunction drawWindow;
        string shortcut,hideLabel;
        KeyCode shownKey;
        BepInEx.Configuration.KeyboardShortcut shownPause,shownCamera;
        static string KeyTitle(BepInEx.Configuration.KeyboardShortcut key){
            return key.MainKey==KeyCode.None?"未绑定":key.ToString().Replace("LeftShift","Shift").Replace("LeftAlt","Alt").Replace("LeftControl","Ctrl");
        }
        readonly System.Collections.Generic.Dictionary<string,string[]> toggleLabels=new System.Collections.Generic.Dictionary<string,string[]>();
        void SetupStyles(){
            if(shortcut==null || shownKey!=panelKey.Value){
                shownPause=pauseKey.Value;shownCamera=cameraKey.Value;
                shownKey=panelKey.Value;
                hideLabel="隐藏 "+shownKey;
                shortcut=KeyTitle(shownPause)+" 暂停/继续    "+KeyTitle(shownCamera)+" 切换镜头    Ctrl + "+shownKey+" 停止";
            }
            if(normal!=null)return;
            drawWindow=DrawPanel;
            normal=new GUIStyle(GUI.skin.label){fontSize=14,alignment=TextAnchor.MiddleLeft,wordWrap=false,richText=false,clipping=TextClipping.Clip};
            heading=new GUIStyle(normal){fontSize=18,fontStyle=FontStyle.Bold};
            hint=new GUIStyle(normal){fontSize=12};
            button=new GUIStyle(normal){alignment=TextAnchor.MiddleCenter,fontSize=14};
            win=new GUIStyle(GUIStyle.none);
        }
        static void Block(Rect r,Color c){
            if(Event.current.type!=EventType.Repaint)return;
            Color old=GUI.color;GUI.color=c;
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            GUI.color=old;
        }
        static void Caption(Rect r,string value,GUIStyle style,Color color){
            if(Event.current.type!=EventType.Repaint)return;
            style.normal.textColor=color;
            GUI.Label(r,value,style);
        }
        void Text(float x,float y,float w,string s,Color c){Caption(new Rect(x,y,w,26),s,normal,c);}
        bool Tap(float x,float y,float width,string text,Color color,float height=27){
            Rect rect=new Rect(x,y,width,height);
            bool hover=GUI.enabled && rect.Contains(Event.current.mousePosition);
            Block(rect,hover?Color.Lerp(color,ButtonHi,.48f):color);
            if(hover)Block(new Rect(x,y+height-2,width,2),Teal);
            Caption(rect,text,button,GUI.enabled?Ink:Muted);
            return GUI.Button(rect,GUIContent.none,GUIStyle.none);
        }
        bool Toggle(float x,float y,float w,string title,bool current){
            string[] labels;
            if(!toggleLabels.TryGetValue(title,out labels)){
                labels=new[]{"○  "+title,"✓  "+title};
                toggleLabels.Add(title,labels);
            }
            if(Tap(x,y,w,labels[current?1:0],current?Glow:Btn))return !current;
            return current;
        }
        static string Clip(string t,int n){
            if(String.IsNullOrEmpty(t))return "";
            return t.Length<=n?t:"…"+t.Substring(t.Length-n+1);
        }
        readonly string[] fileKeys=new string[4],fileTitles=new string[4];
        string DisplayName() {
            var a=Dancer;
            if(!a || a.chaFile==null || a.chaFile.parameter==null)return "等待角色";
            return Clip(a.chaFile.parameter.fullname,19);
        }
        void FileRow(int i,float y){
            string f=FileAt(i);
            Text(17,y,49,FileLabels[i],i==0?Teal:Muted);
            if(fileKeys[i]!=f){
                fileKeys[i]=f;
                fileTitles[i]=f.Length==0?EmptyLabels[i]:Clip(Path.GetFileName(f),31);
            }
            if(Tap(67,y,295,fileTitles[i],Edge))Pick(i);
            if(Tap(368,y,57,"选择",Btn))Pick(i);
            if(Tap(431,y,55,"粘贴",Btn)){
                var path=(GUIUtility.systemCopyBuffer??"").Trim().Trim('"');
                if(path.Length<1024 && Path.IsPathRooted(path) && File.Exists(path)) Choose(i,path);
                else Status("请复制一个已存在的本地文件完整路径。",true);
            }
            if(Tap(492,y,35,"×",Btn))Choose(i,"");
        }
        static string Stamp(float frame) {
            int s=(int)(frame/30f);
            return (s/60).ToString("00")+":"+(s%60).ToString("00");
        }
        float Bar(float x,float y,float w,string text,float cur,float lo,float hi,string fmt){
            Caption(new Rect(x,y,67,24),text,normal,Muted);
            float next=GUI.HorizontalSlider(new Rect(x+66,y+6,w-126,19),cur,lo,hi);
            if(Event.current.type==EventType.Repaint)Caption(new Rect(x+w-54,y,62,24),next.ToString(fmt),hint,Ink);
            return next;
        }
        void OnGUI(){
            if(!visible && Time.realtimeSinceStartup>until)return;
            SetupStyles();
            Matrix4x4 saved=GUI.matrix;
            int depth=GUI.depth;
            var old=GUI.color;
            bool was=GUI.enabled;
            try{
                GUI.depth=-850;
                GUI.color=Color.white;
                float h=advanced?829:486;
                float s=Mathf.Min(1.2f,Mathf.Min(Screen.width/(W+10),Screen.height/(h+12)));
                s=Mathf.Min(s,Mathf.Max(1f,Screen.height/1300f));
                s=Mathf.Max(.1f,s);
                GUI.matrix=Matrix4x4.Scale(new Vector3(s,s,1));
                float sw=Screen.width/s, sh=Screen.height/s;
                if(visible){
                    panel.width=W;panel.height=h;
                    panel.x=Mathf.Clamp(panel.x,0,sw-W);
                    panel.y=Mathf.Clamp(panel.y,0,sh-h);
                    panel=GUI.Window(GetInstanceID()^0x24169,panel,drawWindow,"",win);
                    IMGUIUtils.EatInputInRect(panel);
                } else if(toast.Length!=0 && Time.realtimeSinceStartup<until) {
                    Rect r=new Rect((sw-514)*.5f,35,514,42);
                    Block(r,Paper);Caption(r,toast,button,Teal);
                }
            }finally{GUI.matrix=saved;GUI.depth=depth;GUI.color=old;GUI.enabled=was;}
        }
        void DrawPanel(int id){
            Block(new Rect(0,0,W,panel.height),Paper);
            Block(new Rect(0,0,4,46),Teal);
            Caption(new Rect(16,7,290,30),"MMD Director   /   自由 H",heading,Ink);
            Caption(new Rect(300,9,142,26),"2.9.4   ·   "+(Busy?"载入中":pose==null?"未播放":pose.Playing?"播放中":"暂停"),normal,Teal);
            if(Tap(446,9,81,hideLabel,Btn,26))visible=false;
            Block(new Rect(16,45,511,1),Edge);
            bool was=GUI.enabled;
            GUI.enabled=!Busy;
            var cast=Cast;
            int count=cast==null?0:cast.Count;
            Text(16,54,51,"舞者",Muted);
            GUI.enabled=!Busy && pose==null && count>1;
            if(Tap(67,54,31,"‹",Btn))slot=(slot+count-1)%count;
            if(Event.current.type==EventType.Repaint)Caption(new Rect(100,54,223,27),(slot+1)+" / "+count+"    "+DisplayName(),button,Ink);
            if(Tap(326,54,31,"›",Btn))slot=(slot+1)%count;
            GUI.enabled=!Busy;
            solo=Toggle(368,54,159,"只显示舞者",solo);
            for(int i=0;i<4;i++)FileRow(i,92+i*34);
            GUI.enabled=was;
            Block(new Rect(16,232,511,1),Edge);
            float frame=pose==null?0:pose.Frame,total=pose==null?0:pose.Total;
            if(Event.current.type==EventType.Repaint)Caption(new Rect(16,241,248,22),Stamp(frame)+"   /   "+Stamp(total)+"     "+(int)frame+" 帧",normal,Ink);
            if(Event.current.type==EventType.Repaint)Caption(new Rect(284,241,243,22),pose==null?"演出控制    ·    30 帧 / 秒":"MMDD    ·    "+pose.PairCount+" 组同步    ·    "+pose.IkCount+" 组 IK",hint,Muted);
            GUI.enabled=pose!=null;
            float seek=GUI.HorizontalSlider(new Rect(18,271,508,18),frame,0,Mathf.Max(1,total));
            if(Mathf.Abs(seek-frame)>.02f){wanted=Mathf.Round(seek);command=2;}
            GUI.enabled=!Busy;
            if(Tap(17,299,157,Busy?"正在准备…":pose==null?"载入并播放":"重新载入",Glow,33))Begin();
            GUI.enabled=pose!=null;
            if(Tap(181,299,109,pose!=null && !pose.Playing?"继续":"暂停",Btn,33))command=1;
            if(Tap(297,299,108,"回到开头",Btn,33))command=3;
            GUI.enabled=pose!=null || Busy;
            if(Tap(412,299,115,Busy?"取消":"停止并恢复",Red,33))StopDance("已停止，已恢复。");
            GUI.enabled=was;
            speed=Bar(17,342,245,"速度",speed,.25f,2f,"0.00×");
            volume=Bar(281,342,245,"音量",volume,0,1,"0%");
            loop=Toggle(17,376,106,"循环",loop);
            if(Tap(130,376,91,"原速",Btn))speed=1;
            if(pose!=null && pose.CameraKeys>0)pose.CameraEnabled=Toggle(228,376,143,"VMD 镜头",pose.CameraEnabled);
            else Caption(new Rect(228,376,143,27),"游戏相机",button,Muted);
            if(Tap(378,376,149,advanced?"收起设置  −":"位置与设置  +",Btn))advanced=!advanced;
            float footY=412;
            if(advanced){
                Vector3 old=offset;float oldYaw=yaw,oldMS=motionScale,oldCS=camScale;
                offset.x=Bar(17,412,245,"左右",offset.x,-3,3,"0.00");
                offset.z=Bar(281,412,245,"前后",offset.z,-3,3,"0.00");
                offset.y=Bar(17,440,245,"高度",offset.y,-1,1,"0.000");
                yaw=Bar(281,440,245,"朝向",yaw,-180,180,"0°");
                motionScale=Bar(17,468,245,"位移",motionScale,.5f,1.5f,"0.00×");
                camScale=Bar(281,468,245,"镜头距离",camScale,.5f,2,"0.00×");
                GUI.enabled=!Busy;
                selection.Faces=Toggle(17,501,160,"加载表情",selection.Faces);
                selection.Cameras=Toggle(184,501,175,"加载镜头",selection.Cameras);
                if(Tap(366,501,161,"位置与倍率复位",Btn)){offset=Vector3.zero;yaw=0;motionScale=camScale=1;}
                Text(17,537,80,"骨骼定义",Muted);
                if(Tap(101,537,32,"‹",Btn))definition=(definition+definitions.Count-1)%definitions.Count;
                if(Event.current.type==EventType.Repaint)Caption(new Rect(138,537,347,27),definition==0?"原版默认   ·   vmdlib_charastudio.ini":Clip(Path.GetFileName(definitions[definition]),36),button,Ink);
                if(Tap(492,537,35,"›",Btn))definition=(definition+1)%definitions.Count;
                GUI.enabled=was;
                Caption(new Rect(17,565,510,21),"文件、表情、镜头和骨骼定义更改需重新载入。位置立即生效。",hint,Muted);
                if(pose!=null && (offset!=old || oldYaw!=yaw || oldMS!=motionScale || oldCS!=camScale))pose.Refresh=true;
                GUI.enabled=was && pose!=null && pose.LocalMouth && pose.MouthHeld;
                anchorMouth=Toggle(17,591,144,"嘴部随脸",anchorMouth);
                if(Tap(170,591,103,"嘴部复位",Btn)){mouthOffset=mouthRoll=0;anchorMouth=true;}
                Caption(new Rect(285,592,245,24),"仅用于没有嘴部位移轨道的口型",hint,Muted);
                GUI.enabled=GUI.enabled && anchorMouth;
                mouthOffset=Bar(17,625,245,"嘴部横移",mouthOffset,-8,8,"0.00");
                mouthRoll=Bar(281,625,245,"嘴部倾角",mouthRoll,-15,15,"0.0°");
                GUI.enabled=was;
                autoGround=Toggle(17,654,144,"自动贴地",autoGround);
                if(autoGround && pose!=null){
                    if(Tap(420,654,107,"重新贴地",Btn))pose.RecalibrateGround();
                    if(Event.current.type==EventType.Repaint)Caption(new Rect(174,655,240,24),pose.GroundReady?"地面修正  "+(pose.GroundOffset*100).ToString("+0.0;-0.0;0.0")+" cm":"等待落脚以估算鞋底高度",hint,Muted);
                }
                bool nativeOn=Toggle(17,687,165,"原版手部反馈",nativeHands.Value);
                if(nativeOn!=nativeHands.Value)nativeHands.Value=nativeOn;
                if(nativeOn && !DanceNativeReaction.Install())
                    Caption(new Rect(196,687,338,27),"当前游戏版本未找到原版反馈接口",hint,Amber);
                bool stabilizeOn=Toggle(17,720,185,"动态骨骼防抖",stabilize.Value);
                if(stabilizeOn!=stabilize.Value)stabilize.Value=stabilizeOn;
                Caption(new Rect(212,720,318,27),stabilizeOn?
                    (physics==null?"播放时启用  ·  头发、饰品、衣物":"已启用  ·  仅当前舞者"):"关闭  ·  使用原有物理",hint,stabilizeOn?Teal:Muted);
                footY=756;
            }
            Block(new Rect(16,footY+1,511,1),Edge);
            string status=Busy?(message+"   "+(Now-started).ToString("0.0")+" s"):message;
            Caption(new Rect(17,footY+6,509,31),Clip(status,60),hint,issue?Amber:Teal);
            Caption(new Rect(17,footY+34,509,25),shortcut,hint,Muted);
            GUI.DragWindow(new Rect(0,0,435,44));
        }
    }
}
