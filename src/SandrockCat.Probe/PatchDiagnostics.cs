using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SandrockCat.Probe
{
    public sealed class HookStatus
    {
        public string target, hook, kind, assembly, moduleId;
        public bool present;
    }
    public sealed class PatchStatus
    {
        public bool healthy;
        public HookStatus[] hooks;
    }
    public sealed class PatchDiagnostics
    {
        private readonly string owner;
        private readonly List<Tuple<MethodBase,MethodInfo,string>> expected = new List<Tuple<MethodBase,MethodInfo,string>>();
        public PatchDiagnostics(string owner) { this.owner=owner; }
        public void Expect(MethodBase target, MethodInfo hook, string kind) { expected.Add(Tuple.Create(target,hook,kind)); }
        public PatchStatus Capture()
        {
            var rows=new List<HookStatus>();
            bool healthy=expected.Count>0;
            foreach(var item in expected)
            {
                var info=Harmony.GetPatchInfo(item.Item1);
                bool present=false;
                if(info!=null)
                {
                    IEnumerable<Patch> patches=item.Item3=="prefix" ? info.Prefixes : item.Item3=="postfix" ? info.Postfixes : info.Finalizers;
                    foreach(var patch in patches)
                        if(patch.owner==owner && patch.PatchMethod==item.Item2) present=true;
                }
                rows.Add(new HookStatus { target=item.Item1.DeclaringType.FullName+"."+item.Item1.Name,
                    hook=item.Item2.Name,kind=item.Item3,present=present,
                    assembly=item.Item1.Module.Assembly.FullName,moduleId=item.Item1.Module.ModuleVersionId.ToString() });
                healthy &= present;
            }
            return new PatchStatus { healthy=healthy,hooks=rows.ToArray() };
        }
    }
}
