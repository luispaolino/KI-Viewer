using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace KIViewer
{
    internal sealed class Preview : Control
    {
        const int Inset = 16;
        public static readonly Color Back = Color.FromArgb(16, 18, 23);
        public static readonly Color Line = Color.FromArgb(55, 62, 74);
        public static readonly Color Accent = Color.FromArgb(117, 208, 247);
        public Asset Asset;
        public Clip Clip;
        public bool ShowSheet;
        public SheetLayout Sheet;
        public int Selected;
        public int PixelScale;
        public bool Checker = true;
        public Func<int, Bitmap> LoadImage;
        public Action<int> SelectFrame;
        public Action<int, Point> SpriteMenuRequested;
        public string MessageTitle, MessageBody;
        readonly VScrollBar sheetScroll = new VScrollBar {
            Dock = DockStyle.Right, Visible = false, TabStop = false, AccessibleName = "Sprite sheet scroll"
        };
        private float zoom = 1;
        private PointF pan;
        private Point drag;
        private MouseButtons dragButton;
        private bool rightClickPending;

        public Preview() {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Back;
            SetStyle(ControlStyles.Selectable, true);
            sheetScroll.Scroll += (s, e) => { pan.Y = -e.NewValue; Invalidate(); };
            Controls.Add(sheetScroll);
        }

        bool HasSheet { get { return ShowSheet && Sheet != null; } }

        Rectangle Canvas {
            get { return new Rectangle(0, 0, Math.Max(0, Width - (HasSheet ? sheetScroll.Width : 0)), Height); }
        }

        public void ResetView() {
            zoom = 1;
            pan = PointF.Empty;
            UpdateSheetScroll();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (sheetScroll != null) UpdateSheetScroll();
        }

        void UpdateSheetScroll() {
            if (!HasSheet) {
                sheetScroll.Hide();
                return;
            }

            var scene = new Rectangle(Point.Empty, Sheet.Size);
            float scale = Fitted(scene) * zoom;
            var canvas = Canvas;
            int width = Math.Max(1, canvas.Width - 2 * Inset);
            int height = Math.Max(1, canvas.Height - 2 * Inset);
            int contentHeight = (int)Math.Ceiling(scene.Height * scale);
            int scrollLimit = Math.Max(0, contentHeight - height);
            pan.X = Math.Max(Math.Min(0, width - scene.Width * scale), Math.Min(0, pan.X));
            pan.Y = Math.Max(-scrollLimit, Math.Min(0, pan.Y));
            sheetScroll.Maximum = Math.Max(0, contentHeight - 1);
            sheetScroll.LargeChange = height;
            sheetScroll.SmallChange = Math.Max(1, (int)(Sheet.CellHeight * scale / 3));
            sheetScroll.Value = (int)Math.Round(-pan.Y);
            sheetScroll.Visible = scrollLimit > 0;
        }

        public void RevealSheetFrame(int index) {
            if (!HasSheet) return;
            var scene = new Rectangle(Point.Empty, Sheet.Size);
            float scale = Fitted(scene) * zoom;
            var cell = Project(Sheet.Cell(index), TopLeft(scene, scale), scale);
            var canvas = Canvas;
            pan.X += RevealOffset(cell.Left, cell.Right, canvas.Width);
            pan.Y += RevealOffset(cell.Top, cell.Bottom, canvas.Height);
            UpdateSheetScroll();
            Invalidate();
        }

        static float RevealOffset(float start, float end, int extent) {
            if (start < Inset || end - start > extent - 2 * Inset) return Inset - start;
            return Math.Min(0, extent - Inset - end);
        }

        Rectangle World() {
            if (HasSheet) return new Rectangle(Point.Empty, Sheet.Size);
            if (Asset == null || Asset.frames.Length == 0) return Rectangle.Empty;
            if (Clip != null) return Exporter.Bounds(Asset, Clip);
            var frame = Asset.frames[Selected];
            return new Rectangle(frame.x, frame.y, frame.width, frame.height);
        }

        Rectangle Space() {
            var world = World();
            return !world.IsEmpty && PixelScale != 0 && !ShowSheet ? new Rectangle(0, 0, 320, 240) : world;
        }

        float Fitted(Rectangle scene) {
            if (PixelScale != 0) return PixelScale;
            var canvas = Canvas;
            int visibleHeight = HasSheet ? Sheet.CellHeight : scene.Height;
            return Math.Max(0.01f, Math.Min((canvas.Width - 2f * Inset) / scene.Width,
                (canvas.Height - 2f * Inset) / visibleHeight));
        }

        PointF TopLeft(Rectangle scene, float scale) {
            var canvas = Canvas;
            float x = (canvas.Width - scene.Width * scale) / 2;
            float y = (canvas.Height - scene.Height * scale) / 2;
            if (HasSheet) {
                x = Math.Max(Inset, x);
                y = Math.Max(Inset, y);
            }
            return new PointF((float)Math.Floor(x + pan.X), (float)Math.Floor(y + pan.Y));
        }

        static RectangleF Project(Rectangle rect, PointF offset, float scale) {
            return new RectangleF(offset.X + rect.X * scale, offset.Y + rect.Y * scale,
                rect.Width * scale, rect.Height * scale);
        }

        protected override void OnPaint(PaintEventArgs e) {
            var scene = Space();
            if (scene.IsEmpty) {
                DrawMessage(e.Graphics);
                return;
            }

            var g = e.Graphics;
            Exporter.PixelGraphics(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float scale = Fitted(scene) * zoom;
            var topLeft = TopLeft(scene, scale);
            var viewport = Project(new Rectangle(Point.Empty, scene.Size), topLeft, scale);
            var area = RectangleF.Intersect(viewport, Canvas);
            if (area.IsEmpty) return;
            try {
                g.SetClip(area);
                DrawBackground(g, area, topLeft);
                if (HasSheet)
                    DrawSheet(g, scale, topLeft);
                else
                    DrawFrame(g, scene, scale, topLeft);
                g.ResetClip();
                using (var pen = new Pen(Line)) g.DrawRectangle(pen, viewport.X, viewport.Y, viewport.Width, viewport.Height);
            } catch (System.IO.IOException ex) {
                g.ResetClip();
                TextRenderer.DrawText(g, ex.Message, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            } catch (ArgumentException) {
                g.ResetClip();
                TextRenderer.DrawText(g, "The selected image could not be loaded.", Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        void DrawBackground(Graphics g, RectangleF area, PointF topLeft) {
            using (var dark = new SolidBrush(Color.FromArgb(25, 28, 35)))
                g.FillRectangle(dark, area);
            if (!Checker) return;
            const int size = 12;
            var startX = (int)Math.Floor((area.Left - topLeft.X) / size);
            var startY = (int)Math.Floor((area.Top - topLeft.Y) / size);
            using (var light = new SolidBrush(Color.FromArgb(35, 39, 47))) {
                for (int y = startY; topLeft.Y + y * size < area.Bottom; y++)
                    for (int x = startX; topLeft.X + x * size < area.Right; x++)
                        if (((x + y) & 1) == 0) g.FillRectangle(light, topLeft.X + x * size, topLeft.Y + y * size, size, size);
            }
        }

        void DrawSheet(Graphics g, float scale, PointF topLeft) {
            var clip = g.ClipBounds;
            float rowHeight = Sheet.CellHeight * scale;
            int first = Math.Max(0, (int)Math.Floor((clip.Top - topLeft.Y) / rowHeight)) * Sheet.Columns;
            int end = Math.Min(Sheet.Count, (int)Math.Ceiling((clip.Bottom - topLeft.Y) / rowHeight) * Sheet.Columns);
            using (var border = new Pen(Line))
            using (var selection = new Pen(Accent, 2))
            using (var text = new SolidBrush(Color.FromArgb(192, 205, 219)))
            using (var font = new Font("Consolas", 9, GraphicsUnit.Pixel)) {
                for (int i = first; i < end; i++) {
                    var cell = Project(Sheet.Cell(i), topLeft, scale);
                    if (!clip.IntersectsWith(cell)) continue;
                    var image = Project(Sheet.Image(i, Asset.frames[i]), topLeft, scale);
                    g.DrawImage(LoadImage(i), image);
                    if (scale > 0.55f) g.DrawString((i + 1).ToString("D3"), font, text, cell.X + 4, cell.Bottom - 13 * scale);
                    g.DrawRectangle(i == Selected ? selection : border, cell.X, cell.Y, cell.Width, cell.Height);
                }
            }
        }

        void DrawFrame(Graphics g, Rectangle scene, float scale, PointF topLeft) {
            g.DrawImage(LoadImage(Selected), Project(FrameRectangle(scene), topLeft, scale));
        }

        Rectangle FrameRectangle(Rectangle scene) {
            var frame = Asset.frames[Selected];
            var world = World();
            int shiftX = (scene.Width - world.Width) / 2 - world.X;
            int shiftY = (scene.Height - world.Height) / 2 - world.Y;
            return new Rectangle(frame.x + shiftX, frame.y + shiftY, frame.width, frame.height);
        }

        void DrawMessage(Graphics g) {
            var bounds = new Rectangle(30, Math.Max(18, Height / 2 - 43), Math.Max(1, Width - 60), 38);
            using (var title = new Font(Font.FontFamily, 15, FontStyle.Bold))
                TextRenderer.DrawText(g, MessageTitle ?? "", title, bounds, Color.FromArgb(221, 232, 243), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            bounds.Y += 42;
            bounds.Height = Math.Max(1, Height - bounds.Y);
            TextRenderer.DrawText(g, MessageBody ?? "", Font, bounds, Color.FromArgb(147, 163, 183), TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }

        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            var scene = Space();
            if (scene.IsEmpty || (PixelScale != 0 && !ShowSheet)) return;
            var prev = zoom;
            var center = TopLeft(scene, Fitted(scene) * prev);
            var fitted = Fitted(scene);
            zoom = Math.Max(0.14f, Math.Min(16f / fitted, zoom * (float)Math.Pow(1.18, e.Delta / 120.0)));
            var next = TopLeft(scene, fitted * zoom);
            pan.X += e.X - next.X - (e.X - center.X) * zoom / prev;
            pan.Y += e.Y - next.Y - (e.Y - center.Y) * zoom / prev;
            UpdateSheetScroll();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right) {
                dragButton = e.Button;
                rightClickPending = e.Button == MouseButtons.Right;
                drag = e.Location;
                Capture = true;
                return;
            }
            if (e.Button != MouseButtons.Left || !ShowSheet || SelectFrame == null) return;
            int index = FrameAt(e.Location);
            if (index >= 0) SelectFrame(index);
        }

        internal int FrameAt(Point location) {
            if (Asset == null || Asset.frames.Length == 0 || !Canvas.Contains(location)) return -1;
            var scene = Space();
            var scale = Fitted(scene) * zoom;
            var start = TopLeft(scene, scale);
            float x = (location.X - start.X) / scale;
            float y = (location.Y - start.Y) / scale;
            if (x < 0 || y < 0 || x >= scene.Width || y >= scene.Height) return -1;
            if (!ShowSheet) return FrameRectangle(scene).Contains((int)x, (int)y) ? Selected : -1;
            if (Sheet == null) return -1;
            int index = (int)(x / Sheet.CellWidth) + (int)(y / Sheet.CellHeight) * Sheet.Columns;
            return index < Sheet.Count ? index : -1;
        }

        bool WithinClickDistance(Point location) {
            var size = SystemInformation.DragSize;
            return new Rectangle(drag.X - size.Width / 2, drag.Y - size.Height / 2,
                size.Width, size.Height).Contains(location);
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if (dragButton == MouseButtons.None || (rightClickPending && WithinClickDistance(e.Location))) return;
            rightClickPending = false;
            pan.X += e.X - drag.X;
            pan.Y += e.Y - drag.Y;
            drag = e.Location;
            UpdateSheetScroll();
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if (e.Button != dragButton) return;
            bool requestMenu = rightClickPending && WithinClickDistance(e.Location);
            dragButton = MouseButtons.None;
            rightClickPending = false;
            Capture = false;
            if (requestMenu && SpriteMenuRequested != null) {
                int index = FrameAt(e.Location);
                if (index >= 0) SpriteMenuRequested(index, e.Location);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e) {
            base.OnMouseCaptureChanged(e);
            if (!Capture) {
                dragButton = MouseButtons.None;
                rightClickPending = false;
            }
        }
    }
}
