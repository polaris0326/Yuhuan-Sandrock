using System;

namespace SandrockCat.Probe
{
    // 将组件销毁通知与进程级挂钩的所有权分开，便于真实 Harmony 回归验证。
    internal sealed class ProcessPatchLifetime
    {
        private readonly Action cleanup;
        private bool committed, cleaned;
        internal ProcessPatchLifetime(Action cleanup) { this.cleanup = cleanup; }
        internal void Commit() { if (!cleaned) committed = true; }
        internal void AbortStartup()
        {
            if (committed || cleaned) return;
            cleanup();
            cleaned = true;
        }
        internal void ComponentDestroyed() { AbortStartup(); }
    }
}
