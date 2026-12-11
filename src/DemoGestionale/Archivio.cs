using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace DemoGestionale
{
    public sealed class Cliente
    {
        public string Codice { get; set; } = "";
        public string RagioneSociale { get; set; } = "";
        public string Cap { get; set; } = "";
        public string PartitaIva { get; set; } = "";
        public string Email { get; set; } = "";
    }

    public sealed class Fattura
    {
        public int Numero { get; set; }
        public DateTime Data { get; set; }
        public string CodiceCliente { get; set; } = "";
        public decimal Imponibile { get; set; }
        public int AliquotaIva { get; set; }

        // BUG VOLUTO (arrotondamento): l'IVA viene troncata ai centesimi invece che arrotondata.
        public decimal Iva => (int)(Imponibile * AliquotaIva) / 100m;
        public decimal Totale => Imponibile + Iva;
    }

    /// <summary>Archivio su file JSON. Percorso predefinito: %LOCALAPPDATA%\DemoGestionale\archivio.json.</summary>
    public sealed class Archivio
    {
        public List<Cliente> Clienti { get; set; } = new List<Cliente>();
        public List<Fattura> Fatture { get; set; } = new List<Fattura>();

        [JsonIgnore] public string Percorso { get; private set; }

        public static string PercorsoPredefinito =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DemoGestionale", "archivio.json");

        public static Archivio Carica(string percorso)
        {
            Archivio a = File.Exists(percorso)
                ? JsonConvert.DeserializeObject<Archivio>(File.ReadAllText(percorso, Encoding.UTF8)) ?? new Archivio()
                : new Archivio();
            a.Percorso = percorso;
            return a;
        }

        public void Salva()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Percorso));
            File.WriteAllText(Percorso, JsonConvert.SerializeObject(this, Formatting.Indented), Encoding.UTF8);
        }

        public Cliente TrovaCliente(string codice) => Clienti.FirstOrDefault(c => c.Codice == codice);

        public int ProssimoNumeroFattura() => Fatture.Count == 0 ? 1 : Fatture.Max(f => f.Numero) + 1;
    }
}
