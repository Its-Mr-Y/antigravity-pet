using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace AntigravityPet
{
    public sealed class AgentActivity
    {
        public string State { get; set; }   // idle, thinking, tool_use, waiting, done, error
        public string Event { get; set; }
        public string Tool { get; set; }
        public string Detail { get; set; }
        public string Model { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public AgentActivity()
        {
            State = "idle";
            Detail = "Chilling";
            Model = "";
            UpdatedAtUtc = DateTime.MinValue;
        }
    }

    public sealed class AgentStateWatcher : IDisposable
    {
        private readonly string _stateDir;
        private readonly string _stateFile;
        private FileSystemWatcher _watcher;
        private AgentActivity _latest = new AgentActivity();
        private readonly object _lock = new object();

        public event Action<AgentActivity> ActivityChanged;

        public AgentStateWatcher()
        {
            _stateDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini",
                "antigravity-pet"
            );
            Directory.CreateDirectory(_stateDir);
            _stateFile = Path.Combine(_stateDir, "agent_state.json");
            ReadCurrent(false);
            StartWatcher();
        }

        private void StartWatcher()
        {
            try
            {
                _watcher = new FileSystemWatcher(_stateDir, "agent_state.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    EnableRaisingEvents = true
                };
                _watcher.Changed += (s, e) => ReadCurrent(true);
                _watcher.Created += (s, e) => ReadCurrent(true);
                _watcher.Renamed += (s, e) => ReadCurrent(true);
            }
            catch { }
        }

        public AgentActivity GetEffectiveActivity()
        {
            lock (_lock)
            {
                var raw = _latest;
                if (raw == null || raw.UpdatedAtUtc == DateTime.MinValue)
                {
                    return new AgentActivity { State = "idle", Detail = "Ready" };
                }

                double ageSec = (DateTime.UtcNow - raw.UpdatedAtUtc).TotalSeconds;
                if (raw.State == "done" && ageSec > 9.0)
                {
                    return new AgentActivity { State = "idle", Detail = "Ready", Model = raw.Model, UpdatedAtUtc = raw.UpdatedAtUtc };
                }
                if (raw.State == "error" && ageSec > 14.0)
                {
                    return new AgentActivity { State = "idle", Detail = "Ready", Model = raw.Model, UpdatedAtUtc = raw.UpdatedAtUtc };
                }
                if ((raw.State == "thinking" || raw.State == "tool_use") && ageSec > 120.0)
                {
                    return new AgentActivity { State = "idle", Detail = "Ready", Model = raw.Model, UpdatedAtUtc = raw.UpdatedAtUtc };
                }
                if (raw.State == "waiting" && ageSec > 300.0)
                {
                    return new AgentActivity { State = "idle", Detail = "Ready", Model = raw.Model, UpdatedAtUtc = raw.UpdatedAtUtc };
                }

                return new AgentActivity
                {
                    State = raw.State,
                    Event = raw.Event,
                    Tool = raw.Tool,
                    Detail = raw.Detail,
                    Model = raw.Model,
                    UpdatedAtUtc = raw.UpdatedAtUtc
                };
            }
        }

        public void PollFile()
        {
            ReadCurrent(true);
        }

        private void ReadCurrent(bool notify)
        {
            try
            {
                if (!File.Exists(_stateFile)) return;
                string raw = null;
                for (int i = 0; i < 3; i++)
                {
                    try
                    {
                        using (var fs = new FileStream(_stateFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var sr = new StreamReader(fs))
                        {
                            raw = sr.ReadToEnd();
                        }
                        break;
                    }
                    catch (IOException)
                    {
                        System.Threading.Thread.Sleep(15);
                    }
                }
                if (string.IsNullOrWhiteSpace(raw)) return;

                var js = new JavaScriptSerializer();
                var d = js.DeserializeObject(raw) as Dictionary<string, object>;
                if (d == null) return;

                long ms = 0;
                object msObj;
                if (d.TryGetValue("updatedAtMs", out msObj) && msObj != null)
                {
                    long.TryParse(msObj.ToString(), out ms);
                }

                DateTime updated = ms > 0
                    ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms)
                    : File.GetLastWriteTimeUtc(_stateFile);

                var act = new AgentActivity
                {
                    State = GetStr(d, "state", "idle"),
                    Event = GetStr(d, "event", ""),
                    Tool = GetStr(d, "tool", ""),
                    Detail = GetStr(d, "detail", ""),
                    Model = GetStr(d, "model", ""),
                    UpdatedAtUtc = updated
                };

                bool changed = false;
                lock (_lock)
                {
                    if (_latest.UpdatedAtUtc != act.UpdatedAtUtc || _latest.State != act.State || _latest.Detail != act.Detail)
                    {
                        _latest = act;
                        changed = true;
                    }
                }

                if (notify && changed && ActivityChanged != null)
                {
                    ActivityChanged(act);
                }
            }
            catch { }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string fallback)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v.ToString();
            return fallback;
        }

        public void Dispose()
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }
        }
    }
}
