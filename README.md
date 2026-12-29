# Soundboard (Windows)

Desktop-Soundboard mit globalen Hotkeys. Die Sounds landen **direkt in Discord** (als wären sie dein Mikrofon) und du hörst sie gleichzeitig auf deinen Kopfhörern. Dein echtes Mikrofon wird dazugemischt, du kannst also normal weitersprechen.
<img width="960" height="720" alt="grafik" src="https://github.com/user-attachments/assets/6cb921d5-64f0-4a0e-8cf9-6eac5418d367" />



## Funktionen (v0.1)

- Sounds hinzufügen per Button oder Drag & Drop (mp3, wav, ogg, außerdem flac, m4a, aac, wma, aiff)
- Pro Sound ein globaler Hotkey, der auch funktioniert, wenn Discord oder ein Spiel im Vordergrund ist
- Lautstärke pro Sound (0 bis 150 %) plus Gesamtlautstärke
- „Alles stoppen“ als Button und als eigener globaler Hotkey
- **Zufallsgruppen:** Ordner wählen (Button „Zufallsgruppe“ oder Ordner ins Fenster ziehen), ein Hotkey spielt dann einen zufälligen Sound daraus. Jeder Sound kommt einmal dran, bevor sich etwas wiederholt. Umschaltbar auf „Der Reihe nach“. Neue Dateien im Ordner sind sofort dabei.
- **Boards (Reiter):** mehrere Boards mit eigenen Sounds und Gruppen, z.B. „Memes“, „Musik“, „Gaming“. „+“ legt ein neues an, Doppelklick auf einen Reiter benennt ihn um. Die Hotkeys **aller** Boards bleiben aktiv, du musst im Spiel also nicht erst den Reiter wechseln. Jede Tastenkombination gibt es deshalb nur einmal.
- Ausgabe auf virtuelles Kabel (für Discord) und gleichzeitig auf Kopfhörer zum Mithören
- Mikrofon-Durchleitung mit eigener Lautstärke
- Live-Stimmeffekte fürs Mikrofon: Roboter, Helium, Monster, Echo, Halle, Funk und Autotune (die Stimme springt in festen Tonschritten, per Regler von Halbton bis völlig übertriebener Oktave). Umschalten per Klick oder globalem Hotkey (Rechtsklick auf den Effekt). Derselbe Hotkey nochmal schaltet zurück auf die normale Stimme.
- **Einstellungen** in einem eigenen Fenster (Zahnrad oben rechts oder `Strg + ,`): Audiogeräte, Mikrofon, Hotkey-Verhalten und Design
- **Designs:** „Classic“ (Standard, schwarz und schlicht), „Material 3 Expressive“ mit kräftigen Farben, runden Formen und federnden Knöpfen (fünf Farbpaletten: Rosa, Violett, Blau, Grün, Orange), oder „Acrylic“: durchscheinend wie Classic aus Glas, wahlweise Acrylic (Fenster dahinter verschwommen) oder Mica (Hintergrundbild), mit einstellbarem Abdunkeln. Echtes Acrylic/Mica gibt es ab Windows 11 22H2, ältere Versionen ab Windows 10 1803 bekommen eine einfache Unschärfe. Die Windows-Option „Transparenzeffekte“ muss an sein. Ein Wechsel wird nach einem Neustart aktiv, „Jetzt neu starten“ erledigt das direkt.
- Einstellungen werden automatisch gespeichert in `%AppData%\Soundboard\settings.json`

## Bearbeitungsmodus und Raster

Damit man nicht aus Versehen etwas verstellt, lassen sich Sounds normalerweise nur abspielen. Zum Ändern in der **Liste** auf **✎ Bearbeiten** klicken: Dann kannst du Namen, Bilder, Hotkeys und Lautstärke ändern, Sounds zuschneiden oder entfernen und Boards umbenennen oder löschen. **Fertig** sperrt wieder.

Bild für einen Sound: im Bearbeitungsmodus auf das kleine Vorschaubild klicken (oder ein Bild darauf ziehen), Rechtsklick entfernt es. Das Bild wird nach `%AppData%\Soundboard\Images` kopiert und beim Teilen eines Boards mitgenommen.

Das **Raster** ist nur zum Abspielen: quadratische Kacheln, das Bild füllt die ganze Kachel. Beim Drüberfahren wird es unscharf und ein ▶ erscheint, solange ein Sound läuft, leuchtet und pulsiert der Rand. Die Handy-Seite sieht genauso aus (dort erscheint das ▶ kurz beim Antippen).

## Sounds zuschneiden

Klick im Bearbeitungsmodus in der Liste auf **✂**. Im Fenster ziehst du die beiden Marker auf Anfang und Ende (oder tippst die Sekunden ein), mit **Anhören** (oder Leertaste) hörst du den Ausschnitt nur auf den Kopfhörern. **Stille entfernen** schneidet leise Stellen am Rand automatisch ab. Die Originaldatei bleibt unverändert, gespeichert werden nur Start und Ende. Hotkeys, Handy-Fernbedienung und geteilte Boards spielen dann nur den Ausschnitt. Zugeschnittene Sounds erkennst du an der hellen Schere.

