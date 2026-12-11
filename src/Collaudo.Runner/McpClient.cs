using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Collaudo.Runner
{
    /// <summary>Client MCP minimale su stdio (JSON-RPC 2.0, un messaggio per riga).</summary>
    internal sealed class McpClient : IDisposable
    {
        private readonly Process _proc;
        private readonly StreamWriter _stdin;
        private readonly StreamReader _stdout;
        private readonly StreamWriter _stderrLog;
        private int _nextId = 1;

        public McpClient(string command, IEnumerable<string> args, string stderrLogPath)
        {
            var psi = new ProcessStartInfo(command, string.Join(" ", args.Select(QuoteArg)))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };
            _proc = Process.Start(psi) ?? throw new InvalidOperationException("Impossibile avviare il server MCP: " + command);

            _stdin = new StreamWriter(_proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            _stdout = _proc.StandardOutput;

            _stderrLog = new StreamWriter(stderrLogPath, true, new UTF8Encoding(false)) { AutoFlush = true };
            _proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (_stderrLog) _stderrLog.WriteLine(e.Data); };
            _proc.BeginErrorReadLine();
        }

        public void Initialize()
        {
            Request("initialize", new JObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JObject(),
                ["clientInfo"] = new JObject { ["name"] = "collaudo-runner", ["version"] = "0.1.0" }
            });
            Notify("notifications/initialized");
        }

        public JArray ListTools() => (JArray)Request("tools/list", new JObject())["tools"] ?? new JArray();

        public JObject CallTool(string name, JObject arguments) =>
            (JObject)Request("tools/call", new JObject { ["name"] = name, ["arguments"] = arguments });

        private JToken Request(string method, JObject parameters)
        {
            int id = _nextId++;
            _stdin.WriteLine(new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters
            }.ToString(Formatting.None));

            while (true)
            {
                var line = _stdout.ReadLine();
                if (line == null) throw new IOException("Il server MCP si è chiuso (vedi mcp-stderr.log).");
                if (string.IsNullOrWhiteSpace(line)) continue;

                JObject msg;
                try { msg = JObject.Parse(line); } catch (JsonException) { continue; }
                if (msg["id"] == null || msg["id"].Type != JTokenType.Integer || (int)msg["id"] != id) continue;

                if (msg["error"] != null)
                    throw new InvalidOperationException("Errore MCP: " + (string)msg["error"]["message"]);
                return msg["result"] ?? new JObject();
            }
        }

        private void Notify(string method) =>
            _stdin.WriteLine(new JObject { ["jsonrpc"] = "2.0", ["method"] = method }.ToString(Formatting.None));

        /// <summary>Quoting degli argomenti secondo le regole di CommandLineToArgvW.</summary>
        private static string QuoteArg(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int backslashes = 0;
            foreach (var c in a)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"') { sb.Append('\\', backslashes * 2 + 1).Append('"'); backslashes = 0; continue; }
                sb.Append('\\', backslashes).Append(c);
                backslashes = 0;
            }
            sb.Append('\\', backslashes * 2).Append('"');
            return sb.ToString();
        }

        public void Dispose()
        {
            try
            {
                _stdin.Close();
                if (!_proc.WaitForExit(3000)) _proc.Kill();
            }
            catch { /* già chiuso */ }
            lock (_stderrLog) _stderrLog.Dispose();
        }
    }
}
