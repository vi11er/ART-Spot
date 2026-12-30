using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
#if NET8_0_OR_GREATER
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
#else
using System.Web.Script.Serialization;
#endif

namespace DetectorQALab
{
    public class CameraProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Ip { get; set; }
        public int Port { get; set; }
        public string Protocol { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string Notes { get; set; }

        public CameraProfile()
        {
            Id = "";
            Name = "";
            Ip = "";
            Port = 80;
            Protocol = "http";
            Username = "admin";
            Password = "";
            Notes = "";
        }
    }

    public class CameraDetectorCap
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Ability { get; set; }
        public string Supported { get; set; } // "yes", "no", "unknown"
        public bool Enabled { get; set; }
        public List<string> ActiveRules { get; set; }
        public string Source { get; set; }

        public CameraDetectorCap()
        {
            Key = "";
            Label = "";
            Ability = "";
            Supported = "unknown";
            ActiveRules = new List<string>();
            Source = "";
        }
    }

    public class CameraProbeResult
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public string CameraIp { get; set; }
        public string DeviceModel { get; set; }
        public string FirmwareVersion { get; set; }
        public string SiteVersion { get; set; }
        public string Channel { get; set; }
        public bool ChnSmartOk { get; set; }
        public List<CameraDetectorCap> Detectors { get; set; }

        public CameraProbeResult()
        {
            Error = "";
            CameraIp = "";
            DeviceModel = "";
            FirmwareVersion = "";
            SiteVersion = "";
            Channel = "CH1";
            Detectors = new List<CameraDetectorCap>();
        }
    }

    public class CustomVariantEntry
    {
        public string Id { get; set; }
        public string PresetId { get; set; }
        public string Label { get; set; }
        public string Kind { get; set; } // video, slideshow, audio
        public string FilePath { get; set; }
        public List<string> FilePaths { get; set; }
        public string FolderPath { get; set; }

        public CustomVariantEntry()
        {
            Id = "";
            PresetId = "";
            Label = "";
            Kind = "video";
            FilePath = "";
            FilePaths = new List<string>();
            FolderPath = "";
        }
    }

    public class CustomPresetEntry
    {
        public string Id { get; set; }
        public string Category { get; set; } // detectors, extra
        public string Code { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Kind { get; set; } // video, slideshow, audio
        public bool PlayAudio { get; set; }
        public List<CustomVariantEntry> Variants { get; set; }

        public CustomPresetEntry()
        {
            Id = "";
            Category = "detectors";
            Code = "CUSTOM";
            Title = "";
            Description = "";
            Kind = "video";
            PlayAudio = false;
            Variants = new List<CustomVariantEntry>();
        }
    }

    public class AppConfig
    {
        public List<CameraProfile> Cameras { get; set; }
        public string LastCameraId { get; set; }
        public List<string> MediaRoots { get; set; }
        public List<CustomPresetEntry> CustomPresets { get; set; }
        public List<CustomVariantEntry> CustomVariants { get; set; }
        public string ProofsDir { get; set; }
        public int PollIntervalMs { get; set; }
        public string SubscribeMode { get; set; }
        public double SlideDurationSec { get; set; }
        public double BlackGapSec { get; set; }
        public string LprAnimMode { get; set; }
        public double LprAnimDurationSec { get; set; }
        public double LprPlateScale { get; set; }
        public string LprBgColor { get; set; }
        public string LprCountry { get; set; }
        public string LprPlateType { get; set; }
        public bool LprLoopSingle { get; set; }
        public Dictionary<string, string> FavoriteVariants { get; set; }
        public string Theme { get; set; }
        public bool NewYearMode { get; set; }
        public string SnowHintSeenSeason { get; set; }
        public bool AutoOpenStand { get; set; }

        public AppConfig()
        {
            Cameras = new List<CameraProfile>();
            LastCameraId = "";
            MediaRoots = new List<string>();
            CustomPresets = new List<CustomPresetEntry>();
            CustomVariants = new List<CustomVariantEntry>();
            ProofsDir = "";
            PollIntervalMs = 1000;
            SubscribeMode = "extended";
            SlideDurationSec = 5.0;
            BlackGapSec = 2.0;
            LprAnimMode = "approach";
            LprAnimDurationSec = 5.0;
            LprPlateScale = 1.0;
            LprBgColor = "road";
            LprCountry = "ru";
            LprPlateType = "all";
            LprLoopSingle = false;
            FavoriteVariants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Theme = "dark";
            NewYearMode = false;
            SnowHintSeenSeason = "";
            AutoOpenStand = true;
        }
    }

    public class CameraSessionStatus
    {
        public bool Connected { get; set; }
        public bool Connecting { get; set; }
        public bool Polling { get; set; }
        public string CameraIp { get; set; }
        public int Port { get; set; }
        public string Protocol { get; set; }
        public string SiteVersion { get; set; }
        public string DeviceType { get; set; }
        public string DeviceModel { get; set; }
        public string FirmwareVersion { get; set; }
        public string CustomName { get; set; }
        public bool LoginExclusivity { get; set; }
        public string LastError { get; set; }
        public int HeartbeatOkCount { get; set; }
        public string LastHeartbeatAt { get; set; }
        public int ReaderId { get; set; }
        public int Sequence { get; set; }
        public int LapNumber { get; set; }
        public bool HasLapNumber { get; set; }
        public int EventCount { get; set; }
        public string SubscribeMode { get; set; }
        public int PollIntervalMs { get; set; }
        public bool FilterEnabledOnly { get; set; }
        public bool HasEnabledSnapshot { get; set; }
        public List<string> EnabledDetectors { get; set; }

        public CameraSessionStatus()
        {
            CameraIp = "";
            Port = 80;
            Protocol = "http";
            SiteVersion = "";
            DeviceType = "";
            DeviceModel = "";
            FirmwareVersion = "";
            CustomName = "";
            LastError = "";
            LastHeartbeatAt = "";
            ReaderId = -1;
            SubscribeMode = "extended";
            PollIntervalMs = 1000;
            FilterEnabledOnly = true;
            HasEnabledSnapshot = false;
            EnabledDetectors = new List<string>();
        }
    }

    public class BBoxInfo
    {
        public bool HasBox { get; set; }
        public string Format { get; set; }
        public int X1 { get; set; }
        public int Y1 { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string RawTopLeft { get; set; }
        public string RawBottomRight { get; set; }
        public bool InBounds { get; set; }
        public bool ResolutionMatch { get; set; }
        public bool HasEmptyCoords { get; set; }
        public bool HasTopLeftField { get; set; }
        public bool HasBottomRightField { get; set; }

        public BBoxInfo()
        {
            Format = "";
            RawTopLeft = "";
            RawBottomRight = "";
        }
    }

    public class NormalizedEvent
    {
        public string Id { get; set; }
        public string ReceivedAt { get; set; }
        public string ReceivedIso { get; set; }
        public string CameraTime { get; set; }
        public string Channel { get; set; }
        public string Detector { get; set; }
        public string DetectorLabel { get; set; }
        public bool IsNoise { get; set; }
        public string Summary { get; set; }
        public List<string> Rules { get; set; }
        public string AlarmVal { get; set; }
        public Dictionary<string, string> Attributes { get; set; }
        public bool HasSnapshot { get; set; }
        public bool HasCrop { get; set; }
        public int DeclaredWidth { get; set; }
        public int DeclaredHeight { get; set; }
        public int ActualWidth { get; set; }
        public int ActualHeight { get; set; }
        public int CropWidth { get; set; }
        public int CropHeight { get; set; }
        public string SourceKey { get; set; }
        public string RawSubtype { get; set; }
        public string SourceTag { get; set; }
        public BBoxInfo BBox { get; set; }
        public string LinkedMediaId { get; set; }
        public string LinkedMediaName { get; set; }
        public string LinkedExpected { get; set; }
        public string LinkedExpectedType { get; set; }
        public string RunId { get; set; }

        public NormalizedEvent()
        {
            Id = "";
            ReceivedAt = "";
            ReceivedIso = "";
            CameraTime = "";
            Channel = "CH1";
            Detector = "OTHER";
            DetectorLabel = "Другое";
            Summary = "";
            Rules = new List<string>();
            AlarmVal = "";
            Attributes = new Dictionary<string, string>();
            SourceKey = "";
            RawSubtype = "";
            SourceTag = "";
            BBox = new BBoxInfo();
            LinkedMediaId = "";
            LinkedMediaName = "";
            LinkedExpected = "";
            LinkedExpectedType = "";
            RunId = "";
        }
    }

    public class StoredEvent
    {
        public NormalizedEvent Meta { get; set; }
        public string BgImgBase64 { get; set; }
        public string CropImgBase64 { get; set; }
        public string RawJson { get; set; }

        public StoredEvent()
        {
            Meta = new NormalizedEvent();
            BgImgBase64 = "";
            CropImgBase64 = "";
            RawJson = "";
        }
    }

    public class MediaItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string FileName { get; set; }
        public string Kind { get; set; } // image, video, audio
        public string Ext { get; set; }
        public string FolderPath { get; set; }
        public string RelativePath { get; set; }
        public string ExpectedLabel { get; set; }
        public string ExpectedType { get; set; } // color, car_type, car_brand, rare_sound, plate, people, non_motor, fire_smoke, generic
        public long SizeBytes { get; set; }

        public MediaItem()
        {
            Id = "";
            Name = "";
            FileName = "";
            Kind = "image";
            Ext = "";
            FolderPath = "";
            RelativePath = "";
            ExpectedLabel = "";
            ExpectedType = "generic";
        }
    }

    public class MediaFolderNode
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string FullPath { get; set; }
        public int ItemCount { get; set; }
        public int DirectCount { get; set; }
        public List<MediaFolderNode> Children { get; set; }
        public List<MediaItem> Items { get; set; }

        public MediaFolderNode()
        {
            Id = "";
            Name = "";
            FullPath = "";
            Children = new List<MediaFolderNode>();
            Items = new List<MediaItem>();
        }
    }

    public class PresetVariant
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Kind { get; set; }
        public string Path { get; set; }
        public string Folder { get; set; }
        public int ItemCount { get; set; }
        public bool Available { get; set; }
        public bool IsCustom { get; set; }
        public bool IsFavorite { get; set; }

        public PresetVariant()
        {
            Id = "";
            Label = "";
            Kind = "video";
            Path = "";
            Folder = "";
        }
    }

    public class DetectorPreset
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Code { get; set; }
        public string Title { get; set; }
        public string Icon { get; set; }
        public string Description { get; set; }
        public string Kind { get; set; }
        public bool IsCustom { get; set; }
        public bool PlayAudio { get; set; }
        public List<PresetVariant> Variants { get; set; }

        public DetectorPreset()
        {
            Id = "";
            Category = "detectors";
            Code = "";
            Title = "";
            Icon = "";
            Description = "";
            Kind = "video";
            Variants = new List<PresetVariant>();
        }
    }

    public class LprCountryInfo
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Group { get; set; }
        public int Count { get; set; }
        public List<string> Types { get; set; }

        public LprCountryInfo()
        {
            Id = "";
            Label = "";
            Group = "";
            Types = new List<string>();
        }
    }

    public class LprPlateTypeInfo
    {
        public string Id { get; set; }
        public string Label { get; set; }

        public LprPlateTypeInfo()
        {
            Id = "";
            Label = "";
        }
    }

    public class LprPlateEntry
    {
        public string MediaId { get; set; }
        public string RelPath { get; set; }
        public string FileName { get; set; }
        public string CountryId { get; set; }
        public string CountryLabel { get; set; }
        public string RegionGroup { get; set; }
        public string PlateType { get; set; }
        public string Label { get; set; }

        public LprPlateEntry()
        {
            MediaId = "";
            RelPath = "";
            FileName = "";
            CountryId = "";
            CountryLabel = "";
            RegionGroup = "";
            PlateType = "auto";
            Label = "";
        }
    }

    public class LprCatalog
    {
        public List<LprCountryInfo> Countries { get; set; }
        public List<LprPlateTypeInfo> PlateTypes { get; set; }
        public List<LprPlateEntry> Plates { get; set; }

        public LprCatalog()
        {
            Countries = new List<LprCountryInfo>();
            PlateTypes = new List<LprPlateTypeInfo>();
            Plates = new List<LprPlateEntry>();
        }
    }

    public class StandState
    {
        public string Mode { get; set; } // idle, show, black
        public bool AutoPlay { get; set; }
        public bool AllowAudio { get; set; }
        public bool LoopVideo { get; set; }
        public bool ShowOverlayLabel { get; set; }
        public double SlideDurationSec { get; set; }
        public double BlackGapSec { get; set; }
        public string ActiveFolderId { get; set; }
        public string ActiveFolderName { get; set; }
        public string ActivePresetId { get; set; }
        public string ActiveVariantId { get; set; }
        public string ActivePresetTitle { get; set; }
        public string ActiveKind { get; set; } // video, lpr_animator, slideshow, audio
        public string LprAnimMode { get; set; } // approach, snake, rotate, angle_approach, barrier_stop, drive_lr, drive_rl, night_glow, static
        public double LprAnimDurationSec { get; set; }
        public double LprPlateScale { get; set; }
        public string LprBackdrop { get; set; } // road, dark, gray, white
        public string LprBgColor { get; set; } // hex color (#ffffff) or "road"
        public string LprCountry { get; set; } // all, ru, de, us, ...
        public string LprPlateType { get; set; } // all, auto, moto, diplomatic, taxi, police, military, ev, truck, transit, trailer
        public int AnimSeq { get; set; }
        public bool LprLoopSingle { get; set; }
        public bool Paused { get; set; }
        public int CurrentIndex { get; set; }
        public int TotalItems { get; set; }
        public MediaItem CurrentItem { get; set; }
        public string RunId { get; set; }
        public bool RunActive { get; set; }
        public long UpdatedMs { get; set; }

        public StandState()
        {
            Mode = "idle";
            LoopVideo = true;
            ShowOverlayLabel = false;
            SlideDurationSec = 5.0;
            BlackGapSec = 2.0;
            ActiveFolderId = "";
            ActiveFolderName = "";
            ActivePresetId = "";
            ActiveVariantId = "";
            ActivePresetTitle = "";
            ActiveKind = "video";
            LprAnimMode = "approach";
            LprAnimDurationSec = 5.0;
            LprPlateScale = 1.0;
            LprBackdrop = "road";
            LprBgColor = "road";
            LprCountry = "ru";
            LprPlateType = "all";
            AnimSeq = 0;
            LprLoopSingle = false;
            Paused = false;
            CurrentIndex = -1;
            RunId = "";
        }
    }

    public class DiagnosticEntry
    {
        public string Time { get; set; }
        public string Method { get; set; }
        public string Endpoint { get; set; }
        public int HttpCode { get; set; }
        public string Result { get; set; }
        public string Message { get; set; }
        public string Snippet { get; set; }

        public DiagnosticEntry()
        {
            Time = "";
            Method = "";
            Endpoint = "";
            Result = "";
            Message = "";
            Snippet = "";
        }
    }

    public static class JsonUtil
    {
#if NET8_0_OR_GREATER
        private static readonly JsonSerializerOptions _opts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            MaxDepth = 128,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static string Serialize(object obj)
        {
            if (obj == null) return "null";
            return JsonSerializer.Serialize(obj, obj.GetType(), _opts);
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) return default(T);
            return JsonSerializer.Deserialize<T>(json, _opts);
        }

        public static object DeserializeObj(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 128 }))
            {
                return ConvertElement(doc.RootElement);
            }
        }

        private static object ConvertElement(JsonElement el)
        {
            switch (el.ValueKind)
            {
                case JsonValueKind.Object:
                    Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (JsonProperty prop in el.EnumerateObject())
                    {
                        dict[prop.Name] = ConvertElement(prop.Value);
                    }
                    return dict;
                case JsonValueKind.Array:
                    List<object> list = new List<object>();
                    foreach (JsonElement item in el.EnumerateArray())
                    {
                        list.Add(ConvertElement(item));
                    }
                    return list;
                case JsonValueKind.String:
                    return el.GetString();
                case JsonValueKind.Number:
                    int iv;
                    if (el.TryGetInt32(out iv)) return iv;
                    long lv;
                    if (el.TryGetInt64(out lv)) return lv;
                    double dv;
                    if (el.TryGetDouble(out dv)) return dv;
                    return el.GetRawText();
                case JsonValueKind.True:
                    return true;
                case JsonValueKind.False:
                    return false;
                default:
                    return null;
            }
        }
