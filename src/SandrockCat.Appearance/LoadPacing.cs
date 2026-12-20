namespace SandrockCat.Appearance
{
    // 仅在本次进程的首次冷加载中延后。按真实的上一帧耗时选择开始时机，绝不阻塞游戏。
    internal struct LoadPacing
    {
        private int calm;
        private float extraMs;
        internal string Reason {get;private set;}
        internal bool Start(int age,float priorMs,bool loading)
        {
            if(age<5)return false;
            if(age>5)extraMs+=priorMs;
            calm=priorMs>0 && priorMs<=1000f/60f ? calm+1 : 0;
            if(!loading)Reason="live";
            else if(age>=45||extraMs>=500f)Reason="limit";
            else if(age>=20&&calm>=3)Reason="steady";
            else return false;
            return true;
        }
    }
}
