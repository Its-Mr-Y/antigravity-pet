using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AntigravityPet
{
    public sealed class QuotaBucket
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Window { get; set; }
        public string Description { get; set; }
        public double RemainingFraction { get; set; }
        public bool Disabled { get; set; }
        public DateTime? ResetTimeUtc { get; set; }

        public int Percent
        {
            get
            {
                if (Disabled) return 0;
                double clamped = Math.Max(0.0, Math.Min(1.0, RemainingFraction));
                return (int)Math.Round(clamped * 100.0);
            }
        }
    }

    public sealed class QuotaGroup
    {
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string Description { get; set; }
        public List<QuotaBucket> Buckets { get; set; }

        public QuotaGroup()
        {
            Buckets = new List<QuotaBucket>();
        }
    }

    public sealed class UsageSnapshot
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string AccountLabel { get; set; }
        public DateTime FetchedAtUtc { get; set; }
        public List<QuotaGroup> Groups { get; set; }

        public UsageSnapshot()
        {
            Groups = new List<QuotaGroup>();
        }

        public double LowestGeminiRemaining()
        {
            double lowest = 1.0;
            bool found = false;
            foreach (var g in Groups)
            {
                if (g.Name != null && g.Name.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    foreach (var b in g.Buckets)
                    {
                        if (!b.Disabled)
                        {
                            found = true;
                            if (b.RemainingFraction < lowest) lowest = b.RemainingFraction;
                        }
                    }
                }
            }
            return found ? lowest : 1.0;
        }

        public QuotaBucket GetGeminiWeeklyBucket()
        {
            QuotaBucket fallback = null;
            foreach (var g in Groups)
            {
                if (g.Name != null && g.Name.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    foreach (var b in g.Buckets)
                    {
                        if (fallback == null) fallback = b;
                        if (string.Equals(b.Window, "weekly", StringComparison.OrdinalIgnoreCase) ||
                            (b.Id != null && b.Id.IndexOf("weekly", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            return b;
                        }
                    }
                }
            }
            return fallback;
        }
    }

    public sealed class UsageService
    {
        private readonly string _agyPath;
        private string _cachedAccount = "";
        private int _isRefreshing;

        public UsageService()
        {
            _agyPath = FindAgyExecutable();
        }

        public string AgyPath { get { return _agyPath; } }

        private static string FindAgyExecutable()
        {
            string local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "agy", "bin", "agy.exe"
            );
            if (File.Exists(local)) return local;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), "agy.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return local;
        }

        public void FetchAccountAsync(Action<string> onDone)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string acct = FetchAccountSync();
                if (!string.IsNullOrEmpty(acct)) _cachedAccount = acct;
                if (onDone != null) onDone(_cachedAccount);
            });
        }

        private string FetchAccountSync()
        {
            try
            {
                string stdout, stderr;
                int code = RunProcess(_agyPath, "login --status", 12000, out stdout, out stderr);
                if (code == 0 && !string.IsNullOrWhiteSpace(stdout))
                {
                    string line = stdout.Trim();
                    // e.g. "Signed in as user@gmail.com (Google OAuth)."
                    int idx = line.IndexOf("Signed in as ", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        string rest = line.Substring(idx + "Signed in as ".Length).Trim();
                        int paren = rest.IndexOf('(');
                        if (paren > 0) rest = rest.Substring(0, paren).Trim();
                        return rest.TrimEnd('.');
                    }
                    return line;
                }
            }
            catch { }
            return "";
        }

        public void RefreshAsync(Action<UsageSnapshot> callback)
        {
            if (Interlocked.CompareExchange(ref _isRefreshing, 1, 0) != 0)
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (string.IsNullOrEmpty(_cachedAccount))
                    {
                        _cachedAccount = FetchAccountSync();
                    }
                    UsageSnapshot snap = FetchUsageSync();
                    if (callback != null) callback(snap);
                }
                finally
                {
                    Interlocked.Exchange(ref _isRefreshing, 0);
                }
            });
        }

        public UsageSnapshot FetchUsageSync()
        {
            var snap = new UsageSnapshot
            {
                FetchedAtUtc = DateTime.UtcNow,
                AccountLabel = _cachedAccount
            };

            if (string.IsNullOrEmpty(_agyPath) || !File.Exists(_agyPath))
            {
                snap.Success = false;
                snap.ErrorMessage = "agy CLI not found";
                return snap;
            }

            string stdout, stderr;
            int code = RunProcess(_agyPath, "usage --json", 22000, out stdout, out stderr);
            if (code != 0 || string.IsNullOrWhiteSpace(stdout))
            {
                snap.Success = false;
                string err = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : "Failed to query usage";
                if (err.Length > 80) err = err.Substring(0, 80) + "...";
                snap.ErrorMessage = err;
                return snap;
            }

            try
            {
                int jsonStart = stdout.IndexOf('{');
                string json = jsonStart >= 0 ? stdout.Substring(jsonStart) : stdout;
                var js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var root = js.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null)
                {
                    snap.Success = false;
                    snap.ErrorMessage = "Invalid JSON response";
                    return snap;
                }

                string status = GetStr(root, "status");
                if (!string.IsNullOrEmpty(status) && !string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    snap.Success = false;
                    snap.ErrorMessage = "Status: " + status;
                    return snap;
                }

                var cmd = GetDict(root, "command");
                var data = cmd != null ? GetDict(cmd, "data") : null;
                var groupsArr = data != null ? GetArray(data, "groups") : null;

                if (groupsArr != null)
                {
                    foreach (object gObj in groupsArr)
                    {
                        var gDict = gObj as Dictionary<string, object>;
                        if (gDict == null) continue;

                        string gName = GetStr(gDict, "name");
                        var group = new QuotaGroup
                        {
                            Name = gName,
                            ShortName = ShortenGroupName(gName),
                            Description = GetStr(gDict, "description")
                        };

                        var bucketsArr = GetArray(gDict, "buckets");
                        if (bucketsArr != null)
                        {
                            foreach (object bObj in bucketsArr)
                            {
                                var bDict = bObj as Dictionary<string, object>;
                                if (bDict == null) continue;

                                var bucket = new QuotaBucket
                                {
                                    Id = GetStr(bDict, "id"),
                                    Name = GetStr(bDict, "name"),
                                    Window = GetStr(bDict, "window"),
                                    Description = GetStr(bDict, "description"),
                                    RemainingFraction = GetDouble(bDict, "remaining_fraction", 0.0),
                                    Disabled = GetBool(bDict, "disabled", false),
                                    ResetTimeUtc = ParseUtc(GetStr(bDict, "reset_time"))
                                };
                                group.Buckets.Add(bucket);
                            }
                        }

                        // Sort buckets so 5h comes first, then weekly
                        group.Buckets.Sort((a, b) => BucketOrder(a.Window).CompareTo(BucketOrder(b.Window)));
                        snap.Groups.Add(group);
                    }
                }

                snap.Success = snap.Groups.Count > 0;
                if (!snap.Success) snap.ErrorMessage = "No quota groups returned";
            }
            catch (Exception ex)
            {
                snap.Success = false;
                snap.ErrorMessage = "Parse error: " + ex.Message;
            }

            return snap;
        }

        private static int BucketOrder(string window)
        {
            if (string.Equals(window, "5h", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(window, "weekly", StringComparison.OrdinalIgnoreCase)) return 1;
            return 2;
        }

        private static string ShortenGroupName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Models";
            if (name.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0) return "Gemini";
            if (name.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) >= 0) return "Claude/GPT";
            if (name.Length > 14) return name.Substring(0, 14);
            return name;
        }

        public static string FormatCountdown(DateTime? resetUtc)
        {
            if (!resetUtc.HasValue) return "";
            TimeSpan span = resetUtc.Value - DateTime.UtcNow;
            if (span.TotalSeconds <= 0) return "now";
            if (span.TotalDays >= 1.0)
            {
                return string.Format("{0}d{1}h", (int)span.TotalDays, span.Hours);
            }
            if (span.TotalHours >= 1.0)
            {
                return string.Format("{0}h{1:D2}m", (int)span.TotalHours, span.Minutes);
            }
            if (span.TotalMinutes >= 1.0)
            {
                return string.Format("{0}m", (int)Math.Ceiling(span.TotalMinutes));
            }
            return "<1m";
        }

        public static string FormatLocalReset(DateTime? resetUtc)
        {
            if (!resetUtc.HasValue) return "";
            DateTime local = resetUtc.Value.ToLocalTime();
            DateTime now = DateTime.Now;
            if (local.Date == now.Date)
            {
                return "Resets " + local.ToString("h:mm tt", CultureInfo.CurrentCulture);
            }
            if ((local.Date - now.Date).TotalDays < 6)
            {
                return "Resets " + local.ToString("ddd h:mm tt", CultureInfo.CurrentCulture);
            }
            return "Resets " + local.ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture);
        }

        private static int RunProcess(string exe, string args, int timeoutMs, out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var proc = new Process { StartInfo = psi })
                {
                    var outSb = new StringBuilder();
                    var errSb = new StringBuilder();
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) outSb.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        stderr = "Timed out";
                        return -1;
                    }
                    proc.WaitForExit();
                    stdout = outSb.ToString();
                    stderr = errSb.ToString();
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return -1;
            }
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v)) ? v as Dictionary<string, object> : null;
        }

        private static object[] GetArray(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v)) ? v as object[] : null;
        }

        private static string GetStr(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v) && v != null) ? v.ToString() : "";
        }

        private static double GetDouble(Dictionary<string, object> d, string k, double fallback)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> d, string k, bool fallback)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b;
                if (bool.TryParse(v.ToString(), out b)) return b;
            }
            return fallback;
        }

        private static DateTime? ParseUtc(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return null;
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
            {
                return dt;
            }
            return null;
        }
    }
}
