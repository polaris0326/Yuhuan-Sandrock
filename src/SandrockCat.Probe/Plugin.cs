using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using Pathea.PetNs;
using Pathea.ArchiveNs;
using Pathea.PlatformNs;

namespace SandrockCat.Probe
{
    // 只读诊断阶段：不创建实体、不改配置、不调用游戏存读档方法。
    [BepInPlugin(Id, "Sandrock Cat Read-only Probe", "0.3.4")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal const string Id = "local.sandrockcat.probe";
        private const string ExpectedGameHash = "GAME_HASH";
        private static ManualLogSource log;
        private static string directory;
        private static readonly string session = Guid.NewGuid().ToString("N");
        private static int sequence;
        private static string requestedArchive;
        private static int processId;
        private static string processStartedUtc;
        private Harmony harmony;
        private static PatchDiagnostics diagnostics;
        private ProcessPatchLifetime lifetime;
        private DateTime nextAudit;
        private static int auditCount;
        private static string lastAudit;
        private static int loopbackPrefix, loopbackPostfix;
        private static bool worldReady;
        private static string loadedArchive;
        private static readonly GameplayWatch gameplay=new GameplayWatch();
        private static DateTime nextGameplay;

        private void Awake()
        {
            log = Logger;
            try
            {
                string hash;
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(typeof(PetMgr).Assembly.Location))
                    hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!String.Equals(hash, ExpectedGameHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("游戏程序集版本不匹配，诊断挂钩未启用。");
                directory = Path.Combine(Path.GetDirectoryName(Info.Location), "evidence", session);
                Directory.CreateDirectory(directory);
                using (var process = System.Diagnostics.Process.GetCurrentProcess())
                { processId = process.Id; processStartedUtc = process.StartTime.ToUniversalTime().ToString("o"); }
                harmony = new Harmony(Id);
                lifetime = new ProcessPatchLifetime(harmony.UnpatchSelf);
                diagnostics = new PatchDiagnostics(Id);
                Install(AccessTools.DeclaredMethod(typeof(Plugin), "Loopback"), Hook("LoopbackBefore"), Hook("LoopbackAfter"));
                Patch("OnReady", "Ready", false);
                Patch("Serialize", "BeforeSerialize", true);
                Patch("Deserialize", "AfterDeserialize", false);
                Patch("CheckPetEnable", "CheckedPet", false);
                Patch("Update", "ObserveGameplay", false);
                var load = AccessTools.DeclaredMethod(typeof(Pathea.ArchiveNs.ArchiveMgr), "Load");
                if (load == null) throw new MissingMethodException("ArchiveMgr.Load");
                Install(load, Hook("ArchiveRequested"), Hook("ArchiveRequestReturned"));
                var loadData = AccessTools.DeclaredMethod(typeof(ArchiveMgr), "LoadData");
                var saveResult = AccessTools.DeclaredMethod(typeof(ArchiveMgr), "OnRequestSaveResult");
                var serializerType = typeof(ArchiveMgr).Assembly.GetType("Pathea.FrameworkNs.Serializer", true);
                var deserialize = AccessTools.DeclaredMethod(serializerType, "Deserialize");
                if (loadData == null || saveResult == null || deserialize == null || deserialize.ReturnType != typeof(bool))
                    throw new MissingMethodException("Archive result observation contract");
                Install(loadData, Hook("EnterArchiveData"), null, Hook("ExitArchiveData"));
                Install(deserialize, null, Hook("DeserializeReturned"));
                Install(saveResult, Hook("SaveIoReturned"), null);
                Write("probe-loaded", new { gameHash = hash, version = "0.3.4", mode = "read-only" });
                Audit("awake");
                log.LogInfo("只读诊断已加载；未创建宠物或触发存读档。session=" + session);
                lifetime.Commit();
            }
            catch (Exception ex)
            {
                if (lifetime != null) lifetime.AbortStartup();
                log.LogError("诊断停用：" + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void Patch(string target, string hook, bool prefix)
        {
            var original = AccessTools.DeclaredMethod(typeof(PetMgr), target);
            if (original == null) throw new MissingMethodException(typeof(PetMgr).FullName, target);
            var method = new HarmonyMethod(typeof(Plugin).GetMethod(hook, BindingFlags.Static | BindingFlags.NonPublic));
            Install(original, prefix ? method : null, prefix ? null : method);
        }

        private void Install(MethodBase target, HarmonyMethod prefix, HarmonyMethod postfix, HarmonyMethod finalizer = null)
        {
            harmony.Patch(target, prefix, postfix, null, finalizer, null);
            if (prefix != null) diagnostics.Expect(target, prefix.method, "prefix");
            if (postfix != null) diagnostics.Expect(target, postfix.method, "postfix");
            if (finalizer != null) diagnostics.Expect(target, finalizer.method, "finalizer");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Loopback(int value) { return value + 1; }
        private static void LoopbackBefore() { loopbackPrefix++; }
        private static void LoopbackAfter() { loopbackPostfix++; }

        private void Update()
        {
            if (diagnostics == null || DateTime.UtcNow < nextAudit) return;
            nextAudit = DateTime.UtcNow.AddSeconds(5);
            Safe(delegate { Audit("update"); });
        }
        private void OnEnable() { Lifecycle("enabled"); }
        private void OnDisable() { Lifecycle("disabled"); }
        private void OnApplicationQuit() { Lifecycle("application-quit"); }
        private void Lifecycle(string action)
        {
            if (directory != null) Safe(delegate { Write("probe-lifecycle", new { action = action }); });
        }
        private static void Audit(string reason)
        {
            var status = diagnostics.Capture();
            int before = loopbackPrefix, after = loopbackPostfix;
            int result = Loopback(41);
            bool executed = result == 42 && loopbackPrefix == before + 1 && loopbackPostfix == after + 1;
            var assemblies = new List<object>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (name != "Assembly-CSharp" && name != "Pathea.Framework" && name != "0Harmony") continue;
                assemblies.Add(new { name = assembly.FullName, location = assembly.Location, moduleId = assembly.ManifestModule.ModuleVersionId });
            }
            string fingerprint = JsonConvert.SerializeObject(new { status = status, executed = executed, assemblies = assemblies });
            if (reason != "update" || auditCount < 3 || fingerprint != lastAudit)
            {
                Write("probe-patch-audit", new { reason = reason, healthy = status.healthy && executed,
                    metadataHealthy = status.healthy, loopbackExecuted = executed, hooks = status.hooks, assemblies = assemblies });
                log.LogInfo("PROBE_PATCH_AUDIT reason=" + reason + " metadata=" + status.healthy + " loopback=" + executed);
            }
            lastAudit = fingerprint;
            auditCount++;
        }

        private void OnDestroy()
        {
            // 游戏引导流程会销毁组件；成功安装的静态挂钩须保留到进程结束。
            // 不支持进程内热卸载；部署文件仍只允许在游戏退出后撤销。
            Lifecycle("component-destroyed");
            if (lifetime != null) Safe(lifetime.ComponentDestroyed);
            if (diagnostics != null) Safe(delegate { Audit("after-component-destroyed"); });
        }

        private static HarmonyMethod Hook(string name)
        {
            return new HarmonyMethod(typeof(Plugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        }

        private static void Entered(string hook)
        {
            Safe(delegate { Write("probe-hook-enter", new { hook = hook }); });
            if (diagnostics != null) Safe(delegate { Audit("hook:" + hook); });
        }
        private static void Ready(PetMgr __instance) {
            worldReady=true;gameplay.Reset();nextGameplay=DateTime.MinValue;
            loadedArchive=ArchiveReadScope.Current==null?null:ArchiveReadScope.Current.Filename;
            Entered("Ready"); Capture(__instance, "ready", true);
        }
        private static void ObserveGameplay(PetMgr __instance)
        {
            if(!worldReady||loadedArchive==null||DateTime.UtcNow<nextGameplay)return;
            nextGameplay=DateTime.UtcNow.AddSeconds(2);
            try{if(gameplay.NeedsCapture(__instance))Capture(__instance,"gameplay-state",false);}
            catch(Exception ex){log.LogWarning("宠物变化采样失败："+ex.Message);}
        }
        private static void ArchiveRequested(string __0)
        {
            Entered("ArchiveRequested");
            requestedArchive = __0;
            worldReady=false;loadedArchive=null;gameplay.Reset();
            Safe(delegate { Write("archive-load-requested", new { filename = __0 }); });
        }
        private static void BeforeSerialize(PetMgr __instance) { Entered("BeforeSerialize"); Capture(__instance, "before-serialize", false); }
        private static void ArchiveRequestReturned(string __0, bool __result)
        {
            Safe(delegate { Write("archive-load-request-result", new { filename = __0, accepted = __result }); });
        }
        private static void EnterArchiveData(ArchiveMgr __instance, int ___loadingHandle, out ArchiveReadScope __state)
        {
            Entered("EnterArchiveData");
            __state = ArchiveReadScope.Enter(null);
            Safe(delegate { ArchiveReadScope.Enter(__instance.LastLoadArchiveFileName, ___loadingHandle); });
        }
        private static void ExitArchiveData(ArchiveReadScope __state, Exception __exception)
        {
            var current = ArchiveReadScope.Current;
            ArchiveReadScope.Restore(__state);
            if (__exception != null) Safe(delegate { Write("archive-load-data-exception", new {
                filename = current == null ? null : current.Filename, errorType = __exception.GetType().FullName }); });
            // void finalizer 不替换、吞掉或重新抛出原异常。
        }
        private static void DeserializeReturned(bool __result)
        {
            Entered("DeserializeReturned");
            var current = ArchiveReadScope.Current;
            if (current == null) return;
            Safe(delegate { Write("archive-deserialize-result", new { filename = current.Filename, handle = current.Handle, success = __result }); });
        }
        private static void SaveIoReturned(Platform.IOResult __0, int __1)
        {
            Safe(delegate { Write("archive-save-io-result", new { handle = __1, result = __0.ToString(), success = __0 == Platform.IOResult.Successful }); });
        }
        private static void AfterDeserialize(PetMgr __instance) { Capture(__instance, "after-deserialize", false); }
        private static void CheckedPet(int __0, bool __result)
        {
            if (!__result) Safe(delegate { Write("pet-config-rejected", new { petId = __0 }); });
        }

        private static void Capture(PetMgr manager, string phase, bool includeConfig)
        {
            Safe(delegate
            {
                var rows = new List<object>();
                var identities = new HashSet<string>();
                var duplicateIds = new List<string>();
                manager.ForeachData(delegate(PetData data)
                {
                    string identity = data.PetType + ":" + data.instId;
                    if (!identities.Add(identity)) duplicateIds.Add(identity);
                    var npc = data as PetNpcData;
                    rows.Add(new {
                        petType = data.PetType.ToString(), instId = data.instId,
                        petId = data.petId, protoId = data.protoId,
                        npcId = npc == null ? (int?)null : npc.npcId,
                        ownerId = data.ownerId, origin = data.origin.ToString(),
                        state = data.state.ToString(), level = data.level,
                        name = data.replaceName, defaultName = data.defaultName,
                        homeUnit = data.homeUnit, homeBed = data.homeBed,
                        followState = data.followState.ToString(), mode = data.mode.ToString(),
                        dispatchId = data.dispatchId, dispatchCount = data.dispatchCount, dispatchTime = data.dispatchTime,
                        quality = data.quality.ToString(), flags = data.flag.ToString(),
                        skills = data.skills == null ? null : data.skills.ToArray(),
                        attributes = data.attrs == null ? null : (int[])data.attrs.Clone()
                    });
                });
                Write(phase, new { requestedArchive = requestedArchive, worldArchive = loadedArchive,
                    activeArchive = ArchiveReadScope.Current == null ? null : ArchiveReadScope.Current.Filename,
                    activeArchiveHandle = ArchiveReadScope.Current == null ? (int?)null : ArchiveReadScope.Current.Handle,
                    count = rows.Count, duplicateIds = duplicateIds, pets = rows });
                if(phase=="gameplay-state")gameplay.Commit();
                if (!includeConfig) return;
                var asset = (PetAsset)AccessTools.Field(typeof(PetMgr), "asset").GetValue(manager);
                var origins = new List<object>();
                if (asset != null && asset.npcs != null)
                    foreach (var origin in asset.npcs)
                    {
                        var config = manager.GetPetConfig(origin.petId);
                        origins.Add(new {
                            npcId = origin.npcId, petId = origin.petId,
                            icon = config == null ? null : config.iconPath1,
                            followBehavior = config == null ? null : config.behaviorFollow,
                            defaultBehavior = config == null ? null : config.behaviorDefault
                        });
                    }
                Write("npc-origin-catalog", new { origins = origins });
            });
        }

        private static void Safe(Action action)
        {
            try { action(); }
            catch (Exception ex) { if (log != null) log.LogWarning("诊断记录失败：" + ex.GetType().Name + ": " + ex.Message); }
        }

        private static void Write(string phase, object data)
        {
            int index = System.Threading.Interlocked.Increment(ref sequence);
            var envelope = new { schema = 3, kind = "pet-probe", session = session, sequence = index,
                processId = processId, processStartedUtc = processStartedUtc,
                utc = DateTime.UtcNow.ToString("o"), phase = phase, data = data };
            string path = Path.Combine(directory, index.ToString("D4") + "-" + phase + ".json");
            File.WriteAllText(path, JsonConvert.SerializeObject(envelope, Formatting.Indented));
        }
    }
}
