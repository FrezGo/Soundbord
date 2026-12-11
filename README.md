# Soundboard (Windows)

Desktop-Soundboard mit globalen Hotkeys. Die Sounds landen **direkt in Discord** (als wären sie dein Mikrofon) und du hörst sie gleichzeitig auf deinen Kopfhörern. Dein echtes Mikrofon wird dazugemischt, du kannst also normal weitersprechen.

## Funktionen (v0.1)

- Sounds hinzufügen per Button oder Drag & Drop (mp3, wav, ogg, außerdem flac, m4a, aac, wma, aiff)
- Pro Sound ein globaler Hotkey, der auch funktioniert, wenn Discord oder ein Spiel im Vordergrund ist
- Lautstärke pro Sound (0 bis 150 %) plus Gesamtlautstärke
- „Alles stoppen“ als Button und als eigener globaler Hotkey
- **Zufallsgruppen:** Ordner wählen (Button „Zufallsgruppe“ oder Ordner ins Fenster ziehen), ein Hotkey spielt dann einen zufälligen Sound daraus. Jeder Sound kommt einmal dran, bevor sich etwas wiederholt. Umschaltbar auf „Der Reihe nach“. Neue Dateien im Ordner sind sofort dabei.
- Ausgabe auf virtuelles Kabel (für Discord) und gleichzeitig auf Kopfhörer zum Mithören
- Mikrofon-Durchleitung mit eigener Lautstärke
- Live-Stimmeffekte fürs Mikrofon: Roboter, Helium, Monster, Echo, Halle, Funk. Umschalten per Klick oder globalem Hotkey (Rechtsklick auf den Effekt). Derselbe Hotkey nochmal schaltet zurück auf die normale Stimme.
- Einstellungen werden automatisch gespeichert in `%AppData%\Soundboard\settings.json`

## Sounds online suchen

