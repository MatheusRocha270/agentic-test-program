# Contribuire a Collaudo

Grazie dell'interesse! Ogni contributo è benvenuto: segnalazioni, nuove persone e missioni, supporto per altri controlli UI, documentazione, codice.

## Branch

- **`main`**: solo versioni rilasciate. Ogni merge su `main` corrisponde a un tag `vX.Y.Z`.
- **`develop`**: sviluppo corrente. **Apri le pull request verso `develop`.**
- Rami di lavoro: `feature/<descrizione>`, `fix/<descrizione>`, `docs/<descrizione>`, creati da `develop`.

Per un rilascio: aggiorna `Version` in `Directory.Build.props` e `CHANGELOG.md` su `develop`, poi fai il merge in `main` e aggiungi il tag `vX.Y.Z`. La CI crea la release con lo zip.

## Ambiente di sviluppo

- Windows 10/11 con .NET SDK 8 o successivo (i progetti puntano a .NET Framework 4.8).
- Visual Studio 2022, Rider o VS Code.
- Per provare davvero: Hyper-V e una VM di test (vedi `docs/guida-rapida.md`).

```powershell
.\build.ps1            # compila, test, pacchetto in dist\
dotnet test            # solo i test
```

## Contributi senza codice

- **Nuove persone** (`config/persone/`): parti da `_modello-persona.md`. Spiega nella PR che tipo di problemi trova e allega un report d'esempio su Demo Gestionale.
- **Nuove missioni** (`config/missioni/`): brevi, mirate, scritte con il linguaggio di un utente.
- **Configurazioni di modelli** (`config/modelli/`): indica con quali versioni le hai provate.
- **Risultati**: report di confronto tra modelli e persone su Demo Gestionale. Usa `src/DemoGestionale/BUG-NOTI.md` per contare i bug trovati.

## Regole per il codice

- C#: stile del codice esistente, nomi e commenti in italiano, niente dipendenze nuove senza discuterne in una issue.
- PowerShell: deve funzionare su **Windows PowerShell 5.1** (niente `??`, `?.`, operatore ternario). File salvati in UTF-8 **con BOM**.
- Aggiungi test in `tests/Collaudo.Tests` per la logica che non richiede un desktop (lettura dei file, parsing, gestione del contesto).
- **Demo Gestionale**: i commenti `BUG VOLUTO` segnano bug intenzionali. Non correggerli. Se ne aggiungi uno, aggiornalo anche in `BUG-NOTI.md`.

## Codice di condotta

Sii gentile e costruttivo. Il progetto adotta il [Contributor Covenant](https://www.contributor-covenant.org/), versione 2.1.
