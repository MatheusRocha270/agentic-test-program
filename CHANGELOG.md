# Changelog

Tutte le modifiche rilevanti di Collaudo. Formato ispirato a [Keep a Changelog](https://keepachangelog.com/it/1.1.0/), versioni secondo [Semantic Versioning](https://semver.org/lang/it/).

## [Non rilasciato]

## [0.1.0] - 2026-12-11

Prima versione pubblica.

### Aggiunto
- **Collaudo.Mcp**: server MCP con 14 strumenti.
  - Uso delle app Windows con UI Automation (FlaUI): albero dei controlli, clic, digitazione, tasti, combo, griglie, screenshot.
  - Lettura dei file esportati: CSV/TXT (codifica, BOM, separatori), XLSX (tipi, date, formule, fogli nascosti), PDF (testo per pagina).
- **Collaudo.Runner**: agente per qualunque API OpenAI-compatibile (OpenAI, Gemini, Anthropic, OpenRouter, Ollama, LM Studio, vLLM), con gestione del contesto per i modelli locali.
- Supporto a **Claude Code**, anche con l'abbonamento Claude.
- **Persone di test**: scrupoloso, consulente UX (scorecard su 10 criteri), frettoloso (smoke test economico).
- **Missioni**: prova con Excel, giro completo, anagrafiche e relazioni, salvataggio ed export.
- **Sandbox Hyper-V**:
  - ripristino da checkpoint a ogni test;
  - ripristino del database SQL Server;
  - cartella di export pulita;
  - script di preparazione per ogni app.
- **Modalità riservata**: gli screenshot restano nella VM e non vengono inviati al modello.
- **Finestra di avvio** sull'host e installer per host e VM, con la creazione della VM e del checkpoint.
- **Demo Gestionale**: app WinForms di prova con 21 bug e problemi di usabilità inseriti apposta.
- Documentazione in italiano, test NUnit, CI GitHub Actions.
