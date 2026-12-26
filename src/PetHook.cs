using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AntigravityPet
{
    internal static class PetHook
    {
        private static int Main()
        {
            try
            {
                string input = Console.In.ReadToEnd();
                if (!string.IsNullOrWhiteSpace(input))
                {
                    var js = new JavaScriptSerializer();
                    var payload = js.DeserializeObject(input) as Dictionary<string, object>;
                    if (payload != null)
                    {
                        WriteState(payload, js);
                    }
                }
            }
            catch
            {
                // Always fail open and never interfere with Antigravity.
            }

            Console.Out.Write("{}");
            return 0;
        }

        private static void WriteState(Dictionary<string, object> payload, JavaScriptSerializer js)
        {
            string hookEvent = GetString(payload, "hookEventName");
            string modelName = GetString(payload, "modelName");
            string convId = GetString(payload, "conversationId");
            string toolName = "";
            string error = GetString(payload, "error");
            string termReason = GetString(payload, "terminationReason");
            bool fullyIdle = GetBool(payload, "fullyIdle", true);

            object toolObj;
            if (payload.TryGetValue("toolCall", out toolObj))
            {
                var toolDict = toolObj as Dictionary<string, object>;
                if (toolDict != null)
                {
                    toolName = GetString(toolDict, "name");
                }
            }

            string state = "thinking";
            string detail = "Thinking...";

            switch (hookEvent)
            {
                case "SessionStart":
                    state = "thinking";
                    detail = "Waking up...";
                    break;
                case "PreInvocation":
                    state = "thinking";
                    detail = "Thinking...";
                    break;
                case "PreToolUse":
                    if (string.Equals(toolName, "ask_question", StringComparison.OrdinalIgnoreCase))
                    {
                        state = "waiting";
                        detail = "Needs your input!";
                    }
                    else
                    {
                        state = "tool_use";
                        detail = FriendlyTool(toolName);
                    }
                    break;
                case "PostToolUse":
                    if (!string.IsNullOrWhiteSpace(error))
                    {
                        state = "error";
                        detail = "Tool hiccup!";
                    }
                    else
                    {
                        state = "thinking";
                        detail = "Analyzing...";
                    }
                    break;
                case "PostInvocation":
                    state = "thinking";
                    detail = "Processing...";
                    break;
                case "Stop":
                    if (!string.IsNullOrWhiteSpace(error) || string.Equals(termReason, "ERROR", StringComparison.OrdinalIgnoreCase))
                    {
                        state = "error";
                        detail = "Hit an error";
                    }
                    else if (!fullyIdle)
                    {
                        state = "thinking";
                        detail = "Background task...";
                    }
                    else
                    {
                        state = "done";
                        detail = "All done!";
                    }
                    break;
                default:
                    return;
            }

            long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;

            var record = new Dictionary<string, object>
            {
                { "state", state },
                { "event", hookEvent },
                { "tool", toolName },
                { "detail", detail },
                { "model", FormatModel(modelName) },
                { "conversationId", convId },
                { "updatedAtMs", nowMs }
            };

            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini",
                "antigravity-pet"
            );
            Directory.CreateDirectory(dir);

            string target = Path.Combine(dir, "agent_state.json");
            string tmp = Path.Combine(dir, "agent_state." + Guid.NewGuid().ToString("N") + ".tmp");
            string json = js.Serialize(record);

            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            try
            {
                if (File.Exists(target))
                {
                    File.Replace(tmp, target, null);
                }
                else
                {
                    File.Move(tmp, target);
                }
            }
            catch
            {
                try { File.Copy(tmp, target, true); } catch { }
                try { File.Delete(tmp); } catch { }
            }
        }

        private static string FriendlyTool(string tool)
        {
            if (string.IsNullOrEmpty(tool)) return "Using tool...";
            string t = tool.ToLowerInvariant();
            if (t == "run_command") return "Running shell...";
            if (t == "edit_file" || t == "write_file") return "Writing code...";
            if (t == "read_file") return "Reading files...";
            if (t == "search_web") return "Searching web...";
            if (t == "invoke_subagent" || t == "run_workflow") return "Running agents...";
            if (t.StartsWith("browser") || t.Contains("browser")) return "Browsing web...";
            if (t.StartsWith("mcp_") || t == "call_mcp_tool") return "Calling MCP...";
            if (t == "generate_image") return "Drawing art...";
            return "Running " + tool;
        }

        private static string FormatModel(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string r = raw.ToLowerInvariant();
            if (r.Contains("neon")) return "Gemini Neon";
            if (r.Contains("carbon")) return "Gemini Carbon";
            if (r.Contains("helium")) return "Gemini Helium";
            if (r.Contains("hydrogen")) return "Gemini Hydrogen";
            if (r.Contains("claude")) return "Claude";
            if (r.Contains("gpt")) return "GPT";
            return raw;
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool fallback)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b;
                if (bool.TryParse(v.ToString(), out b)) return b;
            }
            return fallback;
        }
    }
}
