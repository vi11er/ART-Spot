using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DetectorQALab
{
    public class ConfigStore
    {
        private readonly object _lock = new object();
        private readonly string _exeDir;
        private readonly string _configPath;
        private AppConfig _config;
        private string _cachedJson;

        public string ConfigPath
        {
            get { return _configPath; }
        }

        public bool IsPortableMode
        {
            get { return File.Exists(Path.Combine(_exeDir, "portable.flag")); }
        }

        public ConfigStore(string exeDir)
        {
            _exeDir = exeDir;
            string portableFlag = Path.Combine(_exeDir, "portable.flag");
            if (File.Exists(portableFlag))
            {
                string dataDir = Path.Combine(_exeDir, "data");
                _configPath = Path.Combine(dataDir, "config.json");
            }
            else
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData)) appData = _exeDir;
                string newDir = Path.Combine(appData, "ART Spot");
                _configPath = Path.Combine(newDir, "config.json");
                string legacyConfig = Path.Combine(Path.Combine(appData, "DetectorQALab"), "config.json");
                if (!File.Exists(_configPath) && File.Exists(legacyConfig))
                {
                    try
                    {
                        if (!Directory.Exists(newDir)) Directory.CreateDirectory(newDir);
                        File.Copy(legacyConfig, _configPath, false);
                    }
                    catch
                    {
                    }
                }
            }
            Load();
        }

        public void Load()
        {
            lock (_lock)
            {
                AppConfig cfg = null;
                if (File.Exists(_configPath))
                {
                    try
                    {
                        string raw = File.ReadAllText(_configPath, Encoding.UTF8);
                        cfg = JsonUtil.Deserialize<AppConfig>(raw);
                    }
                    catch
                    {
                        cfg = null;
                    }
                }
                if (cfg == null) cfg = new AppConfig();
                NormalizeConfig(cfg);
                _config = cfg;
                SaveInternal();
            }
        }

        private void NormalizeConfig(AppConfig cfg)
        {
            if (cfg.Cameras == null) cfg.Cameras = new List<CameraProfile>();
            if (cfg.MediaRoots == null) cfg.MediaRoots = new List<string>();
            if (cfg.CustomPresets == null) cfg.CustomPresets = new List<CustomPresetEntry>();
            if (cfg.CustomVariants == null) cfg.CustomVariants = new List<CustomVariantEntry>();
            foreach (CustomPresetEntry cp in cfg.CustomPresets)
            {
                if (cp.Variants == null) cp.Variants = new List<CustomVariantEntry>();
                foreach (CustomVariantEntry cv in cp.Variants)
                {
                    if (cv.FilePaths == null) cv.FilePaths = new List<string>();
                }
            }
            foreach (CustomVariantEntry cv in cfg.CustomVariants)
            {
                if (cv.FilePaths == null) cv.FilePaths = new List<string>();
            }
            if (cfg.PollIntervalMs < 250) cfg.PollIntervalMs = 1000;
            if (string.IsNullOrEmpty(cfg.SubscribeMode)) cfg.SubscribeMode = "extended";
            if (cfg.SlideDurationSec <= 0) cfg.SlideDurationSec = 5.0;
            if (cfg.BlackGapSec < 0) cfg.BlackGapSec = 2.0;
            if (cfg.LprAnimMode != "approach" && cfg.LprAnimMode != "rotate" && cfg.LprAnimMode != "night_glow" && cfg.LprAnimMode != "static")
            {
                cfg.LprAnimMode = "approach";
            }
            if (cfg.LprAnimDurationSec < 1.5 || cfg.LprAnimDurationSec > 30.0) cfg.LprAnimDurationSec = 5.0;
            if (cfg.LprPlateScale < 0.4 || cfg.LprPlateScale > 2.0) cfg.LprPlateScale = 1.0;
            if (string.IsNullOrEmpty(cfg.LprBgColor)) cfg.LprBgColor = "road";
            if (string.IsNullOrEmpty(cfg.LprCountry)) cfg.LprCountry = "ru";
            if (string.IsNullOrEmpty(cfg.LprPlateType)) cfg.LprPlateType = "all";
            cfg.Theme = string.Equals(cfg.Theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
            Dictionary<string, string> favs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (cfg.FavoriteVariants != null)
            {
                foreach (KeyValuePair<string, string> kv in cfg.FavoriteVariants)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                    {
                        favs[kv.Key.Trim()] = kv.Value.Trim();
                    }
                }
            }
            cfg.FavoriteVariants = favs;

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(docs)) docs = _exeDir;
            string defaultProofs = Path.Combine(Path.Combine(docs, "ART Spot"), "Proofs");
            string legacyProofs = Path.Combine(Path.Combine(docs, "DetectorQALab"), "Proofs");
            if (string.IsNullOrEmpty(cfg.ProofsDir))
            {
                cfg.ProofsDir = defaultProofs;
            }
            else if (string.Equals(cfg.ProofsDir.TrimEnd('\\', '/'), legacyProofs.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                bool legacyEmpty = true;
                try
                {
                    if (Directory.Exists(legacyProofs))
                    {
                        legacyEmpty = Directory.GetFileSystemEntries(legacyProofs).Length == 0;
                    }
                }
                catch
                {
                    legacyEmpty = false;
                }
                if (legacyEmpty) cfg.ProofsDir = defaultProofs;
            }
        }

        public AppConfig GetSnapshot()
        {
            lock (_lock)
            {
                if (string.IsNullOrEmpty(_cachedJson))
                {
                    _cachedJson = JsonUtil.Serialize(_config);
                }
                return JsonUtil.Deserialize<AppConfig>(_cachedJson);
            }
        }

        public void UpdateSettings(int? pollIntervalMs, string subscribeMode, string proofsDir, double? slideDurationSec, double? blackGapSec, string lastCameraId)
        {
            lock (_lock)
            {
                if (pollIntervalMs.HasValue && pollIntervalMs.Value >= 250 && pollIntervalMs.Value <= 30000)
                {
                    _config.PollIntervalMs = pollIntervalMs.Value;
                }
                if (!string.IsNullOrEmpty(subscribeMode))
                {
                    _config.SubscribeMode = (subscribeMode == "extended") ? "extended" : "standard";
                }
                if (!string.IsNullOrEmpty(proofsDir))
                {
                    _config.ProofsDir = proofsDir.Trim();
                }
                if (slideDurationSec.HasValue && slideDurationSec.Value >= 0.5 && slideDurationSec.Value <= 300)
                {
                    _config.SlideDurationSec = slideDurationSec.Value;
                }
                if (blackGapSec.HasValue && blackGapSec.Value >= 0 && blackGapSec.Value <= 60)
                {
                    _config.BlackGapSec = blackGapSec.Value;
                }
                if (lastCameraId != null)
                {
                    _config.LastCameraId = lastCameraId;
                }
                SaveInternal();
            }
        }

        public void UpdateStandPrefs(double? slideDurationSec, double? blackGapSec, string lprAnimMode, double? lprAnimDurationSec, double? lprPlateScale, string lprBgColor, string lprCountry, string lprPlateType, bool? lprLoopSingle)
        {
            lock (_lock)
            {
                if (slideDurationSec.HasValue && slideDurationSec.Value >= 0.5 && slideDurationSec.Value <= 300.0)
                {
                    _config.SlideDurationSec = slideDurationSec.Value;
                }
                if (blackGapSec.HasValue && blackGapSec.Value >= 0.0 && blackGapSec.Value <= 60.0)
                {
                    _config.BlackGapSec = blackGapSec.Value;
                }
                if (lprAnimMode != null)
                {
                    if (lprAnimMode == "approach" || lprAnimMode == "rotate" || lprAnimMode == "night_glow" || lprAnimMode == "static")
                    {
                        _config.LprAnimMode = lprAnimMode;
                    }
                    else
                    {
                        _config.LprAnimMode = "approach";
                    }
                }
                if (lprAnimDurationSec.HasValue && lprAnimDurationSec.Value >= 1.5 && lprAnimDurationSec.Value <= 30.0)
                {
                    _config.LprAnimDurationSec = lprAnimDurationSec.Value;
                }
                if (lprPlateScale.HasValue && lprPlateScale.Value >= 0.4 && lprPlateScale.Value <= 2.0)
                {
                    _config.LprPlateScale = lprPlateScale.Value;
                }
                if (!string.IsNullOrEmpty(lprBgColor))
                {
                    _config.LprBgColor = lprBgColor.Trim();
                }
                if (!string.IsNullOrEmpty(lprCountry))
                {
                    _config.LprCountry = lprCountry.Trim();
                }
                if (!string.IsNullOrEmpty(lprPlateType))
                {
                    _config.LprPlateType = lprPlateType.Trim();
                }
                if (lprLoopSingle.HasValue)
                {
                    _config.LprLoopSingle = lprLoopSingle.Value;
                }
                SaveInternal();
            }
        }

        public void UpdateUiPrefs(string theme, bool? newYearMode, bool? autoOpenStand, string snowHintSeenSeason = null)
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(theme))
                {
                    _config.Theme = string.Equals(theme.Trim(), "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
                }
                if (newYearMode.HasValue)
                {
                    _config.NewYearMode = newYearMode.Value;
                }
                if (autoOpenStand.HasValue)
                {
                    _config.AutoOpenStand = autoOpenStand.Value;
                }
                if (snowHintSeenSeason != null)
                {
                    _config.SnowHintSeenSeason = snowHintSeenSeason.Trim();
                }
                SaveInternal();
            }
        }

        public void SetFavoriteVariant(string presetId, string variantId)
        {
            if (string.IsNullOrEmpty(presetId)) return;
            lock (_lock)
            {
                if (_config.FavoriteVariants == null)
                {
                    _config.FavoriteVariants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
                string pk = presetId.Trim();
                if (string.IsNullOrEmpty(variantId))
                {
                    _config.FavoriteVariants.Remove(pk);
                }
                else
                {
                    _config.FavoriteVariants[pk] = variantId.Trim();
                }
                SaveInternal();
            }
        }

        public CameraProfile UpsertCamera(CameraProfile cam)
        {
            lock (_lock)
            {
                if (cam == null) return null;
                if (string.IsNullOrEmpty(cam.Id))
                {
                    cam.Id = Guid.NewGuid().ToString("N").Substring(0, 10);
                }
                if (cam.Port <= 0) cam.Port = 80;
                if (string.IsNullOrEmpty(cam.Protocol)) cam.Protocol = "http";
                if (string.IsNullOrEmpty(cam.Name)) cam.Name = cam.Ip;

                int idx = -1;
                for (int i = 0; i < _config.Cameras.Count; i++)
                {
                    if (_config.Cameras[i].Id == cam.Id)
                    {
                        idx = i;
                        break;
                    }
                }
                if (idx >= 0) _config.Cameras[idx] = cam;
                else _config.Cameras.Add(cam);

                _config.LastCameraId = cam.Id;
                SaveInternal();
                return cam;
            }
        }

        public bool DeleteCamera(string id)
        {
            lock (_lock)
            {
                bool removed = false;
                for (int i = _config.Cameras.Count - 1; i >= 0; i--)
                {
                    if (_config.Cameras[i].Id == id)
                    {
                        _config.Cameras.RemoveAt(i);
                        removed = true;
                    }
                }
                if (_config.LastCameraId == id) _config.LastCameraId = "";
                if (removed) SaveInternal();
                return removed;
            }
        }

        public List<CameraProfile> ExportCameras(bool includePasswords)
        {
            lock (_lock)
            {
                List<CameraProfile> list = new List<CameraProfile>();
                foreach (CameraProfile c in _config.Cameras)
                {
                    list.Add(new CameraProfile
                    {
                        Id = c.Id,
                        Name = c.Name,
                        Ip = c.Ip,
                        Port = c.Port,
                        Protocol = c.Protocol,
                        Username = c.Username,
                        Password = includePasswords ? c.Password : "",
                        Notes = c.Notes
                    });
                }
                return list;
            }
        }

        public int ImportCameras(List<CameraProfile> imported)
        {
            if (imported == null) return 0;
            lock (_lock)
            {
                int added = 0;
                foreach (CameraProfile c in imported)
                {
                    if (c == null || string.IsNullOrEmpty(c.Ip)) continue;
                    bool exists = false;
                    foreach (CameraProfile cur in _config.Cameras)
                    {
                        if (string.Equals(cur.Ip, c.Ip, StringComparison.OrdinalIgnoreCase) &&
                            cur.Port == (c.Port > 0 ? c.Port : 80) &&
                            string.Equals(cur.Name, c.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        CameraProfile copy = new CameraProfile
                        {
                            Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                            Name = string.IsNullOrEmpty(c.Name) ? c.Ip : c.Name,
                            Ip = c.Ip.Trim(),
                            Port = c.Port > 0 ? c.Port : 80,
                            Protocol = string.IsNullOrEmpty(c.Protocol) ? "http" : c.Protocol,
                            Username = string.IsNullOrEmpty(c.Username) ? "admin" : c.Username,
                            Password = c.Password ?? "",
                            Notes = c.Notes ?? ""
                        };
                        _config.Cameras.Add(copy);
                        added++;
                    }
                }
                if (added > 0) SaveInternal();
                return added;
            }
        }

        public bool AddMediaRoot(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string full;
            try { full = Path.GetFullPath(path.Trim()); }
            catch { return false; }
            if (!Directory.Exists(full)) return false;

            lock (_lock)
            {
                foreach (string r in _config.MediaRoots)
                {
                    if (string.Equals(r, full, StringComparison.OrdinalIgnoreCase)) return true;
                }
                _config.MediaRoots.Add(full);
                SaveInternal();
                return true;
            }
        }

        public bool RemoveMediaRoot(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            lock (_lock)
            {
                bool removed = false;
                for (int i = _config.MediaRoots.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_config.MediaRoots[i], path, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.MediaRoots.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) SaveInternal();
                return removed;
            }
        }

        public CustomVariantEntry AddCustomVariant(CustomVariantEntry entry)
        {
            if (entry == null) return null;
            lock (_lock)
            {
                entry.Id = "cv_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                entry.PresetId = (entry.PresetId ?? "").Trim();
                entry.Label = (entry.Label ?? "").Trim();
                if (string.IsNullOrEmpty(entry.Kind)) entry.Kind = "video";
                entry.FilePath = (entry.FilePath ?? "").Trim();
                entry.FolderPath = (entry.FolderPath ?? "").Trim();
                if (entry.FilePaths == null) entry.FilePaths = new List<string>();

                List<string> cleaned = new List<string>();
                foreach (string fp in entry.FilePaths)
                {
                    if (!string.IsNullOrEmpty(fp) && !cleaned.Contains(fp.Trim())) cleaned.Add(fp.Trim());
                }
                if (!string.IsNullOrEmpty(entry.FilePath) && !cleaned.Contains(entry.FilePath)) cleaned.Add(entry.FilePath);
                entry.FilePaths = cleaned;
                if (string.IsNullOrEmpty(entry.FilePath) && cleaned.Count == 1) entry.FilePath = cleaned[0];

                if (string.IsNullOrEmpty(entry.Label))
                {
                    if (!string.IsNullOrEmpty(entry.FolderPath)) entry.Label = Path.GetFileName(entry.FolderPath.TrimEnd('\\', '/'));
                    else if (cleaned.Count == 1) entry.Label = Path.GetFileNameWithoutExtension(cleaned[0]);
                    else entry.Label = "Свои файлы (" + cleaned.Count + ")";
                }

                CustomPresetEntry owner = null;
                foreach (CustomPresetEntry cp in _config.CustomPresets)
                {
                    if (string.Equals(cp.Id, entry.PresetId, StringComparison.OrdinalIgnoreCase))
                    {
                        owner = cp;
                        break;
                    }
                }
                if (owner != null)
                {
                    if (owner.Variants == null) owner.Variants = new List<CustomVariantEntry>();
                    owner.Variants.Add(entry);
                }
                else
                {
                    _config.CustomVariants.Add(entry);
                }
                SaveInternal();
                return entry;
            }
        }

        public bool DeleteCustomVariant(string presetId, string variantId)
        {
            if (string.IsNullOrEmpty(variantId)) return false;
            lock (_lock)
            {
                bool removed = false;
                for (int i = _config.CustomVariants.Count - 1; i >= 0; i--)
                {
                    if (_config.CustomVariants[i].Id == variantId &&
                        (string.IsNullOrEmpty(presetId) || string.Equals(_config.CustomVariants[i].PresetId, presetId, StringComparison.OrdinalIgnoreCase)))
                    {
                        _config.CustomVariants.RemoveAt(i);
                        removed = true;
                    }
                }
                foreach (CustomPresetEntry cp in _config.CustomPresets)
                {
                    if (cp.Variants == null) continue;
                    for (int i = cp.Variants.Count - 1; i >= 0; i--)
                    {
                        if (cp.Variants[i].Id == variantId)
                        {
                            cp.Variants.RemoveAt(i);
                            removed = true;
                        }
                    }
                }
                if (removed) SaveInternal();
                return removed;
            }
        }

        public CustomPresetEntry UpsertCustomPreset(CustomPresetEntry preset)
        {
            if (preset == null) return null;
            lock (_lock)
            {
                if (string.IsNullOrEmpty(preset.Id))
                {
                    preset.Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                }
                preset.Title = (preset.Title ?? "").Trim();
                if (string.IsNullOrEmpty(preset.Title)) preset.Title = "Новый детектор";
                preset.Code = (preset.Code ?? "").Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(preset.Code)) preset.Code = "CUSTOM";
                preset.Category = (preset.Category == "extra") ? "extra" : "detectors";
                if (string.IsNullOrEmpty(preset.Kind)) preset.Kind = "video";
                if (preset.Kind == "audio") preset.PlayAudio = true;
                preset.Description = (preset.Description ?? "").Trim();
                if (preset.Variants == null) preset.Variants = new List<CustomVariantEntry>();

                foreach (CustomVariantEntry cv in preset.Variants)
                {
                    if (string.IsNullOrEmpty(cv.Id)) cv.Id = "cv_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    cv.PresetId = preset.Id;
                    if (string.IsNullOrEmpty(cv.Kind)) cv.Kind = preset.Kind;
                    if (cv.FilePaths == null) cv.FilePaths = new List<string>();
                }

                int idx = -1;
                for (int i = 0; i < _config.CustomPresets.Count; i++)
                {
                    if (string.Equals(_config.CustomPresets[i].Id, preset.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
                if (idx >= 0) _config.CustomPresets[idx] = preset;
                else _config.CustomPresets.Add(preset);

                SaveInternal();
                return preset;
            }
        }

        public bool DeleteCustomPreset(string presetId)
        {
            if (string.IsNullOrEmpty(presetId)) return false;
            lock (_lock)
            {
                bool removed = false;
                for (int i = _config.CustomPresets.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_config.CustomPresets[i].Id, presetId, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.CustomPresets.RemoveAt(i);
                        removed = true;
                    }
                }
                for (int i = _config.CustomVariants.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_config.CustomVariants[i].PresetId, presetId, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.CustomVariants.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) SaveInternal();
                return removed;
            }
        }

        private void SaveInternal()
        {
            try
            {
                string dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string compact = JsonUtil.Serialize(_config);
                _cachedJson = compact;
                string json = JsonUtil.PrettyPrint(compact);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath))
                {
                    File.Delete(_configPath);
                }
                File.Move(tmp, _configPath);
            }
            catch
            {
            }
        }
    }
}
