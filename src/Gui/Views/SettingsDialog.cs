using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using DetectorQALab;
using DetectorQALab.Gui.Services;

namespace DetectorQALab.Gui.Views
{
    internal sealed class SettingsDialog
    {
        public static async Task ShowAsync(
            Window owner,
            ApiClient api,
            AppConfig config,
            string configPath,
            bool isDark,
            bool newYearMode,
            bool allowNewYear,
            Action<string> onThemeChanged,
            Action<bool> onNewYearChanged,
            Action<AppConfig> onConfigSaved,
            Action<List<CameraProfile>, int> onCamerasImported,
            Action<string, string> onToast)
        {
            string activeTheme = isDark ? "dark" : "light";

            // Theme picker
            Button btnDark = MakeThemeOption("Тёмная", true, activeTheme == "dark");
            Button btnLight = MakeThemeOption("Светлая", false, activeTheme == "light");
            btnDark.Margin = new Thickness(0, 0, 5, 0);
            btnLight.Margin = new Thickness(5, 0, 0, 0);
            Grid themeGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            Grid.SetColumn(btnLight, 1);
            themeGrid.Children.Add(btnDark);
            themeGrid.Children.Add(btnLight);

            void UpdateThemeChecks(string t)
            {
                activeTheme = t;
                btnDark.Classes.Set("active", t == "dark");
                btnLight.Classes.Set("active", t == "light");
                if (btnDark.Tag is Control c1) c1.IsVisible = t == "dark";
                if (btnLight.Tag is Control c2) c2.IsVisible = t == "light";
            }

            btnDark.Click += (_, __) => UpdateThemeChecks("dark");
            btnLight.Click += (_, __) => UpdateThemeChecks("light");

            // New Year mode (applied only when "Сохранить" is clicked)
            ToggleSwitch swNewYear = new ToggleSwitch { IsChecked = newYearMode, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center };

            Grid winterRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Control snowIco = Icons.MakeRes("snowflake", 18, "DimBrush");
            snowIco.VerticalAlignment = VerticalAlignment.Center;
            StackPanel winterMeta = new StackPanel { Spacing = 2, Margin = new Thickness(11, 0, 11, 0) };
            TextBlock wTitle = new TextBlock { Text = "Новогодний режим", FontSize = 13, FontWeight = FontWeight.Bold };
            wTitle.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
            TextBlock wSub = new TextBlock { Text = "Лёгкий снег и зимний логотип поверх темы", FontSize = 11.5 };
            wSub.Bind(TextBlock.ForegroundProperty, Dyn("DimBrush"));
            winterMeta.Children.Add(wTitle);
            winterMeta.Children.Add(wSub);
            Grid.SetColumn(winterMeta, 1);
            Grid.SetColumn(swNewYear, 2);
            winterRow.Children.Add(snowIco);
            winterRow.Children.Add(winterMeta);
            winterRow.Children.Add(swNewYear);

            // Divider
            Border divider = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 2) };
            divider.Bind(Border.BackgroundProperty, Dyn("BorderSubtleBrush"));

            // Proofs folder
            TextBox tbProofs = new TextBox { Text = config.ProofsDir ?? "", Classes = { "input", "mono" } };
            Button btnPickProofs = new Button { Content = "Выбрать", Classes = { "btn", "btn-sm" }, Margin = new Thickness(8, 0, 0, 0) };
            Button btnOpenProofs = new Button { Content = "Открыть", Classes = { "btn", "btn-sm" }, Margin = new Thickness(8, 0, 0, 0) };
            Grid proofsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
            Grid.SetColumn(btnPickProofs, 1);
            Grid.SetColumn(btnOpenProofs, 2);
            proofsRow.Children.Add(tbProofs);
            proofsRow.Children.Add(btnPickProofs);
            proofsRow.Children.Add(btnOpenProofs);

