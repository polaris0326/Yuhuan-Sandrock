using System;
using System.IO;
using System.Text;

namespace SandrockCat.Appearance
{
    internal static class AppearanceMarker
    {
        const string Expected="SandrockCat appearance native lean v11";
        [ThreadStatic] static byte[] buffer;

        // 每次仍打开文件并核对内容。只复用字节数组，不缓存校验结论或句柄。
        internal static bool Enabled(string path)
        {
            try{
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,128)){
                    long size=file.Length;
                    if(size<=0||size>=128)return false;
                    if(size==Expected.Length){
                        if(buffer==null)buffer=new byte[Expected.Length];
                        int read=0;
                        while(read<buffer.Length){
                            int n=file.Read(buffer,read,buffer.Length-read);
                            if(n==0)return false;
                            read+=n;
                        }
                        for(int i=0;i<read;i++)if(buffer[i]!=Expected[i])return false;
                        return file.ReadByte()==-1;
                    }
                    // 保留此前带 BOM 或换行的手工标记支持。
                    using(var reader=new StreamReader(file,Encoding.UTF8,true,128))
                        return reader.ReadToEnd().Trim()==Expected;
                }
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
    }
}
