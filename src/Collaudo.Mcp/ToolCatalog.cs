using Newtonsoft.Json.Linq;

namespace Collaudo.Mcp
{
    /// <summary>Definizioni degli strumenti esposti all'agente (nome, descrizione, schema input).</summary>
    internal static class ToolCatalog
    {
        public static JArray All() => new JArray
        {
            Tool("launch_app",
                "Avvia l'app sotto test e attende la finestra principale.",
                new JObject { ["args"] = P("string", "Argomenti da riga di comando (opzionale; di default quelli configurati).") }),

            Tool("close_app",
                "Chiude l'app come farebbe l'utente (WM_CLOSE). Con force=true la termina.",
                new JObject { ["force"] = P("boolean", "Termina il processo senza chiedere.") }),

            Tool("get_tree",
                "Mostra l'albero dei controlli di tutte le finestre aperte dell'app, con un ref [eN] per ciascuno. " +
                "I ref precedenti non valgono più dopo questa chiamata. Griglie e liste mostrano solo le prime righe.",
                new JObject
                {
                    ["window"] = P("string", "Solo le finestre il cui titolo contiene questo testo."),
                    ["max_depth"] = P("integer", "Profondità massima (default 25).")
                }),

            Tool("find",
                "Cerca nelle finestre dell'app gli elementi il cui nome o automation id contiene un testo. " +
                "Più economico di get_tree. Aggiunge ref senza invalidare quelli esistenti.",
                new JObject
                {
                    ["text"] = P("string", "Testo da cercare (non distingue maiuscole/minuscole)."),
                    ["control_type"] = P("string", "Filtra per tipo (Button, Edit, ComboBox, MenuItem, DataItem, ...).")
                },
                "text"),

            Tool("click",
                "Clicca un elemento con il mouse, come un utente (con fallback su Invoke se non è visibile).",
                WithTarget(new JObject
                {
                    ["double"] = P("boolean", "Doppio clic."),
                    ["button"] = Enum("Pulsante del mouse.", "left", "right")
                })),

            Tool("type_text",
                "Scrive testo in un campo. Di default svuota il campo e digita tasto per tasto (scatena le validazioni). " +
                "Senza ref né automation_id digita nell'elemento che ha il focus (es. la cella attiva di una griglia), senza svuotare.",
                WithTarget(new JObject
                {
                    ["text"] = P("string", "Testo da scrivere."),
                    ["clear"] = P("boolean", "Svuota prima il campo (default true)."),
                    ["mode"] = Enum("keyboard = digitazione reale (default); value = imposta il valore direttamente.", "keyboard", "value")
                }, optional: true),
                "text"),

            Tool("press_keys",
                "Preme tasti o combinazioni sulla finestra in primo piano. Combinazioni con '+', sequenze separate da spazi. " +
                "Esempi: 'ENTER', 'CTRL+S', 'TAB TAB ENTER', 'ALT+F4', 'F5', 'SHIFT+TAB', 'ESC'.",
                WithTarget(new JObject { ["keys"] = P("string", "Tasti da premere.") }, optional: true),
                "keys"),

            Tool("select_item",
                "Seleziona una voce in una ComboBox, ListBox, TabControl, TreeView o menu, cliccandola come un utente.",
                WithTarget(new JObject { ["item"] = P("string", "Testo della voce (prima uguale, poi 'contiene').") }),
                "item"),

            Tool("set_checked",
                "Imposta una CheckBox (o seleziona un RadioButton).",
                WithTarget(new JObject { ["checked"] = P("boolean", "Stato desiderato (default true).") })),

            Tool("read_grid",
                "Legge le righe di una griglia (DataGridView) o lista: una riga per elemento, celle separate da ' | '.",
                WithTarget(new JObject
                {
                    ["max_rows"] = P("integer", "Numero massimo di righe (default 50, max 500)."),
                    ["cell_refs"] = P("boolean", "Assegna un ref a ogni cella, per poterle cliccare o modificare.")
                })),

            Tool("screenshot",
                "Cattura lo schermo intero (o un solo elemento) e lo salva nella cartella del report. " +
                "Restituisce l'immagine, salvo in modalità riservata (in quel caso la salva soltanto).",
                WithTarget(new JObject { ["name"] = P("string", "Nome del file senza estensione (es. bug-03-salvataggio).") }, optional: true)),

            Tool("list_files",
                "Elenca i file nella cartella di export/salvataggio (dal più recente), con dimensione e data. " +
                "Usalo dopo un salvataggio o un export per verificare che il file sia stato creato.",
                new JObject { ["folder"] = P("string", "Cartella (opzionale, di default quella di export).") }),

            Tool("read_file",
                "Legge un file salvato o esportato dall'app, solo nella cartella di export. " +
                "CSV/TXT/XML/JSON: codifica, BOM, fine riga, separatore e prime righe. " +
                "XLSX: fogli (anche nascosti), celle unite, testi distinti dai numeri, formato numerico, date convertite, formule. " +
                "PDF: numero di pagine, orientamento e testo di ogni pagina. " +
                "Gli altri formati binari (.xls, .docx) vanno verificati riaprendoli nell'app.",
                new JObject
                {
                    ["path"] = P("string", "Percorso assoluto o relativo alla cartella di export."),
                    ["max_lines"] = P("integer", "Righe da mostrare (default 50, max 1000).")
                },
                "path"),

            Tool("wait",
                "Attende (per caricamenti o operazioni lente) e restituisce lo stato delle finestre.",
                new JObject { ["ms"] = P("integer", "Millisecondi (max 30000, default 1000).") })
        };

        private static JObject Tool(string name, string description, JObject properties, params string[] required)
        {
            var schema = new JObject { ["type"] = "object", ["properties"] = properties };
            if (required.Length > 0) schema["required"] = new JArray(required);
            return new JObject { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };
        }

        private static JObject P(string type, string description) =>
            new JObject { ["type"] = type, ["description"] = description };

        private static JObject Enum(string description, params string[] values) =>
            new JObject { ["type"] = "string", ["description"] = description, ["enum"] = new JArray(values) };

        private static JObject WithTarget(JObject extra, bool optional = false)
        {
            var o = new JObject
            {
                ["ref"] = P("string", (optional ? "Opzionale. " : "") + "Ref dell'elemento (es. e12) da get_tree, find o read_grid."),
                ["automation_id"] = P("string", "In alternativa al ref: automation id (il Name del controllo WinForms).")
            };
            foreach (var p in extra.Properties()) o[p.Name] = p.Value;
            return o;
        }
    }
}