Über **„Online suchen“** findest du kostenlose Sounds auf [Freesound.org](https://freesound.org), hörst sie mit ▶ vor (nur auf deinen Kopfhörern, Discord hört nichts) und übernimmst sie mit **„Hinzufügen“**.

- Einmalig nötig: ein kostenloser Freesound-Schlüssel. Im Suchfenster auf „Schlüssel holen“ klicken, bei Freesound anmelden, Namen und Beschreibung eintragen und den angezeigten „Client secret/Api key“ einfügen. Er wird nur lokal in `settings.json` gespeichert.
- Es werden nur Sounds bis 30 Sekunden angezeigt. Übernommen wird die MP3-Vorschau von Freesound (ca. 128 kbit/s), die Dateien liegen in `%AppData%\Soundboard\Online-Sounds`.
- Jeder Sound zeigt seine Lizenz: **CC0** = frei nutzbar, **CC BY** = Urheber nennen, **NC** = nicht kommerziell. Urheber, Lizenz und Link landen automatisch in `Online-Sounds\Quellen und Lizenzen.txt`.

## Handy als Fernbedienung

Mit dem Button **„Handy“** oben rechts startet das Soundboard eine kleine Webseite im eigenen WLAN. Dort liegen alle Sounds als große Kacheln (wie ein Stream Deck), dazu ein Stopp-Button und bei vielen Sounds eine Suche.

1. „Handy“ klicken und oben rechts einschalten.
2. Den QR-Code mit der Handy-Kamera scannen, die Seite öffnet sich im Browser. Tipp: „Zum Startbildschirm hinzufügen“, dann sieht sie aus wie eine App.
3. Antippen = Sound läuft am PC (also auch in Discord).

Gut zu wissen:
- **Handy und PC müssen im selben WLAN sein.** Über das Internet ist die Seite nicht erreichbar.
- **Windows-Firewall:** Beim ersten Einschalten fragt Windows nach. „Private Netzwerke“ anhaken und „Zugriff zulassen“ klicken. Hast du das weggeklickt: Windows-Suche → „Eine App durch die Windows-Firewall zulassen“ → Soundboard bei „Privat“ anhaken.
- Dein WLAN muss in Windows als **„Privates Netzwerk“** eingestellt sein (Einstellungen → Netzwerk und Internet → WLAN → Netzwerkprofiltyp). Bei „Öffentlich“ blockt Windows das Handy.
- **Schutz:** Der QR-Code enthält einen zufälligen Zugangscode. Ohne ihn kann niemand Sounds auslösen, und nach 10 falschen Versuchen wird das Gerät 5 Minuten gesperrt. „Neuen Code erzeugen“ macht alte Links ungültig.
- Die Einstellung wird gespeichert: War die Fernbedienung an, startet sie beim nächsten Öffnen automatisch mit (Port 8765).

## Installation

Lade `Soundboard-Setup-x.y.z.exe` herunter (unter „Releases“ oder „Actions“ → letzter Lauf → „Soundboard-Setup“) und starte sie. Der Installer
- installiert ohne Admin-Rechte für deinen Benutzer (wahlweise für alle Benutzer),
- legt einen Startmenü-Eintrag an, auf Wunsch auch eine Desktop-Verknüpfung,
- trägt das Soundboard unter „Apps & Features“ zum Deinstallieren ein (deine Einstellungen in `%AppData%\Soundboard` bleiben erhalten),
- prüft, ob VB-CABLE installiert ist, und bietet sonst an, die Downloadseite zu öffnen.

VB-CABLE ist nicht im Installer enthalten, weil die Lizenz von VB-Audio das Weitergeben nur mit gekauften Lizenzen erlaubt.

## Einrichtung (einmalig)

1. **VB-CABLE installieren** (kostenlos): https://vb-audio.com/Cable/ → ZIP entpacken → `VBCABLE_Setup_x64.exe` als Administrator ausführen → Neustart.
2. **Soundboard starten.** Beim ersten Start wird „CABLE Input“ automatisch als Discord-Ausgang erkannt, dazu dein Standard-Kopfhörer und -Mikrofon.
3. **In Discord:** Einstellungen → Sprache & Video → **Eingabegerät: „CABLE Output (VB-Audio Virtual Cable)“**.
   Empfohlen: „Eingabeempfindlichkeit automatisch bestimmen“ an lassen oder Push-to-Talk nutzen. Wenn Sounds abgehackt klingen, die Rauschunterdrückung (Krisp) testweise ausschalten, sie filtert Musik manchmal weg.
4. Sounds hinzufügen, auf „Hotkey festlegen…“ klicken und Taste(n) drücken. Esc bricht ab, Entf entfernt den Hotkey.

**Tipp für Hotkeys:** Nimm Kombinationen, die du sonst nicht brauchst, z.B. `Strg + Num 1` oder `F13–F24` (Makrotasten). Ein Hotkey ohne Strg/Alt/Shift blockiert diese Taste in allen anderen Programmen, solange das Soundboard läuft.

## Bauen und starten

Voraussetzung: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (oder Visual Studio 2022 mit „.NET-Desktopentwicklung“).

```powershell
cd soundboard
dotnet run --project src/Soundboard
```

Einzelne .exe zum Weitergeben (braucht auf dem Ziel-PC kein .NET):

```powershell
dotnet publish src/Soundboard/Soundboard.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Sobald das Projekt auf GitHub liegt, baut `.github/workflows/build.yml` die .exe automatisch, sie liegt dann unter „Actions“ → letzter Lauf → „Soundboard-win-x64“.

## Wie es funktioniert

```
Mikrofon ──┐
           ├─► Mixer ─► CABLE Input ══(VB-CABLE)══► CABLE Output ─► Discord
Sounds ────┤
           └─► Mixer ─► Kopfhörer (nur Sounds, zum Mithören)
```

- **Tech-Stack:** C# / .NET 8 WPF + [NAudio](https://github.com/naudio/NAudio). Begründung: native Windows-App ohne Browser-Runtime, direkter Zugriff auf `RegisterHotKey` (globale Hotkeys) und WASAPI (Geräteauswahl, niedrige Latenz, Mikrofon mitschneiden). Tauri/Electron müssten genau diese Teile ohnehin nativ nachbauen.
- Sounds werden beim Hinzufügen einmal in den Speicher dekodiert (48 kHz Stereo), damit der Hotkey ohne Verzögerung auslöst.
- Mehrere Sounds können sich überlagern. „Alles stoppen“ beendet alle, das Mikrofon läuft weiter.

## Bekannte Grenzen / Annahmen

- Nur Windows 10/11, 64 bit.
- Läuft ein Spiel **als Administrator**, muss evtl. auch das Soundboard als Administrator laufen, damit die Hotkeys greifen.
- Die Mikrofon-Durchleitung fügt ca. 40–60 ms Latenz hinzu. Wer das nicht will, kann sie ausschalten und stattdessen in Discord Push-to-Talk mit zwei Geräten nutzen (nicht ideal).
- Die Handy-Seite nutzt einfaches HTTP im WLAN (kein HTTPS). Im eigenen Heimnetz ist das okay, in fremden WLANs (Schule, Hotel) besser ausgeschaltet lassen.
- Noch nicht drin: Tray-Icon / Minimieren in den Infobereich, Kategorien, Sound-Vorschau nur lokal, Autostart.
