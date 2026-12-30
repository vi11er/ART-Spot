using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace DetectorQALab.Gui
{
    public static class Icons
    {
        private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Detector presets
            ["lcd"] = "M3,16 C5.5,11 8,11 10.5,16 C13,21 15.5,21 18,16 C21,11 21,11 21,11 M2,12 L22,12",
            ["qd"] = "M4.8,7 A2.2,2.2 0 1,1 9.2,7 A2.2,2.2 0 1,1 4.8,7 M12.8,7 A2.2,2.2 0 1,1 17.2,7 A2.2,2.2 0 1,1 12.8,7 M4,18 L4,16 A3,3 0 0,1 10,16 L10,18 M12,18 L12,16 A3,3 0 0,1 18,16 L18,18 M19,4 L21,6 L19,8",
            ["intrusion"] = "M10.29,3.86 L1.82,18 A2,2 0 0,0 3.53,21 L20.47,21 A2,2 0 0,0 22.18,18 L13.71,3.86 A2,2 0 0,0 10.29,3.86 Z M12,9 L12,13 M12,17 L12.01,17",
            ["enter_exit"] = "M14,3 L19,3 A2,2 0 0,1 21,5 L21,19 A2,2 0 0,1 19,21 L14,21 M10,17 L15,12 L10,7 M15,12 L3,12",
            ["cc"] = "M5.5,4 L18.5,4 A2.5,2.5 0 0,1 21,6.5 L21,17.5 A2.5,2.5 0 0,1 18.5,20 L5.5,20 A2.5,2.5 0 0,1 3,17.5 L3,6.5 A2.5,2.5 0 0,1 5.5,4 Z M8,9 L8,15 M12,11 L12,15 M16,8 L16,15",
            ["cd"] = "M17,21 L17,19 A4,4 0 0,0 13,15 L5,15 A4,4 0 0,0 1,19 L1,21 M5.5,7 A3.5,3.5 0 1,1 12.5,7 A3.5,3.5 0 1,1 5.5,7 M23,21 L23,19 A4,4 0 0,0 20,15.13 M16,3.13 A3.5,3.5 0 0,1 16,9.88",
            ["heatmap"] = "M14,14.76 L14,3.5 A2.5,2.5 0 0,0 9,3.5 L9,14.76 A4.5,4.5 0 1,0 14,14.76 Z",
            ["pd_vd"] = "M4,17.5 A2.5,2.5 0 1,1 9,17.5 A2.5,2.5 0 1,1 4,17.5 M15,17.5 A2.5,2.5 0 1,1 20,17.5 A2.5,2.5 0 1,1 15,17.5 M4,17.5 L2,17.5 L2,13.5 L5,8.5 L14,8.5 L17,13.5 L20,13.5 L20,17.5 L18,17.5",
            ["fd"] = "M4,7 L4,5 A2,2 0 0,1 6,3 L8,3 M20,7 L20,5 A2,2 0 0,0 18,3 L16,3 M4,17 L4,19 A2,2 0 0,0 6,21 L8,21 M20,17 L20,19 A2,2 0 0,1 18,21 L16,21 M9.4,10 A2.6,2.6 0 1,1 14.6,10 A2.6,2.6 0 1,1 9.4,10 M8.5,17 A4.5,4.5 0 0,1 15.5,17",
            ["lpr"] = "M4,7 L20,7 A2,2 0 0,1 22,9 L22,15 A2,2 0 0,1 20,17 L4,17 A2,2 0 0,1 2,15 L2,9 A2,2 0 0,1 4,7 Z M6,12 L10,12 M13,12 L18,12",
            ["fall"] = "M14.8,6 A2.2,2.2 0 1,1 19.2,6 A2.2,2.2 0 1,1 14.8,6 M5,19 L19,19 M7,15 L12,10 L16,13 L19,15",
            ["fire_smoke"] = "M8.5,14.5 A4.5,4.5 0 0,0 16,12 C16,9.5 14.2,7.5 13,5.5 C11.8,7.5 9.5,9 9.5,12 M12,22 A7,7 0 0,0 19,15 C19,11 16,7.5 13.5,4.5 C11,7.5 8,10 8,15 A7,7 0 0,0 12,22 Z",
            ["rsd"] = "M11,5 L6,9 L2,9 L2,15 L6,15 L11,19 Z M15.54,8.46 A5,5 0 0,1 15.54,15.53 M19.07,4.93 A10,10 0 0,1 19.07,19.07",
            ["sod"] = "M5,7 L19,7 A2,2 0 0,1 21,9 L21,18 A2,2 0 0,1 19,20 L5,20 A2,2 0 0,1 3,18 L3,9 A2,2 0 0,1 5,7 Z M8,7 L8,5 A2,2 0 0,1 10,3 L14,3 A2,2 0 0,1 16,5 L16,7",
            ["vehicle_attrs"] = "M12,2 C6.5,2 2,6.5 2,12 C2,17.5 6.5,22 12,22 C13,22 13.6,21.2 13.6,20.3 C13.6,19.8 13.2,19.1 13.2,18.5 C13.2,17.6 13.9,16.9 14.8,16.9 L16.8,16.9 C19.8,16.9 22,14.4 22,11.3 C22,6.1 17.5,2 12,2 Z M7,12 A1,1 0 1,1 9,12 A1,1 0 1,1 7,12 M9.5,7.5 A1,1 0 1,1 11.5,7.5 A1,1 0 1,1 9.5,7.5 M14.5,7.5 A1,1 0 1,1 16.5,7.5 A1,1 0 1,1 14.5,7.5",
            ["human_attrs"] = "M9.5,5 A2.5,2.5 0 1,1 14.5,5 A2.5,2.5 0 1,1 9.5,5 M9,10 L15,10 L16,16 L14,16 L14,21 L10,21 L10,16 L8,16 Z",
            ["default"] = "M4,12 A8,8 0 1,1 20,12 A8,8 0 1,1 4,12 M9,12 A3,3 0 1,1 15,12 A3,3 0 1,1 9,12",

            // UI Chrome
            ["chevron_down"] = "M6,9 L12,15 L18,9",
            ["chevron_right"] = "M9,18 L15,12 L9,6",
            ["save"] = "M19,21 L5,21 A2,2 0 0,1 3,19 L3,5 A2,2 0 0,1 5,3 L16,3 L21,8 L21,19 A2,2 0 0,1 19,21 Z M17,21 L17,13 L7,13 L7,21 M7,3 L7,8 L15,8",
            ["trash"] = "M3,6 L5,6 L21,6 M19,6 L19,20 A2,2 0 0,1 17,22 L7,22 A2,2 0 0,1 5,20 L5,6 M8,6 L8,4 A2,2 0 0,1 10,2 L14,2 A2,2 0 0,1 16,4 L16,6",
            ["download"] = "M21,15 L21,19 A2,2 0 0,1 19,21 L5,21 A2,2 0 0,1 3,19 L3,15 M7,10 L12,15 L17,10 M12,15 L12,3",
            ["upload"] = "M21,15 L21,19 A2,2 0 0,1 19,21 L5,21 A2,2 0 0,1 3,19 L3,15 M17,8 L12,3 L7,8 M12,3 L12,15",
            ["folder"] = "M22,19 A2,2 0 0,1 20,21 L4,21 A2,2 0 0,1 2,19 L2,5 A2,2 0 0,1 4,3 L9,3 L11,6 L20,6 A2,2 0 0,1 22,8 Z",
            ["settings"] = "M9,12 A3,3 0 1,1 15,12 A3,3 0 1,1 9,12 M19.4,15 A1.65,1.65 0 0,0 19.73,16.82 L19.79,16.88 A2,2 0 1,1 16.96,19.71 L16.9,19.65 A1.65,1.65 0 0,0 15.08,19.32 A1.65,1.65 0 0,0 14.08,20.83 L14.08,21 A2,2 0 1,1 10.08,21 L10.08,20.91 A1.65,1.65 0 0,0 9,19.4 A1.65,1.65 0 0,0 7.18,19.73 L7.12,19.79 A2,2 0 1,1 4.29,16.96 L4.35,16.9 A1.65,1.65 0 0,0 4.68,15.08 A1.65,1.65 0 0,0 3.17,14.08 L3,14.08 A2,2 0 1,1 3,10.08 L3.09,10.08 A1.65,1.65 0 0,0 4.6,9 A1.65,1.65 0 0,0 4.27,7.18 L4.21,7.12 A2,2 0 1,1 7.04,4.29 L7.1,4.35 A1.65,1.65 0 0,0 8.92,4.68 A1.65,1.65 0 0,0 9.92,3.17 L9.92,3 A2,2 0 1,1 13.92,3 L13.92,3.09 A1.65,1.65 0 0,0 15,4.6 A1.65,1.65 0 0,0 16.82,4.27 L16.88,4.21 A2,2 0 1,1 19.71,7.04 L19.65,7.1 A1.65,1.65 0 0,0 19.32,8.92 A1.65,1.65 0 0,0 20.83,9.92 L21,9.92 A2,2 0 1,1 21,13.92 L20.91,13.92 A1.65,1.65 0 0,0 19.4,15 Z",
            ["sun"] = "M8,12 A4,4 0 1,1 16,12 A4,4 0 1,1 8,12 M12,2 L12,4 M12,20 L12,22 M4.93,4.93 L6.34,6.34 M17.66,17.66 L19.07,19.07 M2,12 L4,12 M20,12 L22,12 M6.34,17.66 L4.93,19.07 M19.07,4.93 L17.66,6.34",
            ["moon"] = "M21,12.79 A9,9 0 1,1 11.21,3 A7,7 0 0,0 21,12.79 Z",
            ["play"] = "M6,4 L20,12 L6,20 Z",
            ["pause"] = "M6,5 L10,5 L10,19 L6,19 Z M14,5 L18,5 L18,19 L14,19 Z",
            ["stop"] = "M6,6 L18,6 L18,18 L6,18 Z",
            ["prev"] = "M19,20 L9,12 L19,4 Z M5,19 L5,5",
            ["next"] = "M5,4 L15,12 L5,20 Z M19,5 L19,19",
            ["star"] = "M12,2 L15.09,8.26 L22,9.27 L17,14.14 L18.18,21.02 L12,17.77 L5.82,21.02 L7,14.14 L2,9.27 L8.91,8.26 Z",
            ["eye"] = "M1,12 C5,4 19,4 23,12 C19,20 5,20 1,12 Z M9,12 A3,3 0 1,1 15,12 A3,3 0 1,1 9,12",
            ["eye_off"] = "M17.94,17.94 A10.07,10.07 0 0,1 12,20 C5,20 1,12 1,12 A18.45,18.45 0 0,1 6.06,6.06 M9.9,4.24 A9.12,9.12 0 0,1 12,4 C19,4 23,12 23,12 A18.5,18.5 0 0,1 20.84,15.19 M1,1 L23,23",
            ["check"] = "M20,6 L9,17 L4,12",
            ["x"] = "M18,6 L6,18 M6,6 L18,18",
            ["warn"] = "M10.29,3.86 L1.82,18 A2,2 0 0,0 3.53,21 L20.47,21 A2,2 0 0,0 22.18,18 L13.71,3.86 A2,2 0 0,0 10.29,3.86 Z M12,9 L12,13 M12,17 L12.01,17",
            ["info"] = "M3,12 A9,9 0 1,1 21,12 A9,9 0 1,1 3,12 M12,8 L12,8.01 M12,12 L12,16",
            ["snowflake"] = "M2,12 L22,12 M12,2 L12,22 M20,16 L16,12 L20,8 M4,8 L8,12 L4,16 M16,4 L12,8 L8,4 M8,20 L12,16 L16,20",
            ["camera"] = "M23,7 L16,12 L23,17 Z M3,5 L14,5 A2,2 0 0,1 16,7 L16,17 A2,2 0 0,1 14,19 L3,19 A2,2 0 0,1 1,17 L1,7 A2,2 0 0,1 3,5 Z",
            ["refresh"] = "M23,4 L23,10 L17,10 M20.49,15 A9,9 0 1,1 18.37,5.64 L23,10",
            ["code"] = "M16,18 L22,12 L16,6 M8,6 L2,12 L8,18",
            ["demo"] = "M5,4 L19,4 A2,2 0 0,1 21,6 L21,18 A2,2 0 0,1 19,20 L5,20 A2,2 0 0,1 3,18 L3,6 A2,2 0 0,1 5,4 Z M10,9 L15,12 L10,15 Z",
            ["target"] = "M3,12 A9,9 0 1,1 21,12 A9,9 0 1,1 3,12 M8,12 A4,4 0 1,1 16,12 A4,4 0 1,1 8,12 M11.5,12 A0.5,0.5 0 1,1 12.5,12 A0.5,0.5 0 1,1 11.5,12",
            ["stand_play"] = "M7,5 L19,12 L7,19 Z",
            ["crop_empty"] = "M6,4 L18,4 A2,2 0 0,1 20,6 L20,18 A2,2 0 0,1 18,20 L6,20 A2,2 0 0,1 4,18 L4,6 A2,2 0 0,1 6,4 Z",
            ["bbox_empty"] = "M4,7 L4,5 A2,2 0 0,1 6,3 L8,3 M20,7 L20,5 A2,2 0 0,0 18,3 L16,3 M4,17 L4,19 A2,2 0 0,0 6,21 L8,21 M20,17 L20,19 A2,2 0 0,1 18,21 L16,21 M10,12 A2,2 0 1,1 14,12 A2,2 0 1,1 10,12",
            ["fullscreen"] = "M8,3 L5,3 A2,2 0 0,0 3,5 L3,8 M21,8 L21,5 A2,2 0 0,0 19,3 L16,3 M3,16 L3,19 A2,2 0 0,0 5,21 L8,21 M16,21 L19,21 A2,2 0 0,0 21,19 L21,16"
        };

        private static readonly Dictionary<string, StreamGeometry> Cache = new Dictionary<string, StreamGeometry>(StringComparer.OrdinalIgnoreCase);

        public static StreamGeometry Get(string key)
        {
            if (Cache.TryGetValue(key, out StreamGeometry? cached)) return cached;
            string data = Paths.TryGetValue(key, out string? raw) ? raw : Paths["default"];
            StreamGeometry geo = StreamGeometry.Parse(data);
            Cache[key] = geo;
            return geo;
        }

        public static Control Make(string key, double size, IBrush? stroke = null, bool filled = false, double strokeWidth = 1.85)
        {
            Path p = new Path
            {
                Data = Get(key),
                Width = 24,
                Height = 24,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                StrokeThickness = filled ? 0 : strokeWidth
            };

            if (filled)
            {
                if (stroke != null) p.Fill = stroke;
                else p.Bind(Shape.FillProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("FgBrush"));
            }
            else
            {
                if (stroke != null) p.Stroke = stroke;
                else p.Bind(Shape.StrokeProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("DimBrush"));
            }

            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(p);

            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = c
            };
        }

        public static Control MakeRes(string key, double size, string brushResKey, bool filled = false, double strokeWidth = 1.85)
        {
            Path p = new Path
            {
                Data = Get(key),
                Width = 24,
                Height = 24,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                StrokeThickness = filled ? 0 : strokeWidth
            };
            var dyn = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(brushResKey);
            if (filled) p.Bind(Shape.FillProperty, dyn);
            else p.Bind(Shape.StrokeProperty, dyn);

            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(p);
            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = c
            };
        }

        public static Control MakeStar(double size, bool filled, string brushResKey)
        {
            Path p = new Path
            {
                Data = Get("star"),
                Width = 24,
                Height = 24,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                StrokeThickness = filled ? 1.5 : 1.85
            };
            var dyn = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(brushResKey);
            p.Bind(Shape.StrokeProperty, dyn);
            if (filled) p.Bind(Shape.FillProperty, dyn);

            Canvas c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(p);
            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = c
            };
        }
    }
}
