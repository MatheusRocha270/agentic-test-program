using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using Newtonsoft.Json.Linq;

namespace Collaudo.Mcp
{
    /// <summary>Implementazione degli strumenti con FlaUI (UI Automation 3).</summary>
    internal sealed class UiTools : IDisposable
    {
        private const int MaxNodes = 1500;
        private const int MaxCollectionChildren = 5;
        private const int MaxFindResults = 100;

        private readonly ServerConfig _cfg;
        private readonly FileTools _files;
        private readonly UIA3Automation _automation = new UIA3Automation();
        private readonly Dictionary<string, AutomationElement> _refs = new Dictionary<string, AutomationElement>();

        private Process _proc;
        private Application _app;
        private int _nextRef = 1;
        private int _nextShot = 1;

        public UiTools(ServerConfig cfg)
        {
            _cfg = cfg;
            _files = new FileTools(cfg.FileRoots);
            Directory.CreateDirectory(cfg.OutDir);
        }

        public JObject Call(string name, JObject a)
        {
            try
            {
                switch (name)
                {
                    case "launch_app": return Text(Launch((string)a["args"]));
                    case "close_app": return Text(Close((bool?)a["force"] ?? false));
                    case "get_tree": return Text(GetTree((string)a["window"], (int?)a["max_depth"] ?? 25));
                    case "find": return Text(Find((string)a["text"], (string)a["control_type"]));
                    case "click": return Text(Click(a));
                    case "type_text": return Text(TypeText(a));
                    case "press_keys": return Text(PressKeys(a));
                    case "select_item": return Text(SelectItem(a));
                    case "set_checked": return Text(SetChecked(a));
                    case "read_grid": return Text(ReadGrid(a));
                    case "screenshot": return Screenshot(a);
                    case "list_files": return Text(_files.List((string)a["folder"]));
                    case "read_file": return Text(_files.Read((string)a["path"], Math.Max(1, Math.Min((int?)a["max_lines"] ?? 50, 1000))));
                    case "wait":
                        Thread.Sleep(Math.Max(0, Math.Min((int?)a["ms"] ?? 1000, 30000)));
                        return Text(Status(settle: false));
                    default:
                        return Err("Strumento sconosciuto: " + name);
                }
            }
            catch (Exception ex)
            {
                Program.Log(name + " fallito: " + ex);
                var hint = ex is ElementNotAvailableException || ex is System.Runtime.InteropServices.COMException
                    ? " L'elemento potrebbe non esistere più: rifai get_tree o find."
                    : "";
                return Err($"{ex.GetType().Name}: {ex.Message}{hint}\n{SafeStatus()}");
            }
        }

        // ---------------------------------------------------------------- ciclo di vita dell'app

        private string Launch(string args)
        {
            if (string.IsNullOrEmpty(_cfg.AppPath))
                throw new InvalidOperationException("Percorso dell'app non configurato (--app o WINAPP_PATH).");
            if (_proc != null && !_proc.HasExited)
                return "L'app è già in esecuzione.\n" + Status();

            var psi = new ProcessStartInfo(_cfg.AppPath, args ?? _cfg.AppArgs ?? "")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(_cfg.AppPath)
            };
            _proc = Process.Start(psi);
            _app = Application.Attach(_proc);
            _refs.Clear();

            var main = _app.GetMainWindow(_automation, TimeSpan.FromSeconds(_cfg.LaunchTimeoutSec));
            var msg = main == null
                ? $"Processo avviato, ma nessuna finestra entro {_cfg.LaunchTimeoutSec} s."
                : $"Avviata: finestra \"{NameOf(main)}\".";
            return msg + "\n" + Status();
        }

        private string Close(bool force)
        {
            if (_proc == null || _proc.HasExited) return "L'app non è in esecuzione.";
            if (force)
            {
                _proc.Kill();
                _proc.WaitForExit(5000);
                return "App terminata forzatamente.";
            }
            _app.Close();
            if (_proc.WaitForExit(5000)) return $"App chiusa (exit code {_proc.ExitCode}).";
            return "L'app non si è chiusa: probabilmente chiede una conferma.\n" + Status();
        }

        private Window[] Windows()
        {
            if (_proc == null) throw new InvalidOperationException("L'app non è avviata: usa launch_app.");
            if (_proc.HasExited)
                throw new InvalidOperationException(
                    $"L'app si è chiusa (exit code {_proc.ExitCode}). Se non l'hai chiusa tu è un crash: " +
                    "annotalo nel report e riavviala con launch_app.");
            return _app.GetAllTopLevelWindows(_automation);
        }

