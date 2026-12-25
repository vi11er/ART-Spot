using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace DetectorQALab.Gui.Views
{
    internal static class HelperDialogs
    {
        public static Window CreateModalShell(string title, double width, double? height, Control body, params Control[] footButtons)
        {
            Window win = new Window
            {
                Title = title,
                Width = width,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                SystemDecorations = SystemDecorations.BorderOnly,
                SizeToContent = height.HasValue ? SizeToContent.Manual : SizeToContent.Height
            };
            if (height.HasValue) win.Height = height.Value;

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1)
            };
            card.Bind(Border.BackgroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("PanelBrush"));
            card.Bind(Border.BorderBrushProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("BorderStrongBrush"));

            Grid root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };

            // Header
            Grid head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(20, 16, 16, 12) };
            TextBlock tbTitle = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
            tbTitle.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("FgBrush"));
            Button btnX = new Button { Content = Icons.MakeRes("x", 16, "DimBrush"), Classes = { "icon-btn" }, Width = 32, Height = 32 };
            btnX.Click += (_, __) => win.Close(null);
            Grid.SetColumn(btnX, 1);
            head.Children.Add(tbTitle);
            head.Children.Add(btnX);
            head.PointerPressed += (_, e) => { if (e.GetCurrentPoint(win).Properties.IsLeftButtonPressed) win.BeginMoveDrag(e); };

            // Body
            Border bodyWrap = new Border { Padding = new Thickness(20, 4, 20, 18), Child = body };
            Grid.SetRow(bodyWrap, 1);

            // Footer
            Border footLine = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 13, 20, 16) };
            footLine.Bind(Border.BorderBrushProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("BorderSubtleBrush"));
            StackPanel footRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (Control b in footButtons) footRow.Children.Add(b);
            footLine.Child = footRow;
            Grid.SetRow(footLine, 2);

            root.Children.Add(head);
            root.Children.Add(bodyWrap);
            root.Children.Add(footLine);
            card.Child = root;
            win.Content = card;

            win.Opened += (_, __) =>
            {
                bool isDark = Application.Current?.ActualThemeVariant != ThemeVariant.Light;
                Win32Dwm.ApplyWindowTheme(win, isDark);
            };
            win.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Escape) { win.Close(null); e.Handled = true; }
            };
            return win;
        }

        public static async Task<string?> PromptAsync(Window owner, string title, string label, string defaultValue)
        {
            TextBox tb = new TextBox { Text = defaultValue ?? "", Classes = { "input" } };
            StackPanel body = new StackPanel { Spacing = 8 };
            TextBlock lbl = new TextBlock { Text = label, FontSize = 12.5 };
            lbl.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("DimBrush"));
            body.Children.Add(lbl);
            body.Children.Add(tb);

            Button btnCancel = new Button { Content = "Отмена", Classes = { "btn" } };
            Button btnOk = new Button { Content = "Сохранить", Classes = { "btn", "btn-primary" } };
            Window win = CreateModalShell(title, 440, null, body, btnCancel, btnOk);
            btnCancel.Click += (_, __) => win.Close(null);
            btnOk.Click += (_, __) => win.Close(tb.Text ?? "");
            tb.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) win.Close(tb.Text ?? ""); };
            win.Opened += (_, __) => { tb.Focus(); tb.SelectAll(); };

            return await win.ShowDialog<string?>(owner);
        }

        public static async Task<bool> ConfirmAsync(Window owner, string title, string message, string okLabel = "Удалить")
        {
            TextBlock tb = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13.5 };
            tb.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("FgBrush"));

            Button btnCancel = new Button { Content = "Отмена", Classes = { "btn" } };
            Button btnOk = new Button { Content = okLabel, Classes = { "btn", "btn-danger" } };
            Window win = CreateModalShell(title, 420, null, tb, btnCancel, btnOk);
            btnCancel.Click += (_, __) => win.Close(false);
            btnOk.Click += (_, __) => win.Close(true);

            bool? res = await win.ShowDialog<bool?>(owner);
            return res == true;
        }

        public static async Task<string?> PasteJsonAsync(Window owner)
        {
            TextBlock desc = new TextBlock
            {
                Text = "Вставьте JSON из Postman или Wireshark — утилита декодирует картинки, проверит координаты BBox и поля rule.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5
            };
            desc.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("DimBrush"));

            TextBox tb = new TextBox
            {
                Classes = { "input", "mono" },
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 260,
                VerticalContentAlignment = VerticalAlignment.Top,
                Watermark = "{\"result\":\"success\",\"data\":{...}}"
            };

            StackPanel body = new StackPanel { Spacing = 10 };
            body.Children.Add(desc);
            body.Children.Add(tb);

            Button btnCancel = new Button { Content = "Отмена", Classes = { "btn" } };
            Button btnOk = new Button { Content = "Разобрать", Classes = { "btn", "btn-primary" } };
            Window win = CreateModalShell("Вставить JSON ответа /API/Event/Check", 600, null, body, btnCancel, btnOk);
            btnCancel.Click += (_, __) => win.Close(null);
            btnOk.Click += (_, __) => win.Close(tb.Text ?? "");
            win.Opened += (_, __) => tb.Focus();

            return await win.ShowDialog<string?>(owner);
        }

        public static Task ShowAboutAsync(Window owner, GuiRuntimeContext rt)
        {
            StackPanel body = new StackPanel { Spacing = 10 };
            TextBlock head = new TextBlock { Text = "ART Spot — нативный стенд тестирования детекторов IP-камер", FontSize = 14, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
            head.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("FgBrush"));

            string details =
                "Архитектура:\n" +
                "• Бэкенд: единый C#-модуль + встроенный HTTP/SSE сервер\n" +
                "• GUI: нативный Avalonia UI 11 (.NET 8 + Skia GPU + LibVLC)\n" +
                "• TUI: DetectorQALab.Tui.exe (консольный клиент)\n" +
                "• WEB UI: браузерный доступ к тому же серверу\n\n" +
                "Файл лога: " + Path.Combine(rt.LogsDir ?? "", "app.log");

            TextBlock info = new TextBlock { Text = details, FontSize = 12.5, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
            info.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("DimBrush"));

            body.Children.Add(head);
            body.Children.Add(info);

            Button btnClose = new Button { Content = "Закрыть", Classes = { "btn", "btn-primary" } };
            Window win = CreateModalShell("О программе — ART Spot", 520, null, body, btnClose);
            btnClose.Click += (_, __) => win.Close(null);
            return win.ShowDialog(owner);
        }
    }
}
