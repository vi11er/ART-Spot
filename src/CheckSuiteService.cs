using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace DetectorQALab
{
    public class CheckSuiteService
    {
        private readonly RaysharpClient _camera;

        private class DetectorDef
        {
            public string Key;
            public string Label;
            public string Ability;
            public string[] AbilityAliases;
            public string OldGetPath;
            public bool IsRuleTarget;

            public DetectorDef(string key, string label, string ability, string[] aliases, string oldGetPath, bool isRuleTarget)
            {
                Key = key;
                Label = label;
                Ability = ability;
                AbilityAliases = aliases ?? new string[0];
                OldGetPath = oldGetPath;
                IsRuleTarget = isRuleTarget;
            }
        }

        private static readonly DetectorDef[] TargetDetectors = new DetectorDef[]
        {
            new DetectorDef("LPR", "LPR (Номера)", "LicensePlate", new string[] { "LPR", "LPD", "LicensePlateDetection" }, "/API/AI/Setup/LPD/Get", false),
            new DetectorDef("PID", "PID (Периметр)", "PerimeterIntrusion", new string[] { "PID", "Perimeter" }, "/API/AI/Setup/PID/Get", true),
            new DetectorDef("LCD", "LCD (Линия)", "LineCrossing", new string[] { "LCD", "LineCrossingDetection" }, "/API/AI/Setup/LCD/Get", true),
            new DetectorDef("SOD", "SOD (Предметы)", "ObjectDetection", new string[] { "SOD", "StationaryObject", "Legacy" }, "/API/AI/Setup/SOD/Get", true),
            new DetectorDef("INTRUSION", "Intrusion (Вторжение)", "Intrusion", new string[] { "PEA", "IntrusionDetection" }, "/API/AI/Setup/Intrusion/Get", true),
            new DetectorDef("ENTER_REGION", "Entrance (Вход)", "EnterRegion", new string[] { "RegionEntrance", "Entrance" }, "/API/AI/Setup/RegionEntrance/Get", true),
            new DetectorDef("EXIT_REGION", "Exiting (Выход)", "ExitRegion", new string[] { "RegionExiting", "Exiting" }, "/API/AI/Setup/RegionExiting/Get", true),
            new DetectorDef("PD_VD", "PD&VD (Люди и авто)", "HumanVehicle", new string[] { "PVD", "PD_VD", "PD&VD", "PD", "PedestrianVehicle", "HumanAndVehicle", "HumanVehicleDetection", "PedestrianAndVehicle", "PeopleVehicle" }, "/API/AI/Setup/PVD/Get", true)
        };

        public CheckSuiteService(RaysharpClient camera)
        {
            _camera = camera;
        }

        // ==================== 1. CAMERA CAPABILITIES & ACTIVE RULES PROBE ====================
        public CameraProbeResult ProbeCameraCapabilities(string channel)
        {
            string ch = string.IsNullOrEmpty(channel) ? "CH1" : channel.Trim().ToUpperInvariant();
            if (!ch.StartsWith("CH")) ch = "CH" + ch;

            CameraSessionStatus st = _camera.GetStatus();
            CameraProbeResult res = new CameraProbeResult();
            res.Channel = ch;
            res.CameraIp = st.CameraIp;
            res.DeviceModel = st.DeviceModel;
            res.FirmwareVersion = st.FirmwareVersion;
            res.SiteVersion = st.SiteVersion;

            if (!st.Connected)
            {
                res.Ok = false;
                res.Error = "Камера не подключена";
                foreach (DetectorDef def in TargetDetectors)
                {
                    CameraDetectorCap cap = new CameraDetectorCap();
                    cap.Key = def.Key;
                    cap.Label = def.Label;
                    cap.Ability = def.Ability;
                    cap.Supported = "unknown";
                    res.Detectors.Add(cap);
                }
                return res;
            }

            // Step 1: ChnSmart/Get gives exact ability list and On/Off state
            Dictionary<string, string> smartStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool chnSmartOk = false;
            int csCode;
            string csResp;
            Dictionary<string, string> csHdr;
            string csErr;
            bool csTo;
            string csBody = "{\"version\":\"1.0\",\"data\":{\"no_need_items\":[\"switch\"]}}";
            if (_camera.SendSessionRequest("/API/Event/ChnSmart/Get", csBody, 6000, out csCode, out csResp, out csHdr, out csErr, out csTo) &&
                csCode == 200 && !string.IsNullOrEmpty(csResp))
            {
                chnSmartOk = ParseChnSmartStates(csResp, ch, smartStates);
            }
            res.ChnSmartOk = chnSmartOk;

            // Step 2: Check each target detector + active rules from SettingConfig/Get
            foreach (DetectorDef def in TargetDetectors)
            {
                CameraDetectorCap cap = new CameraDetectorCap();
                cap.Key = def.Key;
                cap.Label = def.Label;
                cap.Ability = def.Ability;

                string matchedKey = null;
                if (chnSmartOk)
                {
                    if (smartStates.ContainsKey(def.Ability)) matchedKey = def.Ability;
                    else
                    {
                        foreach (string al in def.AbilityAliases)
                        {
                            if (smartStates.ContainsKey(al)) { matchedKey = al; break; }
                        }
                    }

                    if (matchedKey != null)
                    {
                        cap.Supported = "yes";
                        cap.Enabled = string.Equals(smartStates[matchedKey], "On", StringComparison.OrdinalIgnoreCase);
                        cap.Source = "ChnSmart";
                    }
                    else
                    {
                        cap.Supported = "no";
                        cap.Enabled = false;
                        cap.Source = "ChnSmart";
                    }
                }
                else
                {
                    cap.Supported = "unknown";
                    cap.Source = "fallback";
                }

                // Query SettingConfig/Get when supported or unknown (for fallback detection & active rules)
                if (cap.Supported == "yes" || cap.Supported == "unknown")
                {
                    string queryAbility = matchedKey ?? def.Ability;
                    string setBody = JsonUtil.Serialize(new Dictionary<string, object>
                    {
                        { "version", "1.0" },
                        { "data", new Dictionary<string, object> { { "channel", ch }, { "ability", queryAbility } } }
                    });
                    int sCode;
                    string sResp;
                    Dictionary<string, string> sHdr;
                    string sErr;
                    bool sTo;
                    bool got = _camera.SendSessionRequest("/API/Event/SettingConfig/Get", setBody, 6000, out sCode, out sResp, out sHdr, out sErr, out sTo);
                    if (got && sCode == 200 && !string.IsNullOrEmpty(sResp) && !IsApiFailed(sResp))
                    {
                        if (cap.Supported == "unknown")
                        {
                            cap.Supported = "yes";
                            cap.Source = "SettingConfig";
                        }
                        if (def.IsRuleTarget)
                        {
                            ExtractActiveRules(sResp, ch, cap.ActiveRules);
                        }
                        if (!chnSmartOk)
                        {
                            cap.Enabled = ExtractDetectorSwitchState(sResp, ch, cap.ActiveRules);
                        }
                    }
                    else if (!string.IsNullOrEmpty(def.OldGetPath))
                    {
                        string oldBody = "{\"version\":\"1.0\",\"data\":{\"page_type\":\"ChannelConfig\"}}";
                        int oCode;
                        string oResp;
                        Dictionary<string, string> oHdr;
                        string oErr;
                        bool oTo;
                        bool gotOld = _camera.SendSessionRequest(def.OldGetPath, oldBody, 6000, out oCode, out oResp, out oHdr, out oErr, out oTo);
                        if (gotOld && oCode == 200 && !string.IsNullOrEmpty(oResp) && !IsApiFailed(oResp))
                        {
                            if (cap.Supported == "unknown")
                            {
                                cap.Supported = "yes";
                                cap.Source = "OldAPI";
                            }
                            if (def.IsRuleTarget)
                            {
                                ExtractActiveRules(oResp, ch, cap.ActiveRules);
                            }
                            if (!chnSmartOk)
                            {
                                cap.Enabled = ExtractDetectorSwitchState(oResp, ch, cap.ActiveRules);
                            }
                        }
                        else if (cap.Supported == "unknown" && gotOld && (oCode == 400 || oCode == 404 || (oCode == 200 && IsApiFailed(oResp))))
                        {
                            cap.Supported = "no";
                            cap.Source = "OldAPI";
                        }
                    }
                }

                res.Detectors.Add(cap);
            }

            List<string> enabledKeys = new List<string>();
            foreach (CameraDetectorCap cap in res.Detectors)
            {
                if (cap.Supported == "yes" && cap.Enabled)
                {
                    enabledKeys.Add(cap.Key);
                }
            }
            _camera.UpdateEnabledDetectors(enabledKeys, true);

            res.Ok = true;
            return res;
        }

        public static bool TryExtractEnabledDetectorsFromChnSmart(string rawJson, string ch, out List<string> enabledKeys)
        {
            enabledKeys = new List<string>();
            if (string.IsNullOrEmpty(rawJson)) return false;
            Dictionary<string, string> smartStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!ParseChnSmartStates(rawJson, ch, smartStates)) return false;

            foreach (DetectorDef def in TargetDetectors)
            {
                string matchedKey = null;
                if (smartStates.ContainsKey(def.Ability)) matchedKey = def.Ability;
                else
                {
                    foreach (string al in def.AbilityAliases)
                    {
                        if (smartStates.ContainsKey(al)) { matchedKey = al; break; }
                    }
                }
                if (matchedKey != null && string.Equals(smartStates[matchedKey], "On", StringComparison.OrdinalIgnoreCase))
                {
                    if (!enabledKeys.Contains(def.Key)) enabledKeys.Add(def.Key);
                }
            }
            return true;
        }

        private static bool ExtractDetectorSwitchState(string rawJson, string ch, List<string> activeRules)
        {
            try
            {
                Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rawJson));
                Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                if (data == null) data = root;
                Dictionary<string, object> chInfo = JsonUtil.GetDict(data, "channel_info");
                Dictionary<string, object> chObj = null;
                if (chInfo != null)
                {
                    chObj = JsonUtil.GetDict(chInfo, ch);
                    if (chObj == null)
                    {
                        foreach (KeyValuePair<string, object> kv in chInfo)
                        {
                            chObj = kv.Value as Dictionary<string, object>;
                            if (chObj != null) break;
                        }
                    }
                }
                if (chObj == null) chObj = data;

                string[] flagKeys = new string[] { "switch", "enable", "enabled", "state", "rule_switch" };
                foreach (string k in flagKeys)
                {
                    if (!chObj.ContainsKey(k) || chObj[k] == null) continue;
                    string s = Convert.ToString(chObj[k]).Trim();
                    if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) || s == "1")
                        return true;
                    if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) || s == "0")
                        return false;
                }
            }
            catch
            {
            }
            return activeRules != null && activeRules.Count > 0;
        }

        private static bool IsApiFailed(string rawJson)
        {
            if (string.IsNullOrEmpty(rawJson)) return true;
            try
            {
                Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rawJson));
                if (root == null) return true;
                string r = JsonUtil.GetString(root, "result", "");
                return string.Equals(r, "failed", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }

        private static bool ParseChnSmartStates(string rawJson, string ch, Dictionary<string, string> outStates)
        {
            try
            {
                Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rawJson));
                if (root == null) return false;
                if (string.Equals(JsonUtil.GetString(root, "result", ""), "failed", StringComparison.OrdinalIgnoreCase)) return false;

                Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                Dictionary<string, object> chInfo = JsonUtil.GetDict(data, "channel_info");
                if (chInfo == null) return false;

                Dictionary<string, object> chObj = JsonUtil.GetDict(chInfo, ch);
                if (chObj == null)
                {
                    foreach (KeyValuePair<string, object> kv in chInfo)
                    {
                        chObj = kv.Value as Dictionary<string, object>;
                        if (chObj != null) break;
                    }
                }
                if (chObj == null || !chObj.ContainsKey("abilities")) return false;

                IList groups = JsonUtil.AsIList(chObj["abilities"]);
                if (groups == null) return false;

                int found = 0;
                foreach (object gObj in groups)
                {
                    Dictionary<string, object> g = gObj as Dictionary<string, object>;
                    if (g == null || !g.ContainsKey("ability_info")) continue;
                    IList items = JsonUtil.AsIList(g["ability_info"]);
                    if (items == null) continue;
                    foreach (object itObj in items)
                    {
                        Dictionary<string, object> it = itObj as Dictionary<string, object>;
                        if (it == null) continue;
                        string ab = JsonUtil.GetString(it, "ability", "");
                        string state = JsonUtil.GetString(it, "state", "");
                        if (!string.IsNullOrEmpty(ab))
                        {
                            outStates[ab] = state;
                            found++;
                        }
                    }
                }
                return found > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void ExtractActiveRules(string rawJson, string ch, List<string> outRules)
        {
            try
            {
                Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rawJson));
                Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                if (data == null) data = root;
                Dictionary<string, object> chInfo = JsonUtil.GetDict(data, "channel_info");
                Dictionary<string, object> chObj = null;
                if (chInfo != null)
                {
                    chObj = JsonUtil.GetDict(chInfo, ch);
                    if (chObj == null)
                    {
                        foreach (KeyValuePair<string, object> kv in chInfo)
                        {
                            chObj = kv.Value as Dictionary<string, object>;
                            if (chObj != null) break;
                        }
                    }
                }
                if (chObj == null) chObj = data;

                Dictionary<string, object> ruleInfo = JsonUtil.GetDict(chObj, "rule_info");
                if (ruleInfo == null) return;

                List<string> keys = new List<string>(ruleInfo.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string k in keys)
                {
                    if (!k.StartsWith("rule_number", StringComparison.OrdinalIgnoreCase)) continue;
                    Dictionary<string, object> r = ruleInfo[k] as Dictionary<string, object>;
                    if (r == null) continue;
                    bool sw = r.ContainsKey("rule_switch")
                        ? JsonUtil.GetBool(r, "rule_switch", false)
                        : JsonUtil.GetBool(chObj, "switch", false);
                    if (sw)
                    {
                        string num = k.Substring("rule_number".Length);
                        if (!string.IsNullOrEmpty(num) && !outRules.Contains(num))
                        {
                            outRules.Add(num);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        // ==================== 2. .PCAPNG / .PCAP EXTRACTOR ====================
        public Dictionary<string, object> ImportPcapFiles(List<string> paths)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            List<NormalizedEvent> allEvents = new List<NormalizedEvent>();
            List<string> errors = new List<string>();
            int filesProcessed = 0;
            int payloadsFound = 0;

            string tshark = FindTshark();
            bool tsharkUsed = !string.IsNullOrEmpty(tshark);

            if (paths != null)
            {
                foreach (string path in paths)
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    {
                        errors.Add("Файл не найден: " + (path ?? ""));
                        continue;
                    }
                    filesProcessed++;
                    string tag = Path.GetFileName(path);
                    List<string> payloads = new List<string>();

                    if (tsharkUsed)
                    {
                        string tsErr;
                        payloads = ExtractViaTshark(tshark, path, out tsErr);
                        if (!string.IsNullOrEmpty(tsErr))
                        {
                            errors.Add(tag + ": " + tsErr);
                        }
                    }

                    if (payloads.Count == 0)
                    {
                        List<string> fallback = ExtractViaRawScan(path);
                        foreach (string fb in fallback) payloads.Add(fb);
                    }

                    payloadsFound += payloads.Count;
                    foreach (string json in payloads)
                    {
                        List<NormalizedEvent> evs = _camera.IngestRawJsonManual(json, tag);
                        foreach (NormalizedEvent ne in evs) allEvents.Add(ne);
                    }
                }
            }

            result["ok"] = true;
            result["tsharkUsed"] = tsharkUsed;
            result["filesProcessed"] = filesProcessed;
            result["payloadsFound"] = payloadsFound;
            result["eventsAdded"] = allEvents.Count;
            result["events"] = allEvents;
            result["errors"] = errors;
            return result;
        }

        private static string FindTshark()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\Wireshark\tshark.exe",
                @"C:\Program Files (x86)\Wireshark\tshark.exe"
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(';');
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                try
                {
                    string p = Path.Combine(d.Trim(), "tshark.exe");
                    if (File.Exists(p)) return p;
                }
                catch
                {
                }
            }
            return "";
        }

        private static List<string> ExtractViaTshark(string tsharkPath, string pcapPath, out string err)
        {
            err = "";
            List<string> payloads = new List<string>();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = tsharkPath;
                psi.Arguments = string.Format(
                    "-r \"{0}\" -o tcp.desegment_tcp_streams:true -o http.desegment_body:true -Y \"http.response && http.file_data\" -T fields -e http.file_data",
                    pcapPath);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;

                using (Process proc = Process.Start(psi))
                {
                    string line;
                    while ((line = proc.StandardOutput.ReadLine()) != null)
                    {
                        string hex = line.Trim().Replace(":", "");
                        if (hex.Length < 40 || (hex.Length % 2) != 0) continue;
                        byte[] raw = HexToBytes(hex);
                        if (raw == null || raw.Length == 0) continue;

                        if (raw.Length > 2 && raw[0] == 0x1F && raw[1] == 0x8B)
                        {
                            byte[] unzipped = TryGunzip(raw);
                            if (unzipped != null) raw = unzipped;
                        }

                        string txt = Encoding.UTF8.GetString(raw).Trim();
                        if (txt.IndexOf("\"ai_snap_picture\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            txt.IndexOf("\"alarm_list\"", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (txt.StartsWith("{")) payloads.Add(txt);
                        }
                    }
                    string stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(15000);
                    if (payloads.Count == 0 && !string.IsNullOrEmpty(stderr) && stderr.IndexOf("appears to be damaged", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        err = "Wireshark сообщил о повреждении файла";
                    }
                }
            }
            catch (Exception ex)
            {
                err = "Ошибка запуска tshark: " + ex.Message;
            }
            return payloads;
        }

        private static byte[] HexToBytes(string hex)
        {
            try
            {
                int len = hex.Length / 2;
                byte[] res = new byte[len];
                for (int i = 0; i < len; i++)
                {
                    res[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                }
                return res;
            }
            catch
            {
                return null;
            }
        }

        private static byte[] TryGunzip(byte[] gz)
        {
            try
            {
                using (MemoryStream inp = new MemoryStream(gz))
                using (GZipStream gs = new GZipStream(inp, CompressionMode.Decompress))
                using (MemoryStream outp = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int n;
                    while ((n = gs.Read(buf, 0, buf.Length)) > 0)
                    {
                        outp.Write(buf, 0, n);
                    }
                    return outp.ToArray();
                }
            }
            catch
            {
                return null;
            }
        }

        private static List<string> ExtractViaRawScan(string pcapPath)
        {
            List<string> payloads = new List<string>();
            try
            {
                byte[] bytes = File.ReadAllBytes(pcapPath);
                string text = Encoding.UTF8.GetString(bytes);
                int idx = 0;
                while (idx < text.Length)
                {
                    int start = text.IndexOf("{\"result\":\"success\",\"data\":", idx, StringComparison.OrdinalIgnoreCase);
                    if (start < 0) start = text.IndexOf("{\"result\": \"success\", \"data\":", idx, StringComparison.OrdinalIgnoreCase);
                    if (start < 0) break;

                    int depth = 0;
                    bool inStr = false;
                    bool esc = false;
                    int end = -1;
                    int limit = Math.Min(text.Length, start + 2 * 1024 * 1024);
                    for (int i = start; i < limit; i++)
                    {
                        char c = text[i];
                        if (inStr)
                        {
                            if (esc) esc = false;
                            else if (c == '\\') esc = true;
                            else if (c == '"') inStr = false;
                        }
                        else
                        {
                            if (c == '"') inStr = true;
                            else if (c == '{') depth++;
                            else if (c == '}')
                            {
                                depth--;
                                if (depth == 0)
                                {
                                    end = i;
                                    break;
                                }
                            }
                        }
                    }

                    if (end > start)
                    {
                        string candidate = text.Substring(start, end - start + 1);
                        if (candidate.IndexOf("\"ai_snap_picture\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            candidate.IndexOf("\"alarm_list\"", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            payloads.Add(candidate);
                        }
                        idx = end + 1;
                    }
                    else
                    {
                        idx = start + 20;
                    }
                }
            }
            catch
            {
            }
            return payloads;
        }

        // ==================== 3. LPR BBOX PROOF PACK ====================
        public string SaveLprProofPack(string eventId, string modelInfo, string jiraComment, string proofsRootDir)
        {
            StoredEvent se = _camera.GetEventById(eventId);
            if (se == null) return null;

            if (!Directory.Exists(proofsRootDir)) Directory.CreateDirectory(proofsRootDir);

            string snapId = se.Meta.Attributes.ContainsKey("SnapId") ? se.Meta.Attributes["SnapId"] : "LPR";
            string safeTag = Regex.Replace(snapId, @"[^\w\-]+", "_");
            if (string.IsNullOrEmpty(safeTag)) safeTag = "LPR";

            string folderName = string.Format("LPR_BBox_{0}_{1}", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"), safeTag);
            string outDir = Path.Combine(proofsRootDir, folderName);
            Directory.CreateDirectory(outDir);

            // 1. 01_coords_json.png
            RenderLprCoordsPng(se, modelInfo, Path.Combine(outDir, "01_coords_json.png"));

            // 2. 02_bg_with_bbox.png + 04_bg_original.jpg
            if (!string.IsNullOrEmpty(se.BgImgBase64))
            {
                byte[] bgBytes = Convert.FromBase64String(se.BgImgBase64);
                File.WriteAllBytes(Path.Combine(outDir, "04_bg_original.jpg"), bgBytes);
                RenderBgWithBBoxPng(bgBytes, se.Meta.BBox, Path.Combine(outDir, "02_bg_with_bbox.png"));
            }

            // 3. 03_plate_crop.jpg
            if (!string.IsNullOrEmpty(se.CropImgBase64))
            {
                byte[] cropBytes = Convert.FromBase64String(se.CropImgBase64);
                File.WriteAllBytes(Path.Combine(outDir, "03_plate_crop.jpg"), cropBytes);
            }

            // 4. lpr_event.json
            File.WriteAllText(Path.Combine(outDir, "lpr_event.json"), se.RawJson ?? "{}", new UTF8Encoding(false));

            // 5. jira_comment.txt
            if (!string.IsNullOrEmpty(jiraComment))
            {
                File.WriteAllText(Path.Combine(outDir, "jira_comment.txt"), jiraComment, new UTF8Encoding(false));
            }

            return outDir;
        }

        private static void RenderLprCoordsPng(StoredEvent se, string modelInfo, string outPath)
        {
            NormalizedEvent m = se.Meta;
            BBoxInfo b = m.BBox ?? new BBoxInfo();
            string snapId = m.Attributes.ContainsKey("SnapId") ? m.Attributes["SnapId"] : "";
            string tl = b.HasTopLeftField ? ("\"" + b.RawTopLeft + "\"") : "<отсутствует>";
            string br = b.HasBottomRightField ? ("\"" + b.RawBottomRight + "\"") : "<отсутствует>";

            List<string> lines = new List<string>();
            lines.Add("LPR Bounding Box Check");
            if (!string.IsNullOrEmpty(modelInfo)) lines.Add("Device: " + modelInfo);
            lines.Add("------------------------------------------------------------");
            lines.Add("  \"SnapId\": \"" + snapId + "\",");
            lines.Add("  \"BgImgWidth\": " + m.DeclaredWidth + ",");
            lines.Add("  \"BgImgHeight\": " + m.DeclaredHeight + ",");
            lines.Add("  \"BgImg (actual JPEG)\": \"" + m.ActualWidth + " x " + m.ActualHeight + "\",");
            lines.Add("  \"PlateImg (actual JPEG)\": \"" + m.CropWidth + " x " + m.CropHeight + "\",");
            lines.Add("  \"PicCoordinateTopLeft\": " + tl + ",");
            lines.Add("  \"PicCoordinateBottomRight\": " + br);
            lines.Add("------------------------------------------------------------");
            lines.Add("  BBox: " + (b.HasBox ? string.Format("({0}, {1}) -> ({2}, {3}) [{4}x{5}]", b.X1, b.Y1, b.X2, b.Y2, b.Width, b.Height) : (b.HasEmptyCoords ? "ПУСТЫЕ КООРДИНАТЫ" : "НЕТ РАМКИ")));
            lines.Add("  BgImg == Declared: " + (b.ResolutionMatch ? "OK" : "MISMATCH") + "   |   InBounds: " + (b.InBounds ? "OK" : "OUT OF BOUNDS"));

            int w = 780;
            int h = 44 + lines.Count * 26;
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font fHead = new Font("Consolas", 13f, FontStyle.Bold))
            using (Font fLine = new Font("Consolas", 11.5f, FontStyle.Regular))
            using (Brush bg = new SolidBrush(Color.FromArgb(24, 26, 36)))
            using (Brush fg = new SolidBrush(Color.FromArgb(226, 232, 240)))
            using (Brush fgAccent = new SolidBrush(Color.FromArgb(157, 141, 241)))
            using (Brush fgOk = new SolidBrush(Color.FromArgb(134, 239, 172)))
            using (Brush fgErr = new SolidBrush(Color.FromArgb(252, 165, 165)))
            using (Pen border = new Pen(Color.FromArgb(72, 76, 98), 2f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.FillRectangle(bg, 0, 0, w, h);
                g.DrawRectangle(border, 1, 1, w - 2, h - 2);

                int y = 20;
                for (int i = 0; i < lines.Count; i++)
                {
                    string ln = lines[i];
                    Brush bUse = fg;
                    if (i == 0) bUse = fgAccent;
                    else if (ln.IndexOf("PicCoordinate") >= 0) bUse = (b.HasBox && !b.HasEmptyCoords) ? fgOk : fgErr;
                    else if (ln.IndexOf("MISMATCH") >= 0 || ln.IndexOf("OUT OF BOUNDS") >= 0 || ln.IndexOf("ПУСТЫЕ") >= 0 || ln.IndexOf("НЕТ РАМКИ") >= 0) bUse = fgErr;
                    else if (ln.IndexOf("OK") >= 0 && i == lines.Count - 1) bUse = fgOk;

                    g.DrawString(ln, i == 0 ? fHead : fLine, bUse, 20, y);
                    y += 26;
                }
                bmp.Save(outPath, ImageFormat.Png);
            }
        }

        private static void RenderBgWithBBoxPng(byte[] bgBytes, BBoxInfo b, string outPath)
        {
            using (MemoryStream ms = new MemoryStream(bgBytes))
            using (Bitmap bmp = new Bitmap(ms))
            using (Bitmap canvas = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
                    if (b != null && b.HasBox)
                    {
                        float penW = Math.Max(3f, bmp.Width / 320f);
                        using (Pen pen = new Pen(Color.FromArgb(230, 30, 30), penW))
                        {
                            if (b.Format == "SinglePoint")
                            {
                                g.DrawEllipse(pen, b.X1 - 14, b.Y1 - 14, 28, 28);
                            }
                            else
                            {
                                g.DrawRectangle(pen, b.X1, b.Y1, Math.Max(2, b.Width), Math.Max(2, b.Height));
                            }
                        }
                        string label = string.Format("({0}, {1}) - ({2}, {3})", b.X1, b.Y1, b.X2, b.Y2);
                        float fontSize = Math.Max(13f, bmp.Width / 64f);
                        using (Font f = new Font("Consolas", fontSize, FontStyle.Bold))
                        using (Brush bgB = new SolidBrush(Color.FromArgb(215, 180, 20, 20)))
                        using (Brush fgB = new SolidBrush(Color.White))
                        {
                            SizeF sz = g.MeasureString(label, f);
                            int ly = Math.Max(0, b.Y1 - (int)sz.Height - 6);
                            g.FillRectangle(bgB, b.X1, ly, sz.Width + 10, sz.Height + 4);
                            g.DrawString(label, f, fgB, b.X1 + 5, ly + 2);
                        }
                    }
                }
                canvas.Save(outPath, ImageFormat.Png);
            }
        }

        // ==================== 4. RULE CHECK PROOF PACK ====================
        public string SaveRuleProofPack(string modelInfo, List<Dictionary<string, object>> rows, List<string> eventIds, string jiraComment, string proofsRootDir)
        {
            if (!Directory.Exists(proofsRootDir)) Directory.CreateDirectory(proofsRootDir);

            string folderName = string.Format("Rule_Check_{0}", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            string outDir = Path.Combine(proofsRootDir, folderName);
            Directory.CreateDirectory(outDir);

            // 1. 00_rules_summary.png
            RenderRulesSummaryPng(modelInfo, rows ?? new List<Dictionary<string, object>>(), Path.Combine(outDir, "00_rules_summary.png"));

            // 2. Individual JSONs
            if (eventIds != null)
            {
                int idx = 1;
                foreach (string eid in eventIds)
                {
                    if (string.IsNullOrEmpty(eid)) continue;
                    StoredEvent se = _camera.GetEventById(eid);
                    if (se == null) continue;
                    string name = Regex.Replace(se.Meta.Detector + "_" + idx, @"[^\w\-]+", "_") + "_rule.json";
                    File.WriteAllText(Path.Combine(outDir, name), se.RawJson ?? "{}", new UTF8Encoding(false));
                    idx++;
                }
            }

            // 3. jira_comment.txt
            if (!string.IsNullOrEmpty(jiraComment))
            {
                File.WriteAllText(Path.Combine(outDir, "jira_comment.txt"), jiraComment, new UTF8Encoding(false));
            }

            return outDir;
        }

        private static void RenderRulesSummaryPng(string modelInfo, List<Dictionary<string, object>> rows, string outPath)
        {
            int w = 960;
            int rowH = 54;
            int headH = 88;
            int h = headH + Math.Max(1, rows.Count) * rowH + 26;

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font fTitle = new Font("Segoe UI", 16f, FontStyle.Bold))
            using (Font fSub = new Font("Segoe UI", 11f, FontStyle.Regular))
            using (Font fCell = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (Font fMono = new Font("Consolas", 10f, FontStyle.Regular))
            using (Brush bg = new SolidBrush(Color.FromArgb(20, 21, 28)))
            using (Brush cardBg = new SolidBrush(Color.FromArgb(29, 31, 42)))
            using (Brush hdrBg = new SolidBrush(Color.FromArgb(34, 36, 50)))
            using (Brush fg = new SolidBrush(Color.FromArgb(240, 241, 247)))
            using (Brush fgDim = new SolidBrush(Color.FromArgb(154, 160, 180)))
            using (Brush fgAccent = new SolidBrush(Color.FromArgb(157, 141, 241)))
            using (Brush fgOk = new SolidBrush(Color.FromArgb(134, 239, 172)))
            using (Brush fgErr = new SolidBrush(Color.FromArgb(252, 165, 165)))
            using (Brush fgWarn = new SolidBrush(Color.FromArgb(253, 230, 138)))
            using (Pen gridPen = new Pen(Color.FromArgb(52, 55, 72), 1f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.FillRectangle(bg, 0, 0, w, h);

                g.DrawString("Проверка поля rule во встроенной аналитике", fTitle, fgAccent, 20, 16);
                string envTxt = string.IsNullOrEmpty(modelInfo) ? "Устройство не указано" : modelInfo;
                g.DrawString(envTxt + "   |   " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), fSub, fgDim, 20, 46);

                // Table header
                int ty = headH - 22;
                g.FillRectangle(hdrBg, 20, ty, w - 40, 28);
                g.DrawRectangle(gridPen, 20, ty, w - 40, 28);
                g.DrawString("Детектор", fSub, fgDim, 30, ty + 5);
                g.DrawString("Статус", fSub, fgDim, 250, ty + 5);
                g.DrawString("rule", fSub, fgDim, 420, ty + 5);
                g.DrawString("Фрагмент JSON", fSub, fgDim, 510, ty + 5);

                int y = headH + 6;
                foreach (Dictionary<string, object> r in rows)
                {
                    string det = JsonUtil.GetString(r, "label", "");
                    string status = JsonUtil.GetString(r, "status", "");
                    string statusTxt = JsonUtil.GetString(r, "statusText", "");
                    string rules = JsonUtil.GetString(r, "rules", "—");
                    string snippet = JsonUtil.GetString(r, "snippet", "—");

                    g.FillRectangle(cardBg, 20, y, w - 40, rowH - 4);
                    g.DrawRectangle(gridPen, 20, y, w - 40, rowH - 4);

                    Brush stBrush = fgDim;
                    if (status == "ok") stBrush = fgOk;
                    else if (status == "fail") stBrush = fgErr;
                    else if (status == "wait") stBrush = fgWarn;

                    g.DrawString(det, fCell, fg, 30, y + 14);
                    g.DrawString(statusTxt, fCell, stBrush, 250, y + 14);
                    g.DrawString(string.IsNullOrEmpty(rules) ? "—" : rules, fMono, stBrush, 420, y + 15);
                    g.DrawString(snippet, fMono, fgDim, 510, y + 15);
                    y += rowH;
                }

                bmp.Save(outPath, ImageFormat.Png);
            }
        }
    }
}
