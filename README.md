# Collaudo

**Un agente AI che collauda il tuo gestionale Windows come farebbe un cliente.**

Collaudo installa la tua applicazione in una macchina virtuale usa e getta e la fa usare a un agente AI *come un utente vero*: apre le finestre, compila i form, crea clienti e documenti e li collega tra loro, salva, stampa ed esporta. Poi **verifica che i file Excel, CSV e PDF prodotti contengano esattamente i dati inseriti** e scrive un report con bug, prove e suggerimenti.

> 🇬🇧 *Collaudo ("acceptance test" in Italian) lets an AI agent test Windows desktop business apps (WinForms, .NET Framework) like a real customer: it drives the UI through UI Automation inside a disposable Hyper-V VM, cross-checks exported Excel/CSV/PDF files against the data it entered, and writes a bug report. It works with Claude, OpenAI, Gemini, OpenRouter or local models (Ollama, LM Studio). Documentation is in Italian.*

## Perché

I test automatici tradizionali verificano ciò che lo sviluppatore ha previsto. Un cliente, invece, scrive la data nel formato sbagliato, mette un apostrofo nella ragione sociale, esporta in Excel e scopre che il CAP `00184` è diventato `184`. Collaudo porta quel cliente nel tuo ciclo di sviluppo, prima del rilascio.

## Cosa sa fare

- **Usa l'app dall'interfaccia**: clic, digitazione, menu, combo, griglie, finestre di dialogo, tramite UI Automation (FlaUI).
- **Verifica gli export**:
  - **CSV**: codifica, BOM, separatori;
  - **Excel**: testi e numeri, date, formule, fogli nascosti;
  - **PDF**: testo e numero di pagine; con i modelli che vedono le immagini, anche l'aspetto.
- **Lo confronta con un registro** dei dati inseriti e ricalcola totali e IVA.
- **Tre persone di test**, che si combinano con qualunque missione:

  | Persona | Per cosa | Costo |
  |---|---|---|
  | 🔍 **Lo scrupoloso** | Cerca l'errore ovunque: casi limite, persistenza, ogni export campo per campo | alto |
  | 🎨 **Il consulente UX** | Misura i compiti tipici, dà un voto 1-10 su 10 criteri di usabilità e propone miglioramenti in ordine di priorità | medio |
  | ⚡ **Il frettoloso** | Smoke test economico: tocca tutte le funzioni, commette le distrazioni tipiche, riferisce cosa è rotto | basso |

- **Qualunque modello AI**: Claude (anche con l'abbonamento, tramite Claude Code), OpenAI, Gemini, OpenRouter, oppure **modelli locali** come Qwen su Ollama o LM Studio, senza che nessun dato esca dalla tua rete.
- **Modalità riservata**: gli screenshot restano nella VM e il modello lavora solo sul testo.
- **Sandbox vera**: VM Hyper-V ripristinata a ogni test; database SQL Server e cartelle riportati allo stato iniziale.
- **Pronto da provare**: include *Demo Gestionale*, una piccola app WinForms con bug realistici inseriti apposta.

## Come funziona

```
 HOST (il tuo PC con Hyper-V)                    VM usa e getta (checkpoint "pulito")
 ┌───────────────────────────┐                   ┌─────────────────────────────────────────────┐
 │ Finestra "Collaudo"       │  ripristina VM    │ avvia-sessione.ps1                           │
 │  app · missione · persona │ ────────────────▶ │  ├ ripristina export, database, dati app     │
 │  modello · screenshot     │  copia config     │  ├ agente: Claude Code  oppure  Collaudo.Runner ──▶ modello AI
 │                           │  avvia sessione   │  │           └▶ Collaudo.Mcp (UI Automation + lettura file) ──▶ la tua app
 │ report\<data>\report.md   │ ◀──────────────── │  └ verifica DB, copia file esportati         │
 └───────────────────────────┘                   └─────────────────────────────────────────────┘
```

## Avvio rapido

Requisiti: Windows 10/11 Pro o Enterprise con Hyper-V, un'immagine ISO di Windows e un modello AI (chiave API o modello locale).

```powershell
# 1. Compila e crea il pacchetto (serve .NET SDK 8+)
.\build.ps1

# 2. Sull'host, come amministratore: crea la VM e installa Windows
.\dist\Collaudo-0.1.0\installa\Nuova-VM.ps1 -Iso "D:\ISO\Win11.iso"

# 3. Quando Windows è pronto: configura l'host e installa Collaudo nella VM
.\dist\Collaudo-0.1.0\installa\Installa-Host.ps1 -InstallaNellaVM

# 4. Nella VM: prova a mano con l'app demo, poi dall'host crea il checkpoint
.\dist\Collaudo-0.1.0\installa\Crea-Checkpoint.ps1

# 5. Apri "Collaudo" dal desktop, scegli app/missione/persona/modello e premi "Avvia test"
```

La guida passo passo è in **[docs/guida-rapida.md](docs/guida-rapida.md)**.

## Documentazione

| | |
|---|---|
| [Guida rapida](docs/guida-rapida.md) | Dalla VM vuota al primo report |
| [Configurazione](docs/configurazione.md) | Profili delle app, missioni, persone e come crearne di nuove |
| [Modelli AI](docs/modelli.md) | Claude, OpenAI, Gemini, OpenRouter, Ollama, LM Studio: configurazione, costi, privacy |
| [Architettura](docs/architettura.md) | Componenti, strumenti MCP, flusso di una sessione |
| [Privacy e sicurezza](SECURITY.md) | Cosa esce dalla VM, chiavi API, segnalazioni di vulnerabilità |

## Struttura del repository

```
src/Collaudo.Mcp       server MCP: UI Automation (FlaUI) + lettura di CSV/XLSX/PDF
src/Collaudo.Runner    agente per qualunque API OpenAI-compatibile
src/DemoGestionale     app WinForms di prova, con bug inseriti apposta
tests/Collaudo.Tests   test NUnit
config/                profili delle app, missioni, persone, modelli
agente/                istruzioni generali per l'agente
scripts/               sessione (VM), avvio e finestra (host)
installa/              installazione host e VM, creazione VM e checkpoint
docs/                  documentazione
```

## Limiti

- Funziona con app desktop Windows che espongono **UI Automation**: WinForms e WPF sì; controlli disegnati a mano o di terze parti dipendono da quanto sono accessibili.
- L'agente è bravo a trovare problemi, ma **non sostituisce** i test automatici scritti né la revisione umana: usa i suoi report come punto di partenza.
- I modelli locali piccoli faticano nelle sessioni lunghe: usa missioni brevi o modelli più grandi.

## Contribuire

Le segnalazioni e le pull request sono benvenute: leggi [CONTRIBUTING.md](CONTRIBUTING.md). Il lavoro si fa sul branch `develop`; `main` contiene solo le versioni rilasciate.

## Licenza

[MIT](LICENSE)
