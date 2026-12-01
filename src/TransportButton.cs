using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KIViewer
{
    internal enum TransportIcon { Previous, Play, Pause, Stop, Next }

    internal sealed class TransportButton : Button
    {
        TransportIcon icon;

        public TransportIcon Icon {
            get { return icon; }
            set {
                icon = value;
                AccessibleName = value == TransportIcon.Previous ? "Previous frame" :
                    value == TransportIcon.Next ? "Next frame" : value.ToString();
                Invalidate();
            }
        }

        public TransportButton(TransportIcon icon) {
            Icon = icon;
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var graphics = e.Graphics;
            var state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TranslateTransform(ClientSize.Width / 2f, ClientSize.Height / 2f);
            float scale = Math.Min(ClientSize.Width, ClientSize.Height) / 36f;
            graphics.ScaleTransform(scale, scale);
            using (var ink = new SolidBrush(Enabled ? ForeColor : Color.FromArgb(123, 135, 151))) {
                switch (Icon) {
                    case TransportIcon.Pause:
                        graphics.FillRectangle(ink, -6, -7, 4, 14);
                        graphics.FillRectangle(ink, 2, -7, 4, 14);
                        break;
                    case TransportIcon.Stop:
                        graphics.FillRectangle(ink, -6, -6, 12, 12);
                        break;
                    case TransportIcon.Play:
                        DrawTriangle(graphics, ink, -5, 7);
                        break;
                    case TransportIcon.Previous:
                        graphics.ScaleTransform(-1, 1);
                        goto case TransportIcon.Next;
                    case TransportIcon.Next:
                        DrawTriangle(graphics, ink, -8, 3);
                        graphics.FillRectangle(ink, 5, -7, 3, 14);
                        break;
                }
            }
            graphics.Restore(state);
        }

        static void DrawTriangle(Graphics graphics, Brush brush, int left, int tip) {
            graphics.FillPolygon(brush, new[] { new Point(left, -7), new Point(tip, 0), new Point(left, 7) });
        }
    }
}
