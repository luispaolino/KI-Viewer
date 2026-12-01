using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace KIViewer
{
    // F3D scene capture reads the original guest display lists, before RSP
    // projection. It does not reconstruct geometry from a rendered picture.
    internal static class SceneMath
    {
        public static double[] Identity() { return new double[] { 1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1 }; }
        public static double[] Multiply(double[] a, double[] b) {
            var result = new double[16];
            for (int r=0;r<4;r++) for (int c=0;c<4;c++) for (int k=0;k<4;k++) result[r*4+c] += a[r*4+k]*b[k*4+c];
            return result;
        }
        public static double[] Inverse(double[] a) {
            var rows = new double[4,8];
            for (int i=0;i<4;i++) for (int j=0;j<4;j++) { rows[i,j]=a[i*4+j]; rows[i,j+4]=i==j?1:0; }
            for (int c=0;c<4;c++) {
                int pivot=c;
                for (int r=c+1;r<4;r++) if (Math.Abs(rows[r,c])>Math.Abs(rows[pivot,c])) pivot=r;
                if (Math.Abs(rows[pivot,c])<1e-12) throw new IOException("The stage has a singular camera matrix.");
                for (int j=0;j<8;j++) { double v=rows[pivot,j]; rows[pivot,j]=rows[c,j]; rows[c,j]=v; }
                double divisor=rows[c,c]; for (int j=0;j<8;j++) rows[c,j]/=divisor;
                for (int r=0;r<4;r++) if(r!=c) { double factor=rows[r,c]; for(int j=0;j<8;j++) rows[r,j]-=factor*rows[c,j]; }
            }
            var result=new double[16];for(int r=0;r<4;r++) for(int c=0;c<4;c++) result[r*4+c]=rows[r,c+4];return result;
        }
        public static float[] Point(double[] a, double x, double y, double z) {
            return new[] { (float)(x*a[0]+y*a[4]+z*a[8]+a[12]), (float)(x*a[1]+y*a[5]+z*a[9]+a[13]),
                (float)(x*a[2]+y*a[6]+z*a[10]+a[14]) };
        }
        public static string Hash(byte[] bytes) { using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(bytes)); }
        public static byte[] Png(byte[] rgba,int width,int height) {
            using(var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb)) {
                var bgra=(byte[])rgba.Clone();for(int i=0;i<bgra.Length;i+=4) {byte r=bgra[i];bgra[i]=bgra[i+2];bgra[i+2]=r;}
                var bits=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                try {Marshal.Copy(bgra,0,bits.Scan0,bgra.Length);} finally {bitmap.UnlockBits(bits);}
                using(var output=new MemoryStream()) {bitmap.Save(output,ImageFormat.Png);return output.ToArray();}
            }
        }
    }

    internal sealed class N64Memory
    {
        readonly byte[] ram;
        public N64Memory(byte[] ram) { this.ram=ram; }
        public byte Byte(uint address) { return ram[(address&0x7FFFFF)^3]; }
        public int SignedByte(uint address) { return unchecked((sbyte)Byte(address)); }
        public ushort Half(uint address) { return (ushort)(Byte(address)<<8|Byte(address+1)); }
        public short SignedHalf(uint address) { return unchecked((short)Half(address)); }
        public uint Word(uint address) { return BitConverter.ToUInt32(ram,(int)(address&0x7FFFFC)); }
        public double[] Matrix(uint address) {
            var matrix=new double[16];for(uint i=0;i<16;i++) matrix[i]=SignedHalf(address+i*2)+Half(address+32+i*2)/65536.0;return matrix;
        }
    }

    internal sealed class SceneImage
    {
        public string Key;
        public byte[] Rgba;
        public int Width,Height;
        public byte[] Encoded;
    }
    internal sealed class SceneMaterial
    {
        public string Key;
        public SceneImage Image;
        public int WrapS=10497,WrapT=10497,Filter=9729;
        public float[] Factor={1,1,1,1};
        public bool Blend;
        public uint Combine0,Combine1;
    }
    internal sealed class ScenePart
    {
        public string Key,Name;
        public SceneMaterial Material;
        public readonly List<float> Positions=new List<float>(),Uv=new List<float>(),Colors=new List<float>();
        public bool Overlay;
        public int VertexCount { get {return Positions.Count/3;} }
    }
    internal sealed class SceneLight
    {
        public float[] Color,Direction;
    }
    internal sealed class SceneFrame
    {
        public readonly List<ScenePart> Parts=new List<ScenePart>();
        public readonly List<SceneLight> Lights=new List<SceneLight>();
        public double[] Camera=SceneMath.Identity(),Projection=SceneMath.Identity();
        public int Triangles;
    }

    internal sealed class N64Scene
    {
        sealed class Tile {
            public int Format,Size,Line,Tmem,Palette,ModeS,ModeT,MaskS,MaskT,ShiftS,ShiftT,Uls,Ult,Lrs,Lrt;
        }
        sealed class Vertex {
            public float[] Point,Color;
            public double S,T;
        }
        sealed class MatrixState {
            public double[] Matrix;
            public string Key;
        }
        sealed class Call {
            public uint Return;
            public string Path;
        }
        readonly N64Memory memory;
        readonly Dictionary<string,SceneImage> images;
        readonly Tile[] tiles=Enumerable.Range(0,8).Select(_=>new Tile()).ToArray();
        readonly Vertex[] vertices=new Vertex[16];
        readonly uint[] segments=new uint[16];
        readonly byte[] tmem=new byte[8192];
        readonly ushort[] palette=new ushort[256];
        readonly SceneLight[] lights=new SceneLight[8];
        readonly Stack<MatrixState> matrices=new Stack<MatrixState>();
        readonly Dictionary<string,int> invocations=new Dictionary<string,int>();
        MatrixState model=new MatrixState {Matrix=SceneMath.Identity(),Key="world"};
        double[] viewInverse=SceneMath.Identity();
        bool gotView,textureOn;
        int textureTile,lightCount;
        double scaleS=1,scaleT=1;
        uint imageAddress,geometry,otherHigh,otherLow,combine0,combine1;
        int imageWidth=1,imageSize;
        float[] primitive={1,1,1,1},environment={0,0,0,0};
        SceneFrame frame=new SceneFrame();
        ScenePart lastPart;
        string path="root";
        uint root;
        int rectangleIndex;

        public N64Scene(byte[] ram,Dictionary<string,SceneImage> images) {memory=new N64Memory(ram);this.images=images;}
        uint Resolve(uint address) {return (segments[address>>24&15]+(address&0xFFFFFF))&0x7FFFFF;}
        string Address(uint address) {
            return address>=root&&address<root+0x73A0 ? "frame+"+(address-root).ToString("X") : address.ToString("X6");
        }
        static double Shift(int shift) {return shift>10 ? 1<<(16-shift) : 1.0/(1<<shift);}
        static int Signed12(int v) {return (v&2048)!=0?v-4096:v;}
        static int Wrap(int mode) {return (mode&2)!=0?33071:(mode&1)!=0?33648:10497;}
        static float Clamp(double value) {return (float)Math.Max(0,Math.Min(1,value));}

        public SceneFrame Read() {
            // libultra's task staging copy contains the task most recently sent
            // to the RSP. Fall back to a validated graphics task when necessary.
            uint task=0xF600;
            if(!IsTask(task)) {
                task=0;
                for(uint p=0;p<0x400000-64;p+=8) if(IsTask(p)) {task=p;break;}
                if(task==0) throw new IOException("No original Gold graphics task was found.");
            }
            root=memory.Word(task+48)&0x7FFFFF;
            uint pc=root;
            var calls=new Stack<Call>();
            for(int commands=0;commands<300000;commands++) {
                if(pc>=0x7FFFF8) throw new IOException("A stage display list points outside RDRAM.");
                uint at=pc,a=memory.Word(pc),b=memory.Word(pc+4);pc+=8;int op=(int)(a>>24);
                if(op==0xB8) {
                    if(calls.Count==0) {FinishLights();return frame;}
                    var call=calls.Pop();pc=call.Return;path=call.Path;lastPart=null;
                } else if(op==0x06) {
                    uint target=Resolve(b);
                    if((a>>16&255)==0) {
                        if(calls.Count>=64) throw new IOException("A stage display list is nested too deeply.");
                        calls.Push(new Call {Return=pc,Path=path});
                    }
                    string slot=path+"/"+Address(target);int index;invocations.TryGetValue(slot,out index);invocations[slot]=index+1;
                    path=slot+"#"+index;pc=target;lastPart=null;
                } else if(op==0x01) {
                    int flags=(int)(a>>16&255);var incoming=memory.Matrix(Resolve(b));
                    if((flags&1)!=0) frame.Projection=(flags&2)!=0?incoming:SceneMath.Multiply(incoming,frame.Projection);
                    else {
                        if((flags&4)!=0) matrices.Push(new MatrixState {Matrix=model.Matrix,Key=model.Key});
                        model=new MatrixState {Matrix=(flags&2)!=0?incoming:SceneMath.Multiply(incoming,model.Matrix),Key=model.Key+"/m"+Address(Resolve(b))};
                        if(!gotView) {viewInverse=SceneMath.Inverse(model.Matrix);frame.Camera=viewInverse;gotView=true;model.Key="world";}
                    }
                    lastPart=null;
                } else if(op==0xBD) {if(matrices.Count>0) model=matrices.Pop();lastPart=null;}
                else if(op==0x04) LoadVertices(Resolve(b),(int)(a>>20&15)+1,(int)(a>>16&15));
                else if(op==0xBF) Triangle((int)(b>>16&255)/10,(int)(b>>8&255)/10,(int)(b&255)/10,at);
                else if(op==0xB5) {
                    Triangle((int)(b>>24&255)/10,(int)(b>>16&255)/10,(int)(b>>8&255)/10,at);
                    Triangle((int)(b>>24&255)/10,(int)(b>>8&255)/10,(int)(b&255)/10,at);
                } else if(op==0xBC) {
                    int type=(int)(a&255);
                    if(type==6) segments[a>>10&15]=b&0x7FFFFF;
                    else if(type==2 && b>=0x80000020) lightCount=Math.Max(0,Math.Min(7,(int)((b-0x80000000)>>5)-1));
                    else if(type==0) throw new IOException("This stage uses an unsupported inserted projection matrix.");
                } else if(op==0x03) {
                    int type=(int)(a>>16&255);
                    if(type>=0x86&&type<=0x94) {
                        uint p=Resolve(b);lights[(type-0x86)/2]=new SceneLight {
                            Color=new[] {memory.Byte(p)/255f,memory.Byte(p+1)/255f,memory.Byte(p+2)/255f},
                            Direction=new[] {memory.SignedByte(p+8)/127f,memory.SignedByte(p+9)/127f,memory.SignedByte(p+10)/127f}};
                    } else if(type==0x9E) throw new IOException("This stage uses an unsupported forced projection matrix.");
                } else if(op==0xBB) {textureOn=(a&255)!=0;textureTile=(int)(a>>8&7);scaleS=(b>>16)/65536.0;scaleT=(b&65535)/65536.0;lastPart=null;}
                else if(op==0xB6) geometry&=~b;
                else if(op==0xB7) geometry|=b;
                else if(op==0xBA||op==0xB9) {
                    int shift=(int)(a>>8&255),length=(int)(a&255);
                    uint mask=length>=32?UInt32.MaxValue:((1u<<length)-1)<<shift;
                    if(op==0xBA) otherHigh=(otherHigh&~mask)|(b&mask);else otherLow=(otherLow&~mask)|(b&mask);lastPart=null;
                } else if(op==0xFD) {imageAddress=Resolve(b);imageWidth=(int)(a&4095)+1;imageSize=(int)(a>>19&3);}
                else if(op==0xF5) {
                    var t=tiles[b>>24&7];t.Format=(int)(a>>21&7);t.Size=(int)(a>>19&3);t.Line=(int)(a>>9&511);t.Tmem=(int)(a&511);
                    t.Palette=(int)(b>>20&15);t.ModeT=(int)(b>>18&3);t.MaskT=(int)(b>>14&15);t.ShiftT=(int)(b>>10&15);
                    t.ModeS=(int)(b>>8&3);t.MaskS=(int)(b>>4&15);t.ShiftS=(int)(b&15);lastPart=null;
                } else if(op==0xF2) {
                    var t=tiles[b>>24&7];t.Uls=(int)(a>>12&4095);t.Ult=(int)(a&4095);t.Lrs=(int)(b>>12&4095);t.Lrt=(int)(b&4095);lastPart=null;
                } else if(op==0xF3) LoadBlock(a,b);
                else if(op==0xF4) LoadTile(a,b);
                else if(op==0xF0) {
                    int first=(tiles[b>>24&7].Tmem-256)*4,count=(int)(b>>14&1023)+1;
                    for(int i=0;i<count;i++) if(first+i>=0&&first+i<256) palette[first+i]=memory.Half(imageAddress+(uint)(i*2));lastPart=null;
                } else if(op==0xFA) {primitive=Rgba(b);lastPart=null;}
                else if(op==0xFB) {environment=Rgba(b);lastPart=null;}
                else if(op==0xFC) {combine0=a;combine1=b;lastPart=null;}
                else if(op==0xE4||op==0xE5) {
                    Rectangle(a,b,memory.Word(pc+4),memory.Word(pc+12),op==0xE5,at);pc+=16;lastPart=null;
                }
                // CULLDL is intentionally not applied: retained display lists
                // contain the complete model, including its currently hidden faces.
            }
            throw new IOException("The stage display list did not terminate.");
        }
        bool IsTask(uint p) {return memory.Word(p)==1&&memory.Word(p+12)==0xD0&&(memory.Word(p+24)&0x7FFFFF)==0x49640;}
        static float[] Rgba(uint color) {return new[] {(color>>24)/255f,(color>>16&255)/255f,(color>>8&255)/255f,(color&255)/255f};}

        void LoadVertices(uint address,int count,int first) {
            if(first+count>16) throw new IOException("Invalid F3D vertex cache range.");
            var world=SceneMath.Multiply(model.Matrix,viewInverse);
            for(int i=0;i<count;i++) {
                uint p=address+(uint)(i*16);var color=new[] {memory.Byte(p+12)/255f,memory.Byte(p+13)/255f,memory.Byte(p+14)/255f,memory.Byte(p+15)/255f};
                if((geometry&0x20000)!=0) {
                    float[] ambient=lights[Math.Min(7,lightCount)]==null?new float[3]:lights[Math.Min(7,lightCount)].Color;
                    float[] normal={memory.SignedByte(p+12)/127f,memory.SignedByte(p+13)/127f,memory.SignedByte(p+14)/127f};
                    for(int k=0;k<3;k++) {
                        double value=ambient[k];
                        for(int l=0;l<lightCount;l++) if(lights[l]!=null) {
                            double dot=0;for(int j=0;j<3;j++) dot+=normal[j]*lights[l].Direction[j];value+=Math.Max(0,dot)*lights[l].Color[k];
                        }
                        color[k]=Clamp(value);
                    }
                }
                vertices[first+i]=new Vertex {Point=SceneMath.Point(world,memory.SignedHalf(p),memory.SignedHalf(p+2),memory.SignedHalf(p+4)),
                    Color=color,S=memory.SignedHalf(p+8)/32.0,T=memory.SignedHalf(p+10)/32.0};
            }
        }
        void Triangle(int a,int b,int c,uint at) {
            if(a>=16||b>=16||c>=16||vertices[a]==null||vertices[b]==null||vertices[c]==null) throw new IOException("A stage triangle uses an unloaded vertex.");
            if(lastPart==null) {
                var material=Material(textureTile,textureOn);
                lastPart=new ScenePart {Key=path+"/"+model.Key+"/tri"+Address(at),Name="Stage mesh",Material=material};frame.Parts.Add(lastPart);
            }
            foreach(int index in new[]{a,b,c}) AddVertex(lastPart,vertices[index],tiles[textureTile],scaleS,scaleT);
            frame.Triangles++;
        }
        void AddVertex(ScenePart part,Vertex vertex,Tile tile,double sScale,double tScale) {
            part.Positions.AddRange(vertex.Point.Select(v=>v*.01f));
            int width=part.Material.Image==null?1:part.Material.Image.Width,height=part.Material.Image==null?1:part.Material.Image.Height;
            part.Uv.Add((float)((vertex.S*sScale*Shift(tile.ShiftS)-Signed12(tile.Uls)/4.0)/width));
            part.Uv.Add((float)((vertex.T*tScale*Shift(tile.ShiftT)-Signed12(tile.Ult)/4.0)/height));
            var shade=Combine(new float[]{1,1,1,1},vertex.Color);
            for(int i=0;i<4;i++) part.Colors.Add(part.Material.Factor[i]>1e-6?Clamp(shade[i]/part.Material.Factor[i]):shade[i]);
        }
        void LoadBlock(uint a,uint b) {
            var tile=tiles[b>>24&7];int bits=4<<imageSize,count=(int)(b>>12&4095)+1;
            int offset=((int)(a&4095)/4*imageWidth+(int)(a>>12&4095)/4)*bits/8;
            int bytes=(count*bits+7)/8;
            for(int i=0;i<bytes&&i<8192;i++) tmem[(tile.Tmem*8+i)%8192]=memory.Byte(imageAddress+(uint)(offset+i));lastPart=null;
        }
        void LoadTile(uint a,uint b) {
            var tile=tiles[b>>24&7];int bits=4<<imageSize;
            int x0=(int)(a>>12&4095)/4,y0=(int)(a&4095)/4,x1=(int)(b>>12&4095)/4,y1=(int)(b&4095)/4;
            int bytes=((x1-x0+1)*bits+7)/8,stride=tile.Line*8;if(stride==0) stride=bytes;
            for(int y=0;y<=y1-y0&&y<1024;y++) for(int x=0;x<bytes&&x<8192;x++)
                tmem[(tile.Tmem*8+y*stride+x)%8192]=memory.Byte(imageAddress+(uint)(((y+y0)*imageWidth+x0)*bits/8+x));lastPart=null;
        }
        SceneImage ImageFor(int tileIndex) {
            var tile=tiles[tileIndex];int bits=4<<tile.Size;
            int width=tile.MaskS>0&&tile.MaskS<=10?1<<tile.MaskS:(((tile.Lrs-tile.Uls)&4095)/4+1);
            int height=tile.MaskT>0&&tile.MaskT<=10?1<<tile.MaskT:(((tile.Lrt-tile.Ult)&4095)/4+1);
            int stride=tile.Line*8;if(stride==0) stride=(width*bits+7)/8;
            width=Math.Max(1,Math.Min(1024,width));height=Math.Max(1,Math.Min(1024,height));
            if((long)width*height>1048576) throw new IOException("Invalid N64 texture dimensions.");
            var rgba=new byte[width*height*4];
            for(int y=0;y<height;y++) for(int x=0;x<width;x++) {
                int pos=(tile.Tmem*8+y*stride+x*bits/8)%8192;int value=tmem[pos];int output=(y*width+x)*4;
                byte r=255,g=255,bl=255,alpha=255;
                if(tile.Format==0&&tile.Size==2) {
                    int v=value<<8|tmem[(pos+1)%8192];r=(byte)((v>>11)*255/31);g=(byte)((v>>6&31)*255/31);bl=(byte)((v>>1&31)*255/31);alpha=(byte)((v&1)*255);
                } else if(tile.Format==0&&tile.Size==3) {r=(byte)value;g=tmem[(pos+1)%8192];bl=tmem[(pos+2)%8192];alpha=tmem[(pos+3)%8192];}
                else if(tile.Format==2) {
                    int index=tile.Size==0?tile.Palette*16+((x&1)==0?value>>4:value&15):value;int v=palette[index&255];
                    if((otherHigh>>14&3)==3) {r=g=bl=(byte)(v>>8);alpha=(byte)v;}
                    else {r=(byte)((v>>11)*255/31);g=(byte)((v>>6&31)*255/31);bl=(byte)((v>>1&31)*255/31);alpha=(byte)((v&1)*255);}
                } else if(tile.Format==3) {
                    if(tile.Size==0) {int v=(x&1)==0?value>>4:value&15;r=g=bl=(byte)((v>>1)*255/7);alpha=(byte)((v&1)*255);}
                    else if(tile.Size==1) {r=g=bl=(byte)((value>>4)*17);alpha=(byte)((value&15)*17);}
                    else {r=g=bl=(byte)value;alpha=tmem[(pos+1)%8192];}
                } else if(tile.Format==4) {int v=tile.Size==0?((x&1)==0?value>>4:value&15)*17:value;r=g=bl=alpha=(byte)v;}
                else throw new IOException("Unsupported stage texture encoding: "+tile.Format+"/"+tile.Size);
                rgba[output]=r;rgba[output+1]=g;rgba[output+2]=bl;rgba[output+3]=alpha;
            }
            string key=width+"x"+height+":"+SceneMath.Hash(rgba);SceneImage image;
            if(!images.TryGetValue(key,out image)) {image=new SceneImage {Key=key,Rgba=rgba,Width=width,Height=height};images.Add(key,image);}
            return image;
        }
        SceneMaterial Material(int tile,bool textured) {
            var image=textured?ImageFor(tile):null;
            var factor=Combine(new float[]{1,1,1,1},new float[]{1,1,1,1});
            for(int i=0;i<4;i++) if(factor[i]<1e-6) factor[i]=1;
            // FORCE_BL is also enabled by the game's opaque anti-aliasing
            // modes; it does not by itself mean a translucent glTF material.
            bool blend=factor[3]<.999f;
            if(image!=null) for(int i=3;i<image.Rgba.Length;i+=4) if(image.Rgba[i]>0&&image.Rgba[i]<255) {blend=true;break;}
            var result=new SceneMaterial {Image=image,Factor=factor,WrapS=Wrap(tiles[tile].ModeS),WrapT=Wrap(tiles[tile].ModeT),
                Filter=(otherHigh>>12&3)==0?9728:9729,Blend=blend,Combine0=combine0,Combine1=combine1};
            result.Key=(image==null?"none":image.Key)+":"+result.WrapS+":"+result.WrapT+":"+result.Filter+":"+blend+":"+
                String.Join(",",factor.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))+":"+combine0+":"+combine1;
            return result;
        }
        float[] Combine(float[] tex,float[] shade) {
            var combined=new float[4];
            for(int cycle=0;cycle<2;cycle++) {
                int ca=cycle==0?(int)(combine0>>20&15):(int)(combine0>>5&15);
                int cb=cycle==0?(int)(combine1>>28&15):(int)(combine1>>24&15);
                int cc=cycle==0?(int)(combine0>>15&31):(int)(combine0&31);
                int cd=cycle==0?(int)(combine1>>15&7):(int)(combine1>>6&7);
                int aa=cycle==0?(int)(combine0>>12&7):(int)(combine1>>21&7);
                int ab=cycle==0?(int)(combine1>>12&7):(int)(combine1>>3&7);
                int ac=cycle==0?(int)(combine0>>9&7):(int)(combine1>>18&7);
                int ad=cycle==0?(int)(combine1>>9&7):(int)(combine1&7);
                var next=new float[4];
                for(int k=0;k<3;k++) next[k]=Clamp((Input(ca,k,0,tex,shade,combined)-Input(cb,k,0,tex,shade,combined))*Input(cc,k,1,tex,shade,combined)+Input(cd,k,2,tex,shade,combined));
                next[3]=Clamp((Input(aa,3,2,tex,shade,combined)-Input(ab,3,2,tex,shade,combined))*Input(ac,3,3,tex,shade,combined)+Input(ad,3,2,tex,shade,combined));
                combined=next;
            }
            return combined;
        }
        float Input(int code,int channel,int kind,float[] tex,float[] shade,float[] combined) {
            if(kind==3) {if(code==0||code==6||code==7) return 0;return Input(code,3,2,tex,shade,combined);}
            if(kind==1&&code>=7&&code<=12) return Input(code-7,3,2,tex,shade,combined);
            if(code==0) return combined[channel];if(code==1||code==2) return tex[channel];if(code==3) return primitive[channel];
            if(code==4) return shade[channel];if(code==5) return environment[channel];
            return code==6&&kind!=1?1:0;
        }
        void Rectangle(uint a,uint b,uint st,uint delta,bool flip,uint at) {
            float x0=(b>>12&4095)/4f,y0=(b&4095)/4f,x1=(a>>12&4095)/4f,y1=(a&4095)/4f;
            if(x1<=x0||y1<=y0||x0>=320||y0>=240) return;
            int tile=(int)(b>>24&7);var material=Material(tile,true);
            var part=new ScenePart {Key="overlay/"+Address(at)+"/"+rectangleIndex++,Name="Camera-space particle layer",Material=material,Overlay=true};
            frame.Parts.Add(part);double s=unchecked((short)(st>>16))/32.0,t=unchecked((short)st)/32.0;
            double dx=unchecked((short)(delta>>16))/1024.0,dy=unchecked((short)delta)/1024.0;
            int width=material.Image.Width,height=material.Image.Height;
            foreach(var xy in new[] {new[]{x0,y0},new[]{x1,y0},new[]{x1,y1},new[]{x0,y0},new[]{x1,y1},new[]{x0,y1}}) {
                const double depth=100;
                part.Positions.AddRange(new[]{(float)((xy[0]/160.0-1)*depth/frame.Projection[0]*.01),
                    (float)((1-xy[1]/120.0)*depth/frame.Projection[5]*.01),(float)(-depth*.01)});
                part.Uv.Add((float)((s+(flip?xy[1]-y0:xy[0]-x0)*dx)/width));
                part.Uv.Add((float)((t+(flip?xy[0]-x0:xy[1]-y0)*dy)/height));
                part.Colors.AddRange(new float[]{1,1,1,1});
            }
            frame.Triangles+=2;
        }
        void FinishLights() {for(int i=0;i<lightCount;i++) if(lights[i]!=null) frame.Lights.Add(lights[i]);}
    }
}
