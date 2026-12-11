# Configurazione: app, missioni, persone, modelli

Ogni test è la combinazione di quattro scelte, ognuna un file nella cartella `config\`:

| Scelta | Cartella | Domanda | Esempio |
|---|---|---|---|
| **App** (profilo) | `config\profili\*.json` | *Cosa* si testa e come si prepara | `demo.json` |
| **Missione** | `config\missioni\*.md` | *Quale area* si testa | `03-salvataggio-ed-export.md` |
| **Persona** | `config\persone\*.md` | *Come* si testa | `scrupoloso.md` |
| **Modello** | `config\modelli\*.json` | *Con quale AI* | `ollama-qwen.json` |

Modifica i file **sull'host**: a ogni test la cartella `config\` viene copiata nella VM, quindi non serve ricreare il checkpoint. I file che iniziano con `_` sono modelli da copiare e non compaiono nella finestra di avvio.

## Profilo dell'app

Copia `config\profili\_modello-app.json` in un file con il nome della tua app:

```json
{
  "Nome": "Gestionale XY",
  "AppPath": "C:\\Programmi\\XY\\xy.exe",
  "AppArgs": "",
  "NomeProcesso": "xy",
  "ExportDir": "C:\\Collaudo\\export",
  "FileIniziali": "C:\\Collaudo\\config\\file-iniziali\\xy",
  "Preparazione": "C:\\Collaudo\\config\\preparazione\\xy.ps1",
  "Screenshot": "invia",
  "Modello": "claude-code",
  "Persona": "scrupoloso",
  "Note": "Login: tester / Test123!. Gli export sono in Strumenti > Esporta.",
  "Database": {
    "Server": "localhost\\SQLEXPRESS",
    "Nome": "XyTest",
    "Backup": "C:\\Collaudo\\config\\db\\xy-baseline.bak",
    "Seed": "",
    "Verifica": "C:\\Collaudo\\config\\db\\verifica-integrita.sql"
  }
}
```

| Campo | Significato |
|---|---|
| `AppPath`, `AppArgs` | Eseguibile nella VM e argomenti |
| `NomeProcesso` | Nome del processo, per chiuderlo a fine sessione |
| `ExportDir` | Cartella dove l'app salva ed esporta. **Viene svuotata a ogni sessione** ed è l'unica che l'agente può leggere |
| `FileIniziali` | File copiati in `ExportDir` all'inizio, ad esempio da importare |
| `Preparazione` | Script PowerShell eseguito prima dell'agente: azzerare cache, impostazioni, dati locali |
| `Screenshot`, `Modello`, `Persona` | Scelte predefinite, che si possono cambiare a ogni test |
| `Note` | Suggerimenti per l'agente: login, dove sono le funzioni, formati |
| `Database` | `null` se l'app non ne ha uno. Altrimenti il database viene ripristinato dal backup `Backup` a ogni sessione e controllato alla fine con lo script `Verifica` |

### Il database

Crea nella VM il database di test con i dati minimi (utenti, tabelle di base) e salvane il punto di partenza:

```sql
BACKUP DATABASE XyTest TO DISK = 'C:\Collaudo\config\db\xy-baseline.bak' WITH INIT, COPY_ONLY;
```

Il backup resta nella VM: la copia della configurazione dall'host non lo cancella, e il `.gitignore` lo esclude dal repository. Adatta `config\db\verifica-integrita.sql` alle tue tabelle: è lì che emergono le relazioni salvate male che a video sembrano a posto.

### Rendere l'app "leggibile" dall'agente

L'agente vede i controlli tramite UI Automation:
- in WinForms la proprietà `Name` del controllo diventa l'**AutomationId**: chiama i controlli `txtRagioneSociale`, `btnSalva`, non `textBox3`;
- imposta `AccessibleName` sui campi senza etichetta e sui pulsanti con sola icona. Questo migliora anche l'accessibilità per gli utenti con screen reader.

## Missioni

Una missione è un file Markdown con l'obiettivo e i passi. Descrive **cosa** testare, non **come**: la profondità la decide la persona. Esempi inclusi:

| Missione | Area |
|---|---|
| `00-prova-excel` | Collaudo del sistema con Excel |
| `01-giro-completo` | Tutte le funzioni almeno una volta |
| `02-anagrafiche-e-relazioni` | Anagrafiche, collegamenti, eliminazioni, duplicati |
| `03-salvataggio-ed-export` | Export CSV/Excel/PDF confrontati con i dati inseriti |

Per scriverne una nuova bastano pochi passi concreti, in linguaggio da utente: "emetti una fattura a un cliente esistente e stampala in PDF". Le missioni brevi e mirate funzionano meglio, soprattutto con i modelli locali.

## Persone

Una persona definisce il **comportamento** del tester e il **formato del report**. Inizia con un'intestazione:

```markdown
---
nome: Il frettoloso
descrizione: Una riga mostrata nella finestra di avvio.
max-turni: 80
costo: basso
---
```

- `max-turni` limita le azioni dell'agente e quindi il costo.
- Il resto del file è il "copione" del personaggio.

Le tre persone incluse:

- **Scrupoloso** (`scrupoloso.md`, 400 turni): casi limite su ogni campo, tripla verifica (subito, riaprendo la schermata, riavviando l'app), relazioni padre/figlio, export campo per campo. Il report ha una sezione di copertura e bug riprodotti due volte.
- **Consulente UX** (`consulente-ux.md`, 250 turni): misura 4-6 compiti tipici (azioni, errori, uso da tastiera) e dà un voto da 1 a 10 su 10 criteri:
  1. chiarezza;
  2. coerenza;
  3. feedback;
  4. prevenzione degli errori;
  5. efficienza;
  6. navigazione;
  7. leggibilità;
  8. accessibilità;
  9. gestione dei dati;
  10. apprendibilità.

  Ogni voto cita un esempio concreto. Chiude con raccomandazioni ordinate per impatto e sforzo, a partire dai "quick win".
- **Frettoloso** (`frettoloso.md`, 80 turni): un passaggio su tutte le funzioni con almeno 5 distrazioni tipiche (campo dimenticato, doppio clic su Salva, ESC per sbaglio, data nel formato sbagliato...). Il report è un semaforo verde, giallo o rosso, con una tabella di copertura. È ideale come smoke test dopo ogni build e con modelli economici.

Per crearne una nuova copia `config\persone\_modello-persona.md`. Qualche idea: "il nuovo assunto al primo giorno", "il commercialista che controlla solo gli export", "l'utente che lavora solo da tastiera".

## Combinazioni consigliate

| Quando | App | Missione | Persona | Modello |
|---|---|---|---|---|
| Dopo ogni build | la tua | `01-giro-completo` | frettoloso | economico o locale |
| Prima di un rilascio | la tua | `02`, `03` | scrupoloso | il migliore che hai |
| Revisione dell'interfaccia | la tua | `01-giro-completo` | consulente UX | con visione |
| Confronto tra modelli | `demo` | `03-salvataggio-ed-export` | scrupoloso | tutti, uno alla volta |
