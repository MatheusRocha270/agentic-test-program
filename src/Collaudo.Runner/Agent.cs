using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Collaudo.Runner
{
    /// <summary>
    /// Ciclo dell'agente: chiede al modello cosa fare, esegue gli strumenti (MCP + write_file),
    /// restituisce i risultati, finché il modello smette di chiamare strumenti e il report esiste.
    /// </summary>
    internal sealed class Agent
    {
        private readonly Options _o;
        private readonly LlmClient _llm;
        private readonly McpClient _mcp;
        private readonly Transcript _log;
        private readonly HashSet<string> _mcpTools = new HashSet<string>();
        private readonly List<JObject> _imageMessages = new List<JObject>();
        private JArray _tools;
        private int _callCounter;
        private bool _droppedNoteAdded;

        public Agent(Options o, LlmClient llm, McpClient mcp, Transcript log)
        {
            _o = o; _llm = llm; _mcp = mcp; _log = log;
        }

        public int Run(string system, string task)
        {
            _tools = BuildTools();

            var messages = new JArray();
            if (!string.IsNullOrWhiteSpace(system)) messages.Add(Msg("system", system));
            messages.Add(Msg("user", task));
            _log.Write("user", task);

            int nudges = 0;
            for (int turn = 1; turn <= _o.MaxTurns; turn++)
            {
                Compact(messages);

                JObject reply;
                try
                {
                    reply = _llm.Chat(messages, _tools, out var usage);
                    if (usage != null) _log.Write("usage", usage.ToString(Formatting.None));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[{turn}] ERRORE dal modello: {ex.Message}");
                    _log.Write("error", ex.ToString());
                    return 2;
                }

                // Normalizza le chiamate agli strumenti (alcuni server locali omettono id o type).
                var calls = new JArray();
                foreach (var c in reply["tool_calls"] as JArray ?? new JArray())
                {
                    var call = (JObject)c.DeepClone();
                    if (string.IsNullOrEmpty((string)call["id"])) call["id"] = "call_" + (++_callCounter);
                    call["type"] = "function";
                    if (call["function"]?["arguments"] is JObject argsObj)
                        call["function"]["arguments"] = argsObj.ToString(Formatting.None); // deve essere una stringa
                    calls.Add(call);
                }

                var text = (string)reply["content"] ?? "";
                var assistant = new JObject { ["role"] = "assistant", ["content"] = text };
                if (calls.Count > 0) assistant["tool_calls"] = calls;
                messages.Add(assistant);
                _log.Write("assistant", assistant.ToString(Formatting.None));
                if (text.Trim().Length > 0) Console.WriteLine($"[{turn}] {Clip(text, 400)}");

                if (calls.Count == 0)
                {
                    if (File.Exists(_o.ReportPath))
                    {
                        Console.WriteLine($"Missione conclusa in {turn} turni. Report: {_o.ReportPath}");
                        return 0;
                    }
                    if (++nudges > 3)
                    {
                        Console.WriteLine("Il modello si è fermato senza scrivere il report.");
                        return 3;
                    }
                    var nudge = $"La missione non è finita: il report {_o.ReportPath} non esiste ancora. " +
                                "Continua usando gli strumenti. Quando hai finito scrivi il report con write_file.";
                    messages.Add(Msg("user", nudge));
                    _log.Write("user", nudge);
                    continue;
                }
                nudges = 0;

                var images = new List<string>();
                foreach (JObject call in calls)
                {
                    var name = (string)call["function"]?["name"] ?? "";
                    var argText = (string)call["function"]?["arguments"];
                    string result;
                    try
                    {
                        var args = string.IsNullOrWhiteSpace(argText) ? new JObject() : JObject.Parse(argText);
                        result = Execute(name, args, images);
                    }
                    catch (JsonException) { result = "ERRORE: gli argomenti non sono JSON valido: " + Clip(argText, 300); }
                    catch (Exception ex) { result = "ERRORE: " + ex.Message; }

                    Console.WriteLine($"[{turn}] {name} {Clip(argText, 120)} -> {Clip(FirstLine(result), 150)}");
                    var toolMsg = new JObject { ["role"] = "tool", ["tool_call_id"] = (string)call["id"], ["content"] = result };
                    messages.Add(toolMsg);
                    _log.Write("tool", toolMsg.ToString(Formatting.None));
                }

                // Le immagini non possono stare nei messaggi "tool": le allego in un messaggio utente.
                if (images.Count > 0 && _o.Vision)
                {
                    var parts = new JArray { new JObject { ["type"] = "text", ["text"] = "Screenshot richiesti con lo strumento screenshot:" } };
                    foreach (var b64 in images)
                        parts.Add(new JObject { ["type"] = "image_url", ["image_url"] = new JObject { ["url"] = "data:image/png;base64," + b64 } });
                    var imgMsg = new JObject { ["role"] = "user", ["content"] = parts };
                    messages.Add(imgMsg);
                    _imageMessages.Add(imgMsg);
                    _log.Write("user", $"({images.Count} screenshot allegati)");
                }
            }

            Console.WriteLine($"Raggiunto il limite di {_o.MaxTurns} turni.");
            return 4;
        }

        // ------------------------------------------------------------------ strumenti

        private JArray BuildTools()
        {
            var tools = new JArray();
            foreach (JObject t in _mcp.ListTools())
            {
                var name = (string)t["name"];
                _mcpTools.Add(name);
                tools.Add(new JObject
                {
                    ["type"] = "function",
                    ["function"] = new JObject
                    {
                        ["name"] = name,
                        ["description"] = (string)t["description"] ?? "",
                        ["parameters"] = t["inputSchema"] ?? new JObject { ["type"] = "object", ["properties"] = new JObject() }
                    }
                });
            }

            tools.Add(new JObject
            {
                ["type"] = "function",
                ["function"] = new JObject
                {
                    ["name"] = "write_file",
                    ["description"] = "Scrive un file di testo (UTF-8) nella cartella della sessione: report.md, dati-inseriti.md, diario.md. " +
                                      "Sovrascrive il file, salvo append=true.",
                    ["parameters"] = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["path"] = new JObject { ["type"] = "string", ["description"] = "Nome del file o percorso nella cartella della sessione." },
                            ["content"] = new JObject { ["type"] = "string", ["description"] = "Contenuto completo del file (o da aggiungere, con append)." },
                            ["append"] = new JObject { ["type"] = "boolean", ["description"] = "Aggiunge in fondo invece di sovrascrivere." }
                        },
                        ["required"] = new JArray("path", "content")
                    }
                }
            });
            return tools;
        }

        private string Execute(string name, JObject args, List<string> images)
        {
            if (name == "write_file") return WriteFile(args);
            if (!_mcpTools.Contains(name)) return $"ERRORE: lo strumento '{name}' non esiste.";

            var res = _mcp.CallTool(name, args);
            var sb = new StringBuilder();
            if ((bool?)res["isError"] == true) sb.Append("ERRORE: ");
            foreach (var c in res["content"] as JArray ?? new JArray())
            {
                switch ((string)c["type"])
                {
                    case "text":
                        sb.AppendLine((string)c["text"]);
                        break;
                    case "image":
                        if (_o.Vision) { images.Add((string)c["data"]); sb.AppendLine("(immagine allegata nel messaggio successivo)"); }
                        else sb.AppendLine("(immagine non mostrata: il modello non riceve immagini)");
                        break;
                }
            }
            return sb.ToString().TrimEnd();
        }

        private string WriteFile(JObject args)
        {
            var path = (string)args["path"];
            var content = (string)args["content"] ?? "";
            if (string.IsNullOrWhiteSpace(path)) return "ERRORE: manca 'path'.";

            var root = Path.GetFullPath(_o.WorkDir).TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return $"ERRORE: puoi scrivere solo nella cartella della sessione ({root}).";

            Directory.CreateDirectory(Path.GetDirectoryName(full));
            if ((bool?)args["append"] == true) File.AppendAllText(full, content, new UTF8Encoding(false));
            else File.WriteAllText(full, content, new UTF8Encoding(false));
            return $"Scritto {full} ({content.Length} caratteri).";
        }

        // ------------------------------------------------------------------ gestione del contesto

        /// <summary>
        /// Tiene la conversazione entro MaxChars: prima toglie le immagini vecchie, poi accorcia i risultati
        /// vecchi, infine elimina i passi più vecchi (sempre a gruppi interi, per non rompere le coppie
        /// chiamata/risultato). La memoria di lungo periodo sono dati-inseriti.md e diario.md.
        /// </summary>
        private void Compact(JArray messages)
        {
            // 1. Al massimo N messaggi con immagini nel contesto.
            while (_imageMessages.Count > _o.MaxImagesInContext)
            {
                _imageMessages[0]["content"] = "(screenshot precedente rimosso per spazio)";
                _imageMessages.RemoveAt(0);
            }
            if (Size(messages) <= _o.MaxChars) return;

            int head = messages.Count > 0 && (string)messages[0]["role"] == "system" ? 2 : 1;
            int protectFrom = Math.Max(head, messages.Count - _o.KeepRecent);

            // 2. Accorcia i risultati vecchi.
            for (int limit = 600; limit >= 150 && Size(messages) > _o.MaxChars; limit /= 2)
                for (int i = head; i < protectFrom; i++)
                {
                    var m = messages[i];
                    if (m["content"]?.Type == JTokenType.String)
                    {
                        var s = (string)m["content"];
                        if (s.Length > limit) m["content"] = s.Substring(0, limit) + " …(accorciato)";
                    }
                }

            // 3. Elimina i passi più vecchi, a gruppi: assistant + i suoi tool + eventuale messaggio immagini.
            int dropped = 0;
            while (Size(messages) > _o.MaxChars && messages.Count - head > _o.KeepRecent)
            {
                int i = head;
                if (_droppedNoteAdded) i++; // salta la nota
                if (i >= messages.Count) break;
                messages.RemoveAt(i);
                while (i < messages.Count && (string)messages[i]["role"] != "assistant") messages.RemoveAt(i);
                dropped++;
            }

            // 4. Ultima difesa: un singolo risultato recente enorme (es. read_file di un xlsx lungo) non deve
            //    far sforare il limite e provocare un errore 400 del modello.
            if (Size(messages) > _o.MaxChars)
            {
                int tetto = Math.Max(2000, _o.MaxChars / 4);
                for (int i = head; i < messages.Count; i++)
                    if (messages[i]["content"]?.Type == JTokenType.String)
                    {
                        var t = (string)messages[i]["content"];
                        if (t.Length > tetto) messages[i]["content"] = t.Substring(0, tetto) + " …(accorciato: troppo lungo)";
                    }
            }

            if (dropped > 0 && !_droppedNoteAdded)
            {
                messages.Insert(head, Msg("user",
                    "(Nota: i passi più vecchi della sessione sono stati rimossi per spazio. Se ti servono, rileggi " +
                    "dati-inseriti.md e diario.md con read_file e controlla lo stato dell'app con get_tree.)"));
                _droppedNoteAdded = true;
            }
            if (dropped > 0) _log.Write("compact", $"rimossi {dropped} passi vecchi");
        }

        private static int Size(JArray messages)
        {
            int n = 0;
            foreach (var m in messages)
            {
                var c = m["content"];
                if (c == null) continue;
                if (c.Type == JTokenType.String) n += ((string)c).Length;
                else n += 3000; // messaggio con immagini: stima prudente
                if (m["tool_calls"] != null) n += m["tool_calls"].ToString(Formatting.None).Length;
            }
            return n;
        }

        private static JObject Msg(string role, string content) => new JObject { ["role"] = role, ["content"] = content };
        private static string FirstLine(string s) => (s ?? "").Split('\n')[0];
        private static string Clip(string s, int max) { s = (s ?? "").Replace("\r", " ").Replace("\n", " "); return s.Length <= max ? s : s.Substring(0, max) + "…"; }
    }

    /// <summary>Registro completo della conversazione (senza immagini), una riga JSON per evento.</summary>
    internal sealed class Transcript : IDisposable
    {
        private readonly StreamWriter _w;
        public Transcript(string path) { _w = new StreamWriter(path, true, new UTF8Encoding(false)) { AutoFlush = true }; }

        public void Write(string kind, string content) =>
            _w.WriteLine(new JObject { ["time"] = DateTime.Now.ToString("s"), ["kind"] = kind, ["content"] = content }.ToString(Formatting.None));

        public void Dispose() => _w.Dispose();
    }
}