        private string Status(bool settle = true)
        {
            if (settle) Thread.Sleep(_cfg.SettleMs);
            if (_proc == null) return "Stato: app non avviata.";
            if (_proc.HasExited) return $"⚠ Stato: l'app si è CHIUSA (exit code {_proc.ExitCode}).";
            var titles = Safe(() => _app.GetAllTopLevelWindows(_automation)
                .Select(w => "\"" + NameOf(w) + "\"").ToArray());
            return "Stato: finestre aperte " + (titles == null ? "(non leggibili)" : string.Join(", ", titles));
        }

        private string SafeStatus() => Safe(() => Status(settle: false)) ?? "";

        // ---------------------------------------------------------------- lettura dell'interfaccia

        private string GetTree(string windowFilter, int maxDepth)
        {
            var windows = Windows();
            if (!string.IsNullOrEmpty(windowFilter))
                windows = windows.Where(w => Contains(NameOf(w), windowFilter)).ToArray();
            if (windows.Length == 0) return "Nessuna finestra trovata.\n" + Status(settle: false);

            _refs.Clear();
            var sb = new StringBuilder();
            int count = 0;
            foreach (var w in windows) Walk(w, 0, maxDepth, sb, ref count);
            if (count >= MaxNodes)
                sb.AppendLine($"… albero troncato a {MaxNodes} elementi: usa find, oppure get_tree con window o max_depth.");
            return sb.ToString();
        }

        private void Walk(AutomationElement el, int depth, int maxDepth, StringBuilder sb, ref int count)
        {
            if (count >= MaxNodes) return;
            count++;
            sb.Append(' ', depth * 2).AppendLine(Describe(el, Register(el)));
            if (depth >= maxDepth) return;

            var children = Safe(() => el.FindAllChildren());
            if (children == null) return;

            var ct = TypeOf(el);
            bool collection = ct == ControlType.DataGrid || ct == ControlType.Table ||
                              ct == ControlType.List || ct == ControlType.Tree;
            int limit = collection ? MaxCollectionChildren : int.MaxValue;

            for (int i = 0; i < children.Length && i < limit; i++)
                Walk(children[i], depth + 1, maxDepth, sb, ref count);

            if (children.Length > limit)
                sb.Append(' ', (depth + 1) * 2)
                  .AppendLine($"… altri {children.Length - limit} elementi (usa read_grid o find)");
        }

