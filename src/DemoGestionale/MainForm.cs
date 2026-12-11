using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DemoGestionale
{
    /// <summary>
    /// Finestra principale, costruita in codice (niente designer) per tenerla leggibile.
    /// I controlli hanno nomi parlanti: in WinForms il Name diventa l'AutomationId visto dall'agente.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

        private readonly Archivio _archivio;
        private readonly string _cartellaExport;
        private Cliente _clienteCorrente;
        private Fattura _fatturaCorrente;

        // Clienti
        private readonly DataGridView dgvClienti = Griglia("dgvClienti", "Elenco clienti");
        private readonly TextBox txtCodice = Campo("txtCodice", "Codice cliente");
        private readonly TextBox txtRagioneSociale = Campo("txtRagioneSociale", "Ragione sociale");
        private readonly TextBox txtCap = Campo("txtCap", "CAP");
        private readonly TextBox txtPartitaIva = Campo("txtPartitaIva", "Partita IVA");
        private readonly TextBox txtEmail = Campo("txtEmail", null); // nome accessibile mancante: problema di accessibilità voluto
        private readonly Button btnNuovoCliente = Pulsante("btnNuovoCliente", "Nuovo");
        private readonly Button btnSalvaCliente = Pulsante("btnSalvaCliente", "Salva");
        private readonly Button btnEliminaCliente = Pulsante("btnEliminaCliente", "Elimina");

        // Fatture
        private readonly DataGridView dgvFatture = Griglia("dgvFatture", "Elenco fatture");
        private readonly ComboBox cboCliente = new ComboBox { Name = "cboCliente", AccessibleName = "Cliente", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private readonly TextBox txtData = Campo("txtData", "Data fattura");
        private readonly TextBox txtImponibile = Campo("txtImponibile", "Imponibile");
        private readonly ComboBox cboAliquota = new ComboBox { Name = "cboAliquota", AccessibleName = "Aliquota IVA", DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
        private readonly Label lblTotaleFattura = new Label { Name = "lblTotaleFattura", AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        private readonly Button btnNuovaFattura = Pulsante("btnNuovaFattura", "Nuova");
        private readonly Button btnSalvaFattura = Pulsante("btnSalvaFattura", "Salva");
        private readonly Button btnEliminaFattura = Pulsante("btnEliminaFattura", "Elimina");

        private readonly ToolStripStatusLabel lblStato = new ToolStripStatusLabel { Name = "lblStato" };

        public MainForm(Archivio archivio, string cartellaExport)
        {
            _archivio = archivio;
            _cartellaExport = cartellaExport;

            Text = "Demo Gestionale";
            Name = "frmPrincipale";
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterScreen;

            Controls.Add(CreaSchede());
            Controls.Add(CreaMenu());
            var stato = new StatusStrip { Name = "barraStato" };
            stato.Items.Add(lblStato);
            Controls.Add(stato);

            CollegaEventi();
            AggiornaClienti();
            AggiornaFatture();
            NuovoCliente();
            NuovaFattura();
        }

        // ------------------------------------------------------------------ costruzione interfaccia

        private MenuStrip CreaMenu()
        {
            var menu = new MenuStrip { Name = "menuPrincipale" };
            var file = new ToolStripMenuItem("&File") { Name = "mnuFile" };
            file.DropDownItems.Add(new ToolStripMenuItem("Esporta clienti (CSV)...", null, (s, e) => Esporta("clienti.csv", "File CSV|*.csv", Esportazioni.ClientiCsv, false)) { Name = "mnuEsportaClientiCsv" });
            file.DropDownItems.Add(new ToolStripMenuItem("Esporta fatture (Excel)...", null, (s, e) => Esporta("fatture.xlsx", "Cartella di Excel|*.xlsx", Esportazioni.FattureXlsx, true)) { Name = "mnuEsportaFattureExcel" });
            file.DropDownItems.Add(new ToolStripMenuItem("Stampa fatture in PDF...", null, (s, e) => Esporta("fatture.pdf", "PDF|*.pdf", Esportazioni.FatturePdf, true)) { Name = "mnuStampaFatturePdf" });
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(new ToolStripMenuItem("Esci", null, (s, e) => Close()) { Name = "mnuEsci" });

            var aiuto = new ToolStripMenuItem("&?") { Name = "mnuAiuto" };
            aiuto.DropDownItems.Add(new ToolStripMenuItem("Informazioni", null, (s, e) =>
                MessageBox.Show(this, "Demo Gestionale 0.1\nApplicazione di prova per Collaudo.", "Informazioni", MessageBoxButtons.OK, MessageBoxIcon.Information))
            { Name = "mnuInformazioni" });

            menu.Items.Add(file);
            menu.Items.Add(aiuto);
            MainMenuStrip = menu;
            return menu;
        }

        private TabControl CreaSchede()
        {
            var schede = new TabControl { Name = "tabSchede", Dock = DockStyle.Fill };

            // --- Clienti
            var tabClienti = new TabPage("Clienti") { Name = "tabClienti" };
            dgvClienti.Columns.Add("Codice", "Codice");
            dgvClienti.Columns.Add("RagioneSociale", "Ragione sociale");
            dgvClienti.Columns.Add("Cap", "CAP");
            dgvClienti.Columns.Add("PartitaIva", "Partita IVA");
            dgvClienti.Columns.Add("Email", "Email");
            dgvClienti.SetBounds(10, 10, 860, 300);
            tabClienti.Controls.Add(dgvClienti);

            int y = 325;
            AggiungiRiga(tabClienti, "Codice", txtCodice, ref y);
            AggiungiRiga(tabClienti, "Ragione sociale", txtRagioneSociale, ref y);
            AggiungiRiga(tabClienti, "CAP", txtCap, ref y);
            AggiungiRiga(tabClienti, "Partita IVA", txtPartitaIva, ref y);
            AggiungiRiga(tabClienti, "Email", txtEmail, ref y);
            txtRagioneSociale.Width = 360;
            txtEmail.Width = 260;

            // Ordine del TAB volutamente incoerente (problema di usabilità da trovare).
            txtCodice.TabIndex = 0; txtRagioneSociale.TabIndex = 1; txtEmail.TabIndex = 2; txtCap.TabIndex = 3; txtPartitaIva.TabIndex = 4;

            btnNuovoCliente.Location = new Point(560, 325);
            btnSalvaCliente.Location = new Point(660, 325);
            btnEliminaCliente.Location = new Point(760, 325);
            tabClienti.Controls.AddRange(new Control[] { btnNuovoCliente, btnSalvaCliente, btnEliminaCliente });

            // --- Fatture
            var tabFatture = new TabPage("Fatture") { Name = "tabFatture" };
            foreach (var (nome, titolo) in new[] { ("Numero", "N."), ("Data", "Data"), ("Cliente", "Cliente"), ("Imponibile", "Imponibile"), ("Aliquota", "IVA %"), ("Iva", "IVA"), ("Totale", "Totale") })
                dgvFatture.Columns.Add(nome, titolo);
            dgvFatture.SetBounds(10, 10, 860, 300);
            tabFatture.Controls.Add(dgvFatture);

            y = 325;
            AggiungiRiga(tabFatture, "Cliente", cboCliente, ref y);
            AggiungiRiga(tabFatture, "Data (gg/mm/aaaa)", txtData, ref y);
            AggiungiRiga(tabFatture, "Imponibile €", txtImponibile, ref y);
            AggiungiRiga(tabFatture, "Aliquota IVA %", cboAliquota, ref y);
            AggiungiRiga(tabFatture, "Totale", lblTotaleFattura, ref y);
            cboAliquota.Items.AddRange(new object[] { "22", "10", "4", "0" });

            btnNuovaFattura.Location = new Point(560, 325);
            btnSalvaFattura.Location = new Point(660, 325);
            btnEliminaFattura.Location = new Point(760, 325);
            tabFatture.Controls.AddRange(new Control[] { btnNuovaFattura, btnSalvaFattura, btnEliminaFattura });

            schede.TabPages.Add(tabClienti);
            schede.TabPages.Add(tabFatture);
            return schede;
        }

        private static void AggiungiRiga(Control contenitore, string etichetta, Control campo, ref int y)
        {
            contenitore.Controls.Add(new Label { Text = etichetta, Location = new Point(10, y + 3), AutoSize = true });
            campo.Location = new Point(150, y);
            contenitore.Controls.Add(campo);
            y += 32;
        }

        private static DataGridView Griglia(string nome, string accessibile) => new DataGridView
        {
            Name = nome, AccessibleName = accessibile, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        private static TextBox Campo(string nome, string accessibile) => new TextBox { Name = nome, AccessibleName = accessibile, Width = 160 };
        private static Button Pulsante(string nome, string testo) => new Button { Name = nome, Text = testo, Width = 90, Height = 28 };

        // ------------------------------------------------------------------ eventi

        private void CollegaEventi()
        {
            dgvClienti.SelectionChanged += (s, e) =>
            {
                if (dgvClienti.CurrentRow?.Tag is Cliente c) MostraCliente(c);
            };
            btnNuovoCliente.Click += (s, e) => NuovoCliente();
            btnSalvaCliente.Click += (s, e) => SalvaCliente();
            btnEliminaCliente.Click += (s, e) => EliminaCliente();

            dgvFatture.SelectionChanged += (s, e) =>
            {
                if (dgvFatture.CurrentRow?.Tag is Fattura f) MostraFattura(f);
            };
            btnNuovaFattura.Click += (s, e) => NuovaFattura();
            btnSalvaFattura.Click += (s, e) => SalvaFattura();
            btnEliminaFattura.Click += (s, e) => EliminaFattura();
            txtImponibile.TextChanged += (s, e) => AggiornaTotaleFattura();
            cboAliquota.SelectedIndexChanged += (s, e) => AggiornaTotaleFattura();
        }

        // ------------------------------------------------------------------ clienti

        private void NuovoCliente()
        {
            _clienteCorrente = null;
            txtCodice.Text = txtRagioneSociale.Text = txtCap.Text = txtPartitaIva.Text = txtEmail.Text = "";
            txtCodice.Focus();
        }

        private void MostraCliente(Cliente c)
        {
            _clienteCorrente = c;
            txtCodice.Text = c.Codice;
            txtRagioneSociale.Text = c.RagioneSociale;
            txtCap.Text = c.Cap;
            txtPartitaIva.Text = c.PartitaIva;
            txtEmail.Text = c.Email;
        }

        private void SalvaCliente()
        {
            // BUG VOLUTI: nessun controllo su ragione sociale vuota, CAP non numerico o codice duplicato.
            var c = _clienteCorrente ?? new Cliente();
            c.Codice = txtCodice.Text.Trim();
            c.RagioneSociale = txtRagioneSociale.Text; // BUG VOLUTO: gli spazi iniziali/finali restano
            c.Cap = txtCap.Text.Trim();
            c.PartitaIva = txtPartitaIva.Text.Trim();
            c.Email = txtEmail.Text.Trim();
            if (_clienteCorrente == null) _archivio.Clienti.Add(c);

            _archivio.Salva();
            AggiornaClienti();
            AggiornaFatture();
            // Nessun messaggio di conferma: l'utente non sa se ha salvato (problema di usabilità).
        }

        private void EliminaCliente()
        {
            if (_clienteCorrente == null) return;
            // BUG VOLUTO: nessuna conferma e nessun controllo sulle fatture collegate (restano orfane).
            _archivio.Clienti.Remove(_clienteCorrente);
            _archivio.Salva();
            AggiornaClienti();
            AggiornaFatture();
            NuovoCliente();
        }

        private void AggiornaClienti()
        {
            dgvClienti.Rows.Clear();
            foreach (var c in _archivio.Clienti)
            {
                int i = dgvClienti.Rows.Add(c.Codice, c.RagioneSociale, c.Cap, c.PartitaIva, c.Email);
                dgvClienti.Rows[i].Tag = c;
            }
            var selezionato = cboCliente.SelectedItem as ElementoCliente;
            cboCliente.Items.Clear();
            foreach (var c in _archivio.Clienti.OrderBy(x => x.RagioneSociale))
                cboCliente.Items.Add(new ElementoCliente(c));
            if (selezionato != null)
                cboCliente.SelectedItem = cboCliente.Items.Cast<ElementoCliente>().FirstOrDefault(x => x.Cliente == selezionato.Cliente);
        }

        private sealed class ElementoCliente
        {
            public readonly Cliente Cliente;
            public ElementoCliente(Cliente c) { Cliente = c; }
            public override string ToString() => $"{Cliente.RagioneSociale} ({Cliente.Codice})";
        }

        // ------------------------------------------------------------------ fatture

        private void NuovaFattura()
        {
            _fatturaCorrente = null;
            cboCliente.SelectedIndex = -1;
            txtData.Text = DateTime.Today.ToString("dd/MM/yyyy");
            txtImponibile.Text = "";
            cboAliquota.SelectedItem = "22";
            AggiornaTotaleFattura();
        }

        private void MostraFattura(Fattura f)
        {
            _fatturaCorrente = f;
            cboCliente.SelectedItem = cboCliente.Items.Cast<ElementoCliente>().FirstOrDefault(x => x.Cliente.Codice == f.CodiceCliente);
            txtData.Text = f.Data.ToString("dd/MM/yyyy");
            txtImponibile.Text = f.Imponibile.ToString("N2", It);
            cboAliquota.SelectedItem = f.AliquotaIva.ToString(CultureInfo.InvariantCulture);
            AggiornaTotaleFattura();
        }

        private void SalvaFattura()
        {
            if (!(cboCliente.SelectedItem is ElementoCliente cliente))
            {
                MessageBox.Show(this, "Seleziona un cliente.", "Fattura", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!decimal.TryParse(txtImponibile.Text, NumberStyles.Number, It, out var imponibile))
            {
                // Messaggio tecnico e poco utile (problema di usabilità voluto).
                MessageBox.Show(this, "FormatException: input string was not in a correct format.", "Errore", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DateTime data;
            try { data = LeggiData(txtData.Text); }
            catch (FormatException)
            {
                MessageBox.Show(this, "Data non valida.", "Fattura", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var f = _fatturaCorrente ?? new Fattura { Numero = _archivio.ProssimoNumeroFattura() };
            f.CodiceCliente = cliente.Cliente.Codice;
            f.Data = data;
            f.Imponibile = imponibile; // BUG VOLUTO: accetta importi negativi
            f.AliquotaIva = int.Parse((string)cboAliquota.SelectedItem ?? "22", CultureInfo.InvariantCulture);
            if (_fatturaCorrente == null) _archivio.Fatture.Add(f);

            _archivio.Salva();
            AggiornaFatture();
            NuovaFattura();
        }

        /// <summary>
        /// BUG VOLUTO: prova prima il formato americano (mese/giorno). Le date con giorno &lt;= 12
        /// vengono salvate con giorno e mese invertiti; le altre ricadono sul formato italiano.
        /// </summary>
        private static DateTime LeggiData(string testo)
        {
            if (DateTime.TryParseExact(testo.Trim(), new[] { "M/d/yyyy", "MM/dd/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d;
            return DateTime.ParseExact(testo.Trim(), new[] { "d/M/yyyy", "dd/MM/yyyy" }, It, DateTimeStyles.None);
        }

        private void EliminaFattura()
        {
            if (_fatturaCorrente == null) return;
            if (MessageBox.Show(this, $"Eliminare la fattura n. {_fatturaCorrente.Numero}?", "Conferma",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _archivio.Fatture.Remove(_fatturaCorrente);
            _archivio.Salva();
            AggiornaFatture();
            NuovaFattura();
        }

        private void AggiornaFatture()
        {
            dgvFatture.Rows.Clear();
            foreach (var f in _archivio.Fatture.OrderBy(x => x.Numero))
            {
                var c = _archivio.TrovaCliente(f.CodiceCliente);
                int i = dgvFatture.Rows.Add(f.Numero, f.Data.ToString("dd/MM/yyyy"), c?.RagioneSociale ?? "",
                    f.Imponibile.ToString("N2", It), f.AliquotaIva, f.Iva.ToString("N2", It), f.Totale.ToString("N2", It));
                dgvFatture.Rows[i].Tag = f;
            }
            lblStato.Text = $"Clienti: {_archivio.Clienti.Count} - Fatture: {_archivio.Fatture.Count} - " +
                            $"Fatturato totale: {_archivio.Fatture.Sum(f => f.Totale).ToString("N2", It)} €";
        }

        private void AggiornaTotaleFattura()
        {
            if (decimal.TryParse(txtImponibile.Text, NumberStyles.Number, It, out var imp) && cboAliquota.SelectedItem != null)
            {
                var prova = new Fattura { Imponibile = imp, AliquotaIva = int.Parse((string)cboAliquota.SelectedItem, CultureInfo.InvariantCulture) };
                lblTotaleFattura.Text = prova.Totale.ToString("N2", It) + " €";
            }
            else lblTotaleFattura.Text = "-";
        }

        // ------------------------------------------------------------------ export

        private void Esporta(string nomeFile, string filtro, Action<Archivio, string> scrivi, bool chiediSovrascrittura)
        {
            using (var dlg = new SaveFileDialog
            {
                FileName = nomeFile,
                Filter = filtro,
                InitialDirectory = Directory.Exists(_cartellaExport) ? _cartellaExport : "",
                OverwritePrompt = chiediSovrascrittura // BUG VOLUTO: il CSV sovrascrive senza chiedere
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Cursor = Cursors.WaitCursor;
                    scrivi(_archivio, dlg.FileName);
                    MessageBox.Show(this, "Esportazione completata.", "Esporta", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Errore durante l'esportazione: " + ex.Message, "Esporta", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { Cursor = Cursors.Default; }
            }
        }
    }
}
