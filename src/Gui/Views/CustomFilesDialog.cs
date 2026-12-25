using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    internal sealed class CustomFilesDialog
    {
        public static async Task ShowAsync(
            Window owner,
            ApiClient api,
            List<DetectorPreset> presets,
            List<string> mediaRoots,
            List<MediaFolderNode> mediaTree,
            string initialTab,
            string preselectPresetId,
            Action<List<DetectorPreset>> onPresetsChanged,
            Action<List<string>, List<MediaFolderNode>> onMediaChanged,
            Action<string> onFolderLaunch,
            Action<string, string> onToast)
        {
            List<string> cvFiles = new List<string>();
            string cvFolder = "";
            List<string> cpFiles = new List<string>();
            string cpFolder = "";

            string FormatPicked(List<string> files, string folder)
            {
                if (!string.IsNullOrEmpty(folder)) return "Папка: " + Path.GetFileName(folder.TrimEnd('\\', '/'));
                if (files.Count == 1) return Path.GetFileName(files[0]);
                if (files.Count > 1) return "Файлов: " + files.Count;
                return "Ничего не выбрано";
            }

            // Tab buttons
            Button tAddVar = new Button { Content = "Добавить к детектору", Classes = { "modal-tab" } };
            Button tNewDet = new Button { Content = "Новый детектор", Classes = { "modal-tab" } };
            Button tFolders = new Button { Content = "Папки напрямую", Classes = { "modal-tab" } };

            Grid tabStripGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
            tNewDet.Margin = new Thickness(4, 0, 4, 0);
            Grid.SetColumn(tNewDet, 1);
            Grid.SetColumn(tFolders, 2);
            tabStripGrid.Children.Add(tAddVar);
            tabStripGrid.Children.Add(tNewDet);
            tabStripGrid.Children.Add(tFolders);

            Border tabStrip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(4), Child = tabStripGrid };
            tabStrip.Bind(Border.BackgroundProperty, Dyn("InputBgBrush"));

            // ---- Tab 1: Add variant ----
            ComboBox cbPreset = new ComboBox { Classes = { "select" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            TextBlock tbCvSummary = new TextBlock { Text = "Ничего не выбрано", Classes = { "mono", "dim" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            TextBox tbCvLabel = new TextBox { Classes = { "input" }, Watermark = "Например: Ночной двор" };
            Button btnCvFiles = new Button { Content = "+ Файлы (видео/фото/аудио)", Classes = { "btn", "btn-sm" } };
            Button btnCvFolder = new Button { Content = "+ Папка", Classes = { "btn", "btn-sm" } };
            Button btnCvAdd = new Button { Content = "Добавить", Classes = { "btn", "btn-primary" } };
            StackPanel cvListPanel = new StackPanel { Spacing = 6 };

            void PopulatePresetSelect()
            {
                string prev = !string.IsNullOrEmpty(preselectPresetId) ? preselectPresetId : ((cbPreset.SelectedItem as ComboBoxItem)?.Tag as string ?? "");
                cbPreset.Items.Clear();
                foreach (DetectorPreset p in presets.Where(x => x.Id != "lpr"))
                {
                    ComboBoxItem it = new ComboBoxItem { Content = p.Title + " (" + p.Code + ")", Tag = p.Id };
                    cbPreset.Items.Add(it);
                    if (p.Id == prev) cbPreset.SelectedItem = it;
                }
                if (cbPreset.SelectedIndex < 0 && cbPreset.Items.Count > 0) cbPreset.SelectedIndex = 0;
            }

            // ---- Tab 2: New detector ----
            TextBox tbCpTitle = new TextBox { Classes = { "input" }, Watermark = "Например: Парковка тест" };
            TextBox tbCpCode = new TextBox { Classes = { "input", "mono" }, Watermark = "CUSTOM", MaxLength = 16 };
            ComboBox cbCpCat = new ComboBox { Classes = { "select" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            cbCpCat.Items.Add(new ComboBoxItem { Content = "Детекторы", Tag = "detectors" });
            cbCpCat.Items.Add(new ComboBoxItem { Content = "Атрибуты", Tag = "extra" });
            cbCpCat.SelectedIndex = 0;
            ComboBox cbCpKind = new ComboBox { Classes = { "select" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            cbCpKind.Items.Add(new ComboBoxItem { Content = "Видео", Tag = "video" });
            cbCpKind.Items.Add(new ComboBoxItem { Content = "Слайд-шоу (фото)", Tag = "slideshow" });
            cbCpKind.Items.Add(new ComboBoxItem { Content = "Аудио", Tag = "audio" });
            cbCpKind.SelectedIndex = 0;
            CheckBox chkCpAudio = new CheckBox { Content = "Воспроизводить звук видео", Classes = { "chk" } };
            TextBlock tbCpSummary = new TextBlock { Text = "Ничего не выбрано", Classes = { "mono", "dim" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Button btnCpFiles = new Button { Content = "+ Файлы", Classes = { "btn", "btn-sm" } };
            Button btnCpFolder = new Button { Content = "+ Папка", Classes = { "btn", "btn-sm" } };
            Button btnCpCreate = new Button { Content = "Создать детектор", Classes = { "btn", "btn-primary" }, HorizontalAlignment = HorizontalAlignment.Right };
            StackPanel cpListPanel = new StackPanel { Spacing = 6 };

            // ---- Tab 3: Direct folders ----
            Button btnAddRoot = new Button { Content = "+ Выбрать папку", Classes = { "btn", "btn-primary", "btn-sm" } };
            Button btnRescan = new Button { Content = "Обновить", Classes = { "btn", "btn-sm" } };
            StackPanel rootsPanel = new StackPanel { Spacing = 6 };
            StackPanel treePanel = new StackPanel { Spacing = 4 };

            Window? win = null;

            void RenderExistingLists()
            {
                cvListPanel.Children.Clear();
                var vars = presets.SelectMany(p => (p.Variants ?? new List<PresetVariant>()).Where(v => v.IsCustom).Select(v => (p, v))).ToList();
                if (vars.Count == 0)
                {
                    TextBlock empty = new TextBlock { Text = "Своих вариантов пока нет.", FontSize = 12, Margin = new Thickness(6) };
                    empty.Bind(TextBlock.ForegroundProperty, Dyn("MutedBrush"));
                    cvListPanel.Children.Add(empty);
                }
                else
                {
                    foreach (var (p, v) in vars)
                    {
                        Border row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7) };
                        row.Bind(Border.BackgroundProperty, Dyn("PanelBrush"));
                        Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                        TextBlock lbl = new TextBlock { Text = p.Title + " → " + v.Label + " (" + v.ItemCount + ")", FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                        lbl.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                        Button del = new Button { Content = Icons.MakeRes("x", 13, "DimBrush"), Classes = { "icon-btn", "danger-hover" }, Width = 28, Height = 28 };
                        string pid = p.Id, vid = v.Id, vlbl = v.Label;
                        del.Click += async (_, __) =>
                        {
                            try
                            {
                                if (win != null && await HelperDialogs.ConfirmAsync(win, "Удалить вариант", "Удалить вариант «" + vlbl + "»?"))
                                {
                                    presets = await api.DeleteCustomVariantAsync(pid, vid);
                                    onPresetsChanged(presets);
                                    RenderExistingLists();
                                    onToast("Вариант удалён", "ok");
                                }
                            }
                            catch (Exception ex) { onToast("Ошибка удаления: " + ex.Message, "err"); }
                        };
                        Grid.SetColumn(del, 1);
                        g.Children.Add(lbl);
                        g.Children.Add(del);
                        row.Child = g;
                        cvListPanel.Children.Add(row);
                    }
                }

                cpListPanel.Children.Clear();
                var customPresets = presets.Where(p => p.IsCustom).ToList();
                if (customPresets.Count == 0)
                {
                    TextBlock empty = new TextBlock { Text = "Своих детекторов пока нет.", FontSize = 12, Margin = new Thickness(6) };
                    empty.Bind(TextBlock.ForegroundProperty, Dyn("MutedBrush"));
                    cpListPanel.Children.Add(empty);
                }
                else
                {
                    foreach (var p in customPresets)
                    {
                        int cnt = (p.Variants ?? new List<PresetVariant>()).Sum(v => v.ItemCount);
                        Border row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7) };
                        row.Bind(Border.BackgroundProperty, Dyn("PanelBrush"));
                        Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                        TextBlock lbl = new TextBlock { Text = p.Title + " [" + p.Code + "] (" + cnt + " шт.)", FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                        lbl.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                        Button del = new Button { Content = Icons.MakeRes("x", 13, "DimBrush"), Classes = { "icon-btn", "danger-hover" }, Width = 28, Height = 28 };
                        string pid = p.Id, ptitle = p.Title;
                        del.Click += async (_, __) =>
                        {
                            try
                            {
                                if (win != null && await HelperDialogs.ConfirmAsync(win, "Удалить детектор", "Удалить детектор «" + ptitle + "»?"))
                                {
                                    presets = await api.DeleteCustomPresetAsync(pid);
                                    onPresetsChanged(presets);
                                    PopulatePresetSelect();
                                    RenderExistingLists();
                                    onToast("Детектор удалён", "ok");
                                }
                            }
                            catch (Exception ex) { onToast("Ошибка удаления: " + ex.Message, "err"); }
                        };
                        Grid.SetColumn(del, 1);
                        g.Children.Add(lbl);
                        g.Children.Add(del);
                        row.Child = g;
                        cpListPanel.Children.Add(row);
                    }
                }
            }

            void RenderFolders()
            {
                rootsPanel.Children.Clear();
                if (mediaRoots.Count == 0)
                {
                    TextBlock empty = new TextBlock { Text = "Пользовательские папки не подключены.", FontSize = 12, Margin = new Thickness(4) };
                    empty.Bind(TextBlock.ForegroundProperty, Dyn("MutedBrush"));
                    rootsPanel.Children.Add(empty);
                }
                else
                {
                    foreach (string r in mediaRoots.ToList())
                    {
                        Border row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7) };
                        row.Bind(Border.BackgroundProperty, Dyn("PanelBrush"));
                        Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                        TextBlock lbl = new TextBlock { Text = r, Classes = { "mono", "dim" }, FontSize = 12, Margin = new Thickness(0, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                        ToolTip.SetTip(lbl, r);
                        Button del = new Button { Content = Icons.MakeRes("x", 13, "DimBrush"), Classes = { "icon-btn", "danger-hover" }, Width = 28, Height = 28 };
                        string pathCopy = r;
                        del.Click += async (_, __) =>
                        {
                            try
                            {
                                MediaTreeEnvelope env = await api.RemoveMediaRootAsync(pathCopy);
                                mediaRoots = env.Roots;
                                mediaTree = env.Tree;
                                onMediaChanged(mediaRoots, mediaTree);
                                RenderFolders();
                            }
                            catch (Exception ex) { onToast("Ошибка удаления папки: " + ex.Message, "err"); }
                        };
                        Grid.SetColumn(del, 1);
                        g.Children.Add(lbl);
                        g.Children.Add(del);
                        row.Child = g;
                        rootsPanel.Children.Add(row);
                    }
                }

                treePanel.Children.Clear();
                if (mediaTree.Count == 0)
                {
                    TextBlock empty = new TextBlock { Text = "Пользовательские папки ещё не добавлены.", FontSize = 12.5, Margin = new Thickness(6), TextAlignment = TextAlignment.Center };
                    empty.Bind(TextBlock.ForegroundProperty, Dyn("DimBrush"));
                    treePanel.Children.Add(empty);
                }
                else
                {
                    foreach (MediaFolderNode node in mediaTree) AddTreeNode(treePanel, node, 0);
                }
            }

            void AddTreeNode(StackPanel host, MediaFolderNode node, int depth)
            {
                Button row = new Button { Classes = { "row-btn" }, Padding = new Thickness(8 + depth * 14, 6, 8, 6) };
                Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                TextBlock name = new TextBlock { Text = (node.Children?.Count > 0 ? "▾ " : "• ") + node.Name, FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                name.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                TextBlock cnt = new TextBlock { Text = node.ItemCount.ToString(), Classes = { "mono", "muted" }, FontSize = 11.5 };
                Grid.SetColumn(cnt, 1);
                g.Children.Add(name);
                g.Children.Add(cnt);
                row.Content = g;
                string fid = node.Id;
                row.Click += (_, __) =>
                {
                    onFolderLaunch(fid);
                    win?.Close();
                };
                host.Children.Add(row);
                if (node.Children != null)
                {
                    foreach (MediaFolderNode ch in node.Children) AddTreeNode(host, ch, depth + 1);
                }
            }

            // Pickers
            async Task PickFilesAsync(Action<List<string>> done)
            {
                if (win == null) return;
                try
                {
                    var files = await win.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = "Выберите медиафайлы",
                        AllowMultiple = true,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType("Медиафайлы") { Patterns = new[] { "*.mp4", "*.webm", "*.mov", "*.mkv", "*.avi", "*.jpg", "*.jpeg", "*.png", "*.bmp", "*.webp", "*.wav", "*.mp3", "*.ogg" } },
                            new FilePickerFileType("Все файлы") { Patterns = new[] { "*.*" } }
                        }
                    });
                    var list = files?.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList() ?? new List<string>();
                    if (list.Count > 0) done(list);
                }
                catch (Exception ex) { onToast("Ошибка выбора файлов: " + ex.Message, "err"); }
            }

            async Task PickFolderAsync(Func<string, Task> done)
            {
                if (win == null) return;
                try
                {
                    var folders = await win.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = "Выберите папку с медиафайлами",
                        AllowMultiple = false
                    });
                    if (folders != null && folders.Count > 0)
                    {
                        string? p = folders[0].TryGetLocalPath();
                        if (!string.IsNullOrEmpty(p)) await done(p);
                    }
                }
                catch (Exception ex) { onToast("Ошибка выбора папки: " + ex.Message, "err"); }
            }

            btnCvFiles.Click += async (_, __) => await PickFilesAsync(l => { cvFiles = l; cvFolder = ""; tbCvSummary.Text = FormatPicked(cvFiles, cvFolder); });
            btnCvFolder.Click += async (_, __) => await PickFolderAsync(p => { cvFolder = p; cvFiles = new List<string>(); tbCvSummary.Text = FormatPicked(cvFiles, cvFolder); return Task.CompletedTask; });
            btnCpFiles.Click += async (_, __) => await PickFilesAsync(l => { cpFiles = l; cpFolder = ""; tbCpSummary.Text = FormatPicked(cpFiles, cpFolder); });
            btnCpFolder.Click += async (_, __) => await PickFolderAsync(p => { cpFolder = p; cpFiles = new List<string>(); tbCpSummary.Text = FormatPicked(cpFiles, cpFolder); return Task.CompletedTask; });

            btnCvAdd.Click += async (_, __) =>
            {
                try
                {
                    string pid = (cbPreset.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
                    if (string.IsNullOrEmpty(pid) || (cvFiles.Count == 0 && string.IsNullOrEmpty(cvFolder)))
                    {
                        onToast("Выберите детектор и файлы или папку", "err");
                        return;
                    }
                    DetectorPreset? preset = presets.FirstOrDefault(x => x.Id == pid);
                    string kind = preset?.Kind ?? "video";
                    if (kind == "lpr_animator") kind = "slideshow";
                    presets = await api.AddCustomVariantAsync(pid, tbCvLabel.Text?.Trim() ?? "", kind, cvFiles, cvFolder);
                    cvFiles.Clear(); cvFolder = ""; tbCvLabel.Text = ""; tbCvSummary.Text = "Ничего не выбрано";
                    onPresetsChanged(presets);
                    RenderExistingLists();
                    onToast("Вариант добавлен к детектору", "ok");
                }
                catch (Exception ex) { onToast("Ошибка добавления варианта: " + ex.Message, "err"); }
            };

            btnCpCreate.Click += async (_, __) =>
            {
                try
                {
                    string title = tbCpTitle.Text?.Trim() ?? "";
                    if (string.IsNullOrEmpty(title) || (cpFiles.Count == 0 && string.IsNullOrEmpty(cpFolder)))
                    {
                        onToast("Введите название и выберите файлы или папку", "err");
                        return;
                    }
                    string kind = (cbCpKind.SelectedItem as ComboBoxItem)?.Tag as string ?? "video";
                    string cat = (cbCpCat.SelectedItem as ComboBoxItem)?.Tag as string ?? "detectors";
                    string code = string.IsNullOrWhiteSpace(tbCpCode.Text) ? "CUSTOM" : tbCpCode.Text.Trim();
                    bool playAudio = kind == "audio" || chkCpAudio.IsChecked == true;
                    presets = await api.AddCustomPresetAsync(title, code, cat, kind, playAudio, cpFiles, cpFolder);
                    cpFiles.Clear(); cpFolder = ""; tbCpTitle.Text = ""; tbCpCode.Text = ""; chkCpAudio.IsChecked = false; tbCpSummary.Text = "Ничего не выбрано";
                    onPresetsChanged(presets);
                    PopulatePresetSelect();
                    RenderExistingLists();
                    onToast("Детектор создан", "ok");
                }
                catch (Exception ex) { onToast("Ошибка создания детектора: " + ex.Message, "err"); }
            };

            btnAddRoot.Click += async (_, __) => await PickFolderAsync(async p =>
            {
                MediaTreeEnvelope env = await api.AddMediaRootAsync(p);
                mediaRoots = env.Roots; mediaTree = env.Tree;
                onMediaChanged(mediaRoots, mediaTree);
                RenderFolders();
                onToast("Папка добавлена: " + p, "ok");
            });
            btnRescan.Click += async (_, __) =>
            {
                try
                {
                    MediaTreeEnvelope env = await api.RescanMediaAsync();
                    mediaRoots = env.Roots; mediaTree = env.Tree;
                    onMediaChanged(mediaRoots, mediaTree);
                    RenderFolders();
                    onToast("Дерево файлов обновлено", "ok");
                }
                catch (Exception ex) { onToast("Ошибка обновления: " + ex.Message, "err"); }
            };

            // Assemble tab panes
            StackPanel pane1 = new StackPanel { Spacing = 11 };
            pane1.Children.Add(MakeField("Детектор", cbPreset));
            StackPanel p1Pick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p1Pick.Children.Add(btnCvFiles); p1Pick.Children.Add(btnCvFolder); p1Pick.Children.Add(tbCvSummary);
            pane1.Children.Add(p1Pick);
            Grid p1NameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            StackPanel p1Name = MakeField("Название варианта", tbCvLabel);
            btnCvAdd.VerticalAlignment = VerticalAlignment.Bottom;
            btnCvAdd.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(btnCvAdd, 1);
            p1NameRow.Children.Add(p1Name); p1NameRow.Children.Add(btnCvAdd);
            pane1.Children.Add(p1NameRow);
            pane1.Children.Add(MakeField("Добавленные варианты", WrapListBox(cvListPanel)));

            StackPanel pane2 = new StackPanel { Spacing = 11 };
            Grid p2r1 = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*") };
            var fTitle = MakeField("Название", tbCpTitle);
            var fCode = MakeField("Код", tbCpCode);
            fCode.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(fCode, 1);
            p2r1.Children.Add(fTitle); p2r1.Children.Add(fCode);
            Grid p2r2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            var fCat = MakeField("Раздел", cbCpCat);
            var fKind = MakeField("Тип", cbCpKind);
            fKind.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(fKind, 1);
            p2r2.Children.Add(fCat); p2r2.Children.Add(fKind);
            StackPanel p2Pick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p2Pick.Children.Add(btnCpFiles); p2Pick.Children.Add(btnCpFolder); p2Pick.Children.Add(tbCpSummary);
            pane2.Children.Add(p2r1); pane2.Children.Add(p2r2); pane2.Children.Add(chkCpAudio); pane2.Children.Add(p2Pick); pane2.Children.Add(btnCpCreate);
            pane2.Children.Add(MakeField("Мои детекторы", WrapListBox(cpListPanel)));

            StackPanel pane3 = new StackPanel { Spacing = 10 };
            StackPanel p3Top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p3Top.Children.Add(btnAddRoot); p3Top.Children.Add(btnRescan);
            pane3.Children.Add(p3Top);
            pane3.Children.Add(WrapListBox(rootsPanel, 130));
            pane3.Children.Add(WrapListBox(treePanel, 200));

            void SwitchTab(string id)
            {
                tAddVar.Classes.Set("active", id == "custom-add-variant");
                tNewDet.Classes.Set("active", id == "custom-new-detector");
                tFolders.Classes.Set("active", id == "custom-folders");
                pane1.IsVisible = id == "custom-add-variant";
                pane2.IsVisible = id == "custom-new-detector";
                pane3.IsVisible = id == "custom-folders";
            }

            tAddVar.Click += (_, __) => SwitchTab("custom-add-variant");
            tNewDet.Click += (_, __) => SwitchTab("custom-new-detector");
            tFolders.Click += (_, __) => SwitchTab("custom-folders");

            StackPanel body = new StackPanel { Spacing = 14 };
            body.Children.Add(tabStrip);
            body.Children.Add(pane1);
            body.Children.Add(pane2);
            body.Children.Add(pane3);

            PopulatePresetSelect();
            RenderExistingLists();
            RenderFolders();
            SwitchTab(string.IsNullOrEmpty(initialTab) ? "custom-add-variant" : initialTab);

            Button btnClose = new Button { Content = "Закрыть", Classes = { "btn" } };
            win = HelperDialogs.CreateModalShell("Свои файлы и детекторы", 660, null, body, btnClose);
            btnClose.Click += (_, __) => win.Close();

            await win.ShowDialog(owner);
        }

        private static Border WrapListBox(Control content, double maxH = 190)
        {
            Border b = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(8), MaxHeight = maxH };
            b.Bind(Border.BackgroundProperty, Dyn("InputBgBrush"));
            b.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
            b.Child = new ScrollViewer { Content = content };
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

        private static Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension Dyn(string key)
            => new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key);
    }
}
