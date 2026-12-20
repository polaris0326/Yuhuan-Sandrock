// 使用极小的渲染器替身编译真实 NativeLook.cs，测试实例隔离、失败回滚及静态帧开销。
// 不调用游戏或真实 Unity。这个替身不模拟 GPU 和引擎内部资源管理。
using System;
using System.IO;
using UnityEngine;
using SandrockCat.Appearance;
namespace UnityEngine {
    public enum TextureFormat{RGBA32}
    public enum TextureWrapMode{Clamp}
    public enum HideFlags{DontSave}
    public enum FilterMode{Trilinear}
    public struct Vector2{public float x,y;}
    public struct Vector3{public float x,y,z;}
    public class Object{
        public string name;public HideFlags hideFlags;
        public bool destroyed;
        public static implicit operator bool(Object x){return x!=null&&!x.destroyed;}
        public static void Destroy(Object x){if(x.destroyed)throw new Exception("重复释放");x.destroyed=true;}
        public static Mesh Instantiate(Mesh m){return m.Copy();}
    }
    public class Texture2D:Object {
        public int width,height;public TextureWrapMode wrapMode;public FilterMode filterMode;
        public Texture2D(int w,int h,TextureFormat f,bool mip,bool linear){width=w;height=h;}
    }
    public static class ImageConversion{
        public static bool LoadImage(Texture2D tex,byte[] bytes,bool discard){
            if(bytes.Length<24||bytes[0]!=137||bytes[1]!=80||!discard)return false;
            tex.width=bytes[18]*256+bytes[19];tex.height=bytes[22]*256+bytes[23];return true;
        }
    }
    public class MaterialPropertyBlock {
        public Texture2D image;
        public void SetTexture(string key,Texture2D tex){image=tex;}
        public Texture2D GetTexture(string key){return image;}
    }
    public class Material:Object {
        public Texture2D image;public bool compatible=true;
        public static int clones;
        public Material(){}
        public Material(Material src){image=src.image;clones++;}
        public bool HasProperty(string property){return compatible;}
        public void SetTexture(string property,Texture2D tex){image=tex;}
    }
    public class Mesh:Object{
        public bool isReadable=true;
        public static int copies,writes;
        public string[] names={"eye_Close","becurious","happy","anger","tiredout","pain","alarmed","Ah"};
        public Vector3[] points=new Vector3[3772];
        public Vector3[] ns;
        public Vector3[][] nsDeltas;
        public static int normalWrites;
        public static bool recordLight;
        public void GetNormals(System.Collections.Generic.List<Vector3> values){
            values.Clear();
            if(ns!=null)values.AddRange(ns);
            else for(int j=0;j<3772;j++)values.Add(new Vector3{z=1f});
        }
        public void SetNormals(System.Collections.Generic.List<Vector3> values){
            ns=values.ToArray();normalWrites++;
        }
        public Vector2[] coords=new Vector2[3772];
        public static int uvWrites,bufferReads;
        // 本机 Unity GetListForChannel 直接填充已有容量。.NET Framework 的 AddRange 会额外申请中间数组。
        public void GetVertices(System.Collections.Generic.List<Vector3> list){list.Clear();for(int i=0;i<points.Length;i++)list.Add(points[i]);bufferReads++;}
        public void GetUVs(int c,System.Collections.Generic.List<Vector2> list){
            if(c!=0)throw new Exception();list.Clear();if(coords!=null)for(int i=0;i<coords.Length;i++)list.Add(coords[i]);bufferReads++;
        }
        public void SetVertices(System.Collections.Generic.List<Vector3> list){list.CopyTo(points);writes++;}
        public void SetUVs(int c,System.Collections.Generic.List<Vector2> list){if(c!=0)throw new Exception();list.CopyTo(coords);uvWrites++;}
        public Vector2[] uv{get{return coords==null?null:(Vector2[])coords.Clone();}set{coords=value;uvWrites++;}}
        public Vector3[][] deltas=new Vector3[8][];
        static int[] Region(){
            var ids=new int[1372];
            using(var f=typeof(Mesh).Assembly.GetManifestResourceStream("Yuhuan.Look17.bin")){
                f.Position=8+3772*12;
                var reader=new BinaryReader(f);
                for(int i=0;i<ids.Length;i++)ids[i]=reader.ReadInt32();
            }
            return ids;
        }
        static readonly int[] region=Region();
        public Mesh(){
            foreach(int i in region)points[i]=new Vector3{x=.04472f,y=.52031f,z=.371f};
            points[3006]=new Vector3{x=0,y=.57328f,z=.39547f};
        }
        public Mesh Copy(){copies++;return new Mesh{vertexCount=vertexCount,indices=indices,blendShapeCount=blendShapeCount};}
        public Vector3[] vertices{get{return (Vector3[])points.Clone();}set{points=value;writes++;}}
        public string GetBlendShapeName(int i){return names[i];}
        public int GetBlendShapeFrameCount(int i){return 1;}
        public float GetBlendShapeFrameWeight(int i,int f){return 100;}
        public void GetBlendShapeFrameVertices(int i,int f,Vector3[] v,Vector3[] n,Vector3[] t){
            if(deltas[i]!=null)Array.Copy(deltas[i],v,v.Length);
            if(nsDeltas!=null)Array.Copy(nsDeltas[i],n,n.Length);
        }
        public void ClearBlendShapes(){blendShapeCount=0;}
        public void AddBlendShapeFrame(string name,float weight,Vector3[] v,Vector3[] n,Vector3[] t){
            if(weight!=100||names[blendShapeCount]!=name)throw new Exception("通道顺序错误");
            if(recordLight){
                if(nsDeltas==null)nsDeltas=new Vector3[8][];
                nsDeltas[blendShapeCount]=(Vector3[])n.Clone();
            }
            deltas[blendShapeCount++]=(Vector3[])v.Clone();
        }
        public int vertexCount,blendShapeCount,subMeshCount=1;
        public uint indices;public uint GetIndexCount(int n){return indices;}
    }
    public class Transform:Object {
        public int scans;
        public SkinnedMeshRenderer[] parts;public Animator anim=new Animator();
        public void GetComponentsInChildren<T>(bool inactive,System.Collections.Generic.List<T> rows){
            if(!inactive||rows.Count!=0)throw new Exception("渲染器缓存未清理");
            scans++;
            rows.AddRange(parts as T[]);
        }
        public T GetComponentInChildren<T>(bool inactive) where T:class{return anim as T;}
    }
    public class Animator:Object {
        public static int reads;
        public int fullPathHash=42;public float normalizedTime=.7f;
        public Animator GetCurrentAnimatorStateInfo(int layer){reads++;return this;}
    }
    public class SkinnedMeshRenderer:Object{
        public Texture2D image;
        public bool HasPropertyBlock(){return image!=null;}
        public void SetPropertyBlock(MaterialPropertyBlock b){
            if(failOnce){failOnce=false;throw new IOException();}
            writes++;image=b==null?null:b.image;
        }
        public static int probes; public void GetPropertyBlock(MaterialPropertyBlock b){probes++;b.image=image;}
        public Mesh sharedMesh;public static int writes;public bool isVisible=true,failOnce;Material mat;
        public Material sharedMaterial{get{return mat;}set{if(failOnce){failOnce=false;throw new IOException();}writes++;mat=value;}}
        public bool extra;
        public void GetSharedMaterials(System.Collections.Generic.List<Material> rows){
            if(rows.Count!=0)throw new Exception("材质缓存未清理");
            rows.Add(mat);if(extra)rows.Add(mat);
        }
        public T GetComponentInParent<T>() where T:class{return null;}
    }
}
namespace SandrockCat.Appearance{
    internal class FrameComparison {
        internal static bool begin,showOriginal;
        internal bool Native{get{return showOriginal;}}
        internal bool Running{get{return begin;}}
        internal static int instances,polls;
        internal FrameComparison(Animator a,Action<string> log){instances++;}
        internal void Step(bool visible,bool engine,bool idle,bool newFrame,int delay,double ms){polls++;}
    }
}
class NativeLookTests {
    static int checks;
    static void Check(bool condition){checks++;if(!condition)throw new Exception("原生外观策略断言失败 "+checks);}
    static Material original=new Material(),eyes=new Material();
    static Transform Fixture(){
        var obj=new Transform();obj.parts=new SkinnedMeshRenderer[3];
        for(int i=0;i<3;i++)obj.parts[i]=new SkinnedMeshRenderer{
            name="Animal_Yellowcat_0_"+(i==0?"":i==1?"LeftEye_":"RightEye_")+"Msh_0",
            sharedMesh=new Mesh{vertexCount=i==0?3772:130,indices=i==0?16050u:672u,blendShapeCount=i==0?8:0},
            sharedMaterial=i==0?original:eyes};
        return obj;
    }
    static bool Unchanged(Transform obj){return obj.parts[0].sharedMaterial==original&&obj.parts[1].sharedMaterial==eyes&&obj.parts[2].sharedMaterial==eyes;}
    static void Reject(Action<Transform> mutate){
        var obj=Fixture();mutate(obj);bool blocked=false;var src=obj.parts[0].sharedMesh;
        try{using(var look=NativeLook.Create(obj,true,null)){}}
        catch(IOException){blocked=true;}catch(InvalidDataException){blocked=true;}
        Check(blocked);Check(Unchanged(obj));Check(obj.parts[0].sharedMesh==src);
    }
    static void Main(){
        NativeLook.Preload();
        Check(Mesh.writes==2&&Mesh.uvWrites==2&&Mesh.copies==1&&Mesh.bufferReads==2);
        Mesh.copies=0; // 不计入单独断言的预热临时对象。
        int initialWrites=Mesh.writes,initialUv=Mesh.uvWrites;
        var pet=Fixture();var other=Fixture();var mesh=pet.parts[0].sharedMesh;
        other.parts[0].sharedMesh=mesh;
        Check(NativeLook.PrepareLoaded(pet));
        Check(Mesh.writes==initialWrites&&Mesh.uvWrites==initialUv);
        Check(!NativeLook.PrepareLoaded(pet)&&Mesh.copies==1);
        int preparedScans=pet.scans;
        Check(pet.parts[0].sharedMesh==mesh&&!pet.parts[0].HasPropertyBlock()&&Unchanged(other));
        Check(NativeLook.CompleteFace(pet));
        Check(pet.parts[0].sharedMesh==mesh&&mesh.blendShapeCount==8&&!pet.parts[0].HasPropertyBlock());
        Check(!NativeLook.CompleteFace(pet));
        Check(pet.scans==preparedScans);
        using(var quiet=NativeLook.Create(pet,true,null)){
            Check(pet.scans==preparedScans+1);
            int writeStart=SkinnedMeshRenderer.writes;
            for(int frame=0;frame<100000;frame++){
                if(!quiet.Bound)throw new Exception("普通绑定失效");
                quiet.Tick();
            }
            Check(SkinnedMeshRenderer.writes==writeStart&&Material.clones==0);
            Check(FrameComparison.instances==0&&FrameComparison.polls==0&&Animator.reads==0);
            Check(quiet.SourceAnimator&&quiet.Intact&&quiet.CacheHit);
        }
        var applied=NativeLook.Create(pet,true,null,false,true);
        Check(FrameComparison.instances==1);
        Check(Mesh.bufferReads==4);
        Check(applied.CacheHit&&applied.IsWorld&&!applied.IsNative);
        applied.SceneMode(true);applied.Tick();
        Check(applied.Intact&&applied.IsNative&&pet.parts[0].sharedMesh==mesh);
        applied.SceneMode(false);
        Check(!applied.IsNative&&applied.Intact);
        var copy=pet.parts[0].sharedMesh;
        Check(copy!=mesh&&other.parts[0].sharedMesh==mesh&&mesh.blendShapeCount==8);
        Check(Math.Abs(copy.points[2974].y-mesh.points[2974].y-.0378138f)<.00001f&&mesh.points[2974].y==.52031f);
        Check(copy.ns!=null&&copy.ns.Length==3772&&mesh.ns==null);
        var center=new Vector2{x=.931f,y=.821f};
        var left=NativeLook.Blaze(new Vector3{x=-.04f,y=.75f,z=.32f},center);
        var right=NativeLook.Blaze(new Vector3{x=.04f,y=.75f,z=.32f},center);
        Check(left.x<center.x&&right.x>center.x&&Math.Abs(left.x+right.x-2*center.x)<1e-6);
        Check(NativeLook.Blaze(new Vector3{x=0,y=.75f,z=.32f},center).x==center.x);
        Check(NativeLook.Blaze(new Vector3{x=.04f,y=.1f,z=.32f},center).x==center.x);
        for(int i=1;i<8;i++)Check(Math.Abs(copy.deltas[i][2974].y)<.05f&&copy.deltas[i][2974].y<0);
        Check(copy.deltas[2][2974].y!=copy.deltas[3][2974].y);
        Check(Math.Abs(copy.points[3006].y-mesh.points[3006].y-.005945f)<.00001f);
        Check(copy.deltas[0][2974].y==0f);
        Check(applied.Intact&&applied.Rendered);Check(Unchanged(other));Check(!original.image&&!eyes.image);
        Check(pet.parts[0].image.name=="Yuhuan.Coat.png");
        Check(pet.parts[1].image.name=="Yuhuan.Iris.png");
        Check(pet.parts[2].sharedMaterial==pet.parts[1].sharedMaterial);
        int before=SkinnedMeshRenderer.writes,clones=Material.clones;
        int probes=SkinnedMeshRenderer.probes;
        for(int i=0;i<100000;i++){if(!applied.Bound)throw new Exception("意外丢失绑定");applied.Tick();}
        Check(SkinnedMeshRenderer.probes==probes);
        var iris=pet.parts[1].image;
        pet.parts[1].image=null;Check(!applied.Bound);
        pet.parts[1].image=pet.parts[0].image;Check(applied.Bound&&!applied.Intact);
        pet.parts[1].image=iris;Check(applied.Intact);
        Check(SkinnedMeshRenderer.writes==before&&clones==Material.clones&&Animator.reads==0);
        Check(Mesh.uvWrites==initialUv+1);
        Check(pet.parts[0].sharedMesh==copy&&Mesh.copies==1&&Mesh.writes==initialWrites+1);
        FrameComparison.begin=true;FrameComparison.showOriginal=true;applied.Tick();
        Check(Unchanged(pet)&&!pet.parts[0].HasPropertyBlock()&&applied.Intact&&pet.parts[0].sharedMesh==mesh);
        FrameComparison.showOriginal=false;applied.Tick();Check(Unchanged(pet)&&pet.parts[0].HasPropertyBlock()&&applied.Intact);
        FrameComparison.begin=false;var own=pet.parts[0].sharedMaterial;
        applied.Dispose();applied.Dispose();Check(Unchanged(pet)&&Unchanged(other)&&!own.destroyed&&!pet.parts[0].HasPropertyBlock()&&Material.clones==0);
        Check(pet.parts[0].sharedMesh==mesh);
        var externalMesh=new Mesh();
        var foreign=new Material();using(var second=NativeLook.Create(pet,false,null)){
            Check(pet.parts[0].sharedMesh==copy&&Mesh.copies==1&&Mesh.writes==initialWrites+1);
            try{second.SceneMode(true);throw new Exception("互动实例不能作为场景采样");}catch(InvalidOperationException){}
            pet.parts[0].sharedMesh=externalMesh;Check(!second.Intact);
            pet.parts[0].sharedMaterial=foreign;Check(!second.Intact);
        }
        Check(pet.parts[0].sharedMaterial==foreign&&!foreign.destroyed);Check(pet.parts[1].sharedMaterial==eyes);
        Check(pet.parts[0].sharedMesh==externalMesh&&!externalMesh.destroyed);
        var bad=Fixture();bad.parts[0].sharedMesh.vertexCount=1;
        try{NativeLook.PrepareLoaded(bad);throw new Exception("加载期应拒绝其他网格");}catch(InvalidDataException){}
        Check(!copy.destroyed&&Unchanged(bad)&&!bad.parts[0].HasPropertyBlock());
        var discarded=Fixture();
        Check(NativeLook.PrepareLoaded(discarded));
        var replacement=Fixture();
        replacement.parts[0].sharedMesh=discarded.parts[0].sharedMesh;
        try{NativeLook.CompleteFace(replacement);throw new Exception("不能在另一实例继续修形");}catch(InvalidDataException){}
        Check(Unchanged(discarded)&&Unchanged(replacement));
        Check(NativeLook.PrepareLoaded(discarded));
        var missed=Fixture();
        using(var cold=NativeLook.Create(missed,true,null)){Check(!cold.CacheHit&&cold.Intact);}
        Check(copy.destroyed&&!mesh.destroyed);
        Reject(t=>t.parts[0].sharedMesh.isReadable=false);
        Reject(t=>t.parts[0].sharedMesh.names[3]="foreign");
        Reject(t=>t.parts[0].sharedMesh.points[2974]=new Vector3());
        Reject(t=>{
            var p=t.parts[0].sharedMesh.points;
            int outside=Array.FindIndex(p,a=>a.y==0);
            p[outside]=p[1];p[1]=new Vector3();
        });
        Reject(t=>t.parts[0].sharedMesh.ns=new Vector3[3771]);
        Reject(t=>t.parts[0].sharedMesh.coords=null);
        Reject(t=>t.parts[0].sharedMesh.vertexCount++);
        Reject(t=>t.parts[1].sharedMesh.indices++);
        Reject(t=>t.parts[0].sharedMesh.blendShapeCount=0);
        Reject(t=>t.parts[2].sharedMesh.subMeshCount=2);
        Reject(t=>t.parts[1].name="unrelated");
        Reject(t=>t.parts[2].failOnce=true);
        var occupied=Fixture();
        var tex=new Texture2D(4,4,TextureFormat.RGBA32,false,false);
        occupied.parts[1].image=tex;
        try{NativeLook.Create(occupied,true,null);throw new Exception("未拒绝已有覆盖");}catch(InvalidDataException){}
        Check(occupied.parts[1].image==tex&&!occupied.parts[0].HasPropertyBlock());
        var stolen=Fixture();
        using(var active=NativeLook.Create(stolen,true,null)){
            stolen.parts[2].image=tex;
            Check(!active.Intact);
        }
        Check(stolen.parts[2].image==tex&&!stolen.parts[1].HasPropertyBlock());
        Reject(t=>t.anim=null);
        Reject(t=>t.parts[2].name=t.parts[1].name);
        Reject(t=>t.parts[1].name="Other");
        Reject(t=>t.parts[2].extra=true);
        Reject(t=>t.parts[2].sharedMesh=null);
        Reject(t=>t.parts[1].name=t.parts[0].name);
        eyes.compatible=false;Reject(t=>{});eyes.compatible=true;
        var reference=Fixture();
        var initial=reference.parts[0].sharedMesh;
        using(var test=NativeLook.Create(reference,true,null,true,false)){
            Check(reference.parts[0].sharedMesh==initial&&test.Intact&&!test.Testing);
            Check(test.Describe().Contains("staticFace=False")&&NativeLook.Body(reference)==reference.parts[0]);
        }
        Check(reference.parts[0].sharedMesh==initial&&!reference.parts[0].HasPropertyBlock()&&!initial.destroyed);
        var panel=Fixture();using(var view=NativeLook.Create(panel,false,null)){
            var old=panel.parts[0].sharedMaterial;
            panel.parts[2].destroyed=true;Check(view.SourceDestroyed);Check(!view.Intact);
            Check(old==original);
        }
        Check(panel.parts[0].sharedMaterial==original&&panel.parts[1].sharedMaterial==eyes);
        Check(!original.destroyed&&!eyes.destroyed);
        NativeLook.ClearCache();
        Check(copy.destroyed&&!mesh.destroyed);
        Console.WriteLine("PASS: "+checks+" 个材质与实例断言，100000 次普通更新无重复绑定、材质克隆或动画状态读取。仅模拟。");
    }
}
