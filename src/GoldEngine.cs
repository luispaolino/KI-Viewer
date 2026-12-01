using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Linq;

namespace KIViewer
{
    // The N64 core lives in a private helper process. All calls and callbacks
    // stay on that process's single emulation thread.
    internal sealed class GoldEngine : IDisposable
    {
        const string Core = "parallel_n64_libretro.dll";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        delegate bool EnvironmentCallback(uint command, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void VideoCallback(IntPtr data, uint width, uint height, UIntPtr pitch);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void AudioCallback(short left, short right);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate UIntPtr SamplesCallback(IntPtr data, UIntPtr count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void PollCallback();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate short InputCallback(uint port, uint device, uint index, uint button);
        [StructLayout(LayoutKind.Sequential)]
        struct Game { public IntPtr path, data; public UIntPtr size; public IntPtr meta; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string path);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_environment(EnvironmentCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_video_refresh(VideoCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_audio_sample(AudioCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_audio_sample_batch(SamplesCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_input_poll(PollCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_set_input_state(InputCallback callback);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_init();
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] static extern bool retro_load_game(ref Game game);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_run();
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr retro_get_memory_data(uint id);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] static extern bool retro_unserialize(byte[] data, UIntPtr size);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern UIntPtr retro_serialize_size();
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] static extern bool retro_serialize(byte[] data, UIntPtr size);
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_unload_game();
        [DllImport(Core, CallingConvention = CallingConvention.Cdecl)] static extern void retro_deinit();

        readonly List<IntPtr> strings = new List<IntPtr>();
        readonly Dictionary<string, IntPtr> options = new Dictionary<string, IntPtr>();
        readonly EnvironmentCallback environment;
        readonly VideoCallback video;
        readonly AudioCallback audio;
        readonly SamplesCallback samples;
        readonly PollCallback poll;
        readonly InputCallback input;
        IntPtr cartridge, directory, memory;
        bool initialized, loaded;
        int pixelFormat;
        int renderScale = 1;
        bool optionsChanged;
        readonly Dictionary<int, IntPtr> scaleOptions = new Dictionary<int, IntPtr>();
        byte[] pixels;
        public Bitmap Image;
        public Size NativeRenderSize;
        readonly GlStageContext gpu;
        readonly Dictionary<int, IntPtr> gpuSizes = new Dictionary<int, IntPtr>();
        public const uint Control = 0x807EF000, Camera = 0x800694BC;

        IntPtr StringPointer(string value) {
            var pointer = Marshal.StringToHGlobalAnsi(value);
            strings.Add(pointer);
            return pointer;
        }

        public GoldEngine(string rom, string corePath, bool hardware = false) {
            string manifestPath = Path.Combine(Path.GetDirectoryName(rom), "manifest.json");
            var manifest = Library.Json.Deserialize<StageManifest>(File.ReadAllText(manifestPath));
            using (var sha = SHA256.Create()) {
                if (manifest.coreSha256 != BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(corePath))).Replace("-", "").ToLowerInvariant())
                    throw new IOException("The stage entry points and renderer versions differ. Regenerate Gold's stage library with this core.");
            }
            if (LoadLibrary(Path.GetFullPath(corePath)) == IntPtr.Zero)
                throw new IOException("The stage renderer could not be loaded (" + Marshal.GetLastWin32Error() + ").");
            directory = StringPointer(Path.GetDirectoryName(rom));
            foreach (var pair in new[] { "gfxplugin=angrylion", "rspplugin=hle", "pak1=none", "pak2=none", "pak3=none", "pak4=none" }) {
                string[] option = pair.Split('=');
                options.Add("parallel-n64-" + option[0], StringPointer(option[1]));
            }
            foreach (int factor in new[] { 1, 2, 4 }) scaleOptions.Add(factor, StringPointer(factor + "x"));
            options.Add("parallel-n64-upscaling", scaleOptions[1]);
            options.Add("parallel-n64-parallel-rdp-native-texture-lod", StringPointer("enabled"));
            if (hardware) {
                gpu = new GlStageContext();
                options["parallel-n64-gfxplugin"] = StringPointer("gliden64");
                options.Add("parallel-n64-gliden64-EnableNativeResFactor", StringPointer("0"));
                options.Add("parallel-n64-gliden64-EnableShadersStorage", StringPointer("True"));
                foreach (int factor in new[] { 1, 2, 4 }) gpuSizes.Add(factor, StringPointer((320*factor) + "x" + (240*factor)));
                options.Add("parallel-n64-screensize", gpuSizes[4]);
            }
            environment = Environment;
            video = Video;
            audio = (left, right) => { };
            samples = (data, count) => count;
            poll = () => { };
            input = (port, device, index, button) => 0;
            retro_set_environment(environment);
            retro_set_video_refresh(video);
            retro_set_audio_sample(audio);
            retro_set_audio_sample_batch(samples);
            retro_set_input_poll(poll);
            retro_set_input_state(input);
            byte[] bytes = File.ReadAllBytes(rom);
            using (var sha = SHA1.Create()) {
                if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() !=
                    "aaeb492b1e538af65a3544a97240675ef438a04f")
                    throw new IOException("The live stage library needs the supplied Gold USA Rev B cartridge.");
            }
            cartridge = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, cartridge, bytes.Length);
            retro_init(); initialized = true;
            var game = new Game { path = StringPointer(rom), data = cartridge, size = (UIntPtr)bytes.Length };
            if (!retro_load_game(ref game)) throw new IOException("Gold could not be initialized.");
            loaded = true;
            if (gpu != null) gpu.Reset();
            retro_run();
            memory = retro_get_memory_data(2);
            if (memory == IntPtr.Zero) throw new IOException("Gold's stage memory is unavailable.");
        }

