# Missione 00 - Prova del sistema con Excel

Questa sessione serve a verificare che gli strumenti funzionino. Excel fa da "gestionale" finto. Usala con la persona "frettoloso" per spendere poco.

1. Avvia l'app con `launch_app`. Se compare la schermata iniziale, apri una cartella di lavoro vuota.
2. Crea un piccolo elenco fatture con intestazioni in riga 1:
   `Numero | Data | Cliente | CAP | Imponibile | IVA % | IVA | Totale`
3. Inserisci 6 righe usando i dati "difficili" descritti nelle istruzioni generali: date 31/12 e 01/01, un CAP con zero iniziale, un cliente con apostrofo e virgolette, una nota di credito negativa, importi con decimali. Registra tutto in `dati-inseriti.md` prima di digitarlo.
4. In IVA e Totale scrivi le formule (es. `=E2*F2/100` e `=E2+G2`) e in fondo una riga di totale con `=SOMMA(...)`.
5. Salva come `fatture.xlsx` nella cartella di export (F12, poi il percorso completo nel campo Nome file).
6. Salva una copia come CSV (`fatture.csv`, tipo "CSV (delimitato dal separatore di elenco)").
7. Esporta in PDF (`fatture.pdf`, da File > Esporta oppure scegliendo PDF come tipo in Salva con nome).
8. Verifica i tre file con `list_files` e `read_file` seguendo la checklist delle istruzioni generali. Ricalcola tu i totali.
9. Prova anche: annullare una finestra Salva (nessun file deve comparire) e salvare sopra un file esistente (deve chiedere conferma).
10. Chiudi Excel con `close_app` (gestisci la richiesta di salvataggio) e scrivi il report.

In questa prova i bug di Excel non ci interessano: nel report concentrati su **cosa ha funzionato e cosa no negli strumenti** (controlli non trovati, azioni che non hanno avuto effetto, letture dei file incomplete).
