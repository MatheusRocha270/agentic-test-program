# Architettura

## Componenti

| Componente | Dove gira | Ruolo |
|---|---|---|
| `scripts/host/avvia-test-gui.ps1` | Host | Finestra di avvio: app, missione, persona, modello, screenshot |
| `scripts/host/esegui-test.ps1` | Host | Ripristina la VM, copia config/script, avvia la sessione, recupera il report |
| `scripts/vm/avvia-sessione.ps1` | VM, desktop dell'utente di test | Prepara app, export e database; compone istruzioni e prompt; avvia l'agente; esegue le verifiche finali |
| **Claude Code** | VM | Agente per i modelli Claude (abbonamento o API) |
| `Collaudo.Runner.exe` | VM | Agente per qualunque API OpenAI-compatibile |
| `Collaudo.Mcp.exe` | VM | Server MCP (stdio): usa l'app con UI Automation e legge i file esportati |
| La tua app | VM | L'applicazione sotto test |

## Flusso di una sessione

```
GUI host ──▶ esegui-test.ps1
               1. Restore-VMCheckpoint "pulito" (VM con desktop già aperto)
               2. Copy-Item -ToSession: config\, agente\, scripts\
               3. scrive sessione-corrente.json, Start-ScheduledTask "Collaudo"
                                   │
                                   ▼  (nella VM, sessione interattiva dell'utente di test)
               avvia-sessione.ps1
               4. svuota ExportDir (+ FileIniziali), RESTORE del database, script di Preparazione
               5. istruzioni = agente\ISTRUZIONI-AGENTE.md + persona;  prompt = missione + contesto
               6. agente ◀──▶ modello AI
                    └─ strumenti MCP (Collaudo.Mcp) ◀──▶ app sotto test, file esportati
               7. verifica-integrita.sql, copia degli export, FATTO.txt
                                   │
               8. esegui-test.ps1 copia report\<sessione>\ sull'host e apre report.md
```

**Perché un'attività pianificata?** UI Automation funziona solo in una sessione con desktop. Un comando lanciato via PowerShell remoto non vede le finestre. L'attività "Collaudo" è registrata come *Interactive* e gira nel desktop dell'utente connesso.

**Perché checkpoint Standard?** Salvano anche la memoria: il ripristino riporta la VM accesa, con l'utente già connesso e lo schermo sbloccato, in pochi secondi.

## Strumenti dell'agente (Collaudo.Mcp)

| Strumento | Cosa fa |
|---|---|
| `launch_app`, `close_app` | Avvia e chiude l'app (`close_app` con `force` la termina) |
| `get_tree` | Albero dei controlli di tutte le finestre dell'app, con ref `[eN]`; griglie e liste mostrano solo le prime righe |
| `find` | Cerca controlli per nome o AutomationId |
| `click` | Clic del mouse (sinistro, destro, doppio), con fallback su Invoke |
| `type_text` | Digitazione reale tasto per tasto, oppure impostazione diretta del valore |
| `press_keys` | Tasti e combinazioni (`CTRL+S`, `TAB TAB ENTER`) |
| `select_item` | Voci di combo, liste, schede, alberi, menu (con clic, come un utente) |
| `set_checked` | Caselle di controllo e radio button |
| `read_grid` | Righe e celle di una DataGridView o lista |
| `screenshot` | Schermo o singolo elemento; in modalità riservata solo su disco |
| `list_files`, `read_file` | File salvati o esportati: CSV/TXT (codifica, BOM, separatori), XLSX (tipi, date, formule), PDF (testo per pagina) |
| `wait` | Attesa e stato delle finestre |

Dopo ogni azione lo strumento restituisce lo **stato**: le finestre aperte, oppure l'avviso che l'app si è chiusa (crash). Così l'agente si accorge di MessageBox, dialoghi di errore e crash.

La lettura dei file è limitata alle cartelle passate con `--files`, cioè la cartella di export e quella della sessione.

## Collaudo.Runner

È un ciclo agente minimale per le API `/chat/completions` con *tool calling*:

1. converte gli strumenti MCP in funzioni OpenAI e aggiunge `write_file`, per report e registri;
2. a ogni turno chiama il modello, esegue le chiamate agli strumenti e restituisce i risultati;
3. le immagini restituite dagli strumenti vanno in un messaggio utente separato, solo se il modello ha la visione;
4. **gestione del contesto**:
   - tiene al massimo 2 messaggi con immagini;
   - oltre `ContestoCaratteri` accorcia i risultati vecchi;
   - se serve, elimina i passi più vecchi a gruppi interi, così chiamate e risultati restano accoppiati.

   La memoria di lungo periodo dell'agente sono i file `dati-inseriti.md` e `diario.md`;
5. si ferma quando il modello non chiama più strumenti e `report.md` esiste. Se il modello si ferma prima, lo sollecita fino a 3 volte;
6. si adatta ai fornitori:
   - genera gli id mancanti delle chiamate;
   - toglie `temperature` se il modello la rifiuta;
   - passa a `max_completion_tokens` se serve;
   - ritenta sugli errori 429 e 5xx.

Il registro completo è in `conversazione.jsonl`.

## Sicurezza della sandbox

- La VM è ripristinata a ogni test: l'agente può creare, modificare e cancellare senza conseguenze.
- Con Claude Code: niente `Bash`, `WebFetch` e `WebSearch`. Senza immagini è disattivato anche `Read`.
- Con il runner: l'agente ha solo gli strumenti MCP e `write_file`, limitato alla cartella della sessione.
- La documentazione e l'elenco dei bug della demo **non** vengono copiati nella VM, così l'agente non può "copiare le risposte".
