using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KIViewer
{
    // Private GPU surface on the emulator thread; it never displays a window.
    internal sealed class GlStageContext : IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void ContextCallback();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate UIntPtr FramebufferCallback();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr AddressCallback(IntPtr name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr CreateContextCallback(IntPtr dc, IntPtr share, int[] attributes);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BindFramebufferCallback(uint target, uint buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GenerateCallback(int count, out uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void AttachTextureCallback(uint target, uint attachment, uint textureTarget, uint texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void StorageCallback(uint target, uint format, int width, int height);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void AttachBufferCallback(uint target, uint attachment, uint bufferTarget, uint buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint StatusCallback(uint target);
        [StructLayout(LayoutKind.Sequential)]
        struct Hardware {
            public uint Type;
            public IntPtr Reset, Framebuffer, Address;
            [MarshalAs(UnmanagedType.I1)] public bool Depth;
            [MarshalAs(UnmanagedType.I1)] public bool Stencil;
            [MarshalAs(UnmanagedType.I1)] public bool BottomLeft;
            public uint Major, Minor;
            [MarshalAs(UnmanagedType.I1)] public bool Cache;
            public IntPtr Destroy;
            [MarshalAs(UnmanagedType.I1)] public bool Debug;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PixelFormatDescriptor {
            public ushort Size, Version;
            public uint Flags;
            public byte Type, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift;
            public byte AccumBits, AccumRed, AccumGreen, AccumBlue, AccumAlpha, DepthBits, StencilBits, AuxBuffers, Layer, Reserved;
            public uint LayerMask, VisibleMask, DamageMask;
        }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormatDescriptor format);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr dc, int index, ref PixelFormatDescriptor format);
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr context);
        [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string name);
        [DllImport("opengl32.dll")] static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll")] static extern void glReadBuffer(uint buffer);
        [DllImport("opengl32.dll")] static extern void glPixelStorei(uint name, int value);
        [DllImport("opengl32.dll")] static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, IntPtr pixels);
        [DllImport("opengl32.dll")] static extern void glGenTextures(int count, out uint value);
        [DllImport("opengl32.dll")] static extern void glBindTexture(uint target, uint texture);
        [DllImport("opengl32.dll")] static extern void glTexImage2D(uint target, int level, int format, int width, int height, int border, uint inputFormat, uint type, IntPtr pixels);
        [DllImport("opengl32.dll")] static extern void glTexParameteri(uint target, uint name, int value);

        readonly NativeWindow window = new NativeWindow();
        readonly FramebufferCallback framebuffer;
        readonly AddressCallback address;
        readonly IntPtr module;
        IntPtr dc, context;
        ContextCallback reset, destroy;
        BindFramebufferCallback bind;
        uint output;
        public readonly string Renderer;

        public GlStageContext() {
            window.CreateHandle(new CreateParams { Caption = "KI stage render surface", Style = unchecked((int)0x80000000), Width = 320, Height = 240 });
            dc = GetDC(window.Handle);
            var pixel = new PixelFormatDescriptor { Size = (ushort)Marshal.SizeOf(typeof(PixelFormatDescriptor)), Version = 1,
                Flags = 0x25, ColorBits = 32, DepthBits = 24, StencilBits = 8 };
            int format = ChoosePixelFormat(dc, ref pixel);
            if (format == 0 || !SetPixelFormat(dc, format, ref pixel)) throw new IOException("GPU pixel format is unavailable.");
            context = wglCreateContext(dc);
            if (context == IntPtr.Zero || !wglMakeCurrent(dc, context)) throw new IOException("GPU context is unavailable.");
            var createAddress = wglGetProcAddress("wglCreateContextAttribsARB");
            if (createAddress != IntPtr.Zero) {
                var create = (CreateContextCallback)Marshal.GetDelegateForFunctionPointer(createAddress, typeof(CreateContextCallback));
                var next = create(dc, IntPtr.Zero, new[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 });
                if (next != IntPtr.Zero) { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(context); context = next; wglMakeCurrent(dc, context); }
            }
            module = LoadLibrary("opengl32.dll");
            Renderer = Marshal.PtrToStringAnsi(glGetString(0x1F01));
            if (String.IsNullOrEmpty(Renderer) || Renderer.IndexOf("GDI Generic", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new IOException("A hardware OpenGL driver is required for GPU stage rendering.");
            framebuffer = () => (UIntPtr)output;
            address = pointer => Find(Marshal.PtrToStringAnsi(pointer));
            var bindAddress = Find("glBindFramebuffer");
            if (bindAddress != IntPtr.Zero) bind = (BindFramebufferCallback)Marshal.GetDelegateForFunctionPointer(bindAddress, typeof(BindFramebufferCallback));
            var generate = (GenerateCallback)Marshal.GetDelegateForFunctionPointer(Find("glGenFramebuffers"), typeof(GenerateCallback));
            generate(1, out output);
            bind(0x8D40, output);
            uint texture;
            glGenTextures(1, out texture); glBindTexture(0x0DE1, texture);
            glTexParameteri(0x0DE1, 0x2801, 0x2600); glTexParameteri(0x0DE1, 0x2800, 0x2600);
            glTexImage2D(0x0DE1, 0, 0x8058, 1280, 960, 0, 0x80E1, 0x1401, IntPtr.Zero);
            var attach = (AttachTextureCallback)Marshal.GetDelegateForFunctionPointer(Find("glFramebufferTexture2D"), typeof(AttachTextureCallback));
            attach(0x8D40, 0x8CE0, 0x0DE1, texture, 0);
            var genDepth = (GenerateCallback)Marshal.GetDelegateForFunctionPointer(Find("glGenRenderbuffers"), typeof(GenerateCallback));
            uint depth; genDepth(1, out depth);
            var bindDepth = (BindFramebufferCallback)Marshal.GetDelegateForFunctionPointer(Find("glBindRenderbuffer"), typeof(BindFramebufferCallback));
            bindDepth(0x8D41, depth);
            var storage = (StorageCallback)Marshal.GetDelegateForFunctionPointer(Find("glRenderbufferStorage"), typeof(StorageCallback));
            storage(0x8D41, 0x88F0, 1280, 960);
            var attachDepth = (AttachBufferCallback)Marshal.GetDelegateForFunctionPointer(Find("glFramebufferRenderbuffer"), typeof(AttachBufferCallback));
            attachDepth(0x8D40, 0x821A, 0x8D41, depth);
            var status = (StatusCallback)Marshal.GetDelegateForFunctionPointer(Find("glCheckFramebufferStatus"), typeof(StatusCallback));
            if (status(0x8D40) != 0x8CD5) throw new IOException("GPU stage framebuffer is incomplete.");
        }

        IntPtr Find(string name) {
            IntPtr result = wglGetProcAddress(name);
            if (result == IntPtr.Zero || result.ToInt64() == 1 || result.ToInt64() == 2 || result.ToInt64() == 3 || result.ToInt64() == -1)
                result = GetProcAddress(module, name);
            return result;
        }
        public bool Negotiate(IntPtr data) {
            var hardware = (Hardware)Marshal.PtrToStructure(data, typeof(Hardware));
            if (hardware.Type != 1 && hardware.Type != 3) return false;
            hardware.Framebuffer = Marshal.GetFunctionPointerForDelegate(framebuffer);
            hardware.Address = Marshal.GetFunctionPointerForDelegate(address);
            if (hardware.Reset != IntPtr.Zero) reset = (ContextCallback)Marshal.GetDelegateForFunctionPointer(hardware.Reset, typeof(ContextCallback));
            if (hardware.Destroy != IntPtr.Zero) destroy = (ContextCallback)Marshal.GetDelegateForFunctionPointer(hardware.Destroy, typeof(ContextCallback));
            Marshal.StructureToPtr(hardware, data, false);
            return true;
        }
        public void Reset() { if (reset == null) throw new IOException("GPU renderer did not negotiate a context."); reset(); }
        public void Resize(int width, int height) { SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, width, height, 0x16); }
        public Bitmap Capture(int width, int height) {
            if (bind != null) bind(0x8D40, output);
            glReadBuffer(0x8CE0);
            glPixelStorei(0x0D05, 4);
            glPixelStorei(0x0D02, 0);
            glPixelStorei(0x0D03, 0);
            glPixelStorei(0x0D04, 0);
            var image = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { glReadPixels(0, 0, width, height, 0x80E1, 0x1401, bits.Scan0); }
            finally { image.UnlockBits(bits); }
            image.RotateFlip(RotateFlipType.RotateNoneFlipY);
            return image;
        }
        public void Dispose() {
            // The core releases its GL resources during retro_deinit. Destroy
            // this private surface's context after that teardown has finished.
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (context != IntPtr.Zero) { wglDeleteContext(context); context = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { ReleaseDC(window.Handle, dc); dc = IntPtr.Zero; }
            window.DestroyHandle();
        }
    }
}
