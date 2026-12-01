using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace KIViewer
{
    // GLB 2.0 with embedded PNGs. Native shader/UV/geometry changes are baked
    // into a standard node-scale STEP clip, avoiding proprietary video or
    // material-animation extensions in the exported file.
    internal sealed class StageGlb
    {
        sealed class Variant { public int Node; public string Key; }
        readonly MemoryStream binary=new MemoryStream();
        readonly List<object> views=new List<object>(),accessors=new List<object>(),meshes=new List<object>(),nodes=new List<object>(),
            materials=new List<object>(),images=new List<object>(),textures=new List<object>(),samplers=new List<object>();
        readonly Dictionary<string,int> imageIds=new Dictionary<string,int>(),materialIds=new Dictionary<string,int>(),
            meshIds=new Dictionary<string,int>(),accessorIds=new Dictionary<string,int>(),samplerIds=new Dictionary<string,int>();
        readonly Dictionary<string,Variant> variants=new Dictionary<string,Variant>();
        readonly List<HashSet<int>> activeFrames=new List<HashSet<int>>();
        readonly List<float> times=new List<float>();
        readonly List<int> worldNodes=new List<int>(),overlayNodes=new List<int>();
        readonly string name;
        SceneFrame first;
        public int TriangleCount;
        public int TextureCount {get{return images.Count;}}
        public int NodeCount {get{return variants.Count;}}

        internal static Dictionary<string,object> Obj(params object[] pairs) {
            var result=new Dictionary<string,object>();for(int i=0;i<pairs.Length;i+=2) result.Add((string)pairs[i],pairs[i+1]);return result;
        }
        public StageGlb(string name) {this.name=name;}

        public void AddFrame(SceneFrame frame,float time) {
            if(first==null) {first=frame;TriangleCount=frame.Triangles;}
            var active=new HashSet<int>();
            foreach(var part in frame.Parts) {
                if(part.VertexCount==0) continue;
                int material=Material(part.Material);
                byte[] pos=Floats(part.Positions),uv=Floats(part.Uv),color=Floats(part.Colors);
                string digest;
                using(var key=new MemoryStream()) {
                    key.Write(pos,0,pos.Length);key.Write(uv,0,uv.Length);key.Write(color,0,color.Length);
                    digest=material+":"+SceneMath.Hash(key.ToArray());
                }
                int mesh;
                if(!meshIds.TryGetValue(digest,out mesh)) {
                    int position=FloatAccessor(pos,part.VertexCount,3,true,34962);
                    int texcoord=FloatAccessor(uv,part.VertexCount,2,false,34962);
                    int colors=FloatAccessor(color,part.VertexCount,4,false,34962);
                    int normal=FloatAccessor(Floats(Normals(part.Positions)),part.VertexCount,3,false,34962);
                    mesh=meshes.Count;meshIds.Add(digest,mesh);
                    meshes.Add(Obj("name",part.Name,"primitives",new[]{Obj("attributes",Obj("POSITION",position,"NORMAL",normal,"TEXCOORD_0",texcoord,"COLOR_0",colors),
                        "material",material,"mode",4)}));
                }
                string id=part.Key+":"+digest;Variant variant;
                if(!variants.TryGetValue(id,out variant)) {
                    int node=nodes.Count;variant=new Variant {Node=node,Key=id};variants.Add(id,variant);
                    nodes.Add(Obj("name",part.Name+" "+variants.Count,"mesh",mesh,"scale",new[]{0f,0f,0f},
                        "extras",Obj("source","Original N64 F3D display list","cameraSpace",part.Overlay)));
                    (part.Overlay?overlayNodes:worldNodes).Add(node);
                }
                active.Add(variant.Node);
            }
            activeFrames.Add(active);times.Add(time);
            if(binary.Length>512L*1024*1024) throw new IOException("The GLB exceeds 512 MB. Export a shorter animation.");
        }

        public void Write(string path,Action<int,string> progress) {
            if(first==null||variants.Count==0) throw new IOException("The stage did not emit any exportable geometry.");
            var channels=new List<object>();var animationSamplers=new List<object>();
            foreach(var variant in variants.Values) {
                var node=(Dictionary<string,object>)nodes[variant.Node];
                bool initial=activeFrames[0].Contains(variant.Node);
                node["scale"]=initial?new[]{1f,1f,1f}:new[]{0f,0f,0f};
                var keyTimes=new List<float>();var scales=new List<float>();bool previous=!initial;
                for(int i=0;i<times.Count;i++) {
                    bool present=activeFrames[i].Contains(variant.Node);
                    if(present!=previous||i==times.Count-1) {
                        keyTimes.Add(times[i]);float s=present?1f:0f;scales.Add(s);scales.Add(s);scales.Add(s);previous=present;
                    }
                }
                if(keyTimes.Count==2&&scales[0]==scales[3]) continue;
                int input=FloatAccessor(Floats(keyTimes),keyTimes.Count,1,true,0);
                int output=FloatAccessor(Floats(scales),keyTimes.Count,3,false,0);
                int sampler=animationSamplers.Count;animationSamplers.Add(Obj("input",input,"output",output,"interpolation","STEP"));
                channels.Add(Obj("sampler",sampler,"target",Obj("node",variant.Node,"path","scale")));
            }
            int camera=nodes.Count;
            double[] cameraMatrix=(double[])first.Camera.Clone();cameraMatrix[12]*=.01;cameraMatrix[13]*=.01;cameraMatrix[14]*=.01;
            var cameraNode=Obj("name","Original stage camera","camera",0,"matrix",cameraMatrix);
            if(overlayNodes.Count>0) cameraNode.Add("children",overlayNodes.ToArray());
            nodes.Add(cameraNode);
            var sceneNodes=new List<int>(worldNodes);sceneNodes.Add(camera);
            double yfov=2*Math.Atan(1/Math.Abs(first.Projection[5]));
            if(Double.IsNaN(yfov)||yfov<=0||yfov>=Math.PI) yfov=Math.PI/4;
            var document=Obj("asset",Obj("version","2.0","generator","KI Viewer "+Program.ReleaseVersion,
                "extras",Obj("stage",name,"lighting","Original baked vertex shading","animation","Sampled original game animation; STEP mesh/material variants",
                    "durationSeconds",times.Last(),"units","metres (0.01 per game unit)","screenSpaceEffects","Camera-aligned layers retain their original 2D behavior")),
                "scene",0,"scenes",new[]{Obj("name",name,"nodes",sceneNodes.ToArray())},"nodes",nodes,"meshes",meshes,
                "materials",materials,"accessors",accessors,"bufferViews",views,"buffers",new[]{Obj("byteLength",(int)binary.Length)},
                "cameras",new[]{Obj("type","perspective","perspective",Obj("yfov",yfov,"aspectRatio",4.0/3,"znear",.02))},
                "extensionsUsed",new[]{"KHR_materials_unlit"});
            if(images.Count>0) {document.Add("images",images);document.Add("textures",textures);document.Add("samplers",samplers);}
            if(channels.Count>0) document.Add("animations",new[]{Obj("name","Stage animation","samplers",animationSamplers,"channels",channels,
                "extras",Obj("baked",true,"loop",false))});
            if(first.Lights.Count>0) AddLights(document,sceneNodes);
            if(progress!=null) progress(95,"Writing embedded textures and animation");
            byte[] json=Encoding.UTF8.GetBytes(new JavaScriptSerializer {MaxJsonLength=256*1024*1024}.Serialize(document));
            int jsonSize=(json.Length+3)&~3,binSize=((int)binary.Length+3)&~3;
            using(var file=new BinaryWriter(File.Create(path))) {
                file.Write(0x46546C67);file.Write(2);file.Write(12+8+jsonSize+8+binSize);
                file.Write(jsonSize);file.Write(0x4E4F534A);file.Write(json);for(int i=json.Length;i<jsonSize;i++) file.Write((byte)32);
                file.Write(binSize);file.Write(0x004E4942);binary.Position=0;binary.CopyTo(file.BaseStream);
                for(int i=(int)binary.Length;i<binSize;i++) file.Write((byte)0);
            }
        }
        void AddLights(Dictionary<string,object> doc,List<int> sceneNodes) {
            var lights=new List<object>();
            foreach(var light in first.Lights) {
                int index=lights.Count;lights.Add(Obj("type","directional","color",light.Color,"intensity",1,
                    "extras",Obj("source","Original N64 directional light; relative intensity")));
                double x=-light.Direction[0],y=-light.Direction[1],z=-light.Direction[2],length=Math.Sqrt(x*x+y*y+z*z);
                if(length<1e-6) {x=0;y=-1;z=0;length=1;}x/=length;y/=length;z/=length;
                double[] q;
                if(z>.999999) q=new double[]{0,1,0,0};
                else {double s=Math.Sqrt((1-z)*2);q=new[]{y/s,-x/s,0,s/2};}
                int node=nodes.Count;nodes.Add(Obj("name","Original directional light "+(index+1),"rotation",q,
                    "extensions",Obj("KHR_lights_punctual",Obj("light",index))));sceneNodes.Add(node);
            }
            doc["scenes"]=new[]{Obj("name",name,"nodes",sceneNodes.ToArray())};
            doc["extensionsUsed"]=new[]{"KHR_materials_unlit","KHR_lights_punctual"};
            doc["extensions"]=Obj("KHR_lights_punctual",Obj("lights",lights));
        }
        int Material(SceneMaterial material) {
            int id;if(materialIds.TryGetValue(material.Key,out id)) return id;
            var pbr=Obj("baseColorFactor",material.Factor,"metallicFactor",0,"roughnessFactor",1);
            if(material.Image!=null) {
                int image;
                if(!imageIds.TryGetValue(material.Image.Key,out image)) {
                    image=images.Count;imageIds.Add(material.Image.Key,image);
                    if(material.Image.Encoded==null) material.Image.Encoded=SceneMath.Png(material.Image.Rgba,material.Image.Width,material.Image.Height);
                    images.Add(Obj("name","Original stage texture "+image,"mimeType","image/png","bufferView",Bytes(material.Image.Encoded,0)));
                }
                string key=material.WrapS+":"+material.WrapT+":"+material.Filter;int sampler;
                if(!samplerIds.TryGetValue(key,out sampler)) {sampler=samplers.Count;samplerIds.Add(key,sampler);
                    samplers.Add(Obj("magFilter",material.Filter,"minFilter",material.Filter,"wrapS",material.WrapS,"wrapT",material.WrapT));}
                int texture=textures.Count;textures.Add(Obj("sampler",sampler,"source",image));pbr.Add("baseColorTexture",Obj("index",texture));
            }
            id=materials.Count;materialIds.Add(material.Key,id);
            var definition=Obj("name","Original stage material "+id,"pbrMetallicRoughness",pbr,"doubleSided",true,
                "alphaMode",material.Blend?"BLEND":"MASK",
                "extensions",Obj("KHR_materials_unlit",Obj()),"extras",Obj("n64Combine",new[]{material.Combine0,material.Combine1},
                    "lighting","Baked original vertex colors; unlit prevents applying scene lighting twice"));
            if(!material.Blend) definition.Add("alphaCutoff",.01);
            materials.Add(definition);
            return id;
        }
        int Bytes(byte[] data,int target) {
            while((binary.Length&3)!=0) binary.WriteByte(0);
            int offset=(int)binary.Length;binary.Write(data,0,data.Length);
            var view=Obj("buffer",0,"byteOffset",offset,"byteLength",data.Length);if(target!=0) view.Add("target",target);
            int id=views.Count;views.Add(view);return id;
        }
        int FloatAccessor(byte[] data,int count,int width,bool bounds,int target) {
            string key=width+":"+count+":"+bounds+":"+target+":"+SceneMath.Hash(data);int existing;
            if(accessorIds.TryGetValue(key,out existing)) return existing;
            var accessor=Obj("bufferView",Bytes(data,target),"componentType",5126,"count",count,
                "type",width==1?"SCALAR":"VEC"+width);
            if(bounds) {
                var min=Enumerable.Repeat(Single.PositiveInfinity,width).ToArray();var max=Enumerable.Repeat(Single.NegativeInfinity,width).ToArray();
                for(int i=0;i<count;i++) for(int j=0;j<width;j++) {float v=BitConverter.ToSingle(data,(i*width+j)*4);if(Single.IsNaN(v)||Single.IsInfinity(v)) throw new IOException("Non-finite stage vertex.");
                    min[j]=Math.Min(min[j],v);max[j]=Math.Max(max[j],v);}
                accessor.Add("min",min);accessor.Add("max",max);
            }
            int id=accessors.Count;accessors.Add(accessor);accessorIds.Add(key,id);return id;
        }
        static byte[] Floats(IEnumerable<float> data) {using(var stream=new MemoryStream()) using(var writer=new BinaryWriter(stream)) {foreach(float v in data) writer.Write(v);return stream.ToArray();}}
        static IEnumerable<float> Normals(List<float> positions) {
            for(int p=0;p<positions.Count;p+=9) {
                double ax=positions[p+3]-positions[p],ay=positions[p+4]-positions[p+1],az=positions[p+5]-positions[p+2];
                double bx=positions[p+6]-positions[p],by=positions[p+7]-positions[p+1],bz=positions[p+8]-positions[p+2];
                double x=ay*bz-az*by,y=az*bx-ax*bz,z=ax*by-ay*bx,length=Math.Sqrt(x*x+y*y+z*z);
                if(length<1e-12) {x=0;y=1;z=0;length=1;}
                for(int v=0;v<3;v++) {yield return (float)(x/length);yield return (float)(y/length);yield return (float)(z/length);}
            }
        }
    }
}