        private string Find(string text, string controlType)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("Manca 'text'.");
            var sb = new StringBuilder();
            int n = 0;
            foreach (var w in Windows())
            {
                foreach (var el in Safe(() => w.FindAllDescendants()) ?? new AutomationElement[0])
                {
                    if (n >= MaxFindResults) break;
                    if (!Contains(NameOf(el), text) && !Contains(IdOf(el), text)) continue;
                    if (!string.IsNullOrEmpty(controlType) &&
                        !string.Equals(TypeOf(el).ToString(), controlType, StringComparison.OrdinalIgnoreCase)) continue;
                    sb.AppendLine(Describe(el, Register(el)));
                    n++;
                }
            }
            return n == 0 ? $"Nessun elemento contiene \"{text}\"." : sb.ToString();
        }

        private string ReadGrid(JObject a)
        {
            var el = Resolve(a);
            int max = Math.Max(1, Math.Min((int?)a["max_rows"] ?? 50, 500));
            bool cellRefs = (bool?)a["cell_refs"] ?? false;

            var rows = el.FindAllChildren()
                .Where(r => { var t = TypeOf(r); return t != ControlType.ScrollBar && t != ControlType.Thumb; })
                .ToArray();

            var sb = new StringBuilder();
            int shown = 0;
            foreach (var row in rows)
            {
                if (shown >= max) break;
                var cells = Safe(() => row.FindAllChildren()) ?? new AutomationElement[0];
                string line = cells.Length == 0
                    ? (ValueOf(row) ?? NameOf(row))
                    : string.Join(" | ", cells.Select(c =>
                        (cellRefs ? "[" + Register(c) + "]" : "") + OneLine(ValueOf(c) ?? NameOf(c))));
                sb.Append('[').Append(Register(row)).Append("] ").Append(NameOf(row)).Append(": ").AppendLine(line);
                shown++;
            }
            return $"{rows.Length} righe (incluse le intestazioni), mostrate {shown}.\n" + sb;
        }

        // ---------------------------------------------------------------- azioni

        private string Click(JObject a)
        {
            var el = Resolve(a);
            var label = Label(el);
            var button = ((string)a["button"] ?? "left").ToLowerInvariant();
            bool dbl = (bool?)a["double"] ?? false;
            BringToFront(el);

            try
            {
                if (button == "right") el.RightClick();
                else if (dbl) el.DoubleClick();
                else el.Click();
            }
            catch (NoClickablePointException)
            {
                if (button == "left" && !dbl && Safe(() => el.Patterns.Invoke.IsSupported))
                {
                    el.Patterns.Invoke.Pattern.Invoke();
                    return $"{label} non era visibile a schermo: attivato con Invoke.\n" + Status();
                }
                throw;
            }
            return $"Cliccato {label}.\n" + Status();
        }

        private string TypeText(JObject a)
        {
            var text = (string)a["text"] ?? "";

            // Senza bersaglio: digita dove si trova il cursore (es. cella attiva di una griglia o di Excel).
            if (a["ref"] == null && a["automation_id"] == null)
            {
                Keyboard.Type(text);
                return $"Digitato \"{Clip(text)}\" nell'elemento con il focus.\n" + Status();
            }

            var el = Resolve(a);
            bool clear = (bool?)a["clear"] ?? true;
            var mode = ((string)a["mode"] ?? "keyboard").ToLowerInvariant();
            var label = Label(el);
            bool hasValue = Safe(() => el.Patterns.Value.IsSupported);
            BringToFront(el);

            if (mode == "value")
            {
                if (!hasValue) throw new InvalidOperationException("L'elemento non supporta ValuePattern: usa mode=keyboard.");
                el.Patterns.Value.Pattern.SetValue(text);
            }
            else
            {
                el.Focus();
                if (clear)
                {
                    bool readOnly = hasValue && Safe(() => el.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault);
                    if (hasValue && !readOnly) el.Patterns.Value.Pattern.SetValue("");
                    else
                    {
                        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
                        Keyboard.Type(VirtualKeyShort.DELETE);
                    }
                }
                Keyboard.Type(text);
            }

            var now = Safe(() => ValueOf(el));
            return $"Scritto in {label}. Valore attuale: \"{Clip(now ?? "")}\"\n" + Status();
        }

        private string PressKeys(JObject a)
        {
            var keys = (string)a["keys"];
            if (string.IsNullOrWhiteSpace(keys)) throw new ArgumentException("Manca 'keys'.");
            if (a["ref"] != null || a["automation_id"] != null)
            {
                var el = Resolve(a);
                BringToFront(el);
                el.Focus();
            }

            foreach (var combo in keys.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var vks = combo.Split('+').Where(k => k.Length > 0).Select(KeyParser.Parse).ToArray();
                Keyboard.TypeSimultaneously(vks);
                Thread.Sleep(80);
            }
            return $"Premuto: {keys}.\n" + Status();
        }

        private string SelectItem(JObject a)
        {
            var el = Resolve(a);
            var wanted = (string)a["item"];
            if (string.IsNullOrEmpty(wanted)) throw new ArgumentException("Manca 'item'.");
            BringToFront(el);

            bool expanded = false;
            if (TypeOf(el) == ControlType.ComboBox && Safe(() => el.Patterns.ExpandCollapse.IsSupported))
            {
                el.Patterns.ExpandCollapse.Pattern.Expand();
                expanded = true;
                Thread.Sleep(300);
            }

            var items = (Safe(() => el.FindAllDescendants()) ?? new AutomationElement[0])
                .Where(d => IsItem(TypeOf(d))).ToList();
            var match = items.FirstOrDefault(i => string.Equals(NameOf(i), wanted, StringComparison.OrdinalIgnoreCase))
                     ?? items.FirstOrDefault(i => Contains(NameOf(i), wanted));

            if (match == null)
            {
                if (expanded) Safe(() => el.Patterns.ExpandCollapse.Pattern.Collapse());
                var available = string.Join(", ", items.Take(50).Select(i => "\"" + NameOf(i) + "\""));
                throw new ArgumentException($"Voce \"{wanted}\" non trovata. Disponibili: {available}");
            }

            var label = NameOf(match);
            Safe(() => match.Patterns.ScrollItem.Pattern.ScrollIntoView());
            try
            {
                match.Click(); // come un utente: scatena anche SelectionChangeCommitted
            }
            catch (NoClickablePointException)
            {
                if (Safe(() => match.Patterns.SelectionItem.IsSupported)) match.Patterns.SelectionItem.Pattern.Select();
                else throw;
            }

            if (expanded && Safe(() => el.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault) == ExpandCollapseState.Expanded)
                Safe(() => el.Patterns.ExpandCollapse.Pattern.Collapse());

            return $"Selezionato \"{label}\" in {Label(el)}.\n" + Status();
        }

        private string SetChecked(JObject a)
        {
            var el = Resolve(a);
            bool want = (bool?)a["checked"] ?? true;
            var label = Label(el);
            BringToFront(el);

            if (Safe(() => el.Patterns.Toggle.IsSupported))
            {
                for (int i = 0; i < 3 && (el.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault == ToggleState.On) != want; i++)
                {
                    try { el.Click(); }
                    catch (NoClickablePointException) { el.Patterns.Toggle.Pattern.Toggle(); }
                    Thread.Sleep(150);
                }
                return $"{label}: stato {el.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault}.\n" + Status();
            }

            if (Safe(() => el.Patterns.SelectionItem.IsSupported))
            {
                if (!want) return $"{label} è un radio button: per deselezionarlo seleziona un'altra opzione.";
                try { el.Click(); }
                catch (NoClickablePointException) { el.Patterns.SelectionItem.Pattern.Select(); }
                return $"Selezionato {label}.\n" + Status();
            }

            throw new InvalidOperationException($"{label} non è una casella di controllo né un radio button.");
        }

        private JObject Screenshot(JObject a)
        {
            var dir = Path.Combine(_cfg.OutDir, "screens");
            Directory.CreateDirectory(dir);
            var name = Sanitize((string)a["name"]) ?? $"shot-{_nextShot:000}";
            _nextShot++;
            var path = Path.Combine(dir, name + ".png");

            bool element = a["ref"] != null || a["automation_id"] != null;
            using (var img = element ? Capture.Element(Resolve(a)) : Capture.Screen())
                img.ToFile(path);

            // Modalità riservata: l'immagine resta su disco per il report e NON viene restituita al modello.
            if (!_cfg.SendScreenshots)
                return Text($"Screenshot salvato in {path} (modalità riservata: l'immagine non ti viene mostrata, " +
                            "serve come prova nel report. Per capire lo schermo usa get_tree, find e read_grid).");

            return new JObject
            {
                ["content"] = new JArray
                {
                    new JObject
                    {
                        ["type"] = "image",
                        ["data"] = Convert.ToBase64String(File.ReadAllBytes(path)),
                        ["mimeType"] = "image/png"
                    },
                    new JObject { ["type"] = "text", ["text"] = "Salvato in " + path }
                }
            };
        }

        // ---------------------------------------------------------------- supporto

        private AutomationElement Resolve(JObject a)
        {
            var r = (string)a["ref"];
            if (!string.IsNullOrEmpty(r))
            {
                if (!_refs.TryGetValue(r, out var found))
                    throw new ArgumentException($"Ref {r} sconosciuto o scaduto: rifai get_tree o find.");
                return found;
            }

            var id = (string)a["automation_id"];
            if (!string.IsNullOrEmpty(id))
            {
                foreach (var w in Windows())
                {
                    var hit = w.FindFirstDescendant(cf => cf.ByAutomationId(id));
                    if (hit != null) return hit;
                }
                throw new ArgumentException($"Nessun elemento con automation_id={id}.");
            }
            throw new ArgumentException("Serve 'ref' oppure 'automation_id'.");
        }

        private string Register(AutomationElement el)
        {
            var r = "e" + _nextRef++;
            _refs[r] = el;
            return r;
        }

        private void BringToFront(AutomationElement el)
        {
            try
            {
                var desktop = _automation.GetDesktop();
                var current = el;
                for (int i = 0; i < 100; i++)
                {
                    var parent = current.Parent;
                    if (parent == null || parent.Equals(desktop)) break;
                    current = parent;
                }
                if (TypeOf(current) == ControlType.Window) current.AsWindow().SetForeground();
            }
            catch
            {
                // Non bloccante: al massimo il clic arriva su una finestra coperta.
            }
        }

        private string Describe(AutomationElement el, string r)
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(r).Append("] ").Append(TypeOf(el));

            var name = NameOf(el);
            if (name.Length > 0) sb.Append(" \"").Append(Clip(name)).Append('"');

            var id = IdOf(el);
            if (id.Length > 0 && !id.All(char.IsDigit)) sb.Append(" id=").Append(id);

            var value = ValueOf(el);
            if (value != null && value != name) sb.Append(" value=\"").Append(Clip(value)).Append('"');

            if (Safe(() => el.Patterns.Toggle.IsSupported))
            {
                var t = Safe(() => el.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault);
                sb.Append(t == ToggleState.On ? " [x]" : t == ToggleState.Indeterminate ? " [-]" : " [ ]");
            }
            if (Safe(() => el.Patterns.SelectionItem.IsSupported && el.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault))
                sb.Append(" selected");
            if (Safe(() => el.Patterns.ExpandCollapse.IsSupported))
            {
                var s = Safe(() => el.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault);
                if (s == ExpandCollapseState.Collapsed) sb.Append(" collapsed");
                else if (s == ExpandCollapseState.Expanded) sb.Append(" expanded");
            }
            if (TypeOf(el) == ControlType.Edit && Safe(() => el.Patterns.Value.IsSupported && el.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault))
                sb.Append(" readonly");
            if (!Safe(() => el.Properties.IsEnabled.ValueOrDefault)) sb.Append(" disabled");
            if (Safe(() => el.Properties.IsOffscreen.ValueOrDefault)) sb.Append(" offscreen");

            return sb.ToString();
        }

        private static bool IsItem(ControlType t) =>
            t == ControlType.ListItem || t == ControlType.TabItem || t == ControlType.TreeItem ||
            t == ControlType.MenuItem || t == ControlType.DataItem;

        private static ControlType TypeOf(AutomationElement el) => Safe(() => el.Properties.ControlType.ValueOrDefault);
        private static string NameOf(AutomationElement el) => Safe(() => el.Properties.Name.ValueOrDefault) ?? "";
        private static string IdOf(AutomationElement el) => Safe(() => el.Properties.AutomationId.ValueOrDefault) ?? "";
        private static string Label(AutomationElement el) => $"{TypeOf(el)} \"{Clip(NameOf(el))}\"";

        private static string ValueOf(AutomationElement el)
        {
            var v = Safe(() => el.Patterns.Value.IsSupported ? el.Patterns.Value.Pattern.Value.ValueOrDefault : null);
            if (string.IsNullOrEmpty(v))
                v = Safe(() => el.Patterns.LegacyIAccessible.IsSupported ? el.Patterns.LegacyIAccessible.Pattern.Value.ValueOrDefault : null);
            return string.IsNullOrEmpty(v) ? null : v;
        }

        private static bool Contains(string s, string part) =>
            !string.IsNullOrEmpty(s) && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string OneLine(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ");
        private static string Clip(string s, int max = 120) { s = OneLine(s); return s.Length <= max ? s : s.Substring(0, max) + "…"; }

        private static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        private static T Safe<T>(Func<T> f) { try { return f(); } catch { return default(T); } }
        private static void Safe(Action f) { try { f(); } catch { } }

        private static JObject Text(string t) =>
            new JObject { ["content"] = new JArray { new JObject { ["type"] = "text", ["text"] = t } } };

        private static JObject Err(string t) { var o = Text(t); o["isError"] = true; return o; }

        public void Dispose()
        {
            Safe(() => _app?.Dispose());
            Safe(() => _automation.Dispose());
        }
    }

    /// <summary>Converte nomi di tasti ("CTRL", "ENTER", "F5", "S") in codici virtual-key.</summary>
    internal static class KeyParser
    {
        private static readonly Dictionary<string, ushort> Named = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["CTRL"] = 0x11, ["CONTROL"] = 0x11, ["ALT"] = 0x12, ["SHIFT"] = 0x10, ["WIN"] = 0x5B,
            ["ENTER"] = 0x0D, ["INVIO"] = 0x0D, ["RETURN"] = 0x0D, ["TAB"] = 0x09,
            ["ESC"] = 0x1B, ["ESCAPE"] = 0x1B, ["SPACE"] = 0x20, ["SPAZIO"] = 0x20,
            ["BACKSPACE"] = 0x08, ["DELETE"] = 0x2E, ["DEL"] = 0x2E, ["CANC"] = 0x2E, ["INSERT"] = 0x2D, ["INS"] = 0x2D,
            ["HOME"] = 0x24, ["END"] = 0x23, ["PAGEUP"] = 0x21, ["PAGEDOWN"] = 0x22,
            ["LEFT"] = 0x25, ["UP"] = 0x26, ["RIGHT"] = 0x27, ["DOWN"] = 0x28,
            ["APPS"] = 0x5D, ["MENU"] = 0x5D
        };

        public static VirtualKeyShort Parse(string key)
        {
            key = key.Trim();
            if (Named.TryGetValue(key, out var vk)) return (VirtualKeyShort)vk;

            var k = key.ToUpperInvariant();
            if (k.Length == 1 && ((k[0] >= 'A' && k[0] <= 'Z') || (k[0] >= '0' && k[0] <= '9')))
                return (VirtualKeyShort)k[0];
            if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k.Substring(1), out var f) && f >= 1 && f <= 24)
                return (VirtualKeyShort)(0x70 + f - 1);

            throw new ArgumentException($"Tasto non riconosciuto: \"{key}\". Per digitare testo usa type_text.");
        }
    }
}
