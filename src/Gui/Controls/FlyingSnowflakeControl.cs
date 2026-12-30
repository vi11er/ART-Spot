using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DetectorQALab.Gui.Controls
{
    /// <summary>
    /// Renders a glowing crystal snowflake with a subtle sparkle trail flying along a curved arc into Settings.
    /// Drawn directly via DrawingContext so transforms and glow render reliably on every frame.
    /// </summary>
    public sealed class FlyingSnowflakeControl : Control
    {
        private bool _active = false;
        private bool _isLight = false;
        private Point _pos;
        private double _scale = 1.0;
        private double _angleDeg = 0.0;
        private double _opacity = 1.0;
        private readonly Point[] _trail = new Point[4];
        private int _trailCount = 0;

        public FlyingSnowflakeControl()
        {
            IsHitTestVisible = false;
            IsVisible = false;
        }

        public void Begin(Point start, bool isLight)
        {
            _isLight = isLight;
            _pos = start;
            _scale = 1.08;
            _angleDeg = 0.0;
            _opacity = 1.0;
            _trailCount = 0;
            _active = true;
            IsVisible = true;
            InvalidateVisual();
        }

        public void UpdateFrame(Point pos, double scale, double angleDeg, double opacity)
        {
            if (!_active) return;
            for (int i = Math.Min(_trailCount, _trail.Length - 1); i > 0; i--)
            {
                _trail[i] = _trail[i - 1];
            }
            _trail[0] = _pos;
            if (_trailCount < _trail.Length) _trailCount++;

            _pos = pos;
            _scale = scale;
            _angleDeg = angleDeg;
            _opacity = Math.Max(0.0, Math.Min(1.0, opacity));
            InvalidateVisual();
        }

        public void Stop()
        {
            _active = false;
            _trailCount = 0;
            IsVisible = false;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (!_active || _opacity <= 0.01) return;

            Color accent = _isLight ? Color.Parse("#2B4E87") : Color.Parse("#93B0DF");
            Color coreFill = _isLight ? Color.Parse("#CAD4E3") : Color.Parse("#232937");
            Color sparkleCol = _isLight ? Color.Parse("#3A6396") : Color.Parse("#E0F2FE");

            // Subtle icy sparkle trail behind the flying snowflake
            for (int i = 0; i < _trailCount; i++)
            {
                double frac = 1.0 - (i + 1) / (double)(_trail.Length + 1);
                byte a = (byte)(150 * frac * _opacity);
                if (a < 8) continue;
                double r = (2.8 * frac + 0.8) * Math.Max(0.5, _scale);
                context.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, sparkleCol.R, sparkleCol.G, sparkleCol.B)), null, _trail[i], r, r);
            }

            // Outer radial frost glow
            double glowR = 26.0 * _scale;
            RadialGradientBrush glow = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb((byte)(155 * _opacity), accent.R, accent.G, accent.B), 0.0),
                    new GradientStop(Color.FromArgb((byte)(65 * _opacity), accent.R, accent.G, accent.B), 0.55),
                    new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0)
                }
            };
            context.DrawEllipse(glow, null, _pos, glowR, glowR);

            // Frosted badge + crisp rotating Lucide snowflake crystal
            double badgeR = 16.0 * _scale;
            SolidColorBrush bgBrush = new SolidColorBrush(Color.FromArgb((byte)(238 * _opacity), coreFill.R, coreFill.G, coreFill.B));
            Pen borderPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(230 * _opacity), accent.R, accent.G, accent.B)), 1.5);
            context.DrawEllipse(bgBrush, borderPen, _pos, badgeR, badgeR);

            double iconScale = 0.78 * _scale;
            double rad = _angleDeg * Math.PI / 180.0;
            Matrix m =
                Matrix.CreateTranslation(-12.0, -12.0) *
                Matrix.CreateScale(iconScale, iconScale) *
                Matrix.CreateRotation(rad) *
                Matrix.CreateTranslation(_pos.X, _pos.Y);

            Pen snowPen = new Pen(
                new SolidColorBrush(Color.FromArgb((byte)(255 * _opacity), sparkleCol.R, sparkleCol.G, sparkleCol.B)),
                2.2,
                lineCap: PenLineCap.Round,
                lineJoin: PenLineJoin.Round);

            using (context.PushTransform(m))
            {
                context.DrawGeometry(null, snowPen, Icons.Get("snowflake"));
            }
        }
    }
}