## Boards mit Freunden teilen

1. Board öffnen und auf **„Teilen“** klicken. Das Soundboard speichert eine Datei `Name.soundboard`, darin stecken alle Sounds (auch die der Zufallsgruppen), Namen, Lautstärken, Zuschnitte und Hotkeys.
2. Die Datei z.B. per Discord an Freunde schicken.
3. Die Freunde ziehen die Datei ins Soundboard-Fenster (oder **„Importieren“**). Es entsteht ein neuer Reiter, die Dateien landen in `%AppData%\Soundboard\Boards`.

Hotkeys, die beim Empfänger schon belegt sind, werden beim Import weggelassen, seine eigenen Tasten gehen vor. Löscht man ein importiertes Board, werden auch dessen Dateien gelöscht.

## Sounds von YouTube

Über **„YouTube“** suchst du direkt im Soundboard auf YouTube oder fügst einen Link ein (Video, Short oder Playlist). Mit ▶ hörst du rein (nur auf deinen Kopfhörern, Discord hört nichts), **„Hinzufügen“** übernimmt die Tonspur als Sound. Clips über 15 Sekunden öffnen danach gleich den ✂-Editor zum Zuschneiden.

- Dahinter steckt [yt-dlp](https://github.com/yt-dlp/yt-dlp). Beim ersten Öffnen lädt die App es nach `%LocalAppData%\Soundboard\tools` und prüft danach einmal am Tag auf Updates, weil YouTube öfter etwas ändert.
- Zum Herunterladen braucht yt-dlp die JavaScript-Laufzeit [Deno](https://deno.com). Ist sie nicht installiert, lädt die App sie einmalig in denselben Ordner (ca. 45 MB).
- Übernommen wird die M4A-Tonspur (AAC, kein ffmpeg nötig). Die Dateien liegen in `%AppData%\Soundboard\YouTube-Sounds`, Titel und Link stehen in `Quellen.txt`. Videos über 20 Minuten werden nicht übernommen.
- Herunterladen verstößt gegen die Nutzungsbedingungen von YouTube. Nutze es nur privat und achte auf Urheberrechte.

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

Lade `Soundboard-win-Setup.exe` von der neuesten [Release-Seite](https://github.com/FrezGo/Soundbord/releases/latest) herunter und starte sie. Das Setup braucht keine Admin-Rechte, installiert nach `%LocalAppData%\Soundboard`, legt Startmenü- und Desktop-Verknüpfung an und trägt das Soundboard unter „Apps & Features“ ein. Deine Einstellungen und Sounds in `%AppData%\Soundboard` bleiben bei Updates und beim Deinstallieren erhalten.

Hattest du noch die alte Version 0.2.0 (Inno-Setup) installiert: diese einmal unter „Apps & Features“ deinstallieren, dann das neue Setup starten. Deine Einstellungen bleiben dabei erhalten.

VB-CABLE ist nicht enthalten, weil die Lizenz von VB-Audio das Weitergeben nur mit gekauften Lizenzen erlaubt. Die App weist beim Start darauf hin, wenn es fehlt.

## Updates

Du installierst nur einmal. Danach prüft das Soundboard beim Start selbst, ob es auf GitHub eine neuere Version gibt. Wenn ja, erscheint oben neben dem Titel der Knopf **„Update auf vX.Y.Z“**: ein Klick lädt nur die Änderungen herunter, ersetzt die App und startet sie neu. Mit einem Klick auf die Versionsnummer neben dem Titel prüfst du jederzeit von Hand.

### Neue Version veröffentlichen

**Automatisch:** Wird ein Pull Request nach `main` gemergt und ist dabei die `<Version>` in `src/Soundboard/Soundboard.csproj` gestiegen (z.B. `0.7.2` → `0.7.3`), legt der Workflow selbst Tag und Release `vX.Y.Z` an und hängt Setup und Update-Pakete an. Gibt es das Release für die Version schon, passiert nichts.

**Von Hand** (z.B. wenn die Version nicht im Code erhöht wurde):

1. Auf GitHub → „Releases“ → **„Draft a new release“**.
2. Bei „Choose a tag“ einen neuen Tag eintippen, z.B. `v0.3.1` (immer höher als der letzte, Format `vX.Y.Z`), Ziel `main`.
3. Titel und Beschreibung nach Wunsch, dann **„Publish release“**.
4. Fertig. Der Workflow baut die Version (dauert ein paar Minuten) und hängt Setup und Update-Pakete automatisch an das Release. Danach bieten alle installierten Soundboards das Update an.

Als „Pre-release“ markierte Releases werden nicht als Update angeboten.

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

Bei jedem Push baut `.github/workflows/build.yml` automatisch Setup und portable Version, sie liegen dann unter „Actions“ → letzter Lauf → „Soundboard-Setup“ bzw. „Soundboard-Portable“. Updates innerhalb der App funktionieren nur bei Versionen, die über ein GitHub-Release veröffentlicht wurden.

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
