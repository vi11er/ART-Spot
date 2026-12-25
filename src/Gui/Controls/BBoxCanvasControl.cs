using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DetectorQALab;

namespace DetectorQALab.Gui.Controls
{
    public sealed class BBoxCanvasControl : Control
    {
        private static readonly IBrush RedStrokeBrush = new SolidColorBrush(Color.Parse("#EF4444"));
        private static readonly IBrush LabelBgBrush = new SolidColorBrush(Color.FromArgb(230, 185, 28, 28));
        private static readonly Typeface LabelTypeface = new Typeface("Consolas", FontStyle.Normal, FontWeight.Bold);

        private Bitmap? _image;
        private BBoxInfo? _bbox;
        private bool _showBox = true;

        public void SetData(Bitmap? image, BBoxInfo? bbox, bool showBox)
        {
            _image = image;
            _bbox = bbox;
            _showBox = showBox;
            InvalidateVisual();
        }

        public void SetShowBox(bool showBox)
        {
            _showBox = showBox;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if (_image == null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

            double imgW = _image.PixelSize.Width;
            double imgH = _image.PixelSize.Height;
            if (imgW <= 0 || imgH <= 0) return;

            double scale = Math.Min(Bounds.Width / imgW, Bounds.Height / imgH);
            double drawW = imgW * scale;
            double drawH = imgH * scale;
            double ox = (Bounds.Width - drawW) * 0.5;
            double oy = (Bounds.Height - drawH) * 0.5;
            Rect dest = new Rect(ox, oy, drawW, drawH);

            context.DrawImage(_image, dest);

            if (_showBox && _bbox != null && _bbox.HasBox)
            {
                Pen redPen = new Pen(RedStrokeBrush, Math.Max(2.2, 3.0 * scale * (imgW / 960.0)));
                double sx1 = ox + _bbox.X1 * scale;
                double sy1 = oy + _bbox.Y1 * scale;

                if (_bbox.Format == "SinglePoint")
                {
                    context.DrawEllipse(null, redPen, new Point(sx1, sy1), 10, 10);
                }
                else
                {
                    double rw = Math.Max(2, _bbox.Width * scale);
                    double rh = Math.Max(2, _bbox.Height * scale);
                    context.DrawRectangle(null, redPen, new Rect(sx1, sy1, rw, rh));
                }

                string lbl = string.Format("({0}, {1}) - ({2}, {3})", _bbox.X1, _bbox.Y1, _bbox.X2, _bbox.Y2);
                FormattedText ft = new FormattedText(
                    lbl,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    LabelTypeface,
                    11.5,
                    Brushes.White
                );
                double padX = 6;
                double padY = 3;
                double bgW = ft.Width + padX * 2;
                double bgH = ft.Height + padY * 2;
                double ly = Math.Max(oy, sy1 - bgH - 3);
                double lx = Math.Clamp(sx1, ox, Math.Max(ox, ox + drawW - bgW));
                context.FillRectangle(LabelBgBrush, new Rect(lx, ly, bgW, bgH));
                context.DrawText(ft, new Point(lx + padX, ly + padY));
            }
        }
    }
}
