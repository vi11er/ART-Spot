using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DetectorQALab
{
    public sealed class LogEntry
    {
        public long Seq;
        public string Time;
        public string Level;
        public string Source;
        public string Message;
    }

    public static class AppLogger
    {
        private const int MaxMemoryEntries = 500;
        private const long MaxLogFileBytes = 2 * 1024 * 1024;

        private static readonly object _lock = new object();
        private static readonly List<LogEntry> _entries = new List<LogEntry>();
        private static long _seqCounter = 0;
        private static string _logDir = "";
        private static string _logFilePath = "";
        private static string _prevLogFilePath = "";

        public static event Action<LogEntry> OnEntry;

        public static string LogFilePath
        {
            get
            {
                lock (_lock)
                {
                    return _logFilePath;
                }
            }
        }

        public static void Init(string logsDir)
        {
            if (string.IsNullOrEmpty(logsDir)) return;
            lock (_lock)
            {
                _logDir = logsDir;
                _logFilePath = Path.Combine(logsDir, "app.log");
                _prevLogFilePath = Path.Combine(logsDir, "app.prev.log");
                try
                {
                    if (!Directory.Exists(_logDir)) Directory.CreateDirectory(_logDir);
                }
                catch
                {
                }
            }
            Info("AppLogger", "Журнал логов инициализирован");
        }

        public static void Info(string source, string message)
        {
            Write("INFO", source, message);
        }

        public static void Warn(string source, string message)
        {
            Write("WARN", source, message);
        }

        public static void Error(string source, string message)
        {
            Write("ERROR", source, message);
        }

        private static void Write(string level, string source, string message)
        {
            string lvl = string.IsNullOrEmpty(level) ? "INFO" : level.ToUpperInvariant();
            string src = string.IsNullOrEmpty(source) ? "App" : source;
            string msg = message ?? "";
            DateTime now = DateTime.Now;
            string ts = now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            LogEntry entry;

            lock (_lock)
            {
                _seqCounter++;
                entry = new LogEntry
                {
                    Seq = _seqCounter,
                    Time = ts,
                    Level = lvl,
                    Source = src,
                    Message = msg
                };
                _entries.Add(entry);
                if (_entries.Count > MaxMemoryEntries)
                {
                    _entries.RemoveAt(0);
                }

                if (!string.IsNullOrEmpty(_logFilePath))
                {
                    try
                    {
                        if (!Directory.Exists(_logDir)) Directory.CreateDirectory(_logDir);
                        RotateIfNeededUnsafe();
                        string line = "[" + ts + "] [" + lvl + "] [" + src + "] " + msg.Replace("\r", " ").Replace("\n", " ") + Environment.NewLine;
                        File.AppendAllText(_logFilePath, line, Encoding.UTF8);
                    }
                    catch
                    {
                    }
                }
            }

            Action<LogEntry> handler = OnEntry;
            if (handler != null)
            {
                try
                {
                    handler(entry);
                }
                catch
                {
                }
            }
        }

        private static void RotateIfNeededUnsafe()
        {
            try
            {
                if (!File.Exists(_logFilePath)) return;
                FileInfo fi = new FileInfo(_logFilePath);
                if (fi.Length < MaxLogFileBytes) return;
                if (File.Exists(_prevLogFilePath)) File.Delete(_prevLogFilePath);
                File.Move(_logFilePath, _prevLogFilePath);
            }
            catch
            {
            }
        }

        public static Dictionary<string, object> GetSnapshot(string levelFilter, string query)
        {
            string lf = string.IsNullOrEmpty(levelFilter) ? "ALL" : levelFilter.Trim().ToUpperInvariant();
            string q = string.IsNullOrEmpty(query) ? "" : query.Trim();

            List<LogEntry> filtered = new List<LogEntry>();
            int total = 0;
            string path = "";

            lock (_lock)
            {
                total = _entries.Count;
                path = _logFilePath;
                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    LogEntry e = _entries[i];
                    if (lf != "ALL" && !string.Equals(e.Level, lf, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool match =
                            (e.Message != null && e.Message.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (e.Source != null && e.Source.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (e.Level != null && e.Level.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!match) continue;
                    }
                    filtered.Add(e);
                }
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["entries"] = filtered;
            res["total"] = total;
            res["logPath"] = path ?? "";
            return res;
        }

        public static string GetDownloadText()
        {
            lock (_lock)
            {
                try
                {
                    if (!string.IsNullOrEmpty(_logFilePath) && File.Exists(_logFilePath))
                    {
                        return File.ReadAllText(_logFilePath, Encoding.UTF8);
                    }
                }
                catch
                {
                }

                StringBuilder sb = new StringBuilder();
                foreach (LogEntry e in _entries)
                {
                    sb.Append("[").Append(e.Time).Append("] [").Append(e.Level).Append("] [").Append(e.Source).Append("] ").AppendLine(e.Message);
                }
                return sb.ToString();
            }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
                if (!string.IsNullOrEmpty(_logFilePath))
                {
                    try
                    {
                        File.WriteAllText(_logFilePath, "", Encoding.UTF8);
                    }
                    catch
                    {
                    }
                }
            }
            Info("AppLogger", "Журнал логов очищен пользователем");
        }
    }
}