            btnPickProofs.Click += async (_, __) =>
            {
                try
                {
                    var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = "Выберите папку для сохранения пруфов",
                        AllowMultiple = false
                    });
                    if (folders != null && folders.Count > 0)
                    {
                        string? path = folders[0].TryGetLocalPath();
                        if (!string.IsNullOrEmpty(path)) tbProofs.Text = path;
                    }
                }
                catch (Exception ex)
                {
                    onToast("Ошибка выбора папки: " + ex.Message, "err");
                }
            };
            btnOpenProofs.Click += (_, __) =>
            {
                try
                {
                    string p = tbProofs.Text?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + p + "\"") { UseShellExecute = true });
                    }
                    else
                    {
                        onToast("Папка ещё не создана или недоступна", "err");
                    }
                }
                catch (Exception ex)
                {
                    onToast("Ошибка открытия папки: " + ex.Message, "err");
                }
            };

            // Poll & subscribe
            TextBox tbPoll = new TextBox { Text = (config.PollIntervalMs > 0 ? config.PollIntervalMs : 1000).ToString(), Classes = { "input", "mono" } };
            ComboBox cbSub = new ComboBox { Classes = { "select" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            cbSub.Items.Add(new ComboBoxItem { Content = "Расширенный (eventAiPushPic)", Tag = "extended" });
            cbSub.Items.Add(new ComboBoxItem { Content = "Стандартный (data: {})", Tag = "standard" });
            cbSub.SelectedIndex = config.SubscribeMode == "standard" ? 1 : 0;

            Grid twoCol = new Grid { ColumnDefinitions = new ColumnDefinitions("176,*") };
            StackPanel colPoll = MakeField("Интервал опроса (мс)", tbPoll);
            StackPanel colSub = MakeField("Режим подписки", cbSub);
            colSub.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(colSub, 1);
            twoCol.Children.Add(colPoll);
            twoCol.Children.Add(colSub);

            // Camera export/import
            Button btnExpNoPw = MakeIconBtn("download", "Экспорт (без паролей)");
            Button btnExpPw = MakeIconBtn("download", "Экспорт (с паролями)");
            Button btnImp = MakeIconBtn("upload", "Импорт JSON");
            btnExpNoPw.Margin = new Thickness(0, 0, 8, 8);
            btnExpPw.Margin = new Thickness(0, 0, 8, 8);
            btnImp.Margin = new Thickness(0, 0, 0, 8);
            WrapPanel camRow = new WrapPanel { Orientation = Orientation.Horizontal };
            camRow.Children.Add(btnExpNoPw);
            camRow.Children.Add(btnExpPw);
            camRow.Children.Add(btnImp);

            async Task ExportCamsAsync(bool withPw)
            {
                try
                {
                    string json = await api.ExportCamerasRawAsync(withPw);
                    var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Экспорт профилей камер",
                        SuggestedFileName = withPw ? "cameras_with_passwords.json" : "cameras_profiles.json",
                        DefaultExtension = "json"
                    });
                    if (file != null)
                    {
                        await using Stream s = await file.OpenWriteAsync();
                        byte[] bytes = Encoding.UTF8.GetBytes(json);
                        await s.WriteAsync(bytes, 0, bytes.Length);
                        onToast("Профили камер экспортированы", "ok");
                    }
                }
                catch (Exception ex) { onToast("Ошибка экспорта: " + ex.Message, "err"); }
            }

            btnExpNoPw.Click += async (_, __) => await ExportCamsAsync(false);
            btnExpPw.Click += async (_, __) => await ExportCamsAsync(true);
            btnImp.Click += async (_, __) =>
            {
                try
                {
                    var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = "Импорт профилей камер",
                        AllowMultiple = false,
                        FileTypeFilter = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } }
                    });
                    if (files != null && files.Count > 0)
                    {
                        string? p = files[0].TryGetLocalPath();
                        if (!string.IsNullOrEmpty(p) && File.Exists(p))
                        {
                            string raw = await File.ReadAllTextAsync(p, Encoding.UTF8);
                            var (added, list) = await api.ImportCamerasRawAsync(raw);
                            onCamerasImported(list, added);
                            onToast("Импортировано камер: " + added, "ok");
                        }
                    }
                }
                catch (Exception ex) { onToast("Ошибка импорта: " + ex.Message, "err"); }
            };

            TextBlock cfgNote = new TextBlock { Text = "Профиль: " + (configPath ?? ""), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            cfgNote.Bind(TextBlock.ForegroundProperty, Dyn("MutedBrush"));

            StackPanel body = new StackPanel { Spacing = 14 };
            body.Children.Add(MakeField("Тема оформления", themeGrid));
            if (allowNewYear)
            {
                body.Children.Add(winterRow);
            }
            body.Children.Add(divider);
            body.Children.Add(MakeField("Папка сохранения пруфов", proofsRow));
            body.Children.Add(twoCol);
            body.Children.Add(MakeField("Профили камер", camRow));
            body.Children.Add(cfgNote);

            Button btnClose = new Button { Content = "Закрыть", Classes = { "btn" } };
            Button btnSave = new Button { Content = "Сохранить", Classes = { "btn", "btn-primary" } };
            Window win = HelperDialogs.CreateModalShell("Настройки", 576, null, body, btnClose, btnSave);

            btnClose.Click += (_, __) => win.Close();
            btnSave.Click += async (_, __) =>
            {
                try
                {
                    int pollMs = int.TryParse(tbPoll.Text?.Trim(), out int pv) ? pv : 1000;
                    string subMode = (cbSub.SelectedItem as ComboBoxItem)?.Tag as string ?? "extended";
                    bool chosenNewYear = allowNewYear && swNewYear.IsChecked == true;
                    AppConfig saved = await api.SaveConfigAsync(new Dictionary<string, object>
                    {
                        { "proofsDir", tbProofs.Text?.Trim() ?? "" },
                        { "pollIntervalMs", pollMs },
                        { "subscribeMode", subMode },
                        { "theme", activeTheme },
                        { "newYearMode", chosenNewYear }
                    });
                    onConfigSaved(saved);
                    onThemeChanged(activeTheme);
                    onNewYearChanged(chosenNewYear);
                    onToast("Настройки сохранены", "ok");
                    win.Close();
                }
                catch (Exception ex)
                {
                    onToast("Ошибка сохранения: " + ex.Message, "err");
                }
            };

            await win.ShowDialog(owner);
        }

        private static Button MakeThemeOption(string label, bool darkPreview, bool active)
        {
            Border preview = new Border
            {
                Width = 48,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(darkPreview ? Color.Parse("#39393F") : Color.Parse("#DBDCE5")),
                Background = new SolidColorBrush(darkPreview ? Color.Parse("#19191E") : Color.Parse("#EFF0F4"))
            };
            Grid pg = new Grid { RowDefinitions = new RowDefinitions("8,*") };
            Border bar = new Border { Background = new SolidColorBrush(darkPreview ? Color.Parse("#212127") : Color.Parse("#FFFFFF")) };
            Grid pBody = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14"), Margin = new Thickness(4) };
            Border pCard = new Border { CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 3, 0), Background = new SolidColorBrush(darkPreview ? Color.Parse("#2B2B33") : Color.Parse("#FFFFFF")) };
            Border pAcc = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(darkPreview ? Color.Parse("#9686C4") : Color.Parse("#724BCB")) };
            Grid.SetColumn(pAcc, 1);
            pBody.Children.Add(pCard);
            pBody.Children.Add(pAcc);
            Grid.SetRow(pBody, 1);
            pg.Children.Add(bar);
            pg.Children.Add(pBody);
            preview.Child = pg;

            TextBlock tb = new TextBlock { Text = label, FontSize = 13.5, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
            tb.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));

            Control check = Icons.MakeRes("check", 16, "AccentBrush", false, 2.2);
            check.IsVisible = active;
            check.VerticalAlignment = VerticalAlignment.Center;

            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            tb.Margin = new Thickness(12, 0, 12, 0);
            Grid.SetColumn(tb, 1);
            Grid.SetColumn(check, 2);
            g.Children.Add(preview);
            g.Children.Add(tb);
            g.Children.Add(check);

            Button b = new Button { Content = g, Tag = check, Classes = { "theme-opt" } };
            b.Classes.Set("active", active);
            return b;
        }

        private static StackPanel MakeField(string label, Control input)
        {
            StackPanel sp = new StackPanel { Spacing = 6 };
            TextBlock tb = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold };
            tb.Bind(TextBlock.ForegroundProperty, Dyn("DimBrush"));
            sp.Children.Add(tb);
            sp.Children.Add(input);
            return sp;
        }

        private static Button MakeIconBtn(string icon, string label)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            sp.Children.Add(Icons.MakeRes(icon, 14, "FgBrush", false, 1.85));
            sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            return new Button { Content = sp, Classes = { "btn", "btn-sm" } };
        }

        private static Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension Dyn(string key)
            => new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key);
    }
}
