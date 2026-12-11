# Guida rapida: dalla VM vuota al primo report

Tempo: circa un'ora, quasi tutta per installare Windows nella VM.

## Cosa serve

- **Host**: un PC con Windows 10/11 Pro o Enterprise, Hyper-V attivo, 16 GB di RAM o più.
- **Immagine ISO di Windows 10/11** per la VM, con una licenza valida per l'uso che ne fai.
- **.NET SDK 8 o successivo** sul PC dove compili (può essere l'host).
- **Un modello AI**, uno a scelta:
  - un abbonamento Claude Pro/Max, con Claude Code;
  - una chiave API di Anthropic, OpenAI, Google Gemini o OpenRouter;
  - un modello locale su Ollama o LM Studio, su un PC con una buona GPU.

  Vedi [modelli.md](modelli.md).

## 1. Compila

```powershell
git clone https://github.com/MatheusRocha270/agentic-test-program.git
cd agentic-test-program
.\build.ps1
```

Ottieni `dist\Collaudo-<versione>\` e lo zip corrispondente. Da qui in poi lavori dentro `dist\Collaudo-<versione>\`. Se vuoi, spostalo dove preferisci, ad esempio in `C:\Collaudo-Host`.

## 2. Crea la VM

In PowerShell **come amministratore** sull'host:

```powershell
cd dist\Collaudo-0.1.0
.\installa\Nuova-VM.ps1 -Iso "D:\ISO\Win11_IT_x64.iso"
```

Si apre la console della VM: installa Windows e crea un **utente locale amministratore**, ad esempio `tester`, con password. È l'utente con cui l'agente lavorerà.

> Lo script imposta i checkpoint **Standard**, che salvano anche la memoria della VM. Così ogni test riparte con il desktop già aperto, senza dover rifare l'accesso.

## 3. Installa Collaudo

Sull'host, come amministratore:

```powershell
.\installa\Installa-Host.ps1 -VMName Collaudo -InstallaNellaVM
```

Ti chiede le credenziali dell'utente di test e poi:
- crea il collegamento **Collaudo** sul desktop dell'host;
- copia Collaudo nella VM, in `C:\Collaudo`;
- registra l'attività pianificata che avvia i test;
- disattiva blocco schermo e sospensione nella VM.

## 4. Prepara il modello AI nella VM

Accedi alla VM come `tester` e scegli una strada:

- **Claude Code (abbonamento Claude):**
  ```powershell
  irm https://claude.ai/install.ps1 | iex
  claude          # fai il login, poi esci con /exit
  ```
- **Chiave API** (OpenAI, Gemini, Anthropic, OpenRouter):
  ```powershell
  setx OPENAI_API_KEY "sk-..."
  ```
  Poi, sull'host, scrivi il nome del modello in `config\modelli\openai.json`.
- **Modello locale**: configura Ollama o LM Studio sul PC con la GPU (vedi [modelli.md](modelli.md)) e scrivi il suo indirizzo in `config\modelli\ollama-qwen.json`.

## 5. Prima prova a mano

Sempre nella VM, come `tester`:

```powershell
powershell -ExecutionPolicy Bypass -File C:\Collaudo\scripts\vm\avvia-sessione.ps1 `
  -Profilo demo -Missione 01-giro-completo -Persona frettoloso -Modello claude-code
```

Vedrai aprirsi **Demo Gestionale** e l'agente al lavoro. Dopo qualche minuto trovi il report in `C:\Collaudo\report\<data>-demo-frettoloso\report.md`.

Se qualcosa non va, guarda prima `log-agente.txt` ed `errore-sessione.txt` nella stessa cartella.

## 6. Crea il checkpoint

Chiudi tutte le app nella VM, **resta connesso** e sull'host esegui:

```powershell
.\installa\Crea-Checkpoint.ps1
```

## 7. Lancia i test dall'host

Apri **Collaudo** dal desktop dell'host:

1. **App**: `demo` per cominciare, poi la tua (vedi [configurazione.md](configurazione.md)).
2. **Missione**: cosa testare, ad esempio `01-giro-completo` o `03-salvataggio-ed-export`.
3. **Persona**: chi testa, cioè scrupoloso, consulente UX o frettoloso.
4. **Modello AI** e casella **Invia gli screenshot al modello**.
5. **Avvia test**.

Si apre una finestra con l'avanzamento. Alla fine il report si apre da solo. Tutti i report sono nella cartella `report\`, che apri anche con il pulsante **Cartella report**.

## Cosa trovi in un report

| File | Contenuto |
|---|---|
| `report.md` | Il report della persona: bug, verifica degli export, scorecard UX o copertura |
| `dati-inseriti.md` | Tutto ciò che l'agente ha inserito: serve a verificare gli export |
| `diario.md` | I passi principali della sessione |
| `file-esportati\` | Copia dei file prodotti dall'app |
| `screens\` | Screenshot dei problemi |
| `sessione.txt` | Scelte della sessione, inizio e fine |
| `integrita-db.txt` | Controlli SQL sul database, se il profilo ne ha uno |
| `log-agente.txt` | Log dell'agente, utile per capire cosa ha fatto |
| `conversazione.jsonl` | Conversazione completa con il modello e consumo di token (solo con Collaudo.Runner, non con Claude Code) |

## Problemi frequenti

| Sintomo | Causa probabile |
|---|---|
| La sessione non parte, nessun report | L'utente di test non è connesso al desktop della VM, oppure il checkpoint è stato creato a VM spenta. Ricrealo con la VM accesa e l'utente connesso |
| L'agente "non vede" le finestre | Schermo bloccato o sessione RDP minimizzata. Usa la console di Hyper-V in sessione di base |
| `HTTP 401` nel log | Chiave API mancante o sbagliata: controlla la variabile d'ambiente nella VM |
| Il modello locale si perde dopo pochi passi | Contesto troppo corto (`OLLAMA_CONTEXT_LENGTH`) o modello troppo piccolo |
| L'export PDF della demo fallisce | Attiva la stampante "Microsoft Print to PDF" nella VM |
