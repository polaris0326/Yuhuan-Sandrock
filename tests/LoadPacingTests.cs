using System;
using System.Globalization;
using SandrockCat.Appearance;

static class LoadPacingTests {
    static int First(float[] ms,int loadingThrough){
        var gate=new LoadPacing();
        for(int age=1;age<=ms.Length;age++)
            if(gate.Start(age,ms[age-1],age<=loadingThrough))return age;
        throw new Exception("等待未收敛");
    }
    static void Check(int actual,int expected){
        if(actual!=expected)throw new Exception("预期 "+expected+"，实际 "+actual);
    }
    public static int Main(string[] args){
        try{
            var ms=new float[60];
            for(int i=0;i<ms.Length;i++)ms[i]=12;
            Check(First(ms,60),20);
            Check(First(ms,0),5);
            Check(First(ms,11),12);
            ms[18]=39;
            Check(First(ms,60),22);
            for(int i=0;i<ms.Length;i++)ms[i]=25;
            Check(First(ms,60),25);
            for(int i=0;i<ms.Length;i++)ms[i]=(i%3==0?17:1);
            Check(First(ms,60),45);
            if(args.Length==0){Console.WriteLine("PASS 首次加载、退出加载、长帧重置、时间与帧数上限");return 0;}
            string row;
            while((row=Console.ReadLine())!=null){
                var frames=Array.ConvertAll(row.Split(','),s=>float.Parse(s,CultureInfo.InvariantCulture));
                Console.WriteLine(First(frames,frames.Length));
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}
