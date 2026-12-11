# Privacy e sicurezza

## Cosa esce dalla VM

L'agente "vede" l'app come un utente, e tutto ciò che vede viene inviato al modello AI scelto:

| Dato | Modello cloud, screenshot "invia" | Modello cloud, screenshot "locale" | Modello locale |
|---|---|---|---|
| Nomi dei campi, menu, valori a video | inviati | inviati | restano nella tua rete |
| Contenuto dei file esportati letti dall'agente | inviato | inviato | resta nella tua rete |
| Screenshot | inviati | **solo nel report** | restano nella tua rete |
| Codice sorgente dell'app | mai | mai | mai |

Come i fornitori trattano i dati (conservazione, addestramento) dipende dal tipo di account e dai loro termini: leggili prima di usare un modello cloud con app o dati riservati.

**Regola d'oro: nella VM usa solo dati di test inventati**, mai copie di database con dati reali di clienti.

## Chiavi API

- Le chiavi stanno nelle variabili d'ambiente dell'utente di test della VM, mai nei file di configurazione. I file in `config\modelli\` contengono solo il *nome* della variabile.
- Usa chiavi dedicate a Collaudo, con limiti di spesa impostati presso il fornitore.
- Il `.gitignore` esclude `.env`, `*.key`, i report e le impostazioni locali.

## La sandbox

- La VM viene ripristinata da un checkpoint a ogni test: le azioni dell'agente non lasciano traccia.
- L'agente non ha una shell né accesso al web. Legge e scrive file solo nelle cartelle di export e della sessione.
- Per isolare ancora di più, limita il traffico in uscita della VM con Windows Firewall: con un modello cloud lascia aperto solo l'endpoint del fornitore; con un modello locale basta l'IP del PC con il modello.

## Segnalare una vulnerabilità

Non aprire una issue pubblica per i problemi di sicurezza. Usa la funzione **"Report a vulnerability"** del repository su GitHub (scheda *Security*), con una descrizione e i passi per riprodurre il problema. Ti risponderemo il prima possibile.