#else
        public static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            ser.RecursionLimit = 256;
            return ser;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static T Deserialize<T>(string json)
        {
            return CreateSerializer().Deserialize<T>(json);
        }

        public static object DeserializeObj(string json)
        {
            return CreateSerializer().DeserializeObject(json);
        }
#endif

        public static Dictionary<string, object> AsDict(object obj)
        {
            return obj as Dictionary<string, object>;
        }

        public static ArrayList AsList(object obj)
        {
            return obj as ArrayList;
        }

        public static object[] AsArray(object obj)
        {
            return obj as object[];
        }

        public static IList AsIList(object obj)
        {
            return obj as IList;
        }

        public static string GetString(Dictionary<string, object> d, string key, string defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
#if NET8_0_OR_GREATER
            if (d[key] is JsonElement)
            {
                JsonElement je = (JsonElement)d[key];
                return je.ValueKind == JsonValueKind.String ? je.GetString() : je.GetRawText();
            }
            return Convert.ToString(d[key], CultureInfo.InvariantCulture);
#else
            return Convert.ToString(d[key]);
#endif
        }

        public static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
#if NET8_0_OR_GREATER
            if (d[key] is JsonElement)
            {
                JsonElement je = (JsonElement)d[key];
                int jv;
                if (je.ValueKind == JsonValueKind.Number && je.TryGetInt32(out jv)) return jv;
                if (je.ValueKind == JsonValueKind.String && int.TryParse(je.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out jv)) return jv;
                return defVal;
            }
            int val;
            if (int.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out val)) return val;
            try { return Convert.ToInt32(d[key], CultureInfo.InvariantCulture); }
            catch { return defVal; }
