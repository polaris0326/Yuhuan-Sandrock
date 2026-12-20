using System;

namespace SandrockCat.Probe
{
    // 只追踪 ArchiveMgr.LoadData 的动态范围，不能把任意 Deserialize 关联到上次请求。
    public sealed class ArchiveReadScope
    {
        public readonly string Filename;
        public readonly int Handle;
        public ArchiveReadScope(string filename, int handle = -1) { Filename = filename; Handle = handle; }
        [ThreadStatic] private static ArchiveReadScope current;
        public static ArchiveReadScope Current { get { return current; } }
        public static ArchiveReadScope Enter(string filename, int handle = -1)
        {
            ArchiveReadScope previous = current;
            current = new ArchiveReadScope(filename, handle);
            return previous;
        }
        public static void Restore(ArchiveReadScope previous) { current = previous; }
    }
}
