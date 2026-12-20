using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Logging;
using Pathea.NpcNs;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SandrockCat.Appearance
{
    [BepInPlugin("local.sandrockcat.appearance","Sandrock Cat Appearance Preview","0.4.26")]
    [BepInDependency("local.sandrockcat.sandbox","0.4.4")]
    [BepInDependency("local.sandrockcat.identity","0.5.9")]
    public sealed class Plugin:BaseUnityPlugin
    {
        private const string ExpectedHash="CCE9397068061EF72D8F28B289EF7F63DBB1589E80EF681250CDA0D71A884826";
        private static readonly string Marker=Path.Combine(SandrockCat.Runtime.RuntimeLayout.Control,"appearance.enabled");
        private static readonly string SaveRoot=SandrockCat.Runtime.RuntimeLayout.Saves;
        private static NativeLook swap;private static PropertyInfo actorView;
        private static Func<Pathea.ActorNs.Actor,Pathea.ActorNs.ViewData> readView;
        static Pathea.ActorNs.ViewData ReflectView(Pathea.ActorNs.Actor actor){
            return (Pathea.ActorNs.ViewData)actorView.GetValue(actor,null);
        }
        private static bool active,quitting;private static float nextPoll,nextDiagnostic;
        private static ManualLogSource log;
        private static AppearanceLoop loop;
        private static FrameComparison sceneComparison;
        private static Pathea.NpcNs.Npc visualNpc;
        private static FieldInfo currentInteraction,interactionNpc,interactionView;
        private static bool Enabled(){
            return AppearanceMarker.Enabled(Marker);
        }
        private void Awake()
        {
            log=Logger;
            if(!Enabled()){Logger.LogInfo("APPEARANCE_DISABLED: 未启用外观实验");return;}
            try {
                if(!Sandbox.Plugin.IsActiveFor(SaveRoot))throw new InvalidOperationException("隔离未就绪");
                using(var sha=SHA256.Create())using(var file=File.OpenRead(typeof(NpcMgr).Assembly.Location))
                    if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=ExpectedHash)throw new InvalidOperationException("游戏程序集版本不符");
                actorView=typeof(Pathea.ActorNs.Actor).GetProperty("viewData",BindingFlags.Instance|BindingFlags.NonPublic);
                if(actorView==null)throw new MissingFieldException("身份或视图接口不兼容");
                try{
                    readView=(Func<Pathea.ActorNs.Actor,Pathea.ActorNs.ViewData>)Delegate.CreateDelegate(
                        typeof(Func<Pathea.ActorNs.Actor,Pathea.ActorNs.ViewData>),actorView.GetGetMethod(true));
                }catch(ArgumentException){readView=ReflectView;}
                catch(MemberAccessException){readView=ReflectView;}
                currentInteraction=typeof(Pathea.InteractiveNs.InteractiveMgr).GetField("interactive",BindingFlags.Instance|BindingFlags.NonPublic);
                interactionNpc=typeof(Pathea.InteractiveNs.InteractiveNpc).GetField("npc",BindingFlags.Instance|BindingFlags.NonPublic);
                interactionView=typeof(Pathea.InteractiveNs.InteractiveCharacter).GetField("view",BindingFlags.Instance|BindingFlags.NonPublic);
                if(currentInteraction==null||interactionNpc==null||interactionView==null)throw new MissingFieldException("互动视图接口不兼容");
                var preload=System.Diagnostics.Stopwatch.StartNew();
                string mode="off";
                string probe=Path.Combine(SandrockCat.Runtime.RuntimeLayout.Control,"load-compare.enabled");
                if(File.Exists(probe)&&new FileInfo(probe).Length<=64){
                    string token=File.ReadAllText(probe).Trim();
                    // 普通安装无需持续轮询开发标记。启动时只开放指定的一个对照入口。
                    mode=FrameComparison.Mode(token);
                    nearComparison=mode=="near";
                    if(mode=="scene")sceneComparison=new FrameComparison(null,message=>log.LogInfo(message),true);
                    timing=nearComparison||sceneComparison!=null;
                    if(token=="trace-native"||token=="trace-texture"||token=="trace-custom"){
                        token=token.Substring(6);
                        trace=new FrameTrace(token);startup=new FrameTrace(token,true);
                        textureOnly=token=="texture";
                    }
                    if(token=="native"||token=="custom"||textureOnly){
                        timing=true;nativeLoad=token=="native";
                        loadWindow=new float[180];
                        log.LogInfo("YUH_LOAD_MODE "+token);
                    }
                }
                if(!nativeLoad)NativeLook.Preload(textureOnly);
                active=true;
                SceneManager.sceneLoaded+=SceneLoaded;
                Pathea.ActorNs.ViewData.g_ViewLoaded+=ViewLoaded;
                if(!nativeLoad)try{PetPortraits.Install();log.LogInfo("APPEARANCE_PORTRAITS: ready");}
                catch(Exception e){PetPortraits.Clear();log.LogWarning("APPEARANCE_PORTRAITS: disabled "+e);}
                Application.quitting+=Quit;
                log.LogInfo(FrameComparison.ModeRecord(mode));
                EnsureLoop();
                log.LogInfo("APPEARANCE_PREVIEW: 隔离外观验证模式 preloadMs="+preload.Elapsed.TotalMilliseconds.ToString("F2"));
            }catch(Exception ex){Stop(ex);}
        }
        private static int preparedFrame=-1,attachFrame=-1,arrival=-1;
        private static LoadPacing pacing;
        private static bool firstLook=true;
        private static int textureFrame=-1;
        private static bool finishFace,nativeLoad,timing,nearComparison,textureOnly;
        private static FrameTrace trace,startup,pendingTrace;
        private static float traceAfter=float.PositiveInfinity;
        private static SkinnedMeshRenderer traceBody;
        private static Transform traceRoot;
        private static Pathea.ActorNs.Actor traceActor;
        private static long guardTicks;
        internal static bool Tracing{get{return trace!=null&&active&&!quitting&&
            ((loadWindow!=null&&loadFrame>=0&&Time.frameCount>loadFrame)||Time.unscaledTime>=traceAfter);}}
        static void AbortTrace(Exception ex){
            trace=null;startup=null;pendingTrace=null;traceRoot=null;traceActor=null;traceBody=null;
            log.LogWarning("YUH_TRACE_ABORT "+ex.Message);
        }
        internal static void BeginTrace(long now){
            guardTicks=0;pendingTrace=null;
            try{
                if(loadWindow!=null){
                    startup.Begin(now,"loading",false);
                    if(!startup.Finished)pendingTrace=startup;
                    return;
                }
                string key=Identity.Plugin.ComparisonWorld(true);
                if(!trace.Started){
                    var npc=NpcMgr.Self.GetNpc(980501);
                    if(npc==null||npc.actor==null||npc.actor.InstanceId!=980501||!OwnsPortrait(npc.actor))
                        throw new InvalidOperationException("trace-owner");
                    traceActor=npc.actor;traceRoot=readView(traceActor).actorTrans;
                    traceBody=NativeLook.Body(traceRoot);
                }
                var view=readView(traceActor);
                if(!traceBody||!traceRoot||view==null||!view.hasView||view.actorTrans!=traceRoot||
                    (nativeLoad?swap!=null:swap==null||swap.Root!=traceRoot||!swap.IsWorld||swap.IsNative))
                    throw new InvalidOperationException("trace-view");
                trace.Begin(now,key,traceBody.isVisible);
                if(!trace.Finished)pendingTrace=trace;
                if(trace.Finished){
                    startup.Dump(message=>log.LogInfo(message));
                    trace.Dump(message=>log.LogInfo(message));
                    trace=null;startup=null;pendingTrace=null;traceRoot=null;traceActor=null;traceBody=null;
                }
            }catch(Exception ex){AbortTrace(ex);}
        }
        internal static void EndTrace(long update,long lateStart){
            if(pendingTrace==null)return;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            try{pendingTrace.End(update,now-lateStart,guardTicks,now);pendingTrace=null;}
            catch(Exception ex){AbortTrace(ex);}
        }
        private static float[] loadWindow;
        private static int loadFrame=-1,loadCount;
        // 仅诊断进程保留从实际视图通知开始的全部连续帧。两组都包含等待帧。
        private static void SampleLoad(){
            if(loadFrame<0||loadFrame==Time.frameCount)return;
            if(!Application.isFocused||Time.frameCount!=loadFrame+loadCount+1){
                log.LogWarning("YUH_LOAD_ABORT");loadWindow=null;return;
            }
            loadWindow[loadCount++]=Time.unscaledDeltaTime*1000f;
            if(loadCount<loadWindow.Length)return;
            if(trace!=null)traceAfter=Time.unscaledTime+8;
            log.LogInfo("YUH_LOAD_SERIES mode="+(nativeLoad?"native":textureOnly?"texture":"custom")+" start="+loadFrame+
                " width="+Screen.width+" height="+Screen.height+" quality="+QualitySettings.GetQualityLevel()+
                " ms="+String.Join(",",Array.ConvertAll(loadWindow,InvariantFloat)));
            loadWindow=null;
        }
        private static string InvariantFloat(float ms){return Invariant(ms);}
        private static string Invariant(double ms){return ms.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);}
        // 事件参数是 Actor.InstanceId。仅玉环本人的模型可触发，任何缺失回退到受保护的原绑定路径。
        private static void ViewLoaded(int instance){
            if(instance!=980501||!active||quitting||swap!=null)return;
            // 加载通知自身只记下帧号。下一帧按当前的世界与角色重新取得实例。
            if(loadWindow!=null&&loadFrame<0)loadFrame=Time.frameCount;
            if(nativeLoad)return;
            if(arrival<0&&!finishFace&&textureFrame<0){
                arrival=Time.frameCount;pacing=new LoadPacing();
            }
            nextPoll=0;
        }
        private static void PrepareModel(int instance,bool finish){
            if(instance!=980501||!active||quitting||swap!=null)return;
            long start=timing?System.Diagnostics.Stopwatch.GetTimestamp():0;
            try{
                if(!Enabled()||!Sandbox.Plugin.IsActiveFor(SaveRoot)||Identity.Plugin.IdentityFailed)return;
                if(pendingTrace!=null)guardTicks=System.Diagnostics.Stopwatch.GetTimestamp()-start;
                var owner=Identity.Plugin.ActivePrototype;
                if(owner==null)return;
                var npc=NpcMgr.Self.GetNpc(980501);
                if(npc==null||!System.Object.ReferenceEquals(npc.protoData,owner)||npc.actor==null||npc.actor.InstanceId!=instance)return;
                var view=readView(npc.actor);
                if(view==null||!view.actorTrans)return;
                long checkedAt=timing?System.Diagnostics.Stopwatch.GetTimestamp():0;
                bool built=false;
                if(finish)finishFace=NativeLook.CompleteFace(view.actorTrans);
                else finishFace=built=NativeLook.PrepareLoaded(view.actorTrans);
                preparedFrame=Time.frameCount;
                nextPoll=0;
                if(!timing)return;
                int frame=preparedFrame;
                double ms=Cost(start,0);
                if(built){
                    double scale=1000.0/System.Diagnostics.Stopwatch.Frequency;
                    log.LogInfo("YUH_COST gate="+Invariant((checkedAt-start)*scale)+
                        " find="+Invariant((NativeLook.FindEnd-checkedAt)*scale)+
                        " clone="+Invariant(ms-(NativeLook.FindEnd-start)*scale));
                }
                log.LogInfo("APPEARANCE_PREP frame="+frame+" built="+built+" ms="+Invariant(ms));
            }catch(Exception ex){log.LogWarning("APPEARANCE_PREP_MISSED "+ex.Message);}
        }
        private static void RecordFrame(ref int frame,string kind){
            if(frame<0||frame==Time.frameCount)return;
            log.LogInfo("APPEARANCE_WALL kind="+kind+" frame="+frame+" next="+Time.frameCount+
                " focused="+Application.isFocused+" ms="+Invariant(1000.0*Time.unscaledDeltaTime));
            frame=-1;
        }
        internal static void Update()
        {
            if(!active)return;
            if(loadWindow!=null)SampleLoad();
            if(nativeLoad)return;
            if(timing){RecordFrame(ref preparedFrame,"prepare");RecordFrame(ref attachFrame,"attach");}
            else if(preparedFrame>=0&&preparedFrame!=Time.frameCount)preparedFrame=-1;
            if(arrival>=0){
                int age=unchecked(Time.frameCount-arrival);
                if(age<5)return;
                var scenario=firstLook?Pathea.ScenarioNs.ScenarioModule.Self:null;
                bool loading=scenario!=null&&(scenario.Loading||scenario.PostingLoading);
                if(!pacing.Start(age,Time.unscaledDeltaTime*1000f,loading))return;
                if(timing)log.LogInfo("YUH_VIEW_SCHEDULE frame="+arrival+" prepare="+Time.frameCount+" reason="+pacing.Reason);
                arrival=-1;
                if(!textureOnly){PrepareModel(980501,false);return;}
                textureFrame=Time.frameCount;
            }
            if(textureFrame>=0){
                if(unchecked(Time.frameCount-textureFrame)<3)return;
                textureFrame=-1;
            }
            if(finishFace){
                finishFace=false;
                PrepareModel(980501,true);
                return;
            }
            if(Time.unscaledTime<nextPoll)return;nextPoll=Time.unscaledTime+.5f;
            try {
                long gateStart=timing?System.Diagnostics.Stopwatch.GetTimestamp():0;
                if(!Enabled()||!Sandbox.Plugin.IsActiveFor(SaveRoot)||Identity.Plugin.IdentityFailed){Release();active=false;return;}
                if(pendingTrace!=null)guardTicks=System.Diagnostics.Stopwatch.GetTimestamp()-gateStart;
                // Update先于LateUpdate；卸载中的输入不能在这里误判为所有权破坏。
                if(swap!=null&&swap.SourceDestroyed){Release();nextDiagnostic=0;return;}
                object owner=Identity.Plugin.ActivePrototype;if(owner==null){Release();return;}
                var npc=NpcMgr.Self.GetNpc(980501);
                if(npc==null||!System.Object.ReferenceEquals(npc.protoData,owner)||npc.actor==null){Release();return;}
                var view=readView(npc.actor);
                if(view==null||!view.hasView){Release();return;}
                var root=VisualRoot(npc,view.actorTrans);if(!root){Release();return;}
                if(swap!=null){if(swap.Root==root){if(!swap.Intact)throw new InvalidOperationException("外观所有权发生变化，停止重试");return;}Release();}
                // 同帧回调后延至下一次 Update，避免网格生成和首次绑定叠加。
                if(preparedFrame==Time.frameCount){nextPoll=0;return;}
                swap=NativeLook.Create(root,root==view.actorTrans,message=>log.LogInfo(message),textureOnly,nearComparison);
                firstLook=false;
                visualNpc=npc;
                if(!timing){
                    log.LogInfo("YUH_LOOK_READY npc=980501 view="+(swap.IsWorld?"world":"interaction"));
                    return;
                }
                var input=swap.SourceAnimator;
                log.LogInfo("APPEARANCE_INPUT: view="+(root==view.actorTrans?"world":"interaction")+" layers="+(input?input.layerCount:-1)+" controller="+(input&&input.runtimeAnimatorController?input.runtimeAnimatorController.name:"none"));
                log.LogInfo("APPEARANCE_APPLIED: NPC=980501; native-paced-v26; view="+(root==view.actorTrans?"world":"interaction")+"; "+swap.Describe());
                nextDiagnostic=Time.unscaledTime+5;
                attachFrame=Time.frameCount;
                log.LogInfo("APPEARANCE_ATTACH_MS="+Invariant(Cost(gateStart,0))+" frame="+attachFrame+" hit="+swap.CacheHit);
            }catch(Exception ex){Stop(ex);}
        }
        internal static bool Measuring{get{return active&&((sceneComparison!=null&&sceneComparison.Running)||(swap!=null&&swap.Testing));}}
        internal static void LateUpdate(long updateTicks)
        {
            if(!active||nativeLoad)return;
            try {
                long start=Measuring?System.Diagnostics.Stopwatch.GetTimestamp():0;
                if(swap==null){
                    if(sceneComparison!=null)sceneComparison.MeasureScene(null,Cost(start,updateTicks));
                    return;
                }
                // 正常退回菜单会销毁Actor，属于释放/等待新实例，不是永久故障。
                if(swap.SourceDestroyed){Release();nextPoll=0;return;}
                // 互动副本可被原生容器释放/复用；每帧先核对当前目标，不继续更新旧副本。
                var view=visualNpc==null||visualNpc.actor==null?null:readView(visualNpc.actor);
                if(view==null||!view.hasView||swap.Root!=VisualRoot(visualNpc,view.actorTrans)){Release();nextPoll=0;return;}
                if(!swap.BindingOnLiveSource)throw new InvalidOperationException("独立外观实例或原渲染器所有权变化");
                if(nearComparison)swap.Tick(Cost(start,updateTicks));
                if(sceneComparison!=null)sceneComparison.MeasureScene(swap,Cost(start,updateTicks));
                if(timing&&!Measuring&&Time.unscaledTime>=nextDiagnostic){nextDiagnostic=float.PositiveInfinity;log.LogInfo("APPEARANCE_FRAME: "+swap.Describe());}
            }catch(Exception ex){Stop(ex);}
        }
        private static double Cost(long start,long prior){
            return start==0?0:(prior+System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
        private static Transform VisualRoot(Pathea.NpcNs.Npc npc,Transform world)
        {
            object prototype=Identity.Plugin.ActivePrototype;
            if(npc==null||prototype==null||!System.Object.ReferenceEquals(npc.protoData,prototype))return null;
            var mgr=Pathea.InteractiveNs.InteractiveMgr.Self;
            var interaction=mgr==null?null:(Pathea.InteractiveNs.Interactive)currentInteraction.GetValue(mgr);
            var target=interaction==null?null:interaction.target as Pathea.InteractiveNs.InteractiveNpc;
            if(target==null||!System.Object.ReferenceEquals(interactionNpc.GetValue(target),npc))return world;
            var item=(Pathea.ActorNs.ActorViewModelItem)interactionView.GetValue(target);
            if(item==null)return world;
            return item.isReady&&!item.loadFailed?item.rootTrans:null;
        }
        internal static void Release(){
            if(swap!=null){swap.Dispose();swap=null;}
            visualNpc=null;NativeLook.CancelPreparation();finishFace=false;
        }
        internal static void LoopDestroyed(AppearanceLoop destroyed){
            // 旧场景对象延迟销毁时不能释放已经重建的新循环持有的外观。
            if(!System.Object.ReferenceEquals(loop,destroyed))return;
            Release();loop=null;arrival=textureFrame=-1;nextPoll=0;
        }
        private static void Stop(Exception ex){Release();active=false;log.LogError("APPEARANCE_STOPPED: "+ex);}
        private static void SceneLoaded(Scene scene,LoadSceneMode mode){EnsureLoop();}
        private static void EnsureLoop(){
            if(!active||quitting||loop!=null)return;
            var host=new GameObject("SandrockCat.AppearanceLoop");
            UnityEngine.Object.DontDestroyOnLoad(host);loop=host.AddComponent<AppearanceLoop>();
            log.LogInfo("APPEARANCE_LOOP_CREATED scene="+SceneManager.GetActiveScene().name);
        }
        internal static bool OwnsPortrait(Pathea.ActorNs.Actor actor)
        {
            if(!active||quitting||Identity.Plugin.IdentityFailed||!Sandbox.Plugin.IsActiveFor(SaveRoot))return false;
            var owner=Identity.Plugin.ActivePrototype;if(owner==null)return false;
            var npc=NpcMgr.Self.GetNpc(980501);
            return npc!=null&&System.Object.ReferenceEquals(npc.protoData,owner)
                &&(actor==null||System.Object.ReferenceEquals(npc.actor,actor));
        }
        private static void Quit(){quitting=true;active=false;Pathea.ActorNs.ViewData.g_ViewLoaded-=ViewLoaded;Release();NativeLook.ClearCache();PetPortraits.Clear();}
        private void OnDestroy(){log.LogInfo("APPEARANCE_BOOTSTRAP_DESTROYED; scene callbacks retained");}
    }
    // 游戏引导主动销毁BepInEx组件；独立实例由静态场景回调重新建立。
    // 静态Update方法不是Unity消息，只有本组件调用；销毁时恢复原渲染器。
    public sealed class AppearanceLoop:MonoBehaviour
    {
        private long updateTicks;
        private void Update(){
            bool trace=Plugin.Tracing;
            if(trace)Plugin.BeginTrace(System.Diagnostics.Stopwatch.GetTimestamp());
            long start=trace||Plugin.Measuring?System.Diagnostics.Stopwatch.GetTimestamp():0;
            Plugin.Update();
            updateTicks=start==0?0:System.Diagnostics.Stopwatch.GetTimestamp()-start;
        }
        private void LateUpdate(){
            long start=Plugin.Tracing?System.Diagnostics.Stopwatch.GetTimestamp():0;
            Plugin.LateUpdate(updateTicks);
            if(start!=0)Plugin.EndTrace(updateTicks,start);
            updateTicks=0;
        }
        private void OnDestroy(){Plugin.LoopDestroyed(this);}
    }
}
