using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using DetectorQALab;

namespace DetectorQALab.Gui.Controls
{
    public static class JsonHighlighter
    {
        private static readonly Regex RuleTokenRx = new Regex(
            "\"rule\"\\s*:\\s*(?:\\[[^\\]]*\\]|\"[^\"]*\"|\\d+)",
            RegexOptions.Compiled);

        private static readonly Regex JsonTokenRx = new Regex(
            "(\"(?:\\\\.|[^\"\\\\])*\")(\\s*:)?|(-?\\d+(?:\\.\\d+)?)|\\b(true|false|null)\\b",
            RegexOptions.Compiled);

        private static IBrush Res(Control host, string key, IBrush fallback)
        {
            if (host.TryFindResource(key, host.ActualThemeVariant, out object? val) && val is IBrush b)
                return b;
            return fallback;
        }

        public static void RenderRuleJson(SelectableTextBlock target, string rawJson, bool hasRule)
        {
            target.Inlines?.Clear();
            InlineCollection inlines = target.Inlines ?? new InlineCollection();
            if (target.Inlines == null) target.Inlines = inlines;

            IBrush keyBrush = Res(target, "JsonKeyBrush", Brushes.MediumPurple);
            IBrush strBrush = Res(target, "JsonStrBrush", Brushes.MediumSeaGreen);
            IBrush numBrush = Res(target, "JsonNumBrush", Brushes.Goldenrod);
            IBrush boolBrush = Res(target, "JsonBoolBrush", Brushes.CornflowerBlue);
            IBrush dimBrush = Res(target, "DimBrush", Brushes.Gray);
            IBrush okBg = Res(target, "OkBgBrush", Brushes.DarkGreen);
            IBrush okFg = Res(target, "OkFgBrush", Brushes.LightGreen);
            IBrush errBg = Res(target, "DangerBgBrush", Brushes.DarkRed);
            IBrush errFg = Res(target, "DangerFgBrush", Brushes.Salmon);

            if (!hasRule && !string.IsNullOrEmpty(rawJson) && rawJson != "{}")
            {
                Span warn = new Span { Background = errBg };
                warn.Inlines.Add(new Run("// В этом событии отсутствует поле \"rule\"") { Foreground = errFg, FontWeight = FontWeight.SemiBold });
                inlines.Add(warn);
                inlines.Add(new LineBreak());
            }

            string text = rawJson ?? "{}";
            int pos = 0;
            foreach (Match rm in RuleTokenRx.Matches(text))
            {
                if (rm.Index > pos)
                {
                    AppendSyntaxTokens(inlines, text.Substring(pos, rm.Index - pos), keyBrush, strBrush, numBrush, boolBrush, dimBrush);
                }
                Span hl = new Span { Background = okBg };
                hl.Inlines.Add(new Run(rm.Value) { Foreground = okFg, FontWeight = FontWeight.Bold });
                inlines.Add(hl);
                pos = rm.Index + rm.Length;
            }
            if (pos < text.Length)
            {
                AppendSyntaxTokens(inlines, text.Substring(pos), keyBrush, strBrush, numBrush, boolBrush, dimBrush);
            }
        }

