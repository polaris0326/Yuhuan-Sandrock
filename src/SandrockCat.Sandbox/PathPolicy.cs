using System;
using System.IO;

namespace SandrockCat.Sandbox
{
    public static class PathPolicy
    {
        private const string OwnerFile=".sandbox-owner";
        private const string OwnerText="SandrockCat sandbox v1";
        public static string ValidateOwnedRoot(string root)
        {
            string full=ValidateRoot(root);
            var marker=new FileInfo(Path.Combine(full,OwnerFile));
            if(!marker.Exists || (marker.Attributes & FileAttributes.ReparsePoint)!=0 ||
               marker.Length>128 || File.ReadAllText(marker.FullName).Trim()!=OwnerText)
                throw new InvalidOperationException("独立存档目录归属标记无效。");
            return full;
        }

        // 仅用于 IsActiveFor 的重复只读检查。安装、启动和每次隔离 I/O 仍使用上方完整入口。
        // 实例仅限创建它的线程使用。复用路径对象，绝不复用存在性、属性、内容或上次结论。
        internal sealed class LiveRoot
        {
            readonly DirectoryInfo[] chain;
            readonly FileInfo marker;
            readonly byte[] bytes=new byte[OwnerText.Length];
            internal LiveRoot(string root){
                string full=ValidateRoot(root);
                if(!String.Equals(full,root,StringComparison.Ordinal))
                    throw new InvalidOperationException("需要规范的独立目录路径");
                var path=new System.Collections.Generic.List<DirectoryInfo>();
                for(var dir=new DirectoryInfo(full);dir!=null;dir=dir.Parent)path.Add(dir);
                path.Reverse();
                chain=path.ToArray();
                marker=new FileInfo(Path.Combine(full,OwnerFile));
            }
            internal bool ValidateOwnedRoot(){
                foreach(var dir in chain){
                    dir.Refresh();
                    if(!dir.Exists||(dir.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=FileAttributes.Directory)
                        return false;
                }
                marker.Refresh();
                if(!marker.Exists||(marker.Attributes&FileAttributes.ReparsePoint)!=0||marker.Length>128)return false;
                using(var file=new FileStream(marker.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,128)){
                    long n=file.Length;
                    if(n<=0||n>128)return false;
                    if(n!=bytes.Length){
                        using(var reader=new StreamReader(file,System.Text.Encoding.UTF8,true,128))
                            return reader.ReadToEnd().Trim()==OwnerText;
                    }
                    int read=0;
                    while(read<bytes.Length){
                        int size=file.Read(bytes,read,bytes.Length-read);
                        if(size==0)return false;
                        read+=size;
                    }
                    for(int k=0;k<read;k++)if(bytes[k]!=OwnerText[k])return false;
                    return file.ReadByte()==-1;
                }
            }
        }

        public static string ValidateRoot(string root)
        {
            if (!Path.IsPathRooted(root)) throw new InvalidOperationException("测试根目录必须为绝对路径。");
            string full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException(full);
            for (var info = new DirectoryInfo(full); info != null; info = info.Parent)
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("测试路径不允许重解析点。");
            return full;
        }

        public static string ValidateLeaf(string root, string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name == "." || name == ".." ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 ||
                name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal))
                throw new InvalidOperationException("拒绝不安全的测试文件名。");
            if(String.Equals(name,OwnerFile,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("游戏文件不能使用隔离目录归属标记。");
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem=="CONIN$" || stem=="CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".IndexOf(stem[3])>=0))
                throw new InvalidOperationException("拒绝设备文件名。");
            string path = Path.GetFullPath(Path.Combine(root, name));
            if (!String.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("测试文件超出根目录。");
            if (File.Exists(path) || Directory.Exists(path))
            {
                if(name.IndexOf('~')>=0 && String.Equals(new FileInfo(path).Name,OwnerFile,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("拒绝标记文件的短名称。");
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("测试文件不允许重解析点。");
            }
            return name;
        }

        public static string ValidateFilter(string filter)
        {
            if (String.IsNullOrEmpty(filter) || filter.IndexOfAny(new[] { '/', '\\', ':', '\0' }) >= 0 || filter.Contains(".."))
                throw new InvalidOperationException("拒绝不安全的枚举过滤器。");
            string plain = filter.Replace("*", "x").Replace("?", "x");
            if (plain.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidOperationException("拒绝无效过滤器。");
            return filter;
        }
    }
}