#else
            int val;
            if (int.TryParse(Convert.ToString(d[key]), out val)) return val;
            try { return Convert.ToInt32(d[key]); }
            catch { return defVal; }
#endif
        }

        public static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
#if NET8_0_OR_GREATER
            if (d[key] is JsonElement)
            {
                JsonElement je = (JsonElement)d[key];
                if (je.ValueKind == JsonValueKind.True) return true;
                if (je.ValueKind == JsonValueKind.False) return false;
                bool jb;
                if (je.ValueKind == JsonValueKind.String && bool.TryParse(je.GetString(), out jb)) return jb;
                return defVal;
            }
#endif
            bool val;
            if (bool.TryParse(Convert.ToString(d[key]), out val)) return val;
            return defVal;
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        public static string PrettyPrint(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            StringBuilder sb = new StringBuilder();
            bool inQuotes = false;
            bool escaped = false;
            int indent = 0;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (escaped)
                {
                    sb.Append(c);
                    escaped = false;
                    continue;
                }
                if (c == '\\' && inQuotes)
                {
                    sb.Append(c);
                    escaped = true;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append(c);
                    inQuotes = !inQuotes;
                    continue;
                }
                if (inQuotes)
                {
                    sb.Append(c);
                    continue;
                }

                if (c == '{' || c == '[')
                {
                    sb.Append(c);
                    sb.Append('\n');
                    indent++;
                    AppendIndent(sb, indent);
                }
                else if (c == '}' || c == ']')
                {
                    sb.Append('\n');
                    indent = Math.Max(0, indent - 1);
                    AppendIndent(sb, indent);
                    sb.Append(c);
                }
                else if (c == ',')
                {
                    sb.Append(c);
                    sb.Append('\n');
                    AppendIndent(sb, indent);
                }
                else if (c == ':')
                {
                    sb.Append(": ");
                }
                else if (!char.IsWhiteSpace(c))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int indent)
        {
            for (int i = 0; i < indent; i++)
            {
                sb.Append("  ");
            }
        }
    }
}
