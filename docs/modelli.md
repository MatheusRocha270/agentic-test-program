# Modelli AI

Collaudo funziona con due motori:

- **Claude Code**, per i modelli Claude. Funziona anche con l'abbonamento Claude Pro o Max, senza chiave API.
- **Collaudo.Runner**, per qualunque modello con API **compatibile OpenAI** (`/chat/completions` con *tool calling*): OpenAI, Google Gemini, Anthropic, OpenRouter, Mistral e, in locale, Ollama, LM Studio, vLLM, llama.cpp.

Gli strumenti dell'agente (usare l'app, leggere gli export) sono gli stessi per tutti, quindi i report sono confrontabili.

## I file in `config\modelli\`

```json
{
  "Nome": "Qwen in locale con Ollama (solo testo)",
  "Tipo": "openai",
  "BaseUrl": "http://192.168.1.50:11434/v1",
  "Modello": "qwen3:32b",
  "ChiaveApiVariabile": "",
  "Immagini": false,
  "Temperatura": 0.2,
  "ContestoCaratteri": 80000
}
```

| Campo | Significato |
|---|---|
| `Tipo` | `claude-code` oppure `openai` (qualunque API compatibile) |
| `BaseUrl` | Indirizzo dell'API, fino a `/v1` |
| `Modello` | Nome del modello presso il fornitore. **I nomi cambiano spesso**: prendili dalla documentazione del fornitore |
| `ChiaveApiVariabile` | Nome della variabile d'ambiente della VM che contiene la chiave. Vuoto per i modelli locali |
| `Immagini` | `true` se il modello legge immagini (screenshot e aspetto dei PDF) |
| `Temperatura` | Facoltativa. Alcuni modelli accettano solo il valore predefinito: in quel caso il runner la toglie da solo |
| `ContestoCaratteri` | Quanta conversazione tenere, circa 2,5 caratteri per token del contesto reale del modello. Oltre questa soglia il runner accorcia i passi più vecchi |
| `MaxTokens`, `TimeoutMinuti` | Facoltativi |

## I file inclusi

| File | Serve | Dati inviati a |
|---|---|---|
| `claude-code.json` | Claude Code nella VM con login (abbonamento o chiave) | Anthropic |
| `claude-api.json` | `ANTHROPIC_API_KEY` | Anthropic |
| `openai.json` | `OPENAI_API_KEY` | OpenAI |
| `gemini.json` | `GEMINI_API_KEY` | Google |
| `openrouter.json` | `OPENROUTER_API_KEY` | OpenRouter e il fornitore del modello scelto |
| `ollama-qwen.json`, `ollama-qwen-vl.json` | Ollama nella tua rete | nessuno: restano nella tua rete |
| `lmstudio.json` | LM Studio nella tua rete | nessuno: restano nella tua rete |

**Abbonamento non vuol dire API.** ChatGPT Plus, Gemini Advanced e simili non danno accesso all'API: serve una chiave API del fornitore, con consumo a pagamento. L'eccezione è Claude Code, che funziona con l'abbonamento Claude.

Imposta le chiavi **nella VM**, come utente di test:

```powershell
setx OPENAI_API_KEY "sk-..."
```

Fallo prima di creare il checkpoint, oppure rifai il checkpoint dopo.

## Modelli locali

Il modello gira su un PC della tua rete con una GPU adeguata, di solito l'host. La VM lo raggiunge via rete.

### Ollama

1. Sul PC con la GPU:
   ```powershell
   ollama pull qwen3:32b
   setx OLLAMA_HOST "0.0.0.0"
   setx OLLAMA_CONTEXT_LENGTH "32768"
   ```
   Riavvia Ollama e apri la porta 11434 nel firewall.
2. In `config\modelli\ollama-qwen.json` metti l'IP di quel PC in `BaseUrl`.

> **Importante:** senza `OLLAMA_CONTEXT_LENGTH` Ollama usa un contesto corto e **taglia la conversazione senza avvisare**. L'agente perde le istruzioni dopo pochi passi.

### LM Studio

Carica il modello, attiva il server (*Developer > Start Server*, con l'opzione per servire sulla rete locale) e scrivi in `Modello` il nome esatto mostrato da LM Studio.

### Quanto grande?

Il test di un gestionale è un compito lungo, con decine o centinaia di chiamate agli strumenti:
- **7-8B**: si perdono presto. Vanno bene solo per missioni brevissime con il frettoloso;
- **30B e oltre** con buon *tool calling*: risultati utili, soprattutto con missioni mirate;
- **con visione** (per esempio le varianti "VL"): servono per il consulente UX e per controllare l'aspetto dei PDF.

Confronta sempre i primi report di un modello nuovo con i file in `file-esportati\`, per capire quanto fidarti.

## Screenshot e privacy

| | Screenshot "invia" | Screenshot "locale" |
|---|---|---|
| Il modello vede le schermate | sì, se `Immagini` è `true` | no |
| Il modello riceve i testi (campi, valori, file esportati) | sì | sì |
| Gli screenshot finiscono nel report | sì | sì |

Con un modello cloud, anche in modalità "locale" **i testi** escono dalla VM. Se nessun dato deve uscire, usa un modello locale. In ogni caso, nella VM usa solo dati di test.

## Costi

Il costo dipende soprattutto da **persona** e **missione**: il frettoloso usa circa 80 azioni, lo scrupoloso fino a 400. Per tenere i costi bassi:
- usa il frettoloso dopo ogni build e lo scrupoloso solo prima dei rilasci;
- scrivi missioni brevi e mirate;
- usa la modalità screenshot "locale" quando l'aspetto grafico non interessa: le immagini sono la parte più costosa;
- abbassa "Azioni max" nella finestra di avvio.

Il runner registra il consumo di token di ogni chiamata in `conversazione.jsonl` (righe `usage`).
