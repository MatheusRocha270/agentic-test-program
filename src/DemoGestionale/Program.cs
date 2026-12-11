using System;
using System.Windows.Forms;

namespace DemoGestionale
{
    /// <summary>
    /// Demo Gestionale: un piccolo gestionale WinForms con bug inseriti apposta, per provare Collaudo
    /// senza toccare la propria applicazione.
    ///
    /// Argomenti:
    ///   --dati &lt;file.json&gt;        archivio (default %LOCALAPPDATA%\DemoGestionale\archivio.json)
    ///   --export-dir &lt;cartella&gt;   cartella proposta nelle finestre Salva (default C:\Collaudo\export)
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string dati = Archivio.PercorsoPredefinito;
            string export = @"C:\Collaudo\export";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--dati") dati = args[++i];
                else if (args[i] == "--export-dir") export = args[++i];
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(Archivio.Carica(dati), export));
        }
    }
}
