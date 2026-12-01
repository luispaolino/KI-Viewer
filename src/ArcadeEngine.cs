using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace KIViewer
{
    internal static class ArcadeEngine
    {
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern int ki_open(int second, string boot, string disk, string sound);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern int ki_state(string path, int load);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_freeze(int freeze);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_run(int count, uint first, uint second);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_pixels(byte[] pixels, int background);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_scroll(float position,int enabled);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_scroll_info([Out] float[] info);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr ki_snapshot([In,Out] byte[] buffer,int load);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_stage_view(float height,int broken);
        [DllImport("runtime/ki_arcade.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void ki_stage_features([Out] float[] info);

        internal static int Host(string[] args) {
            try {
                string directory = Path.GetDirectoryName(args[2]);
                int second = Path.GetFileName(args[2]).StartsWith("ki2", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                if (ki_open(second, args[2], Path.Combine(directory, "disk.raw"), directory) == 0)
                    throw new IOException("The arcade stage inputs could not be opened.");
                ki_freeze(1);
                using (var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut)) {
                    pipe.Connect(15000);
                    using (var reader = new BinaryReader(pipe))
                    using (var writer = new BinaryWriter(pipe)) {
                        var pixels = new byte[320*240*4];
                        byte[] enlarged=null,row=null,frozenBuffer=null;
                        bool first = true;
                        while (true) {
                            int command = reader.ReadInt32();
                            if (command == 2) break;
                            if (command == 1 && ki_state(reader.ReadString(), 1) == 0)
                                throw new IOException("The arcade stage state could not be read.");
                            int scale = Math.Max(1, Math.Min(4, reader.ReadInt32()));
                            int advance = reader.ReadInt32();
                            bool free=reader.ReadBoolean();reader.ReadBoolean();reader.ReadBoolean();reader.ReadBoolean();
                            var camera=new float[6];for(int i=0;i<6;i++) camera[i]=reader.ReadSingle();
                            byte[] checkpoint=null;
                            if(advance<0&&!first) {
                                int size=checked((int)ki_snapshot(null,0).ToUInt64());
                                if(size<1||size>64*1024*1024) throw new IOException("Invalid arcade checkpoint size.");
                                if(frozenBuffer==null||frozenBuffer.Length!=size) frozenBuffer=new byte[size];
                                checkpoint=frozenBuffer;ki_snapshot(checkpoint,0);
                            }
                            var info=new float[6];var features=new float[5];
                            try {
                                ki_stage_view(camera[1],camera[2]>.5f?1:0);
                                ki_scroll(camera[0],free?1:0);
                                ki_run(first?Math.Max(3,advance):advance>0?advance:4,0,0);
                                ki_pixels(pixels,1);ki_scroll_info(info);ki_stage_features(features);
                            } finally {if(checkpoint!=null) ki_snapshot(checkpoint,1);}
                            int width = 320*scale, height = 240*scale;
                            byte[] output;
                            if (scale == 1) output = pixels;
                            else {
                                // Arcade scenes are raster artwork; preserve their original pixels.
                                if(enlarged==null||enlarged.Length!=width*height*4) enlarged=new byte[width*height*4];
                                if(row==null||row.Length!=width*4) row=new byte[width*4];
                                output=enlarged;
                                for (int y = 0; y < 240; y++) {
                                    for (int x = 0; x < 320; x++) {
                                        int source = (y*320+x)*4;
                                        for (int repeat = 0; repeat < scale; repeat++) {
                                            int target = (x*scale+repeat)*4;
                                            row[target] = pixels[source]; row[target+1] = pixels[source+1];
                                            row[target+2] = pixels[source+2]; row[target+3] = 255;
                                        }
                                    }
                                    for (int repeat = 0; repeat < scale; repeat++)
                                        Buffer.BlockCopy(row, 0, output, (y*scale+repeat)*width*4, row.Length);
                                }
                            }
                            writer.Write(0x4B495354);
                            foreach(float value in info) writer.Write(value);
                            foreach(float value in features) writer.Write(value);
                            writer.Write(width); writer.Write(height); writer.Write(output); writer.Flush();
                            first = false;
                        }
                    }
                }
                return 0;
            } catch (Exception error) {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ki-stage-" + args[1] + ".log"), error.ToString()); } catch (IOException) { }
                return 1;
            }
        }
    }
}
