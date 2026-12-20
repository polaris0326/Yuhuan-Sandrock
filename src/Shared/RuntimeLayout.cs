using System;
using System.IO;
using System.Reflection;

namespace SandrockCat.Runtime
{
    // 每个插件编译同一内部类型；所有运行路径都相对插件目录，不接受正式存档根覆盖。
    internal static class RuntimeLayout
    {
        internal static readonly string DirectoryPath=Path.GetFullPath(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
        internal static readonly string State=Path.Combine(DirectoryPath,"state");
        internal static readonly string Saves=Path.Combine(State,"saves");
        internal static readonly string Control=Path.Combine(State,"control");
        internal static readonly string Appearance=Path.Combine(DirectoryPath,"appearance");
    }
}
