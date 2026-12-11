using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Collaudo.Runner
{
    /// <summary>
    /// Agente di test indipendente dal modello: usa qualunque endpoint OpenAI-compatibile
    /// (Ollama, LM Studio, vLLM, llama.cpp, OpenRouter, OpenAI...) e gli strumenti di un server MCP su stdio.
    ///
    /// Uso:
    ///   Collaudo.Runner.exe --base-url http://host:11434/v1 --model qwen3:32b --prompt-file prompt.md
    ///                   --system ISTRUZIONI.md --workdir C:\Collaudo\report\x
    ///                   -- C:\Collaudo\bin\mcp\Collaudo.Mcp.exe --app ... --out ...
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            Options o;
            try { o = Options.Parse(args); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Argomenti non validi: " + ex.Message);
                return 64;
            }

            Directory.CreateDirectory(o.WorkDir);
            // Un report rimasto da una sessione precedente farebbe chiudere subito la missione: lo metto da parte.
            if (File.Exists(o.ReportPath))
                File.Move(o.ReportPath, o.ReportPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".old");
            var system = string.Join("\n\n", o.SystemFiles.Where(File.Exists).Select(f => File.ReadAllText(f, Encoding.UTF8)));
            var task = File.ReadAllText(o.PromptFile, Encoding.UTF8);

            Console.WriteLine($"Modello: {o.Model} su {o.BaseUrl} - immagini: {(o.Vision ? "sì" : "no")} - max {o.MaxTurns} turni");

            using (var transcript = new Transcript(Path.Combine(o.WorkDir, "conversazione.jsonl")))
            using (var mcp = new McpClient(o.McpCommand, o.McpArgs, Path.Combine(o.WorkDir, "mcp-stderr.log")))
            {
                mcp.Initialize();
                var agent = new Agent(o, new LlmClient(o), mcp, transcript);
                return agent.Run(system, task);
            }
        }
    }

    internal sealed class Options
    {
        public string BaseUrl;
        public string Model;
        public string ApiKeyEnv;
        public bool Vision;
        public double? Temperature; // null = non inviata (alcuni modelli accettano solo il valore predefinito)
        public int MaxTokens;
        public int MaxTurns = 300;
        public int MaxChars = 120000;
        public int KeepRecent = 16;
        public int MaxImagesInContext = 2;
        public int TimeoutMinutes = 10;
        public string PromptFile;
        public readonly List<string> SystemFiles = new List<string>();
        public string WorkDir;
        public string ReportPath;
        public string McpCommand;
        public readonly List<string> McpArgs = new List<string>();

        public static Options Parse(string[] args)
        {
            var o = new Options();
            int i = 0;
            for (; i < args.Length; i++)
            {
                if (args[i] == "--") { i++; break; }
                string v = i + 1 < args.Length ? args[i + 1] : throw new ArgumentException("Manca il valore di " + args[i]);
                switch (args[i])
                {
                    case "--base-url": o.BaseUrl = v; break;
                    case "--model": o.Model = v; break;
                    case "--api-key-env": o.ApiKeyEnv = v; break;
                    case "--vision": o.Vision = v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1"; break;
                    case "--temperature": o.Temperature = double.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture); break;
                    case "--max-tokens": o.MaxTokens = int.Parse(v); break;
                    case "--max-turns": o.MaxTurns = int.Parse(v); break;
                    case "--max-chars": o.MaxChars = int.Parse(v); break;
                    case "--keep-recent": o.KeepRecent = int.Parse(v); break;
                    case "--timeout-minutes": o.TimeoutMinutes = int.Parse(v); break;
                    case "--prompt-file": o.PromptFile = v; break;
                    case "--system": o.SystemFiles.Add(v); break;
                    case "--workdir": o.WorkDir = v; break;
                    case "--report": o.ReportPath = v; break;
                    default: throw new ArgumentException("Opzione sconosciuta: " + args[i]);
                }
                i++;
            }
            if (i < args.Length) { o.McpCommand = args[i]; o.McpArgs.AddRange(args.Skip(i + 1)); }

            if (string.IsNullOrEmpty(o.BaseUrl)) throw new ArgumentException("--base-url obbligatorio");
            if (string.IsNullOrEmpty(o.Model)) throw new ArgumentException("--model obbligatorio");
            if (string.IsNullOrEmpty(o.PromptFile)) throw new ArgumentException("--prompt-file obbligatorio");
            if (string.IsNullOrEmpty(o.McpCommand)) throw new ArgumentException("dopo -- serve il comando del server MCP");
            if (string.IsNullOrEmpty(o.WorkDir)) o.WorkDir = Environment.CurrentDirectory;
            if (string.IsNullOrEmpty(o.ReportPath)) o.ReportPath = Path.Combine(o.WorkDir, "report.md");
            return o;
        }
    }
}
