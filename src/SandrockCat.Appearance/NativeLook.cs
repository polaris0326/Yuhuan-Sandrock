using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SandrockCat.Appearance
{
    // 仅切换玉环实例的引用。对宿主身体的私有副本做一次静态嘴形调整，继续使用原生动画。
    internal sealed class NativeLook:IDisposable
    {
        internal Transform Root{get;private set;}
        static Texture2D coat,iris;
        static Mesh cachedSource,cachedFace;
        // Unity 主线程串行准备。预分配工作区，避免首个角色出现时申请大数组。
        static readonly Vector3[] dv=new Vector3[3772],dn=new Vector3[3772],dt=new Vector3[3772];
        static readonly int[] changed=new int[Influenced];
        Mesh face;
        internal static long FindEnd;
        // 只保存未挂到渲染器的私有克隆。下一帧重新验证源引用，成功修形后才能使用。
        static Mesh stagedSource,stagedCopy;
        static Transform stagedRoot;
        static SkinnedMeshRenderer stagedBody;
        static bool baseReady;
        static void DropStage(){
            if(stagedCopy)Object.Destroy(stagedCopy);
            stagedSource=stagedCopy=null;baseReady=false;
            stagedRoot=null;stagedBody=null;
        }
        static Mesh Duplicate(Mesh source){
            Mesh clone=Object.Instantiate(source);
            if(!clone||clone==source)throw new InvalidOperationException("无法独立复制身体");
            clone.hideFlags=HideFlags.DontSave;
            return clone;
        }
        internal bool CacheHit{get;private set;}
        internal bool IsWorld{get;private set;}
        internal bool IsNative{get{return native;}}
        internal void SceneMode(bool original){
            if(!IsWorld||Testing||!Intact)throw new InvalidOperationException("场景对照实例无效");
            if(original!=native)Switch(original);
        }
        // 模型加载通知阶段只读源网格。此时不绑定渲染器，也不修改其他角色。
        internal static bool PrepareLoaded(Transform root){
            if(!root)throw new InvalidDataException("加载视图缺失");
            var body=Body(root);
            var source=body.sharedMesh;
            if(source==cachedFace||source.vertexCount!=3772||source.blendShapeCount!=8||
                source.subMeshCount!=1||source.GetIndexCount(0)!=16050u)throw new InvalidDataException("加载网格版本错误");
            if(cachedSource==source&&cachedFace)return false;
            FindEnd=System.Diagnostics.Stopwatch.GetTimestamp();
            if(stagedRoot==root&&stagedBody==body&&stagedSource==source&&stagedCopy)return false;
            if(!source.isReadable)throw new InvalidDataException("原生身体不可读");
            DropStage();
            stagedCopy=Duplicate(source);stagedSource=source;
            stagedRoot=root;stagedBody=body;
            return true;
        }
        // 只加载玉环原创的空间修正量及动作权重。没有源顶点、UV 或原始表情帧。
        // 读取发生在预热阶段，切换视图时不访问资源流。
        const int Count=3772,Influenced=1372;
        static readonly float[] rest=new float[Count*3],motion=new float[Influenced*3*7];
        static readonly int[] left={1,1861,1870,0,1871,2,1864,1876},right={5,2964,2973,3,2972,4,2966,2978};
        const int Lit=900;
        static readonly int[] litIds=new int[Lit];
        static readonly float[] light=new float[Lit*4];
        // Unity 在数组属性读取时返回副本。工作区只在主线程使用，容量在首次出场前分配。
        static readonly System.Collections.Generic.List<Vector3> pointBuffer=new System.Collections.Generic.List<Vector3>(Count);
        static readonly System.Collections.Generic.List<Vector2> uvBuffer=new System.Collections.Generic.List<Vector2>(Count);
        static readonly System.Collections.Generic.List<Vector3> normalBuffer=new System.Collections.Generic.List<Vector3>(Count);
        static bool ready;
        static void ReadBlock(Stream stream,byte[] scratch,Array target){
            int n=Buffer.ByteLength(target);
            for(int written=0;written<n;){
                int r=stream.Read(scratch,0,Math.Min(n-written,scratch.Length));
                if(r<=0)throw new EndOfStreamException("玉环外观表截断");
                Buffer.BlockCopy(scratch,0,target,written,r);
                written+=r;
            }
        }
        static void ReadLook(){
            if(ready)return;
            const int n=8+Count*12+Influenced*(4+7*12)+4+Lit*20;
            using(var file=typeof(NativeLook).Assembly.GetManifestResourceStream("Yuhuan.Look17.bin")){
                if(file==null||file.Length!=n||!BitConverter.IsLittleEndian)throw new InvalidDataException("玉环表情版本不符");
                if(new BinaryReader(file).ReadUInt64()!=0x37314B4F4F4C4859UL)throw new InvalidDataException("玉环表情头错误"); // YHLOOK17
                var scratch=new byte[8192];
                ReadBlock(file,scratch,rest);
                ReadBlock(file,scratch,changed);
                ReadBlock(file,scratch,motion);
                if(new BinaryReader(file).ReadInt32()!=Lit)throw new InvalidDataException("胡须垫范围错误");
                ReadBlock(file,scratch,litIds);
                ReadBlock(file,scratch,light);
            }
            for(int i=0;i<rest.Length;i++)if(!(Math.Abs(rest[i])<.08f))throw new InvalidDataException("玉环轮廓超限");
            for(int i=0;i<Influenced;i++)
                if(changed[i]<0||changed[i]>=Count||(i>0&&changed[i]<=changed[i-1])||(i<6&&changed[i]!=i))
                    throw new InvalidDataException("玉环影响范围错误");
            for(int i=0;i<motion.Length;i+=3)
                if(!(motion[i]>0&&motion[i]<=1&&motion[i+1]>0&&motion[i+1]<=1&&Math.Abs(motion[i+2])<.05f))
                    throw new InvalidDataException("玉环表情系数超限");
            for(int i=0;i<Lit;i++){
                int j=litIds[i],k=i*4;
                if(j<0||j>=Count||(i>0&&j<=litIds[i-1])||!(Math.Abs(light[k])<=1f&&Math.Abs(light[k+1])<=1f&&
                   light[k+2]>=0f&&light[k+2]<=1f&&light[k+3]>0f&&light[k+3]<=1.05f))
                   throw new InvalidDataException("胡须垫受光表异常");
            }
            ready=true;
        }
        // 两侧缝合点共享同一修正平移，保留各自的原始开合。横向收窄系数在接缝区恒定。
        static void Corner(int[] ids,Vector3 original,Vector3[] originalValues){
            int anchor=ids[0];
            float x=dv[anchor].x-original.x*.882f,y=dv[anchor].y-original.y,z=dv[anchor].z-original.z;
            for(int k=1;k<ids.Length;k++){
                int j=ids[k];var p=originalValues[k];
                dv[j].x=p.x*.882f+x;dv[j].y=p.y+y;dv[j].z=p.z+z;
            }
        }
        static readonly Vector3[] beforeLeft=new Vector3[8],beforeRight=new Vector3[8];
        static void Reshape(int channel){
            for(int k=0;k<8;k++){beforeLeft[k]=dv[left[k]];beforeRight[k]=dv[right[k]];}
            int q=(channel-1)*Influenced*3;
            var values=dv;
            var gains=motion;
            var indices=changed;
            for(int k=0;k<indices.Length;k++,q+=3){
                int j=indices[k];
                float g=gains[q+1];
                values[j].x*=gains[q];values[j].y=values[j].y*g+gains[q+2];values[j].z*=g;
            }
            // 与基础法线共用同一个线性变换，法线增量不重复加偏移。眨眼完全保留。
            var normals=dn;
            for(int i=0;i<Lit;i++){
                int j=litIds[i];
                float gain=light[i*4+3];
                normals[j].x*=gain;normals[j].y*=gain;normals[j].z*=gain;
            }
            Corner(left,beforeLeft[0],beforeLeft);Corner(right,beforeRight[0],beforeRight);
        }
        static float Bump(float center,float width,float x){
            float t=(x-center)/width,q=Math.Max(0,1-t*t);
            return q*q;
        }
        // 两半脸共享同一块贴图。在副本的眉间内区错开采样，接缝与外圈保持不动。
        static bool InBlaze(Vector3 p){return p.z>=.24f&&p.y>=.61f&&Math.Abs(p.x)<=.13f;}
        internal static Vector2 Blaze(Vector3 p,Vector2 uv){
            if(!InBlaze(p))return uv;
            float gain=(p.x>0?1:-1)*Bump(.931f,.033f,uv.x)*Bump(.821f,.059f,uv.y)*Math.Min(1f,Math.Abs(p.x)/.025f);
            uv.x+=.0057f*gain;uv.y+=.0034f*gain;
            return uv;
        }
        // Plugin 同时只持有一个 NativeLook。只缓存最近的身体，原模型从不写入。
        static readonly string[] Channels={"eye_Close","becurious","happy","anger","tiredout","pain","alarmed","Ah"};
        internal static bool CompleteFace(Transform root){
            // 两批修形只写私有副本。结束后立即释放临时引用，Attach 必须重新查找并核对全套渲染器。
            if(!root||root!=stagedRoot||!stagedBody||!stagedSource||!stagedCopy||
                stagedBody.sharedMesh!=stagedSource){DropStage();throw new InvalidDataException("准备期间原网格或实例变化");}
            try{
                if(PrepareFace(stagedSource,true)==null)return true;
                DropStage();
                return false;
            }catch{DropStage();throw;}
        }
        internal static void CancelPreparation(){DropStage();}
        static Mesh PrepareFace(Mesh source,bool split=false){
            if(cachedSource==source&&cachedFace)return cachedFace;
            if(!source.isReadable)throw new InvalidDataException("原生身体不可读");
            var names=Channels;
            for(int i=0;i<names.Length;i++)
                if(source.GetBlendShapeName(i)!=names[i]||source.GetBlendShapeFrameCount(i)!=1||
                   source.GetBlendShapeFrameWeight(i,0)!=100f)throw new InvalidDataException("原生表情版本不一致");
            // 只暂存私有副本。第一批构建基础表面、眨眼和第一个表情，第二批补齐其余六个。
            if(baseReady && (stagedSource!=source||!stagedCopy))DropStage();
            bool resume=baseReady;
            Mesh copy;
            if(resume){
                copy=stagedCopy;stagedCopy=stagedSource=null;baseReady=false;
            }else{
                var points=pointBuffer;
                var uv=uvBuffer;
                points.Clear();uv.Clear();
                source.GetVertices(points);
                source.GetUVs(0,uv);
                if(uv.Count!=points.Count)throw new InvalidDataException("缺少原生猫毛色坐标");
                if(points.Count!=Count)throw new InvalidDataException("身体点数变化");
                ReadLook();
                if(Math.Abs(points[2974].y-.52031f)>.0001f||Math.Abs(points[3006].y-.57328f)>.0001f)
                    throw new InvalidDataException("原生猫嘴部坐标不匹配");
                int count=0;
                for(int j=0,q=0;j<Count;j++,q+=3){
                    var p=points[j];
                    if(p.y>.409f&&p.y<.672f&&p.z>.246f&&Math.Abs(p.x)<.151f){
                        if(count>=Influenced||changed[count]!=j)throw new InvalidDataException("原生猫嘴部点位顺序变化");
                        count++;
                    }
                    if(InBlaze(p))uv[j]=Blaze(p,uv[j]);
                    p.x+=rest[q];p.y+=rest[q+1];p.z+=rest[q+2];points[j]=p;
                }
                normalBuffer.Clear();
                source.GetNormals(normalBuffer);
                if(normalBuffer.Count!=Count)throw new InvalidDataException("缺少原生法线");
                for(int i=0;i<Lit;i++){
                    int j=litIds[i],k=i*4;
                    var a=normalBuffer[j];
                    float g=light[k+3];
                    a.x=a.x*g+light[k];a.y=a.y*g+light[k+1];a.z=a.z*g+light[k+2];
                    normalBuffer[j]=a;
                }
                if(count!=Influenced)throw new InvalidDataException("原生猫嘴部范围变化");
                if(stagedSource==source&&stagedCopy){
                    copy=stagedCopy;stagedSource=stagedCopy=null;
                }else{DropStage();copy=Duplicate(source);}
                if(!split){stagedRoot=null;stagedBody=null;}
                try{
                    copy.hideFlags=HideFlags.DontSave;
                    copy.ClearBlendShapes();
                    copy.SetVertices(points);
                    copy.SetNormals(normalBuffer);
                    copy.SetUVs(0,uv);
                }catch{Object.Destroy(copy);throw;}
            }
            try{
                if(resume&&copy.blendShapeCount!=2)throw new InvalidDataException("私有表情阶段不完整");
                int limit=split&&!resume?2:names.Length;
                for(int i=resume?2:0;i<limit;i++){
                    Array.Clear(dv,0,dv.Length);Array.Clear(dn,0,dn.Length);Array.Clear(dt,0,dt.Length);
                    source.GetBlendShapeFrameVertices(i,0,dv,dn,dt);
                    if(i!=0)Reshape(i);
                    copy.AddBlendShapeFrame(names[i],100f,dv,dn,dt);
                }
                if(limit==2){
                    if(copy.blendShapeCount!=2)throw new InvalidDataException("首批表情数量异常");
                    stagedSource=source;stagedCopy=copy;baseReady=true;return null;
                }
                if(copy.blendShapeCount!=8||copy.vertexCount!=3772||copy.GetIndexCount(0)!=16050u)
                    throw new InvalidOperationException("独立表情通道不完整");
            }catch{Object.Destroy(copy);throw;}
            if(cachedFace)Object.Destroy(cachedFace);
            cachedSource=source;cachedFace=copy;
            return copy;
        }
        readonly SkinnedMeshRenderer[] renderers=new SkinnedMeshRenderer[3];
        readonly Material[] originals=new Material[3];
        readonly MaterialPropertyBlock[] own=new MaterialPropertyBlock[3];
        static MaterialPropertyBlock probe;
        static MaterialPropertyBlock[] textures;
        static MaterialPropertyBlock Block(Texture2D texture,bool main){
            var block=new MaterialPropertyBlock();
            block.SetTexture("_BaseMap",texture);
            if(main)block.SetTexture("_MainTex",texture);
            return block;
        }
        bool OurBlock(int i){
            renderers[i].GetPropertyBlock(probe);
            return probe.GetTexture("_BaseMap")== (i==0?coat:iris);
        }
        readonly Mesh[] meshes=new Mesh[3];
        Animator animator;
        internal Animator SourceAnimator{get{return animator;}}
        FrameComparison compare;
        bool attached,native;
        float previousTime;
        int previousState;
        internal bool Testing{get{return compare!=null&&compare.Running;}}
        internal bool Rendered{get{return attached&&renderers[0]&&renderers[0].isVisible;}}
        internal bool SourceDestroyed{get{return !Root||!renderers[0]||!renderers[1]||!renderers[2]||!animator;}}
        // 每帧保留网格、共享材质和属性块存在性检查，具体贴图在轮询和切换前核验。
        internal bool Bound{get{return !SourceDestroyed&&BindingOnLiveSource;}}
        // LateUpdate 已在同一主线程内单独处理销毁，避免连续两次跨 Unity 边界检查同五个对象。
        internal bool BindingOnLiveSource{
            get{
                if(!attached||!face)return false;
                for(int i=0;i<3;i++)if(!meshes[i]||renderers[i].sharedMesh!=(i==0&&!native?face:meshes[i])||
                    renderers[i].sharedMaterial!=originals[i]||renderers[i].HasPropertyBlock()==native)return false;
                return true;
            }
        }
        internal bool Intact{
            get{
                if(!Bound)return false;
                if(!native)for(int i=0;i<3;i++)if(!OurBlock(i))return false;
                return true;
            }
        }
        static Texture2D Load(string name)
        {
            using(var stream=typeof(NativeLook).Assembly.GetManifestResourceStream(name)){
                if(stream==null||stream.Length>4194304)throw new InvalidDataException("缺少玉环贴图 "+name);
                byte[] png=new BinaryReader(stream).ReadBytes((int)stream.Length);
                var tex=new Texture2D(2,2,TextureFormat.RGBA32,true,false);
                try{
                    if(!ImageConversion.LoadImage(tex,png,true)||tex.width!=1024||tex.height!=1024)throw new InvalidDataException("贴图格式错误");
                    tex.name=name;tex.hideFlags=HideFlags.DontSave;tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Trilinear;
                    return tex;
                }catch{Object.Destroy(tex);throw;}
            }
        }
        // 只预编译本类的托管方法，不调用入口、不保留指针，不创建任何场景对象。
        static void WarmBinding()
        {
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|
                System.Reflection.BindingFlags.DeclaredOnly;
            foreach(string name in new[]{"DropStage","Duplicate","PrepareLoaded","CompleteFace","Create","Attach","Find","PrepareFace","Switch","Describe","OurBlock",
                    "get_Bound","get_BindingOnLiveSource","get_Intact","get_Rendered","get_SourceDestroyed","Reshape","Corner","Blaze","Bump"}){
                var method=typeof(NativeLook).GetMethod(name,flags);
                if(method!=null)method.MethodHandle.GetFunctionPointer();
            }
        }
        // 首次调用 Unity 网格包装函数会在 Mono 中生成代码。预热只接触这里创建的三点空网格。
        static void WarmMesh(){
            var scratch=new Mesh();
            try{
                scratch.hideFlags=HideFlags.DontSave;
                scratch.vertices=new Vector3[3];
                scratch.uv=new Vector2[3];
                scratch.GetVertices(pointBuffer);scratch.GetUVs(0,uvBuffer);
                if(pointBuffer.Count!=3||uvBuffer.Count!=3)throw new InvalidDataException("顶点工作区预热失败");
                scratch.SetVertices(pointBuffer);scratch.SetUVs(0,uvBuffer);
                var delta=scratch.vertices;
                var normal=new Vector3[3];var tangent=new Vector3[3];
                delta[0].y=.001f;
                scratch.AddBlendShapeFrame("eye_Close",100f,delta,normal,tangent);
                scratch.GetBlendShapeFrameVertices(0,0,delta,normal,tangent);
                if(scratch.uv.Length!=3||scratch.GetBlendShapeName(0)!="eye_Close"||
                   scratch.GetBlendShapeFrameCount(0)!=1||scratch.GetBlendShapeFrameWeight(0,0)!=100f)
                    throw new InvalidDataException("网格预热失败");
                // 在启动时用私有临时对象预热泛型克隆和可读性接口。
                var duplicate=Object.Instantiate(scratch);
                if(!duplicate||duplicate==scratch)throw new InvalidOperationException("临时副本无效");
                try{
                    duplicate.hideFlags=HideFlags.DontSave;
                    if(!duplicate.isReadable||duplicate.blendShapeCount!=1)throw new InvalidDataException("预热副本格式错误");
                }finally{Object.Destroy(duplicate);}
                scratch.ClearBlendShapes();
            }finally{Object.Destroy(scratch);}
        }
        internal static void Preload(bool textureOnly=false)
        {
            try{WarmBinding();}catch(NotSupportedException){}catch(NotImplementedException){}
            if(!textureOnly){ReadLook();WarmMesh();}
            try{coat=Load("Yuhuan.Coat.png");iris=Load("Yuhuan.Iris.png");
                probe=new MaterialPropertyBlock();
                textures=new[]{Block(coat,false),Block(coat,true),Block(iris,false),Block(iris,true)};
            }
            catch{ClearCache();throw;}
        }
        internal static void ClearCache()
        {
            DropStage();probe=null;textures=null;
            if(cachedFace)Object.Destroy(cachedFace);cachedSource=cachedFace=null;
            Array.Clear(dv,0,dv.Length);Array.Clear(dn,0,dn.Length);Array.Clear(dt,0,dt.Length);
            if(coat)Object.Destroy(coat);if(iris)Object.Destroy(iris);coat=iris=null;
        }
        // Unity 每次读取 name 都会构造托管字符串。主线程一次遍历定位身体和双眼。
        // 只复用列表容量，不跨帧保留视图对象，切换互动副本时仍重新核验。
        static readonly System.Collections.Generic.List<SkinnedMeshRenderer> parts=new System.Collections.Generic.List<SkinnedMeshRenderer>(8);
        static readonly System.Collections.Generic.List<Material> slots=new System.Collections.Generic.List<Material>(2);
        internal static SkinnedMeshRenderer Body(Transform root){return Find(root,null);}
        static SkinnedMeshRenderer Find(Transform root,SkinnedMeshRenderer[] output)
        {
            SkinnedMeshRenderer body=null;
            try{
                root.GetComponentsInChildren<SkinnedMeshRenderer>(true,parts);
                foreach(var item in parts){
                    if(!item)continue;
                    string name=item.name;
                    if(name=="Animal_Yellowcat_0_Msh_0"){
                        if(body)throw new InvalidDataException("存在重复渲染器 "+name);
                        body=item;
                    }else if(output!=null){
                        int eye=name=="Animal_Yellowcat_0_LeftEye_Msh_0"?1:name=="Animal_Yellowcat_0_RightEye_Msh_0"?2:0;
                        if(eye==0)continue;
                        if(output[eye])throw new InvalidDataException("存在重复渲染器 "+name);
                        output[eye]=item;
                    }
                }
                if(!body||!body.sharedMesh||!body.sharedMaterial)throw new InvalidDataException("原生猫身体未就绪");
                if(output!=null)output[0]=body;
                return body;
            }finally{parts.Clear();}
        }
        static bool SingleMaterial(SkinnedMeshRenderer renderer,Material expected){
            try{renderer.GetSharedMaterials(slots);return slots.Count==1&&slots[0]==expected;}
            finally{slots.Clear();}
        }
        internal static NativeLook Create(Transform root,bool world,Action<string> report,bool textureOnly=false,bool nearComparison=false)
        {
            var look=new NativeLook();
            try{look.Attach(root,world,report,textureOnly,nearComparison);return look;}catch{look.Dispose();throw;}
        }
        void Attach(Transform root,bool world,Action<string> report,bool textureOnly,bool nearComparison)
        {
            if(!root||!coat||!iris)throw new InvalidOperationException("实例或贴图未就绪");
            Root=root;
            Find(root,renderers);
            animator=renderers[0].GetComponentInParent<Animator>();
            if(!animator)animator=root.GetComponentInChildren<Animator>(true);
            if(!animator)throw new InvalidDataException("缺少原生动画组件");
            for(int i=0;i<3;i++){
                var r=renderers[i];
                if(!r)throw new InvalidDataException("原生猫渲染器未就绪");
                var m=meshes[i]=r.sharedMesh;
                var src=originals[i]=r.sharedMaterial;
                if(!m||!src||m.vertexCount!=(i==0?3772:130)||m.blendShapeCount!=(i==0?8:0)||m.subMeshCount!=1||
                   m.GetIndexCount(0)!=(i==0?16050u:672u)||!SingleMaterial(r,src)||!src.HasProperty("_BaseMap"))
                    throw new InvalidDataException("原生网格或材质与已核验版本不符 "+r.name);
                // NearCameraFader 持有原始材质。只覆盖空闲渲染器的贴图，保留原生透明度更新。
                if(r.HasPropertyBlock())throw new InvalidDataException("已有实例贴图覆盖，保留原状 "+r.name);
                own[i]=textures[(i==0?0:2)+(src.HasProperty("_MainTex")?1:0)];
            }
            CacheHit=(cachedFace&&cachedSource==meshes[0])||(stagedCopy&&stagedSource==meshes[0]);
            face=textureOnly?meshes[0]:PrepareFace(meshes[0]);
            IsWorld=world;
            if(world&&nearComparison)compare=new FrameComparison(animator,report);
            attached=true;
            Switch(false);
            if(!Intact)throw new InvalidOperationException("专属材质绑定失败");
        }
        void Switch(bool toNative)
        {
            if(face!=meshes[0])renderers[0].sharedMesh=toNative?meshes[0]:face;
            for(int i=0;i<3;i++){
                if(toNative?!OurBlock(i):renderers[i].HasPropertyBlock())throw new InvalidOperationException("实例贴图归属已变化");
                renderers[i].SetPropertyBlock(toNative?null:own[i]);
            }
            native=toNative;
        }
        // 普通帧不读取骨骼或更新材质，仅诊断期间读取动画状态。
        internal void Tick(double priorMs=0)
        {
            if(compare==null)return;
            if(!compare.Running){compare.Step(false,false,false,false,0,0);if(!compare.Running)return;}
            else{
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                var state=animator.GetCurrentAnimatorStateInfo(0);
                bool changed=state.fullPathHash!=previousState||state.normalizedTime!=previousTime;
                previousState=state.fullPathHash;previousTime=state.normalizedTime;
                double animatorMs=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                compare.Step(Rendered,true,!changed,changed,0,priorMs+animatorMs);
            }
            if(compare.Native!=native){
                if(!Intact)throw new InvalidOperationException("切换前属性块不匹配");
                Switch(compare.Native);
            }
        }
        internal string Describe()
        {return "native-paced-v26; staticFace="+(!native&&face!=meshes[0])+"; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference="+native+"; visible="+Rendered;}
        public void Dispose()
        {
            if(attached&&renderers[0]&&face&&face!=meshes[0]&&renderers[0].sharedMesh==face&&meshes[0])renderers[0].sharedMesh=meshes[0];
            for(int i=0;i<3;i++){
                if(attached&&renderers[i]&&probe!=null&&OurBlock(i))renderers[i].SetPropertyBlock(null);
            }
            attached=false;

        }
    }
}
