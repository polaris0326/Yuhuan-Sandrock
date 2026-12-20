using UnityEngine;
using UnityEngine.SceneManagement;

namespace SandrockCat.Sandbox
{
    // 独立持久对象：BepInEx组件被销毁后，提示仍跨主菜单和读档场景存在。
    public sealed class SandboxNotice : MonoBehaviour
    {
        private static SandboxNotice instance;
        private static bool subscribed, quitting;
        private GUIStyle style;
        private Font font;
        private bool fontAttempted;
        private GUIContent content;
        private int size;
        private float measuredWidth,height;
        internal static void EnsureCreated()
        {
            if(!subscribed) {
                subscribed=true;
                SceneManager.sceneLoaded+=SceneLoaded;
                Application.quitting+=delegate {quitting=true;};
            }
            if(quitting)return;
            if(instance!=null)return;
            var host=new GameObject("SandrockCat.TestCopyNotice");
            Object.DontDestroyOnLoad(host);
            instance=host.AddComponent<SandboxNotice>();
            Debug.Log("SANDBOX_NOTICE_CREATED scene="+SceneManager.GetActiveScene().name);
        }
        private static void SceneLoaded(Scene scene,LoadSceneMode mode){EnsureCreated();}
        private void OnGUI()
        {
            if(Event.current.type!=EventType.Repaint)return;
            if(style==null) {
                style=new GUIStyle(GUI.skin.label);
                style.richText=false;style.wordWrap=true;style.alignment=TextAnchor.MiddleLeft;
                style.padding=new RectOffset(12,12,4,4);style.normal.textColor=Color.white;
            }
            if(!fontAttempted) {
                fontAttempted=true;
                try{font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei"},18);}catch{}
                if(font!=null)style.font=font;
            }
            int desired=Mathf.Clamp(Mathf.RoundToInt(Screen.height/60f),14,24);
            // 上沿避开状态栏和对话框。未就绪与入档提示仍显示完整信息。
            bool compact=Plugin.CompactNotice;
            if(compact)desired=Mathf.Clamp(desired-4,14,18);
            float width=Mathf.Min(Screen.width-24,compact?desired*9+24:980);
            string text=Plugin.NoticeText;
            if(content==null||size!=desired||measuredWidth!=width||content.text!=text){
                if(content==null)content=new GUIContent();
                content.text=text;measuredWidth=width;
                if(size!=desired)style.fontSize=size=desired;
                style.alignment=compact?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
                height=style.CalcHeight(content,width);
            }
            var rect=new Rect((Screen.width-width)/2,6,width,height);
            var color=GUI.color;int depth=GUI.depth;
            try {
                GUI.depth=-10000;GUI.color=new Color(0.16f,0.10f,0.02f,0.94f);
                GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;
                GUI.Label(rect,content,style);
            }finally{GUI.color=color;GUI.depth=depth;}
        }
        private void OnDestroy()
        {
            Debug.Log("SANDBOX_NOTICE_DESTROYED quitting="+quitting);
            if(font!=null)Object.Destroy(font);
            if(instance==this)instance=null;
        }
    }
}