        bool Environment(uint command, IntPtr data) {
            switch (command & 0xFFFF) {
                case 3: Marshal.WriteByte(data, 1); return true;
                case 9: case 31: Marshal.WriteIntPtr(data, directory); return true;
                case 10: pixelFormat = Marshal.ReadInt32(data); return pixelFormat >= 0 && pixelFormat <= 2;
                case 15:
                    IntPtr value;
                    if (!options.TryGetValue(Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(data)), out value)) return false;
                    Marshal.WriteIntPtr(data, IntPtr.Size, value); return true;
                case 14: return gpu != null && gpu.Negotiate(data);
                case 17:
                    Marshal.WriteByte(data, optionsChanged ? (byte)1 : (byte)0);
                    optionsChanged = false; return true;
                case 47: Marshal.WriteInt32(data, 1); return true; // render, discard audio
                case 32: case 37: return true;
                default: return false;
            }
        }

        void Video(IntPtr data, uint width, uint height, UIntPtr pitchValue) {
            if (data == IntPtr.Zero || width == 0 || height == 0 || width > 4096 || height > 4096) return;
            int w = (int)width, h = (int)height, pitch = (int)pitchValue.ToUInt64();
            NativeRenderSize = new Size(w, h);
            if (data.ToInt64() == -1 && gpu != null) {
                var image = gpu.Capture(w, h);
                if (image.Size != new Size(320*renderScale, 240*renderScale)) {
                    var sized = new Bitmap(320*renderScale, 240*renderScale, PixelFormat.Format32bppRgb);
                    using (var graphics = Graphics.FromImage(sized)) {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        graphics.DrawImage(image, new Rectangle(0, 0, sized.Width, sized.Height));
                    }
                    image.Dispose(); image = sized;
                }
                if (Image != null) Image.Dispose();
                Image = image;
                return;
            }
            if (pixels == null || pixels.Length != pitch*h) pixels = new byte[pitch*h];
            Marshal.Copy(data, pixels, 0, pixels.Length);
            using (var bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb)) {
                var bits = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try {
                    if (pixelFormat == 1) {
                        for (int y = 0; y < h; y++) Marshal.Copy(pixels, y*pitch, IntPtr.Add(bits.Scan0, y*bits.Stride), w*4);
                    } else {
                        var row = new byte[w*4];
                        for (int y = 0; y < h; y++) {
                            for (int x = 0; x < w; x++) {
                                int color = pixels[y*pitch+x*2] | pixels[y*pitch+x*2+1] << 8;
                                int b = color & 31, g = (color >> 5) & (pixelFormat == 2 ? 63 : 31), r = (color >> (pixelFormat == 2 ? 11 : 10)) & 31;
                                row[x*4] = (byte)((b << 3) | (b >> 2));
                                row[x*4+1] = (byte)(pixelFormat == 2 ? (g << 2) | (g >> 4) : (g << 3) | (g >> 2));
                                row[x*4+2] = (byte)((r << 3) | (r >> 2));
                            }
                            Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, y*bits.Stride), row.Length);
                        }
                    }
                } finally { bitmap.UnlockBits(bits); }
                // Gold's VI emits twice as many horizontal samples as game
                // pixels. Correct that pixel aspect at every raster scale;
                // retain every rendered row, including 2x/4x geometry detail.
                int rasterScale = Math.Max(1, w/640);
                var next = new Bitmap(320*rasterScale, 240*rasterScale, PixelFormat.Format32bppRgb);
                using (var graphics = Graphics.FromImage(next)) {
                    // Upscaled VI frames contain 237 active rows per scale;
                    // put their overscan border back without stretching rows.
                    graphics.Clear(Color.Black);
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    graphics.DrawImage(bitmap, new Rectangle(0, (next.Height-h)/2, next.Width, h), 0, 0, w, h, GraphicsUnit.Pixel);
                }
                if (Image != null) Image.Dispose();
                Image = next;
            }
        }

        public void Load(string state) {
            byte[] data;
            using (var source = File.OpenRead(state))
            using (var gzip = new GZipStream(source, CompressionMode.Decompress))
            using (var buffer = new MemoryStream()) { gzip.CopyTo(buffer); data = buffer.ToArray(); }
            if (!retro_unserialize(data, (UIntPtr)data.Length)) throw new IOException("Gold's stage entry point could not be restored.");
        }

        public uint Read(uint address) { return unchecked((uint)Marshal.ReadInt32(memory, (int)(address & 0x7FFFFF))); }
        public void Write(uint address, uint value) { Marshal.WriteInt32(memory, (int)(address & 0x7FFFFF), unchecked((int)value)); }
        internal byte[] Snapshot() {
            var data=new byte[(int)retro_serialize_size().ToUInt64()];
            if(!retro_serialize(data,(UIntPtr)data.Length)) throw new IOException("Could not save the stage for export.");
            return data;
        }
        internal void Restore(byte[] data) {
            if(!retro_unserialize(data,(UIntPtr)data.Length)) throw new IOException("Could not restore the stage after export.");
        }
        internal byte[] SceneMemory() {var ram=new byte[8*1024*1024];Marshal.Copy(memory,ram,0,ram.Length);return ram;}

        internal void InstallBackdropCapture() {
            // Temporarily substitute an empty RSP list. The game's separate
            // CPU/RDP sky pass still runs. These hooks only live in the saved
            // export session and are removed by restoring its original state.
            byte[] before=Snapshot();
            uint original0=Read(0x8000376C),original1=Read(0x80003770);
            uint[] stub={0x3C1A807F,0x375ADF00,0x8F5B0000,0x1360000A,0,
                0x8C9B0000,0x277BFFFF,0x17600006,0,0x3C1A807F,0x375AE000,
                0xAC9A0030,0x241B0018,0xAC9B0034,original0,original1,0x08000DDD,0};
            for(uint i=0;i<stub.Length;i++) Write(0x807FC000+i*4,stub[i]);
            uint[] empty={0xE7000000,0,0xE9000000,0,0xB8000000,0};
            for(uint i=0;i<empty.Length;i++) Write(0x807FE000+i*4,empty[i]);
            Write(0x807FDF00,0);Write(0x8000376C,0x081FF000);Write(0x80003770,0);
            // This core invalidates only RAM pages changed by a state load.
            // Round-trip both versions so previously compiled libultra code
            // sees the temporary hook as well as its eventual removal.
            byte[] patched=Snapshot();Restore(before);Restore(patched);
        }
        public float[] CurrentCamera() {
            var result = new float[6];
            for (uint i = 0; i < 6; i++) result[i] = BitConverter.ToSingle(BitConverter.GetBytes(Read(Camera + i*4)), 0);
            return result;
        }

        public void Run(int count, bool free, bool fighters, bool hud, bool particles, float[] camera, int scale = 1) {
            if (!scaleOptions.ContainsKey(scale)) throw new ArgumentOutOfRangeException("scale");
            if (renderScale != scale) {
                renderScale = scale;
                options["parallel-n64-upscaling"] = scaleOptions[scale];
                if (gpu != null) { options["parallel-n64-gliden64-EnableNativeResFactor"] = StringPointer(scale.ToString()); }
                optionsChanged = true;
            }
            byte[] frozen = null;
            if (count < 0) {
                frozen = new byte[(int)retro_serialize_size().ToUInt64()];
                if (!retro_serialize(frozen, (UIntPtr)frozen.Length)) throw new IOException("Stage pause failed.");
                count = -count;
            }
            Write(Control, free ? 1U : 0U);
            Write(Control + 4, fighters ? 0U : 1U);
            Write(Control + 8, hud ? 0U : 1U);
            Write(Control + 12, particles ? 0U : 1U);
            for (int frame = 0; frame < count; frame++) {
                if (free) for (uint i = 0; i < 6; i++) Write(Camera + i*4, BitConverter.ToUInt32(BitConverter.GetBytes(camera[i]), 0));
                // Keep the scene alive indefinitely without a timeout or KO.
                Marshal.WriteInt16(memory, 0x1D3514 ^ 2, 0x7800);
                Marshal.WriteInt16(memory, 0x1D3614 ^ 2, 0x7800);
                Marshal.WriteByte(memory, 0x1D5DE1 ^ 3, 9);
                Marshal.WriteByte(memory, 0x1D5DE2 ^ 3, 9);
                retro_run();
            }
            if (frozen != null && !retro_unserialize(frozen, (UIntPtr)frozen.Length))
                throw new IOException("Stage pause could not be restored.");
        }

        public void Dispose() {
            if (loaded) { retro_unload_game(); loaded = false; }
            if (initialized) { retro_deinit(); initialized = false; }
            if (gpu != null) gpu.Dispose();
            if (Image != null) { Image.Dispose(); Image = null; }
            if (cartridge != IntPtr.Zero) { Marshal.FreeHGlobal(cartridge); cartridge = IntPtr.Zero; }
            foreach (var pointer in strings) Marshal.FreeHGlobal(pointer);
            strings.Clear();
        }

        internal static int Host(string[] args) {
            // Arguments are executable-owned paths, not game scripts.
            try {
                using (var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut)) {
                    pipe.Connect(15000);
                    using (var reader = new BinaryReader(pipe))
                    using (var writer = new BinaryWriter(pipe))
                    using (var engine = new GoldEngine(args[2], args[3], true)) {
                        while (true) {
                            int command = reader.ReadInt32();
                            if (command == 2) break;
                            if (command == 3) {
                                string path=reader.ReadString(),name=reader.ReadString(),cancel=reader.ReadString();
                                int duration=reader.ReadInt32();bool effects=reader.ReadBoolean();
                                try {
                                    GoldStageExport.Save(engine,path,name,duration,effects,()=>File.Exists(cancel),
                                        (percent,message)=>{writer.Write(0);writer.Write(percent);writer.Write(message);writer.Flush();});
                                    writer.Write(1);writer.Write(100);writer.Write("Stage exported");
                                } catch(Exception error) {writer.Write(-1);writer.Write(0);writer.Write(error.Message);}
                                writer.Flush();continue;
                            }
                            if (command == 1) engine.Load(reader.ReadString());
                            int scale = reader.ReadInt32(), count = reader.ReadInt32();
                            bool free = reader.ReadBoolean(), fighters = reader.ReadBoolean(), hud = reader.ReadBoolean(), particles = reader.ReadBoolean();
                            var camera = new float[6];
                            for (int i = 0; i < 6; i++) camera[i] = reader.ReadSingle();
                            engine.Run(count, free, fighters, hud, particles, camera, scale);
                            writer.Write(0x4B495354);
                            foreach (float value in engine.CurrentCamera()) writer.Write(value);
                            int width = engine.Image == null ? 320*scale : engine.Image.Width;
                            int height = engine.Image == null ? 240*scale : engine.Image.Height;
                            writer.Write(width); writer.Write(height);
                            byte[] bytes = new byte[width*height*4];
                            if (engine.Image != null) {
                                var bits = engine.Image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                                try { Marshal.Copy(bits.Scan0, bytes, 0, bytes.Length); }
                                finally { engine.Image.UnlockBits(bits); }
                            }
                            writer.Write(bytes);
                            writer.Flush();
                        }
                    }
                }
                return 0;
            } catch (Exception error) {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ki-stage-" + args[1] + ".log"), error.ToString()); } catch (IOException) { }
                return 1;
            }
        }

        static int Difference(Bitmap first, Bitmap second) {
            int changed = 0;
            for (int y = 0; y < 240; y++) for (int x = 0; x < 320; x++)
                if (first.GetPixel(x, y).ToArgb() != second.GetPixel(x, y).ToArgb()) changed++;
            return changed;
        }

        internal static int TestRendering(Library library, string folder) {
            string work = Path.GetFullPath(Path.Combine(folder, "..", "work", "stage-render-tests"));
            Directory.CreateDirectory(work);
            var log = new List<string>();
            string report = Path.Combine(work, "results.txt");
            try {
                var stages = library.Read(2).Where(asset => asset.stage != null).OrderBy(asset => asset.stage.index).ToArray();
                using (var engine = new GoldEngine(library.FilePath(2, "stages/game.z64"), Path.Combine(folder, "runtime", Core), true)) {
                    foreach (var stage in stages) {
                        engine.Load(library.FilePath(2, stage.stage.state));
                        engine.Run(12, false, false, false, true, stage.stage.camera);
                        if (engine.Image == null) throw new Exception("No frame for " + stage.name);
                        engine.Image.Save(Path.Combine(work, stage.id + "-clean.png"), ImageFormat.Png);
                        if (stage.stage.index == 0) {
                            double red = 0;
                            for (int y = 185; y < 200; y++) for (int x = 45; x < 85; x++) red += engine.Image.GetPixel(x, y).R;
                            if (red / 600 < 155) throw new Exception("Hidden fighter left a ground shadow in Tiger Shrine.");
                        }
                        if (stage.stage.index == 12) {
                            int ui = 0, ghost = 0;
                            for (int y = 25; y < 65; y++) for (int x = 5; x < 310; x++) {
                                Color pixel = engine.Image.GetPixel(x, y);
                                if (pixel.R > 200 && pixel.G > 200 && pixel.B > 200) ui++;
                            }
                            for (int y = 90; y < 155; y++) for (int x = 125; x < 165; x++) {
                                Color pixel = engine.Image.GetPixel(x, y);
                                if (pixel.G > 55 && pixel.G > pixel.R*1.5 && pixel.G > pixel.B*1.5) ghost++;
                            }
                            if (ui > 10 || ghost > 5) throw new Exception("Dojo retained training UI or the moving fighter ghost: " + ui + "/" + ghost);
                            log.Add("Dojo training overlay and moving ghost are absent with HUD/fighters hidden.");
                        }
                        log.Add(stage.name + ": " + engine.Image.Width + " x " + engine.Image.Height + ", hidden fighters and HUD.");
                        File.WriteAllLines(report, log);
                    }
                    var dojo = stages.First(stage => stage.stage.index == 12);
                    foreach (int scale in new[] { 1, 2, 4, 2, 1 }) {
                        uint time = engine.Read(0x8004D162);
                        engine.Run(-8, true, false, false, true, dojo.stage.camera, scale);
                        engine.Image.Save(Path.Combine(work, "dojo-" + scale + "x.png"), ImageFormat.Png);
                        log.Add("Requested " + scale + "x: " + engine.Image.Width + " x " + engine.Image.Height +
                            ", VI raster " + engine.NativeRenderSize.Width + " x " + engine.NativeRenderSize.Height);
                        File.WriteAllLines(report, log);
                        if (engine.Image.Size != new Size(320*scale, 240*scale)) throw new Exception("Incorrect internal render resolution.");
                        if (engine.NativeRenderSize.Height < 237*scale) throw new Exception("The core did not rasterize at the requested resolution.");
                        if (engine.Read(0x8004D162) != time) throw new Exception("Paused resolution switching advanced stage time.");
                        using (var png = new Bitmap(Path.Combine(work, "dojo-" + scale + "x.png")))
                            if (png.Size != engine.Image.Size) throw new Exception("PNG export lost render resolution.");
                    }
                    engine.Run(12, true, true, true, true, dojo.stage.camera, 1);
                    engine.Image.Save(Path.Combine(work, "dojo-visible.png"), ImageFormat.Png);
                    int restoredUi = 0;
                    for (int y = 25; y < 65; y++) for (int x = 5; x < 310; x++) {
                        Color pixel = engine.Image.GetPixel(x, y);
                        if (pixel.R > 200 && pixel.G > 200 && pixel.B > 200) restoredUi++;
                    }
                    if (restoredUi < 40) throw new Exception("Dojo HUD could not be restored.");
                    log.Add("Fighter/HUD visibility restored after hiding; PNG resolution and paused switching passed.");
                }
                File.WriteAllLines(report, log);
                return 0;
            } catch (Exception error) {
                log.Add(error.ToString()); File.WriteAllLines(report, log); return 1;
            }
        }

        internal static int TestGpu(Library library, string folder) {
            string work = Path.GetFullPath(Path.Combine(folder, "..", "work", "stage-gpu-tests"));
            Directory.CreateDirectory(work);
            string report = Path.Combine(work, "results.txt");
            var log = new List<string>();
            try {
                using (var engine = new GoldEngine(library.FilePath(2, "stages/game.z64"), Path.Combine(folder, "runtime", Core), true)) {
                    log.Add("GPU: " + engine.gpu.Renderer); File.WriteAllLines(report, log);
                    foreach (var stage in library.Read(2).Where(asset => asset.stage != null).OrderBy(asset => asset.stage.index)) {
                        engine.Load(library.FilePath(2, stage.stage.state));
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        engine.Run(120, false, false, false, true, stage.stage.camera, 4);
                        clock.Restart();
                        engine.Run(120, false, false, false, true, stage.stage.camera, 4);
                        clock.Stop();
                        if (engine.Image == null) throw new Exception("No GPU frame.");
                        engine.Image.Save(Path.Combine(work, stage.id + ".png"), ImageFormat.Png);
                        log.Add(stage.name + ": " + engine.Image.Size + ", " + (120/clock.Elapsed.TotalSeconds).ToString("0.0") + " VI/s");
                        File.WriteAllLines(report, log);
                    }
                }
                var dojo = library.Read(2).First(asset => asset.stage != null && asset.stage.index == 12);
                using (var session = new StageSession(library.FilePath(2, dojo.stage.state),
                    library.FilePath(2, "stages/game.z64"), Path.Combine(folder, "runtime", Core), dojo.stage.camera)) {
                    lock (session.Gate) session.RenderScale = 4;
                    session.Refresh();
                    var deadline = System.Diagnostics.Stopwatch.StartNew();
                    while (deadline.Elapsed.TotalSeconds < 20) {
                        lock (session.Gate) {
                            if (session.Error != null) throw new Exception(session.Error);
                            if (session.Seconds >= 5 && session.FramesPerSecond >= 27) break;
                        }
                        System.Threading.Thread.Sleep(25);
                    }
                    lock (session.Gate) {
                        log.Add("Complete x4 viewer pipeline: " + session.FramesPerSecond.ToString("0.0") + " FPS.");
                        File.WriteAllLines(report, log);
                        if (session.Image == null || session.Image.Size != new Size(1280, 960) || session.FramesPerSecond < 27)
                            throw new Exception("The x4 viewer pipeline did not sustain native playback speed.");
                    }
                }
                return 0;
            } catch (Exception error) { log.Add(error.ToString()); File.WriteAllLines(report, log); return 1; }
        }

        internal static int Test(Library library, string folder) {
            string work = Path.GetFullPath(Path.Combine(folder, "..", "work", "stage-tests"));
            Directory.CreateDirectory(work);
            var log = new List<string>();
            try {
                var stages = library.Read(2).Where(asset => asset.stage != null).ToArray();
                if (stages.Length != 13) throw new Exception("Expected all 13 Gold stage entries.");
                using (var engine = new GoldEngine(library.FilePath(2, "stages/game.z64"),
                    Path.Combine(folder, "runtime", Core))) {
                    foreach (var stage in stages) {
                        string state = library.FilePath(2, stage.stage.state);
                        engine.Load(state);
                        engine.Run(4, false, false, false, true, stage.stage.camera);
                        if (engine.Image == null) throw new Exception(stage.name + ": no rendered frame.");
                        using (var first = (Bitmap)engine.Image.Clone()) {
                            engine.Image.Save(Path.Combine(work, stage.id + ".png"), ImageFormat.Png);
                            var camera = engine.CurrentCamera();
                            camera[0] += 250;
                            engine.Run(4, true, false, false, true, camera);
                            var actual = engine.CurrentCamera();
                            if (Math.Abs(actual[0] - camera[0]) > .01 || Math.Abs(actual[4] - camera[4]) > .01)
                                throw new Exception(stage.name + ": camera controller overwrote free view.");
                            int movement = Difference(first, engine.Image);
                            if (movement < 150) throw new Exception(stage.name + ": free camera did not move the scene.");
                            engine.Load(state);
                            engine.Run(244, false, false, false, true, stage.stage.camera);
                            int animation = Difference(first, engine.Image);
                            engine.Load(state);
                            uint before = engine.Read(0x8004D162);
                            engine.Run(-4, true, false, false, false, camera);
                            if (engine.Read(0x8004D162) != before) throw new Exception(stage.name + ": paused rendering advanced simulation.");
                            int paused = Difference(first, engine.Image);
                            if (paused < 150) throw new Exception(stage.name + ": paused camera did not render.");
                            if (new[] { 4, 7, 9 }.Contains(stage.stage.index)) {
                                engine.Load(state);
                                engine.Run(4, false, false, false, true, camera);
                                using (var effects = (Bitmap)engine.Image.Clone()) {
                                    engine.Load(state);
                                    engine.Run(4, false, false, false, false, camera);
                                    int difference = Difference(effects, engine.Image);
                                    if (difference < 20) throw new Exception(stage.name + ": particle visibility had no effect.");
                                    log.Add(stage.name + ": particle visibility passed (" + difference + " pixels).");
                                }
                            }
                            log.Add(stage.name + ": live frame, free camera (" + movement + " pixels), animation (" + animation +
                                " pixels), paused camera, and state switching passed.");
                        }
                    }
                    var maya = stages.First(asset => asset.stage.index == 9);
                    engine.Load(library.FilePath(2, maya.stage.state));
                    // Exceed one full 99-second match without resetting the scene.
                    engine.Run(6300, false, false, false, true, maya.stage.camera);
                    if ((engine.Read(0x8004A2D0) & 0x00FF0000) == 0)
                        throw new Exception("Stage ended during the continuous-play test.");
                    log.Add("105 seconds of continuous simulation retained the live stage.");
                }
                File.WriteAllLines(Path.Combine(work, "results.txt"), log);
                return 0;
            } catch (Exception error) {
                log.Add(error.ToString());
                File.WriteAllLines(Path.Combine(work, "results.txt"), log);
                return 1;
            }
        }
    }
}
