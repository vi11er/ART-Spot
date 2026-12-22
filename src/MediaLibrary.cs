using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DetectorQALab
{
    public class MediaLibrary
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, MediaItem> _itemsById = new Dictionary<string, MediaItem>();
        private readonly Dictionary<string, MediaItem> _bundledByRelPath = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<MediaItem>> _bundledByRelFolder = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, MediaItem> _externalByPath = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, MediaFolderNode> _foldersById = new Dictionary<string, MediaFolderNode>();
        private readonly Dictionary<string, List<MediaItem>> _folderFlatItems = new Dictionary<string, List<MediaItem>>();
        private List<MediaFolderNode> _roots = new List<MediaFolderNode>();
        private string _bundledRootDir = "";
        private int _nextItemNum = 1;
        private int _nextBundledNum = 1;

        private static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif" };
        private static readonly HashSet<string> VideoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".webm", ".mov", ".mkv", ".avi", ".m4v" };
        private static readonly HashSet<string> AudioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".wav", ".mp3", ".ogg", ".m4a", ".aac" };

        public void LoadBundledMedia(string bundledMediaDir)
        {
            Dictionary<string, MediaItem> byRel = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<MediaItem>> byFolder = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(bundledMediaDir) && Directory.Exists(bundledMediaDir))
            {
                string fullRoot = Path.GetFullPath(bundledMediaDir);
                _bundledRootDir = fullRoot;
                ScanBundledDir(fullRoot, fullRoot, byRel, byFolder);
            }

            lock (_lock)
            {
                _bundledByRelPath.Clear();
                foreach (KeyValuePair<string, MediaItem> kv in byRel)
                {
                    _bundledByRelPath[kv.Key] = kv.Value;
                    _itemsById[kv.Value.Id] = kv.Value;
                }
                _bundledByRelFolder.Clear();
                foreach (KeyValuePair<string, List<MediaItem>> kv in byFolder)
                {
                    _bundledByRelFolder[kv.Key] = kv.Value;
                }
            }
        }

        private void ScanBundledDir(
            string dirPath,
            string rootPath,
            Dictionary<string, MediaItem> byRel,
            Dictionary<string, List<MediaItem>> byFolder)
        {
            string relDir = NormalizeRel(MakeRelativePath(rootPath, dirPath));
            if (string.Equals(dirPath, rootPath, StringComparison.OrdinalIgnoreCase)) relDir = "";

            List<MediaItem> list = new List<MediaItem>();
            DirectoryInfo di = new DirectoryInfo(dirPath);

            try
            {
                FileInfo[] files = di.GetFiles();
                Array.Sort(files, delegate(FileInfo a, FileInfo b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                foreach (FileInfo fi in files)
                {
                    string kind = GetKind(fi.Extension);
                    if (kind == null) continue;

                    string relFile = NormalizeRel(MakeRelativePath(rootPath, fi.FullName));
                    MediaItem item = new MediaItem();
                    item.Id = "b" + (_nextBundledNum++);
                    item.FileName = fi.Name;
                    item.Name = Path.GetFileNameWithoutExtension(fi.Name);
                    item.Kind = kind;
                    item.Ext = fi.Extension.ToLowerInvariant();
                    item.FolderPath = fi.FullName;
                    item.RelativePath = relFile;
                    item.SizeBytes = fi.Length;

                    string expLabel;
                    string expType;
                    InferExpected(fi.FullName, rootPath, kind, out expLabel, out expType);
                    item.ExpectedLabel = expLabel;
                    item.ExpectedType = expType;

                    byRel[relFile] = item;
                    list.Add(item);
                }
            }
            catch
            {
            }

            try
            {
                DirectoryInfo[] subs = di.GetDirectories();
                Array.Sort(subs, delegate(DirectoryInfo a, DirectoryInfo b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                foreach (DirectoryInfo sub in subs)
                {
                    if ((sub.Attributes & FileAttributes.Hidden) != 0) continue;
                    ScanBundledDir(sub.FullName, rootPath, byRel, byFolder);
                    string subRel = NormalizeRel(MakeRelativePath(rootPath, sub.FullName));
                    List<MediaItem> subItems;
                    if (byFolder.TryGetValue(subRel, out subItems))
                    {
                        list.AddRange(subItems);
                    }
                }
            }
            catch
            {
            }

            byFolder[relDir] = list;
        }

        public MediaItem GetBundledFile(string relPath)
        {
            string key = NormalizeRel(relPath);
            if (string.IsNullOrEmpty(key)) return null;
            lock (_lock)
            {
                MediaItem item;
                if (_bundledByRelPath.TryGetValue(key, out item)) return item;
                return null;
            }
        }

        public List<MediaItem> GetBundledFolderItems(string relFolder)
        {
            string key = NormalizeRel(relFolder);
            if (string.IsNullOrEmpty(key)) return new List<MediaItem>();
            lock (_lock)
            {
                List<MediaItem> list;
                if (_bundledByRelFolder.TryGetValue(key, out list))
                {
                    return new List<MediaItem>(list);
                }
                return new List<MediaItem>();
            }
        }

        private static string NormalizeRel(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            return p.Replace('\\', '/').Trim('/');
        }

        public void Rescan(List<string> rootPaths)
        {
            Dictionary<string, MediaItem> newItems = new Dictionary<string, MediaItem>();
            Dictionary<string, MediaFolderNode> newFolders = new Dictionary<string, MediaFolderNode>();
            Dictionary<string, List<MediaItem>> newFlat = new Dictionary<string, List<MediaItem>>();
            List<MediaFolderNode> newRoots = new List<MediaFolderNode>();

            if (rootPaths != null)
            {
                foreach (string root in rootPaths)
                {
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                    MediaFolderNode node = ScanDirectory(root, root, newItems, newFolders, newFlat);
                    if (node != null)
                    {
                        newRoots.Add(node);
                    }
                }
            }

            lock (_lock)
            {
                _itemsById.Clear();
                foreach (KeyValuePair<string, MediaItem> kv in _bundledByRelPath) _itemsById[kv.Value.Id] = kv.Value;
                foreach (KeyValuePair<string, MediaItem> kv in _externalByPath) _itemsById[kv.Value.Id] = kv.Value;
                foreach (KeyValuePair<string, MediaItem> kv in newItems) _itemsById[kv.Key] = kv.Value;

                _foldersById.Clear();
                foreach (KeyValuePair<string, MediaFolderNode> kv in newFolders) _foldersById[kv.Key] = kv.Value;

                _folderFlatItems.Clear();
                foreach (KeyValuePair<string, List<MediaItem>> kv in newFlat) _folderFlatItems[kv.Key] = kv.Value;

                _roots = newRoots;
            }
        }

        private MediaFolderNode ScanDirectory(
            string dirPath,
            string rootPath,
            Dictionary<string, MediaItem> itemsMap,
            Dictionary<string, MediaFolderNode> foldersMap,
            Dictionary<string, List<MediaItem>> flatMap)
        {
            DirectoryInfo di = new DirectoryInfo(dirPath);
            string folderId = ComputeShortHash(dirPath.ToLowerInvariant());
            MediaFolderNode node = new MediaFolderNode();
            node.Id = folderId;
            node.Name = di.Name;
            node.FullPath = di.FullName;

            List<MediaItem> allSubItems = new List<MediaItem>();

            try
            {
                FileInfo[] files = di.GetFiles();
                Array.Sort(files, delegate(FileInfo a, FileInfo b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                foreach (FileInfo fi in files)
                {
                    string ext = fi.Extension;
                    string kind = GetKind(ext);
                    if (kind == null) continue;

                    string itemId = "m" + (_nextItemNum++);
                    MediaItem item = new MediaItem();
                    item.Id = itemId;
                    item.FileName = fi.Name;
                    item.Name = Path.GetFileNameWithoutExtension(fi.Name);
                    item.Kind = kind;
                    item.Ext = ext.ToLowerInvariant();
                    item.FolderPath = fi.FullName;
                    item.RelativePath = MakeRelativePath(rootPath, fi.FullName);
                    item.SizeBytes = fi.Length;

                    string expLabel;
                    string expType;
                    InferExpected(fi.FullName, rootPath, kind, out expLabel, out expType);
                    item.ExpectedLabel = expLabel;
                    item.ExpectedType = expType;

                    node.Items.Add(item);
                    itemsMap[itemId] = item;
                    allSubItems.Add(item);
                }
            }
            catch
            {
            }

            node.DirectCount = node.Items.Count;

            try
            {
                DirectoryInfo[] subDirs = di.GetDirectories();
                Array.Sort(subDirs, delegate(DirectoryInfo a, DirectoryInfo b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                foreach (DirectoryInfo sub in subDirs)
                {
                    if ((sub.Attributes & FileAttributes.Hidden) != 0) continue;
                    MediaFolderNode child = ScanDirectory(sub.FullName, rootPath, itemsMap, foldersMap, flatMap);
                    if (child != null && child.ItemCount > 0)
                    {
                        node.Children.Add(child);
                        List<MediaItem> childFlat;
                        if (flatMap.TryGetValue(child.Id, out childFlat))
                        {
                            allSubItems.AddRange(childFlat);
                        }
                    }
                }
            }
            catch
            {
            }

            node.ItemCount = allSubItems.Count;
            foldersMap[folderId] = node;
            flatMap[folderId] = allSubItems;
            return node;
        }

        private static string GetKind(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return null;
            if (ImageExts.Contains(ext)) return "image";
            if (VideoExts.Contains(ext)) return "video";
            if (AudioExts.Contains(ext)) return "audio";
            return null;
        }

        private static string MakeRelativePath(string rootPath, string fullPath)
        {
            if (fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullPath.Substring(rootPath.Length).TrimStart('\\', '/');
                return string.IsNullOrEmpty(rel) ? Path.GetFileName(fullPath) : rel;
            }
            return fullPath;
        }

        private static string ComputeShortHash(string input)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(input));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 6; i++)
                {
                    sb.Append(bytes[i].ToString("x2"));
                }
                return "f_" + sb.ToString();
            }
        }

        public static void InferExpected(string fullPath, string rootPath, string kind, out string expectedLabel, out string expectedType)
        {
            string lower = fullPath.ToLowerInvariant();
            string baseName = Path.GetFileNameWithoutExtension(fullPath);
            string parentName = Path.GetFileName(Path.GetDirectoryName(fullPath)) ?? "";

            // 1. Colors
            if (lower.Contains("\\цвета\\") || lower.Contains("/цвета/") || lower.Contains("\\colors\\") || lower.Contains("/colors/"))
            {
                expectedType = "color";
                expectedLabel = CleanFileTitle(baseName);
                return;
            }

            // 2. Car types
            if (lower.Contains("\\типы\\") || lower.Contains("/типы/") || lower.Contains("\\types\\") || lower.Contains("/types/") || lower.Contains("\\car_types\\") || lower.Contains("\\vehicle_types\\"))
            {
                expectedType = "car_type";
                expectedLabel = CleanFileTitle(baseName);
                return;
            }

            // 3. Car brands (e.g., "BMW - 3 Series.jpg" -> "BMW")
            if (lower.Contains("марки") || lower.Contains("brand"))
            {
                expectedType = "car_brand";
                int dashIdx = baseName.IndexOf(" - ", StringComparison.Ordinal);
                if (dashIdx > 0)
                {
                    expectedLabel = baseName.Substring(0, dashIdx).Trim();
                }
                else
                {
                    expectedLabel = CleanFileTitle(baseName);
                }
                return;
            }

            // 4. Rare sounds (e.g., "01_glass_break.wav")
            if (kind == "audio" || lower.Contains("редкие звуки") || lower.Contains("rare_sound") || lower.Contains("rare sound"))
            {
                expectedType = "rare_sound";
                string cleaned = Regex.Replace(baseName, @"^\d+[_\-\s]+", "");
                if (cleaned.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Glass Break / Разбитие стекла";
                else if (cleaned.IndexOf("baby", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Baby Cry / Плач ребёнка";
                else if (cleaned.IndexOf("siren", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Siren / Сирена";
                else if (cleaned.IndexOf("dog", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Dog Bark / Лай собаки";
                else if (cleaned.IndexOf("gun", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Gunshot / Выстрел";
                else if (cleaned.IndexOf("scream", StringComparison.OrdinalIgnoreCase) >= 0) expectedLabel = "Scream / Крик";
                else expectedLabel = cleaned.Replace('_', ' ').Trim();
                return;
            }

            // 5. License plates (ANPR / Номера / lpr_plates)
            if (lower.Contains("номер") || lower.Contains("anpr") || lower.Contains("plate") || lower.Contains("lpr"))
            {
                expectedType = "plate";
                // Try extract plate-like token if filename contains explicit plate like A777AA77, M284AO70, 001D00177
                Match m = Regex.Match(baseName, @"(?:^|_)([A-ZА-Я0-9]{2,4}[A-ZА-Я]{1,2}\d{2,4}|\d{3}[A-Z]\d{3}\d{2})$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    expectedLabel = m.Groups[1].Value.ToUpperInvariant();
                }
                else
                {
                    expectedLabel = CleanFileTitle(baseName);
                }
                return;
            }

            // 6. Fire / Smoke
            if (lower.Contains("пожар") || lower.Contains("дым") || lower.Contains("fire") || lower.Contains("smoke"))
            {
                expectedType = "fire_smoke";
                if (lower.Contains("smoke") || lower.Contains("дым")) expectedLabel = "Smoke / Дым";
                else expectedLabel = "Fire / Огонь";
                return;
            }

            // 7. Non-motorized transport
            if (lower.Contains("без мотора") || lower.Contains("cyclist") || lower.Contains("scooter") || lower.Contains("nonmotor") || lower.Contains("велосип"))
            {
                expectedType = "non_motor";
                expectedLabel = "Non-Motorized / Велосипед или самокат";
                return;
            }

            // 8. Human attributes (full-body photos)
            if (lower.Contains("\\attributes\\people") || lower.Contains("/attributes/people"))
            {
                expectedType = "human_attr";
                expectedLabel = CleanFileTitle(baseName);
                return;
            }

            // 9. Fall detection
            if (lower.Contains("fall_indoor") || lower.Contains("\\fall\\") || lower.Contains("/fall/"))
            {
                expectedType = "fall";
                expectedLabel = "Fall / Падение человека";
                return;
            }

            // 10. People / Faces
            if (lower.Contains("\\люди\\") || lower.Contains("/люди/") || lower.Contains("people") || lower.Contains("face") || lower.Contains("pedestrian"))
            {
                expectedType = "people";
                expectedLabel = "Person / Pedestrian";
                return;
            }

            // 9. Vehicles generic
            if (lower.Contains("\\машины\\") || lower.Contains("/машины/") || lower.Contains("vehicle") || lower.Contains("car"))
            {
                expectedType = "vehicle";
                expectedLabel = CleanFileTitle(baseName);
                return;
            }

            expectedType = "generic";
            expectedLabel = CleanFileTitle(baseName);
        }

        private static string CleanFileTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string r = Regex.Replace(s, @"^\d+[_\-\s]+", "");
            r = r.Replace('_', ' ').Trim();
            return string.IsNullOrEmpty(r) ? s : r;
        }

        public MediaItem RegisterExternalFile(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return null;
            string fp;
            try { fp = Path.GetFullPath(fullPath.Trim()); }
            catch { return null; }
            if (!File.Exists(fp)) return null;

            FileInfo fi = new FileInfo(fp);
            string kind = GetKind(fi.Extension);
            if (kind == null) return null;

            lock (_lock)
            {
                MediaItem existing;
                if (_externalByPath.TryGetValue(fp, out existing))
                {
                    _itemsById[existing.Id] = existing;
                    return existing;
                }

                MediaItem item = new MediaItem();
                item.Id = "ext_" + ComputeShortHash(fp.ToLowerInvariant());
                item.FileName = fi.Name;
                item.Name = Path.GetFileNameWithoutExtension(fi.Name);
                item.Kind = kind;
                item.Ext = fi.Extension.ToLowerInvariant();
                item.FolderPath = fi.FullName;
                item.RelativePath = fi.Name;
                item.SizeBytes = fi.Length;

                string expLabel;
                string expType;
                InferExpected(fi.FullName, Path.GetDirectoryName(fi.FullName) ?? "", kind, out expLabel, out expType);
                item.ExpectedLabel = expLabel;
                item.ExpectedType = expType;

                _externalByPath[fp] = item;
                _itemsById[item.Id] = item;
                return item;
            }
        }

        public List<MediaItem> GetExternalFolderItems(string folderPath)
        {
            List<MediaItem> result = new List<MediaItem>();
            if (string.IsNullOrEmpty(folderPath)) return result;
            string fullDir;
            try { fullDir = Path.GetFullPath(folderPath.Trim()); }
            catch { return result; }
            if (!Directory.Exists(fullDir)) return result;

            List<string> files = new List<string>();
            CollectMediaFilesRecursive(fullDir, files);
            files.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string f in files)
            {
                MediaItem m = RegisterExternalFile(f);
                if (m != null) result.Add(m);
            }
            return result;
        }

        private static void CollectMediaFilesRecursive(string dir, List<string> outFiles)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    if (GetKind(Path.GetExtension(f)) != null) outFiles.Add(f);
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    DirectoryInfo di = new DirectoryInfo(sub);
                    if ((di.Attributes & FileAttributes.Hidden) != 0) continue;
                    CollectMediaFilesRecursive(sub, outFiles);
                }
            }
            catch
            {
            }
        }

        public List<MediaFolderNode> GetTree()
        {
            lock (_lock)
            {
                return _roots;
            }
        }

        public MediaItem GetItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_lock)
            {
                MediaItem item;
                if (_itemsById.TryGetValue(id, out item)) return item;
                return null;
            }
        }

        public MediaFolderNode GetFolder(string folderId)
        {
            if (string.IsNullOrEmpty(folderId)) return null;
            lock (_lock)
            {
                MediaFolderNode node;
                if (_foldersById.TryGetValue(folderId, out node)) return node;
                return null;
            }
        }

        public List<MediaItem> GetFolderFlatItems(string folderId)
        {
            if (string.IsNullOrEmpty(folderId)) return new List<MediaItem>();
            lock (_lock)
            {
                List<MediaItem> list;
                if (_folderFlatItems.TryGetValue(folderId, out list))
                {
                    return new List<MediaItem>(list);
                }
                return new List<MediaItem>();
            }
        }
    }
}
