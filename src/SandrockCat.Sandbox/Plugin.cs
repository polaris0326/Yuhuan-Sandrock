using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Pathea.DistributeChannelNs;
using Pathea.PlatformNs;
using Steamworks;
using Newtonsoft.Json;

namespace SandrockCat.Sandbox
{
    // 隔离I/O已实测；0.3.2新增可见提示，显示效果仍须单独游戏验证。
    [BepInPlugin(Id, "Sandrock Cat Local Save Sandbox", "0.4.4")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string Id = "local.sandrockcat.sandbox";
        private const string GameHash = "GAME_HASH";
        private static readonly string Root = SandrockCat.Runtime.RuntimeLayout.Saves;
        [ThreadStatic] private static PathPolicy.LiveRoot liveRoot;
        private static readonly string[] operations = { "SaveFile", "LoadFile", "DeleteFile", "DeleteDirectory", "DoesFileExists", "GetFileList", "GetDirectoryList", "RenameFile" };
        // 缓存固定的程序集方法句柄，不缓存目录验证或 Harmony 补丁状态。
        private static readonly string[] cloudOperations={"FileWrite","FileDelete","FileForget"};
        private static readonly MethodInfo[] ioTargets=new MethodInfo[operations.Length];
        private static readonly MethodInfo[] cloudTargets=new MethodInfo[cloudOperations.Length];
        private static readonly MethodInfo interceptPrefix=typeof(Plugin).GetMethod("Intercept",BindingFlags.NonPublic|BindingFlags.Static);
        private static readonly MethodInfo cloudPrefix=typeof(Plugin).GetMethod("DenyCloudWrite",BindingFlags.NonPublic|BindingFlags.Static);
        private static IPlatform local;
        private static ManualLogSource log;
        private static bool ready;
        private static IoJournal journal;
        private static string evidenceDirectory;
        private static readonly string session = Guid.NewGuid().ToString("N");
        private static int sequence;
        private static int processId;
        private static string processStartedUtc;
        private Harmony harmony;
        private const string Header="玉环独立存档 / ISOLATED COPY｜此处进度与原存档分开\n";
        private static string hint;
        private static bool inWorld;
        public static void SetWorldNotice(bool active){inWorld=active&&ready;}
        internal static bool CompactNotice {get{return ready&&inWorld&&(hint==null||UnityEngine.Time.unscaledTime>=until);}}
        private static float until;
        public static void ShowPetHint(string line,float seconds)
        {
            hint=ready&&line!=null?Header+line:null;
            until=UnityEngine.Time.unscaledTime+seconds;
        }
        internal static string NoticeText {get {return ready
            ? (hint!=null&&UnityEngine.Time.unscaledTime<until?hint:CompactNotice?"玉环 · 独立存档":Header+"读写仅在玉环插件 state/saves；查看原存档请退出游戏并撤销本插件。")
            : "隔离测试尚未就绪 / TEST NOT READY｜请勿加载或保存\n此窗口不能用于正常游玩；退出后检查隔离错误日志。";}}

        private void Awake()
        {
            log = Logger;
            ready = false;
            try
            {
                string hash;
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(typeof(SteamPlatformIO).Assembly.Location))
                    hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!String.Equals(hash, GameHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("游戏程序集不匹配，不能验证隔离接口。");
                harmony = new Harmony(Id);
                // 防止调试工具绕过 IPlatform，直接修改正式 Steam 云存储。
                for(int i=0;i<cloudOperations.Length;i++)
                {
                    string operation=cloudOperations[i];
                    var method = AccessTools.DeclaredMethod(typeof(SteamRemoteStorage), operation);
                    if (method == null || method.ReturnType != typeof(bool)) throw new MissingMethodException(operation);
                    harmony.Patch(method, new HarmonyMethod(cloudPrefix));
                    cloudTargets[i]=method;
                }
                for(int i=0;i<operations.Length;i++)
                {
                    string operation=operations[i];
                    var method = AccessTools.DeclaredMethod(typeof(SteamPlatformIO), "Pathea.PlatformNs.IPlatform." + operation);
                    if (method == null) throw new MissingMethodException(operation);
                    harmony.Patch(method, new HarmonyMethod(interceptPrefix));
                    ioTargets[i]=method;
                }
                var respond = AccessTools.DeclaredMethod(typeof(Platform), "RespondToRequest");
                if (respond == null) throw new MissingMethodException("Platform.RespondToRequest");
                harmony.Patch(respond, new HarmonyMethod(typeof(Plugin).GetMethod("ResponseObserved", BindingFlags.NonPublic | BindingFlags.Static)));
                // 先安装拒绝/隔离拦截；即使提示对象创建失败也不能回退正式I/O。
                SandboxNotice.EnsureCreated();
                // 即便目录检查失败，已安装的拦截仍拒绝 I/O，不回退云存档。
                string root = PathPolicy.ValidateOwnedRoot(Root);
                local = new PCPlatformIO();
                using (var process = System.Diagnostics.Process.GetCurrentProcess())
                { processId = process.Id; processStartedUtc = process.StartTime.ToUniversalTime().ToString("o"); }
                evidenceDirectory = Path.Combine(Path.GetDirectoryName(Info.Location), "evidence", "io-" + session);
                Directory.CreateDirectory(evidenceDirectory);
                journal = new IoJournal(root, observation => WriteEvidence(observation.phase, observation));
                WriteEvidence("sandbox-io-loaded", new { root = root, gameHash = hash, version = "0.4.4" });
                ready = true;
                log.LogInfo("SANDBOX_HOOKS_READY io=8 cloudWriteGuards=3 root=" + root + "; 尚需验证实际请求路由，不能据此宣称存读档通过。");
            }
            catch (Exception ex)
            {
                log.LogError("SANDBOX_NOT_READY 禁止加载或保存；已安装拦截保持拒绝。" + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static bool DenyCloudWrite(MethodBase __originalMethod, ref bool __result)
        {
            __result = false;
            if (log != null) log.LogWarning("SANDBOX_CLOUD_WRITE_BLOCKED operation=" + __originalMethod.Name);
            return false;
        }

        // 实验身份模块只在本进程隔离拦截仍完整时允许修改测试世界。
        public static bool IsActiveFor(string expectedRoot)
        {
            if (!ready || !String.Equals(expectedRoot, Root, StringComparison.OrdinalIgnoreCase)) return false;
            try {
                if(liveRoot==null)liveRoot=new PathPolicy.LiveRoot(Root);
                if(!liveRoot.ValidateOwnedRoot())return false;
            } catch {return false;}
            foreach(var target in ioTargets)if(!OwnsPrefix(target,interceptPrefix))return false;
            foreach(var target in cloudTargets)if(!OwnsPrefix(target,cloudPrefix))return false;
            return true;
        }
        private static bool OwnsPrefix(MethodBase method, MethodInfo expected)
        {
            if (method == null) return false;
            var patches = Harmony.GetPatchInfo(method);
            if (patches == null) return false;
            if(expected==null)return false;
            foreach (var patch in patches.Prefixes) if (patch.owner == Id && patch.PatchMethod == expected) return true;
            return false;
        }

        private static bool Intercept(MethodBase __originalMethod, object[] __args, ref Platform.IORequestResult __result)
        {
            __result = Platform.IORequestResult.FailedInvalidRequest;
            IoReceipt receipt = null;
            try
            {
                if (!ready) throw new InvalidOperationException("隔离未就绪。");
                string root = PathPolicy.ValidateOwnedRoot(Root);
                string operation = __originalMethod.Name.Substring(__originalMethod.Name.LastIndexOf('.') + 1);
                int handle = (int)__args[0];
                log.LogInfo("SANDBOX_IO operation=" + operation + " handle=" + handle + " destination=local");
                switch (operation)
                {
                    case "SaveFile":
                        PathPolicy.ValidateLeaf(root, (string)__args[2] + "_Temp");
                        receipt = journal.Begin(handle, operation, (string)__args[2], __args[3] as MemoryStream);
                        __result = local.SaveFile(handle, root, PathPolicy.ValidateLeaf(root, (string)__args[2]), __args[3], __args[4]); break;
                    case "LoadFile":
                        receipt = journal.Begin(handle, operation, (string)__args[2], null);
                        __result = local.LoadFile(handle, root, PathPolicy.ValidateLeaf(root, (string)__args[2]), __args[3]); break;
                    case "DeleteFile":
                        __result = local.DeleteFile(handle, root, PathPolicy.ValidateLeaf(root, (string)__args[2]), __args[3]); break;
                    case "DoesFileExists":
                        __result = local.DoesFileExists(handle, root, PathPolicy.ValidateLeaf(root, (string)__args[2]), __args[3]); break;
                    case "RenameFile":
                        __result = local.RenameFile(handle, root, PathPolicy.ValidateLeaf(root, (string)__args[2]), PathPolicy.ValidateLeaf(root, (string)__args[3]), __args[4]); break;
                    case "GetFileList":
                        __result = local.GetFileList(handle, root, PathPolicy.ValidateFilter((string)__args[2]), __args[3]); break;
                    case "GetDirectoryList":
                        __result = local.GetDirectoryList(handle, root, PathPolicy.ValidateFilter((string)__args[2]), __args[3]); break;
                    default:
                        throw new InvalidOperationException("不允许删除目录或执行未知 I/O。");
                }
                if (receipt != null)
                {
                    Platform.IORequestResult result = __result;
                    Observe(delegate { journal.Returned(receipt, result.ToString(), result == Platform.IORequestResult.Successful); });
                }
            }
            catch (Exception ex)
            {
                if (log != null) log.LogError("SANDBOX_IO_DENIED " + ex.GetType().Name + ": " + ex.Message);
                if (receipt != null) Observe(delegate { journal.Returned(receipt, "Exception", false); });
            }
            return false; // 不执行原 SteamPlatformIO，异常也不回退。
        }
        private static void ResponseObserved(int __0, Platform.IOResult __1, object __2)
        {
            if (journal != null) Observe(delegate { journal.Respond(__0, __1.ToString(), __1 == Platform.IOResult.Successful, __2 as MemoryStream); });
        }
        private static void Observe(Action action)
        {
            try { action(); }
            catch (Exception ex) { if (log != null) log.LogError("SANDBOX_EVIDENCE_ERROR " + ex.GetType().Name + ": " + ex.Message); }
        }
        private static void WriteEvidence(string phase, object data)
        {
            int index = System.Threading.Interlocked.Increment(ref sequence);
            var record = new { schema = 1, kind = "sandbox-io", session = session, sequence = index,
                processId = processId, processStartedUtc = processStartedUtc,
                utc = DateTime.UtcNow.ToString("o"), phase = phase, data = data };
            File.WriteAllText(Path.Combine(evidenceDirectory, index.ToString("D4") + "-" + phase + ".json"),
                JsonConvert.SerializeObject(record, Formatting.Indented));
        }
        // 不提供运行中卸载：移除隔离可能让后续自动保存回到正式云存档。
    }
}
