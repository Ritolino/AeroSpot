# Checklist Gratuita Anti-Falso Positivo AV — Release Windows (`AeroSpot`)

Questa guida raccoglie i passaggi **100% gratuiti** per ridurre e segnalare falsi positivi comportamentali (es. Kaspersky `PDM:Exploit.Win32.Generic` e avvisi Windows SmartScreen/Defender) sui PC degli utenti finali, mantenendo **AeroSpot** fedele ai vincoli di leggerezza (`< 10 MB` Host), zero UAC e portabilità (`Data\`).

---

## Checklist Gratuita per Ogni Nuova Release Pubblica

Dopo aver compilato o scaricato `AeroSpot-vX.Y.Z-win-x64-portable.zip` da GitHub Releases:

### A. Verifica preliminare su VirusTotal
1. Vai su **https://www.virustotal.com/** e verifica gli eseguibili principali (`AeroSpot.exe`, `Uninstall.exe`, `app/AeroSpot.Host.exe`, `app/AeroSpot.Worker.exe`, `app/AeroSpot.Tools.exe`) o i loro hash SHA-256.
2. Controlla che nessun motore segnali falsi positivi.

### B. Whitelisting gratuito su Kaspersky (OpenTIP)
1. Vai su **https://opentip.kaspersky.com/**.
2. Carica gli eseguibili principali (in particolare `AeroSpot.exe` e `app/AeroSpot.Host.exe`) per l'analisi.
3. Se compare qualsiasi rilevamento o stato sconosciuto, clicca **Submit to reanalyze** / segnala come **False Positive** indicando che è un'applicazione desktop open-source (`https://github.com/Ritolino/AeroSpot`).
4. Una volta confermato pulito da Kaspersky Lab, il verdetto viene propagato globalmente tramite **Kaspersky Security Network (KSN)** a tutti gli utenti Kaspersky.

### C. Whitelisting gratuito su Microsoft Defender / SmartScreen (WDSI)
1. Vai su **https://www.microsoft.com/en-us/wdsi/filesubmission**.
2. Accedi con un account Microsoft e seleziona **Software developer**.
3. Carica il pacchetto o gli eseguibili principali (`AeroSpot.exe`, `app/AeroSpot.Host.exe`), seleziona **Microsoft Defender SmartScreen** / **Microsoft Defender Antivirus** e indica *Incorrectly detected / False positive* (o richiesta di analisi pre-release).
4. Questo accelera la reputazione SmartScreen per tutti gli utenti Windows 10/11.
