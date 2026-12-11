using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Collaudo.Mcp
{
    /// <summary>
    /// Server MCP minimale su stdio (JSON-RPC 2.0, un messaggio per riga).
    /// Espone strumenti UI Automation per usare un'app WinForms come farebbe un utente.
    /// </summary>
    internal static class Program
    {
        private static TextWriter _out;

        private static int Main(string[] args)
        {
            var config = ServerConfig.Parse(args);

            var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            _out = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false))
            {
                AutoFlush = true,
                NewLine = "\n"
            };
            // stdout è riservato al protocollo: qualunque Console.WriteLine finisce su stderr.
            Console.SetOut(Console.Error);

            Log($"Avviato. App: {config.AppPath ?? "(non configurata)"} - Output: {config.OutDir} - " +
                $"Screenshot: {(config.SendScreenshots ? "inviati al modello" : "solo in locale")}");

            using (var tools = new UiTools(config))
            {
                string line;
                while ((line = stdin.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    JObject msg;
                    try { msg = JObject.Parse(line); }
                    catch (Exception ex) { Log("JSON non valido: " + ex.Message); continue; }

                    try { Handle(msg, tools); }
                    catch (Exception ex)
                    {
                        Log("Errore interno: " + ex);
                        if (msg["id"] != null) Error(msg["id"], -32603, ex.Message);
                    }
                }
            }
            return 0;
        }

        private static void Handle(JObject msg, UiTools tools)
        {
            var id = msg["id"];
            var method = (string)msg["method"];

            // Notifiche (es. notifications/initialized): nessuna risposta.
            if (id == null || method == null) return;

            switch (method)
            {
                case "initialize":
                    var requested = (string)msg["params"]?["protocolVersion"] ?? "2025-06-18";
                    Reply(id, new JObject
                    {
                        ["protocolVersion"] = requested,
                        ["capabilities"] = new JObject { ["tools"] = new JObject() },
                        ["serverInfo"] = new JObject { ["name"] = "collaudo", ["version"] = "0.1.0" },
                        ["instructions"] =
                            "Strumenti per usare un'app Windows Forms come un utente. " +
                            "Usa get_tree o find per vedere l'interfaccia: gli elementi hanno ref [eN] validi fino alla " +
                            "prossima get_tree. Dopo ogni azione leggi la riga 'Stato': se compare una finestra nuova " +
                            "(errore, conferma, dialogo) gestiscila prima di proseguire."
                    });
                    break;

                case "ping":
                    Reply(id, new JObject());
                    break;

                case "tools/list":
                    Reply(id, new JObject { ["tools"] = ToolCatalog.All() });
                    break;

                case "tools/call":
                    var name = (string)msg["params"]?["name"];
                    var arguments = msg["params"]?["arguments"] as JObject ?? new JObject();
                    Log("-> " + name + " " + arguments.ToString(Formatting.None));
                    Reply(id, tools.Call(name, arguments));
                    break;

                default:
                    Error(id, -32601, "Metodo non supportato: " + method);
                    break;
            }
        }

        private static void Reply(JToken id, JObject result)
        {
            var o = new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
            _out.WriteLine(o.ToString(Formatting.None));
        }

        private static void Error(JToken id, int code, string message)
        {
            var o = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["error"] = new JObject { ["code"] = code, ["message"] = message }
            };
            _out.WriteLine(o.ToString(Formatting.None));
        }

        internal static void Log(string text) => Console.Error.WriteLine("[collaudo-mcp] " + text);
    }

    internal sealed class ServerConfig
    {
        public string AppPath;
        public string AppArgs;
        public string OutDir;
        public List<string> FileRoots = new List<string>();
        /// <summary>false = modalità riservata: gli screenshot restano su disco e non vengono inviati al modello.</summary>
        public bool SendScreenshots = true;
        public int SettleMs = 400;
        public int LaunchTimeoutSec = 60;

        public static ServerConfig Parse(string[] args)
        {
            var c = new ServerConfig
            {
                AppPath = Environment.GetEnvironmentVariable("WINAPP_PATH"),
                AppArgs = Environment.GetEnvironmentVariable("WINAPP_ARGS"),
                OutDir = Path.Combine(Environment.CurrentDirectory, "report")
            };
            var envFiles = Environment.GetEnvironmentVariable("WINAPP_FILES");
            if (!string.IsNullOrEmpty(envFiles)) c.FileRoots.AddRange(envFiles.Split(';'));

            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "--app": c.AppPath = next; i++; break;
                    case "--app-args": c.AppArgs = next; i++; break;
                    case "--out": c.OutDir = next; i++; break;
                    case "--files": c.FileRoots.Add(next); i++; break; // ripetibile
                    case "--screenshots": // invia | locale
                        c.SendScreenshots = !string.Equals(next, "locale", StringComparison.OrdinalIgnoreCase) &&
                                            !string.Equals(next, "local", StringComparison.OrdinalIgnoreCase);
                        i++;
                        break;
                    case "--settle-ms": c.SettleMs = int.Parse(next); i++; break;
                    case "--launch-timeout": c.LaunchTimeoutSec = int.Parse(next); i++; break;
                }
            }
            return c;
        }
    }
}
