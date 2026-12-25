using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace DetectorQALab.Gui.Controls
{
    /// <summary>
    /// Subtle, organic accumulated snowdrift sitting along the top "roof" edge of the Inspector Console card
    /// when New Year mode is enabled.
    /// </summary>
    public sealed class SnowRoofControl : Control
    {
        private static readonly LinearGradientBrush DarkSnowFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#F5FAFF"), 0.0),
                new GradientStop(Color.Parse("#DDEBF9"), 0.65),
                new GradientStop(Color.Parse("#A7C4E3"), 1.0)
            }
        };

        private static readonly LinearGradientBrush LightSnowFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#FFFFFF"), 0.0),
                new GradientStop(Color.Parse("#E3F0FC"), 0.68),
                new GradientStop(Color.Parse("#B5D2EF"), 1.0)
            }
        };

        private static readonly Pen DarkCrestPen = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 1.0);
        private static readonly Pen LightCrestPen = new Pen(new SolidColorBrush(Color.FromArgb(195, 165, 200, 236)), 1.0);
        private static readonly IBrush ShadowBrush = new SolidColorBrush(Color.FromArgb(42, 130, 175, 224));

        private readonly DispatcherTimer _growTimer;
        private double _growth = 0.0;
        private bool _active = false;
        private bool _isLight = false;

        public SnowRoofControl()
        {
            IsHitTestVisible = false;
            Height = 14;
            _growTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _growTimer.Tick += (_, __) =>
            {
                _growth = Math.Min(1.0, _growth + 0.025);
                InvalidateVisual();
                if (_growth >= 1.0) _growTimer.Stop();
            };
        }

        public void SetActive(bool active, bool isLight)
        {
            bool wasActive = _active;
            _active = active;
            _isLight = isLight;
            IsVisible = active;
            if (active && !wasActive)
            {
                _growth = 0.35;
                _growTimer.Start();
            }
            else if (!active)
            {
                _growTimer.Stop();
                _growth = 0.0;
            }
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (!_active || Bounds.Width < 40 || _growth <= 0.01) return;

            double w = Bounds.Width;
            double baseLine = 10.5;
            double leftPad = 7.0;
            double rightPad = w - 7.0;
            double span = rightPad - leftPad;
            if (span <= 20) return;

            int steps = Math.Max(32, (int)(span / 8.0));
            StreamGeometry geo = new StreamGeometry();
            StreamGeometry crestGeo = new StreamGeometry();

            using (StreamGeometryContext g = geo.Open())
            using (StreamGeometryContext cg = crestGeo.Open())
            {
                Point pStart = new Point(leftPad - 2.0, baseLine + 2.4);
                g.BeginFigure(pStart, true);
                cg.BeginFigure(pStart, false);

                for (int i = 0; i <= steps; i++)
                {
                    double u = (double)i / steps;
                    double x = leftPad + u * span;

                    // Smooth edge taper hugging the 12px rounded corners of ConsoleCard
                    double edge = Math.Sin(Math.Min(1.0, Math.Min(u / 0.045, (1.0 - u) / 0.045)) * (Math.PI * 0.5));

                    // Organic gentle multi-harmonic snow mounds (like real settled snow on a card roof)
                    double mound =
                        0.52 +
                        0.22 * Math.Sin(u * Math.PI * 5.2 + 0.4) +
                        0.15 * Math.Sin(u * Math.PI * 11.7 + 1.8) +
                        0.11 * Math.Cos(u * Math.PI * 21.0 + 0.9);
                    double thickness = (2.6 + 4.4 * Math.Clamp(mound, 0.25, 1.0)) * edge * _growth;
                    double yTop = baseLine - thickness;

                    Point pt = new Point(x, yTop);
                    g.LineTo(pt);
                    cg.LineTo(pt);
                }

                g.LineTo(new Point(rightPad + 2.0, baseLine + 2.4));

                // Soft flat-curved bottom resting flush along the card's top border
                for (int i = steps; i >= 0; i--)
                {
                    double u = (double)i / steps;
                    double x = leftPad + u * span;
                    double dip = 0.5 * Math.Sin(u * Math.PI * 9.0 + 0.3) * _growth;
                    double edgeDip = (u < 0.035 || u > 0.965) ? 1.8 : 0.0;
                    g.LineTo(new Point(x, baseLine + 0.4 + dip + edgeDip));
                }
                g.EndFigure(true);
                cg.EndFigure(false);
            }

            // Subtle icy glow directly under snow cap
            context.DrawRectangle(ShadowBrush, null, new Rect(leftPad + 8, baseLine, span - 16, 2.0), 1, 1);
            context.DrawGeometry(_isLight ? LightSnowFill : DarkSnowFill, null, geo);
            context.DrawGeometry(null, _isLight ? LightCrestPen : DarkCrestPen, crestGeo);
        }
    }
}