        public static void RenderLprCoords(SelectableTextBlock target, NormalizedEvent? m)
        {
            target.Inlines?.Clear();
            InlineCollection inlines = target.Inlines ?? new InlineCollection();
            if (target.Inlines == null) target.Inlines = inlines;

            IBrush keyBrush = Res(target, "JsonKeyBrush", Brushes.MediumPurple);
            IBrush strBrush = Res(target, "JsonStrBrush", Brushes.MediumSeaGreen);
            IBrush numBrush = Res(target, "JsonNumBrush", Brushes.Goldenrod);
            IBrush dimBrush = Res(target, "DimBrush", Brushes.Gray);
            IBrush okBg = Res(target, "OkBgBrush", Brushes.DarkGreen);
            IBrush okFg = Res(target, "OkFgBrush", Brushes.LightGreen);
            IBrush errBg = Res(target, "DangerBgBrush", Brushes.DarkRed);
            IBrush errFg = Res(target, "DangerFgBrush", Brushes.Salmon);

            if (m == null)
            {
                inlines.Add(new Run("—") { Foreground = dimBrush });
                return;
            }

            BBoxInfo b = m.BBox ?? new BBoxInfo();
            string snapId = (m.Attributes != null && m.Attributes.TryGetValue("SnapId", out string? s)) ? s : "";
            bool okBox = b.HasBox && !b.HasEmptyCoords;
            IBrush hlBg = okBox ? okBg : errBg;
            IBrush hlFg = okBox ? okFg : errFg;

            void AddKv(string k, string v, IBrush vb, bool comma)
            {
                inlines.Add(new Run("  \"" + k + "\"") { Foreground = keyBrush });
                inlines.Add(new Run(": ") { Foreground = dimBrush });
                inlines.Add(new Run(v) { Foreground = vb });
                inlines.Add(new Run(comma ? ",\n" : "\n") { Foreground = dimBrush });
            }

            AddKv("SnapId", "\"" + snapId + "\"", strBrush, true);
            AddKv("BgImgWidth", m.DeclaredWidth.ToString(), numBrush, true);
            AddKv("BgImgHeight", m.DeclaredHeight.ToString(), numBrush, true);

            string tl = b.HasTopLeftField ? ("\"" + b.RawTopLeft + "\"") : "<отсутствует>";
            string br = b.HasBottomRightField ? ("\"" + b.RawBottomRight + "\"") : "<отсутствует>";

            inlines.Add(new Run("  ") { Foreground = dimBrush });
            Span sTl = new Span { Background = hlBg };
            sTl.Inlines.Add(new Run("\"PicCoordinateTopLeft\": " + tl) { Foreground = hlFg, FontWeight = FontWeight.SemiBold });
            inlines.Add(sTl);
            inlines.Add(new Run(",\n") { Foreground = dimBrush });

            inlines.Add(new Run("  ") { Foreground = dimBrush });
            Span sBr = new Span { Background = hlBg };
            sBr.Inlines.Add(new Run("\"PicCoordinateBottomRight\": " + br) { Foreground = hlFg, FontWeight = FontWeight.SemiBold });
            inlines.Add(sBr);
        }

        private static void AppendSyntaxTokens(
            InlineCollection inlines,
            string segment,
            IBrush keyBrush,
            IBrush strBrush,
            IBrush numBrush,
            IBrush boolBrush,
            IBrush dimBrush)
        {
            int pos = 0;
            foreach (Match m in JsonTokenRx.Matches(segment))
            {
                if (m.Index > pos)
                {
                    inlines.Add(new Run(segment.Substring(pos, m.Index - pos)) { Foreground = dimBrush });
                }

                if (m.Groups[1].Success)
                {
                    if (m.Groups[2].Success)
                    {
                        inlines.Add(new Run(m.Groups[1].Value) { Foreground = keyBrush });
                        inlines.Add(new Run(m.Groups[2].Value) { Foreground = dimBrush });
                    }
                    else
                    {
                        inlines.Add(new Run(m.Groups[1].Value) { Foreground = strBrush });
                    }
                }
                else if (m.Groups[3].Success)
                {
                    inlines.Add(new Run(m.Groups[3].Value) { Foreground = numBrush });
                }
                else if (m.Groups[4].Success)
                {
                    inlines.Add(new Run(m.Groups[4].Value) { Foreground = boolBrush, FontWeight = FontWeight.SemiBold });
                }

                pos = m.Index + m.Length;
            }
            if (pos < segment.Length)
            {
                inlines.Add(new Run(segment.Substring(pos)) { Foreground = dimBrush });
            }
        }
    }
}
