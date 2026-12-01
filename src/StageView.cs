using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KIViewer
{
    internal sealed class StageSession : IDisposable
    {
        public readonly object Gate = new object();
        public Bitmap Image;
        public float[] Camera;
        public float[] ArcadeCameraInfo;
        public float[] ArcadeFeatures;
        public bool Free, Fighters, Hud, Particles = true, Paused;
        public int RenderScale = 1;
        public string Error;
        public double Seconds;
        public double FramesPerSecond;
        public Action Changed;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly string state, rom, core;
        readonly bool arcade;
        double ClockRate { get { return arcade ? 58.9634 : 60; } }
        readonly NamedPipeServerStream pipe;
        volatile bool closed;
        bool dirty = true;
        int steps;
        StageExportJob export;

        public StageExportJob ExportGlb(string path,string name,int seconds,string cancelPath) {
            lock(Gate) {
                if(arcade) throw new InvalidOperationException("The arcade games contain raster stages, not original 3D stage meshes.");
                if(closed||Error!=null) throw new IOException(Error??"The stage renderer has closed.");
                if(export!=null) throw new InvalidOperationException("A stage export is already running.");
                export=new StageExportJob {Path=path,Name=name,Seconds=seconds,CancelPath=cancelPath,Particles=Particles};
                Wake();return export;
            }
        }

        public StageSession(string state, string rom, string core, float[] camera, bool arcade = false) {
            this.state = state; this.rom = rom; this.core = core;
            this.arcade = arcade;
            Camera = (float[])camera.Clone();
            string id = "ki-stage-" + Guid.NewGuid().ToString("N");
            pipe = new NamedPipeServerStream(id, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var thread = new Thread(() => Work(id)) { IsBackground = true, Name = "Gold stage renderer" };
            thread.Start();
        }

        void Wake() { try { if (!closed) wake.Set(); } catch (ObjectDisposedException) { } }
        public void Refresh() { lock (Gate) dirty = true; Wake(); }
        public void Step() { lock (Gate) { Paused = true; steps += 2; } Wake(); }

        void Work(string id) {
            Process process = null;
            try {
                if (!File.Exists(state) || !File.Exists(rom) || !File.Exists(core))
                    throw new IOException("Prepare the live stage library to view this scene.");
                string args = (arcade ? "--arcade-stage-host " : "--stage-host ") + id + " " + Quote(rom) + " " + Quote(core);
                process = Process.Start(new ProcessStartInfo(Application.ExecutablePath, args) {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                });
                // A bounded accept keeps a failed helper from leaving a waiting thread.
                var connection = pipe.BeginWaitForConnection(null, null);
                if (!connection.AsyncWaitHandle.WaitOne(15000)) throw new IOException("The stage renderer did not start.");
                pipe.EndWaitForConnection(connection);
                using (var reader = new BinaryReader(pipe))
                using (var writer = new BinaryWriter(pipe)) {
                    bool first = true;
                    var pacing = Stopwatch.StartNew();
                    var fpsClock = Stopwatch.StartNew();
                    int renderedFrames = 0;
                    double due = 0;
                    while (!closed) {
                        StageExportJob job;
                        lock(Gate) job=export;
                        if(job!=null&&!first) {
                            writer.Write(3);writer.Write(job.Path);writer.Write(job.Name);writer.Write(job.CancelPath);
                            writer.Write(job.Seconds);writer.Write(job.Particles);writer.Flush();
                            while(true) {
                                int result=reader.ReadInt32();job.Percent=reader.ReadInt32();job.Message=reader.ReadString();
                                if(result!=0) {job.Error=result<0?job.Message:null;job.Done=true;break;}
                            }
                            lock(Gate) export=null;
                            due=pacing.Elapsed.TotalSeconds;fpsClock.Restart();renderedFrames=0;
                            continue;
                        }
                        int advance, scale;
                        bool free, fighters, hud, particles;
                        float[] camera;
                        lock (Gate) {
                            if (Paused && !dirty && steps == 0) advance = 0;
                            else advance = Paused ? (steps > 0 ? 2 : -4) : 2;
                            if (steps > 0) steps -= 2;
                            dirty = false;
                            free = Free; fighters = Fighters; hud = Hud; particles = Particles;
                            camera = (float[])Camera.Clone();
                            scale = RenderScale;
                        }
                        if (advance == 0) { wake.WaitOne(100); due = pacing.Elapsed.TotalSeconds; fpsClock.Restart(); renderedFrames = 0; continue; }
                        writer.Write(first ? 1 : 0);
                        if (first) writer.Write(state);
                        writer.Write(scale);
                        writer.Write(advance);
                        writer.Write(free); writer.Write(fighters); writer.Write(hud); writer.Write(particles);
                        foreach (float value in camera) writer.Write(value);
                        writer.Flush();
                        if (reader.ReadInt32() != 0x4B495354) throw new IOException("Invalid stage renderer response.");
                        var current = new float[6];
                        for (int i = 0; i < 6; i++) current[i] = reader.ReadSingle();
                        float[] features=null;
                        if(arcade) {features=new float[5];for(int i=0;i<5;i++) features[i]=reader.ReadSingle();}
                        int width = reader.ReadInt32(), height = reader.ReadInt32();
                        if (width < 1 || height < 1 || width > 4096 || height > 4096)
                            throw new IOException("Invalid stage render size.");
                        byte[] pixels = reader.ReadBytes(width*height*4);
                        if (pixels.Length != width*height*4) throw new IOException("The stage renderer stopped.");
                        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                        var bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                        try { Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length); }
                        finally { bitmap.UnlockBits(bits); }
                        lock (Gate) {
                            if (closed) { bitmap.Dispose(); break; }
                            if (Image != null) Image.Dispose();
                            Image = bitmap;
                            if(arcade) {ArcadeCameraInfo=current;ArcadeFeatures=features;}
                            else if (!Free) Camera = current;
                            if (advance > 0) Seconds += advance / ClockRate;
                            renderedFrames++;
                            if (fpsClock.Elapsed.TotalSeconds >= 1) {
                                FramesPerSecond = renderedFrames/fpsClock.Elapsed.TotalSeconds;
                                renderedFrames = 0; fpsClock.Restart();
                            }
                        }
                        if (Changed != null) Changed();
                        first = false;
                        due += Math.Max(0, advance) / ClockRate;
                        double delay = due - pacing.Elapsed.TotalSeconds;
                        if (delay > 0) wake.WaitOne(Math.Min(100, (int)(delay*1000)));
                        else if (delay < -.25) due = pacing.Elapsed.TotalSeconds;
                    }
                }
            } catch (Exception error) {
                if (!closed) {
                    string message = error.Message;
                    string report = Path.Combine(Path.GetTempPath(), "ki-stage-" + id + ".log");
                    try {
                        if (process != null) process.WaitForExit(500);
                        if (File.Exists(report)) message = File.ReadAllLines(report)[0];
                    } catch (IOException) { }
                    lock (Gate) Error = message;
                    if (Changed != null) Changed();
                }
            } finally {
                lock(Gate) if(export!=null) {export.Error=Error??"The stage renderer stopped during export.";export.Done=true;export=null;}
                pipe.Dispose();
                if (process != null) {
                    try { if (!process.WaitForExit(1000)) process.Kill(); } catch (InvalidOperationException) { }
                    process.Dispose();
                }
                wake.Dispose();
            }
        }

        static string Quote(string value) { return "\"" + value.Replace("\"", "") + "\""; }
        public Bitmap Capture() { lock (Gate) return Image == null ? null : (Bitmap)Image.Clone(); }
        public void Dispose() {
            closed = true;
            pipe.Dispose();
            try { wake.Set(); } catch (ObjectDisposedException) { }
            lock (Gate) { if (Image != null) { Image.Dispose(); Image = null; } }
        }
    }

    internal sealed class StageView : Control
    {
        public StageSession Session;
        int pixelScale;
        public int PixelScale {
            get { return pixelScale; }
            set { pixelScale = value; ResetArcadeView(); UpdateResolution(); Invalidate(); }
        }
        public int RenderScale {
            get { return PixelScale > 0 ? PixelScale : Math.Min(Width/320f, Height/240f) > 2 ? 4 : 2; }
        }
        public Action CameraChanged;
        public Action FrameChanged;
        Point drag;
        MouseButtons button;
        double cx, cy, cz, distance, pitch, yaw, roll;
        bool orbitReady;
        bool arcadeStage;
        float arcadeZoom=1;
        PointF arcadePan;

        public StageView() {
            DoubleBuffered = true; ResizeRedraw = true; BackColor = Preview.Back;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleName = "3D stage viewport";
        }

        public void Open(Library library, int game, Asset asset) {
            Close();
            if (asset == null || asset.stage == null) return;
            bool arcade = asset.stage.engine == "arcade";
            arcadeStage = arcade;
            AccessibleName = arcade ? "2D arcade stage viewport" : "3D stage viewport";
            ResetArcadeView();
            var session = new StageSession(library.FilePath(game, asset.stage.state),
                library.FilePath(game, arcade ? (game == 0 ? "stages/ki1.u98" : "stages/ki2.u98") : "stages/game.z64"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime", arcade ? "ki_arcade.dll" : "parallel_n64_libretro.dll"),
                asset.stage.camera, arcade);
            Session = session;
            UpdateResolution();
            session.Changed = () => {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke((Action)(() => { if (Session == session) { Invalidate(); if (FrameChanged != null) FrameChanged(); } })); }
                catch (InvalidOperationException) { }
            };
            orbitReady = false;
            Invalidate();
        }

        public void Close() { if (Session != null) { Session.Changed = null; Session.Dispose(); Session = null; } }
        void UpdateResolution() {
            var session = Session;
            if (session == null) return;
            lock (session.Gate) session.RenderScale = RenderScale;
            session.Refresh();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateResolution(); }
        public void UseCamera(bool free) {
            if (Session == null) return;
            if (arcadeStage) return;
            lock (Session.Gate) { Session.Free = free; orbitReady = false; }
            Session.Refresh();
        }
        public void ScrollStage(float position) {
            if(Session==null||!arcadeStage) return;
            lock(Session.Gate) {Session.Camera[0]=Math.Max(-1,Math.Min(1,position));Session.Free=true;}
            Session.Refresh();
        }
        public void SetStageHeight(float height) {
            if(Session==null||!arcadeStage) return;
            lock(Session.Gate) {
                var features=Session.ArcadeFeatures;
                if(features==null||features[0]==0) return;
                if(!Session.Free&&Session.ArcadeCameraInfo!=null) {
                    var info=Session.ArcadeCameraInfo;float range=info[3]-info[2];
                    Session.Camera[0]=range>0?Math.Max(-1,Math.Min(1,(info[1]-info[2])/range*2-1)):0;
                }
                Session.Camera[1]=Math.Max(features[1],Math.Min(features[2],height));Session.Free=true;
            }
            Session.Refresh();
        }
        public void SetBrokenWall(bool broken) {
            if(Session==null||!arcadeStage) return;
            lock(Session.Gate) {Session.Camera[2]=broken?1:0;}
            Session.Refresh();
        }
        void ScrollStageBy(float pixels) {
            if(Session==null) return;
            float position,range;
            lock(Session.Gate) {
                var info=Session.ArcadeCameraInfo;if(info==null) return;
                range=info[3]-info[2];if(range<=0) return;
                position=Session.Free?Session.Camera[0]:(info[1]-info[2])/range*2-1;
            }
            ScrollStage(position+pixels/range*2);
        }

        void ResetArcadeView() {arcadeZoom=1;arcadePan=PointF.Empty;Invalidate();}
        float ArcadeScale {get {return (PixelScale>0?PixelScale:Math.Min(Width/320f,Height/240f))*arcadeZoom;}}
        RectangleF ArcadeRectangle {
            get {float scale=ArcadeScale;return new RectangleF((Width-320*scale)/2+arcadePan.X,(Height-240*scale)/2+arcadePan.Y,320*scale,240*scale);}
        }
        void LimitArcadePan() {
            float scale=ArcadeScale;
            float x=Math.Max(0,(Width+320*scale)/2-32),y=Math.Max(0,(Height+240*scale)/2-32);
            arcadePan.X=Math.Max(-x,Math.Min(x,arcadePan.X));arcadePan.Y=Math.Max(-y,Math.Min(y,arcadePan.Y));
        }

        void OrbitStart() {
            if (Session == null || arcadeStage || orbitReady) return;
            float[] camera;
            lock (Session.Gate) { camera = (float[])Session.Camera.Clone(); Session.Free = true; }
            pitch = camera[3]*Math.PI/180; yaw = camera[4]*Math.PI/180; roll = camera[5];
            distance = Math.Max(500, Math.Min(4500, Math.Abs(camera[1]) / Math.Max(.12, Math.Abs(Math.Sin(pitch)))));
            cx = camera[0] + Math.Sin(yaw)*Math.Cos(pitch)*distance;
            cy = camera[1] - Math.Sin(pitch)*distance;
            cz = camera[2] - Math.Cos(yaw)*Math.Cos(pitch)*distance;
            orbitReady = true;
            if (CameraChanged != null) CameraChanged();
        }

        void UpdateCamera() {
            lock (Session.Gate) {
                Session.Camera = new[] { (float)(cx - Math.Sin(yaw)*Math.Cos(pitch)*distance),
                    (float)(cy + Math.Sin(pitch)*distance), (float)(cz + Math.Cos(yaw)*Math.Cos(pitch)*distance),
                    (float)(pitch*180/Math.PI), (float)(yaw*180/Math.PI), (float)roll };
            }
            Session.Refresh();
        }

        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e); Focus(); Capture = true; drag = e.Location; button = e.Button; OrbitStart();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); button = MouseButtons.None; Capture = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) {base.OnMouseCaptureChanged(e);if(!Capture) button=MouseButtons.None;}
        protected override void OnMouseDoubleClick(MouseEventArgs e) {
            base.OnMouseDoubleClick(e);if(arcadeStage&&e.Button==MouseButtons.Left) {ResetArcadeView();ScrollStage(0);SetStageHeight(0);}
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if (Session == null || button == MouseButtons.None) return;
            int dx = e.X - drag.X, dy = e.Y - drag.Y; drag = e.Location;
            if(arcadeStage) {
                if(button==MouseButtons.Left) {
                    if(dx!=0) ScrollStageBy(-dx/Math.Max(.125f,ArcadeScale));
                    if(dy!=0) {float height;lock(Session.Gate) height=Session.Camera[1];SetStageHeight(height+dy/Math.Max(.125f,ArcadeScale));}
                }
                else {arcadePan.X+=dx;arcadePan.Y+=dy;LimitArcadePan();Invalidate();}
                return;
            }
            OrbitStart();
            if (button == MouseButtons.Left) {
                yaw += dx * .006;
                pitch = Math.Max(-1.45, Math.Min(1.45, pitch + dy * .006));
            } else {
                double amount = distance * .0015;
                cx += (-dx*Math.Cos(yaw) + dy*Math.Sin(yaw)*Math.Sin(pitch))*amount;
                cy += dy*Math.Cos(pitch)*amount;
                cz += (-dx*Math.Sin(yaw) - dy*Math.Cos(yaw)*Math.Sin(pitch))*amount;
            }
            UpdateCamera();
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e); if (Session == null) return;
            if(arcadeStage) {
                float oldScale=ArcadeScale;if(oldScale<=0) return;
                var old=ArcadeRectangle;
                float nextScale=Math.Max(.125f,Math.Min(32,oldScale*(float)Math.Pow(1.18,e.Delta/120.0)));
                arcadeZoom*=nextScale/oldScale;
                arcadePan=new PointF(e.X-(e.X-old.X)*nextScale/oldScale-(Width-320*nextScale)/2,
                    e.Y-(e.Y-old.Y)*nextScale/oldScale-(Height-240*nextScale)/2);
                LimitArcadePan();Invalidate();return;
            }
            OrbitStart(); distance = Math.Max(20, Math.Min(20000, distance*Math.Pow(.85, e.Delta/120.0))); UpdateCamera();
        }
        protected override bool IsInputKey(Keys keyData) {
            if(arcadeStage) {var key=keyData&Keys.KeyCode;if(key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End) return true;}
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            base.OnKeyDown(e);if(!arcadeStage) return;
            if(e.KeyCode==Keys.Home) ScrollStage(-1);
            else if(e.KeyCode==Keys.End) ScrollStage(1);
            else if(e.KeyCode==Keys.Left) ScrollStageBy(-16);
            else if(e.KeyCode==Keys.Right) ScrollStageBy(16);
            else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down) {
                float height;lock(Session.Gate) height=Session.Camera[1];SetStageHeight(height+(e.KeyCode==Keys.Up?8:-8));
            }
            else return;
            e.Handled=e.SuppressKeyPress=true;
        }

        protected override void OnPaint(PaintEventArgs e) {
            if (Session == null) return;
            lock (Session.Gate) {
                if (Session.Image == null || Session.Error != null) {
                    TextRenderer.DrawText(e.Graphics, Session.Error ?? (arcadeStage?"Loading live arcade stage…":"Loading live 3D stage…"), Font, ClientRectangle,
                        ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                    return;
                }
                float scale = Math.Min(Width/320f, Height/240f);
                var rectangle = arcadeStage ? ArcadeRectangle : new RectangleF((Width - 320*scale)/2, (Height - 240*scale)/2, 320*scale, 240*scale);
                Exporter.PixelGraphics(e.Graphics);
                if (!arcadeStage && Session.Image.Width > rectangle.Width)
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                e.Graphics.DrawImage(Session.Image, rectangle);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) Close(); base.Dispose(disposing); }
    }
}
