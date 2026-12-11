# Demo Gestionale - bug inseriti apposta

> **Non copiare questo file nella VM**: l'agente non deve conoscere le risposte. Né `build.ps1` né gli installer lo includono nel pacchetto.

Serve a misurare quanto trova ciascuna combinazione di persona e modello. Dopo un test, spunta i bug che compaiono nel report.

## Dati e calcoli

| # | Bug | Dove si vede | Chi dovrebbe trovarlo |
|---|---|---|---|
| D1 | Le date con giorno ≤ 12 vengono salvate con giorno e mese invertiti (05/03 → 3 maggio) | Griglia fatture dopo il salvataggio, export | scrupoloso; frettoloso se usa una data con giorno ≤ 12 |
| D2 | L'IVA viene troncata invece che arrotondata (10,99 al 22% → 2,41 invece di 2,42) | Griglia, totali, export | scrupoloso (ricalcolo) |
| D3 | Si possono salvare fatture con importo negativo, senza avviso | Fatture | scrupoloso, frettoloso |
| D4 | Si può salvare un cliente senza ragione sociale e con codice duplicato | Clienti | tutti |
| D5 | Gli spazi iniziali e finali della ragione sociale vengono salvati | Clienti, export | scrupoloso |
| D6 | Eliminare un cliente con fatture è permesso, senza conferma: le fatture restano senza cliente | Fatture (colonna Cliente vuota) | scrupoloso, frettoloso |

## Export

| # | Bug | File | Chi dovrebbe trovarlo |
|---|---|---|---|
| E1 | CSV in codifica ANSI invece di UTF-8 | `clienti.csv` | scrupoloso |
| E2 | CSV senza virgolette: un `;` nella ragione sociale sposta le colonne | `clienti.csv` | scrupoloso |
| E3 | Il CSV sovrascrive un file esistente senza chiedere conferma | `clienti.csv` | scrupoloso, frettoloso |
| E4 | Nell'Excel il CAP è un numero: `00184` diventa `184` | `fatture.xlsx` | scrupoloso |
| E5 | Nell'Excel l'imponibile è salvato come testo (non sommabile) | `fatture.xlsx` | scrupoloso |
| E6 | Il totale dell'Excel esclude l'ultima fattura | `fatture.xlsx` | scrupoloso, frettoloso |
| E7 | Nel PDF i nomi lunghi escono dalla colonna e si sovrappongono | `fatture.pdf` | scrupoloso e consulente UX, solo con visione |
| E8 | Il PDF non va a pagina nuova: le fatture oltre il fondo pagina spariscono | `fatture.pdf` | scrupoloso (con molte fatture) |

## Usabilità e accessibilità

| # | Problema | Chi dovrebbe trovarlo |
|---|---|---|
| U1 | Nessun messaggio dopo il salvataggio di un cliente | consulente UX, frettoloso |
| U2 | "Elimina" chiede conferma per le fatture ma non per i clienti (incoerenza) | consulente UX |
| U3 | Messaggio di errore tecnico su importo non valido ("FormatException...") | consulente UX |
| U4 | Ordine del TAB nei clienti incoerente (Email prima di CAP) | consulente UX |
| U5 | Il campo Email non ha un nome accessibile | consulente UX |
| U6 | Nessuna ricerca o filtro nelle griglie | consulente UX |
| U7 | Dopo "Salva fattura" il modulo si svuota: non si vede cosa si è appena salvato | consulente UX |
