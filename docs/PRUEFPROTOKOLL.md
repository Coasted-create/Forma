# Prüfprotokoll · Forma 2.3.2-dev

**20. Dezember 2026** · Privater Release-Build für Windows x64, .NET SDK 10.0.401, Dalamud 15.0.4.3 mit API 15, Customize+ 2.2.1.3 und Spielstand `2026.11.25.0000.0000`. Der Bericht bezieht sich auf den lokalen Prüflauf dieser Ausgabe. Das mit jedem Build erzeugte `validation.json` nennt den Hash der geprüften Assembly und die Prüfungen, die in diesem jeweiligen Lauf eingeschaltet waren.

## Ergebnis

**Referenzvergleich 2.3.2** · Die automatisierten Tests verwenden synthetische Bilddaten und simulieren Zwischenablage, Texturen und den Dateidrop in einem ImGui-Testfenster. Die Bildauswahl wird ab Übergabe des Dateipfads geprüft. Die echte Zwischenablage bleibt unberührt. Die Bedienung mit Explorer und FFXIV ist Teil der Ingame-Prüfung.

**Ganzkörperstudio 2.3.1** · Der Archivtest setzt den Miqo’te-Kopf und beide Verbindungsstücke mit Ausrüstung für das weibliche Hyuran-Modell zusammen. Er misst die Kragenhöhe vor und nach der Anpassung und vergleicht die Pixel von vorn, von der Seite und von hinten mit und ohne das vereinfachte Ganzkörpermodell in Slot 15. Die Tests verwenden die Ruhepose. Die Ausrüstung und Animationen der eigenen Spielfigur müssen im Spiel geprüft werden.

**Gemeinsamer Build 2.3** · Die Prüfungen decken Nachbearbeitung freigegebener Ebenen, Varianten, Spiegelung, geschützte Bereiche, Gesichtsgrenzen und die Rücknahme ab. Der Kameratest simuliert auch feste Porträtwinkel, Detailausschnitte und die erneute Verwendung von Objektiveinstellungen. Das Ganzkörperstudio rendert Testgeometrie mit Tiefenpuffer. Die ImGui-Prüfung simuliert die Übergabe der fertigen Textur. Zwei Testtexturen prüfen die Referenzansicht und die Eingabe von Messpunkten. Die Formprüfung verwendet synthetische Schnittflächen und Lidbewegungen. Die Bibliotheksprüfung lädt Teilvorlagen samt Versionsverlauf aus einem temporären Verzeichnis neu.

**KI-Assistent** · Die Tests prüfen die Erzeugung getrennter Projekte für Codex, Claude Code und Claude Desktop, die Erhaltung abweichender Dateien, die eingebetteten Skripte und den lokalen Statusabruf. Ein separater Prozess prüft die MCP-Verbindung mit beiden realen Skripten und einem simulierten Editor. Er prüft unter anderem die Vorschau, die Zurückweisung einer veralteten Revision, die Rücknahme, den Nur-Bild-Zugriff und den Empfang eines Bildblocks. Die Protokollprüfungen stehen separat unter `mcpProtocolChecks` in `validation.json`.

Ausstehend sind der Ablauf mit einem angemeldeten Assistenten in diesem Build, die Einrichtung in Claude Desktop und die Prüfung auf einem zweiten Rechner.

Die Kameratests verwenden eine lokale Kamerastruktur und simulierte Blickrichtungen. Sie prüfen alle acht Winkel in beiden Drehrichtungen, Abbruch, Rückkehr, Kamerawechsel und die Freigabe pro Sitzung. Der Cammy-Test verwendet einen Testanbieter für die öffentliche Eigenschaft `Enabled` und einen simulierten Befehlsdienst. Der getrennte Test `tests/AngleViews.ps1 -Slow` verwendet temporäre Testverbindungen mit zufälligen Namen. Die optische Beurteilung einer echten Kamerafahrt bleibt ein eigener Ingame-Test.

**Schnelleinrichtung und C+-Vorlagen** · Die Tests fangen die Startanforderungen ab und überprüfen Pfad, Starttext und Ausweichlösung. Die Prüfung für Claude Desktop verwendet ausschließlich temporäre Testeinstellungen. Für den Direktimport wurden die Typen der installierten Customize+-DLL, ihr Vorlagenlader und ihr Kopierkonstruktor geprüft. Die Registrierung wird mit einem Testdienst simuliert. Ein vorhandenes Profil wurde dabei nicht beschrieben.

**Offene [Abnahme im Spiel](IN_GAME_TEST.md) für 2.3.2** · Prüfe den App-Start, die Verbindung aus einem lokalen Chat und die dauerhafte Erstellung einer neuen C+-Vorlage. Bei festen Ganzkörperwinkeln sind das Einpassen einer zu kleinen oder zu nahen Figur, die Rückkehr zur Ausgangsansicht und der Abbruch durch Ziehen zu prüfen.

Die Bildtests simulieren projizierte Gesichts- und Körperpunkte sowie den Textur- und JPEG-Dienst. Der separate Pipe-Test überträgt eine synthetische Antwort mit der maximalen Nutzlast über den PowerShell-Client. Die tatsächliche Aufnahme der Figur und die optische Qualität im Spiel sind damit noch nicht geprüft.

| Gegenstand | Beobachtung |
|---|---|
| Kompilierung | 0 Fehler und 0 Warnungen bei vollständigem Release-Neubau der beiden Projekte |
| Automatisierter Testlauf | Vollständiger lokaler Durchlauf mit Spielarchiv, Modellen, Customize+-Vertragsprüfung und ImGui. Anzahl und SHA-256 der geprüften Assembly stehen in `validation.json`. |
| Geometrie in Ruhepose | 3.460 von 3.460 gezielten Strahlen trafen Flächen mit normierten Gewichten |
| Simulierte Bewegung | 5.713 von 5.713 nächstliegenden Trefferpositionen stimmten mit einer unabhängig berechneten Referenz überein, darunter 375 Verdeckungen |
| Modellbestand | 18 Gesichtstypen nach Rasse und Geschlecht sowie 12 Ausrüstungsmodelle aus dem Spielarchiv und 14 lokale Moddateien |
| Gesichtsbereiche | 12.256 von 12.256 Treffern auf 112 Gesichtsdateien aus dem Spielarchiv und 325 lokal unterschiedlichen Moddateien. Bei 6.128 dieser Strahlen lag eine künstliche, an den Kopf gebundene Fläche vor der Haut. |
| Oberfläche | Sechs Modi und sieben Fensterbereiche, Deutsch und Englisch, 460 × 390, 550 × 780 und 720 × 850. Zwei Startzustände zusätzlich. |
| Bereichskonturen | 12.256 von 12.256 sichtbaren Masken mit transparentem Rand. Wiederholte Treffer derselben Partie stimmen in Lage, Raster und Deckkraft überein. |
| Pinselverlauf | 12.256 von 12.256 lokal berechneten Verläufen mit sichtbarer Mitte, transparentem Außenrand und begrenzten Helligkeitsunterschieden zwischen benachbarten Stützstellen |
| Ingame-Abnahme | Offen. Das Entwicklungsplugin wird vor dem Aktualisieren des bestehenden Entwicklungspfads in einem getrennten Verzeichnis getestet. Der automatische Testlauf bedient das Spiel nicht. |

Die zusätzlichen Tests mit `--pipe` verwenden zufällige private Windows-Pipes und ein simuliertes Skelett. Sie prüfen den mitgelieferten PowerShell-Client mit Kontrollabfrage, gemischter Vorschau, Status und Rücknahme. Außerdem prüfen sie ungültige Anfragen, Zeitüberschreitungen, Verbindungswechsel, Masken, manuelle Zwischenänderungen und den Schutz des Ausgangsprofils. Der Test-Client spricht ausschließlich mit der simulierten Sitzung.

Die Zahl der Tests bezeichnet einzelne Prüfbedingungen. Viele enthalten jeweils zahlreiche Messungen oder Eingaben. Sie ist keine Zahl realer Spielsitzungen.

## Was bei der Gesichtsauswahl geprüft wurde

- **Bereichskonturen** – Getrennte Teilmodelle der Oberlippe ergeben eine gemeinsame Fläche. Oberlid und Unterlid verdecken die Iris an den Rändern. Weitere Fälle prüfen unter anderem ausgeblendete Kontrollen, bewegte Haut, starre Gesichter und die Nasenspitze. ImGui erzeugt beim Wechsel des Zeigers innerhalb einer Partie dieselbe Fläche. Bei Deckkraft null bleibt das Auge auswählbar.
- **Pinselverlauf** – Die Prüfung vergleicht dieselbe gewichtete Fläche mit wechselnden Diagonalen, anderer Unterteilung und überlappender Geometrie. Zusätzliche Fälle prüfen einen schmalen Bereich, zu grobe Flächen, fehlende Projektionsdaten und den Einfluss der Pinselhärte.
- **Schräger Blick** – Ein zusätzlicher isolierter Vergleich traf an 325 verschiedenen lokalen Gesichtsdateien 22.150 von 22.150 untersuchten Zielen bei 0, 15, 30, 45 und 60 Grad. Bei paarigen Kontrollen wurde die nähere Seite geprüft. Die Stichprobe enthält die jeweils vorhandenen Kontrollnamen aus der neueren Liste. Sie ist getrennt von den frontalen Prüfungen zu zählen.
- **Feinjustierung und Kamera** – Tests trennen obere und untere Lippen bzw. Lider, geschützte Nachbarbereiche, Iris und Nasenpartien. Bei fünffacher Vergrößerung entspricht die simulierte Tiefenbewegung von fünf Pixeln einem Millimeter. Eine künstliche Kamera prüft Bildausschnitt, Perspektivspeicher und Wiederherstellung. Im Gesichtsstudio dienen eine gekrümmte Testfläche und echte ImGui-Eingaben zur Prüfung von Auswahl, Zoom, Licht und Hintergrund.

- Die Tests bestimmen Hautpunkte aus der aktiven Geometrie jeder Datei. Sie zielen auf Iris, Brauen, Nasenrücken, beide Nasenseiten, Wangen, obere und untere Lippe sowie Kiefer. Für 427 Dateien mit neuerem Skelett sind es je 14 Punkte, für zehn ältere Gesichter je 15 mit den dortigen Augen- und Lid-Bones. Jede Position muss mit der normalen Auswahl und mit dem Filter **Ganzes Gesicht** die erwartete Gruppe treffen. Bei paarigen Zielen wird die Seite, bei den Lippen zusätzlich oben oder unten geprüft.
- Jede Messung läuft einmal ohne zusätzliche Geometrie und einmal mit einem großen, starr an `j_kao` gebundenen Viereck vor dem Gesicht. Bei der zweiten Messung muss der vorderste geometrische Treffer in allen Fällen tatsächlich **Kopf** sein. Das Ziel zum Bearbeiten muss trotzdem die richtige Gesichtspartie sein. Getrennte Tests prüfen verdeckende Hände, einen Treffer von hinten, gestaffelte Flächen im selben Mesh, Drehungen, Skalierung, Zoom und das Ausbleiben einer großflächigen Einfärbung.
- Die ImGui-Prüfung mit einem künstlichen Skelett klickt die Anatomiekarte an und zieht Nase, beide Augen, beide Wangen und beide Mundseiten mit 3 Prozent Nachbareinfluss. Sie überprüft Ziel, betroffene Bones, Rückgängig, Spiegelung, Mausrad, manuelle Trefferwahl und unveränderte Ausgangswerte des simulierten Profils. Ein Speicher- und Ladetest prüft die Beibehaltung der einzelnen Filter.
- Ein gesonderter Offline-Vergleich außerhalb des Buildskripts übertrug je elf ungefähre Positionen aus zwei Bildschirmaufnahmen auf sechs Beispielformen mit je zwei Frisuren. Bei Ausrichtung allein an den Augen fiel der geschätzte Kinnpunkt in 16 von 24 Durchläufen auf die Unterlippe. Nach zusätzlicher Ausrichtung an der Mundhöhe stimmten 264 von 264 Gruppenzuordnungen. Das ist eine Näherung für unterschiedliche Proportionen. Die reale Modkombination und Spielkamera sind damit nicht verifiziert.

## Was tatsächlich ausgeführt wurde

**Quellen und Vertrag mit Customize+** · Die lokale Release- und Entwicklungsfassung von Sculpt+ sowie die installierten Bibliotheken wurden mit den passenden Quellständen abgeglichen. Der Test lädt die echte CustomizePlus-DLL in einen isolierten .NET-Ladekontext. Er prüft die sieben verwendeten IPC-Signaturen und die internen Mitglieder der schreibgeschützten Konfliktprüfung. Die echten Konverter für Vorlagenformat 7, Profil-Datenobjekte und Rückexport verarbeiten synthetische Formen einschließlich einachsiger Änderungen und Kind-Transformationen. Für ältere Formate 4 bis 6 gibt es konstruierte Beispiele. Eine laufende Customize+-Instanz war dabei nicht beteiligt.

**Sitzung und Schutz** · Der echte Forma-Konstruktor wurde mit Dienstattrappen durchlaufen. Registrierung und Freigabe von Befehl, Ereignissen und IPC, die Versionssperre, fremde temporäre Vorschauen, ein geöffneter Vorlageneditor, geänderte Basisdaten, unbekannte Rückgabecodes, fehlende IDs, erneute Bereinigung, Figurenwechsel, A/B und Notfall-Reset wurden kontrolliert. Die IPC-Aufrufe zur eigentlichen Anzeige und Entfernung wurden simuliert. Ein Test prüft den Reset vor dem ersten Framework-Update.

**Eingabe und Layout** · Die Tests erzeugen mit den lokalen Dalamud-Bindings und `cimgui.dll` einen eigenen ImGui-Kontext. Maus- und Tastaturereignisse wählen Modi, Bereiche, Ebenen und Regler aus. Ein künstliches gewichtetes Mesh führt durch die Fensterlogik bis zum simulierten IPC-Aufruf. Die Bildschirmbilder stammen aus den ImGui-Zeichenlisten mit Systemschriften und einem lokalen Symbolfont. Der Browserbericht zeigt 128 Ansichten, darunter 54 für die Einrichtung der drei Apps.

**Modellverarbeitung** · Lumina liest Originaldaten direkt aus SqPack. Weitere Dateien kommen von der lokalen Modablage. Zusätzlich zur Einzelprüfung wurden Modellgruppen über die produktive Vorverarbeitung eingelesen. In vier künstlichen Posen je Modell wurde das blockweise Auswählen mit einer separaten Berechnung über alle Dreiecke verglichen. Die zulässige Positionsabweichung beträgt 0,00001 Modelleinheiten. Geprüft wurde die Rechenmethode. Die reale Ruhepose der persönlichen Figur, Modkombination, Materialtransparenz, Kamera und Projektion des Spiels können abweichen.

**Clientstrukturen** · In eigens angelegten Testdaten mit den echten Typen von FFXIVClientStructs wurden zwei Teilskelette, Gesichtsansatz, Orientierung, Elternbeziehungen, Zusatz-Bones, defekte Rotationen und zyklische Elternbeziehungen geprüft. Eine synthetische Kamera prüft Fokus, Zoom, sieben wiederhergestellte Werte und Wechsel des Kameraobjekts. Es wurde keine Speicherstelle eines Spielprozesses gelesen oder verändert.

**Bearbeitung und Daten** · Die Prüfungen enthalten unter anderem 5.000 Rotationen einschließlich kritischer Winkel, Symmetrie, Mehrfachauswahl, Regler pro Seite, alle 66 Regler auf einem Referenzskelett, Masken, Glätten, Ebenenreihenfolge und Sperren. Speicherprüfungen in temporären Ordnern decken abgeschnittene Dateien, Wiederherstellung aus Sicherungen, Versionsgrenzen und die Ablehnung unbekannter neuerer Daten ab. Ein zweites Einlesen vor dem Beenden simuliert die Wiederaufnahme nach einem Abbruch.

**Umfang des Updates** · Der Testlauf schreibt seine Daten in eigene temporäre Verzeichnisse. Das Update betrifft ausschließlich die Forma-Programmdateien am bisherigen Entwicklungspfad. Im ZIP liegen weder fremde DLLs noch Originalmodelle oder Profile.

## Reproduzieren im Quellpaket

Starte PowerShell 7.2 oder neuer im entpackten Quellordner. Die Grundprüfung setzt lokale Dalamud-Referenzen voraus. Für die Oberflächentests werden zusätzlich `cimgui.dll`, die Segoe-UI-Schriften von Windows und `FontAwesomeFreeSolid.otf` aus den lokalen Dalamud-Ressourcen verwendet.

```powershell
./Build.ps1 -Screens -Package
```

Für den erweiterten Lauf sind der konkrete Customize+-Ordner, die Spielarchive und optional eigene MDL-Pfade erforderlich. Setze `FFXIV_GAME_DIR` auf das Spielverzeichnis, das den Ordner `sqpack` enthält. Das folgende Beispiel nutzt je eine Liste mit absoluten Pfaden für die allgemeinen Geometrietests und für Gesichtsmodelle mit der Endung `_fac.mdl`. Die Gesichtsprüfung zählt identische Dateiinhalte nur einmal.

```powershell
$cp = Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\CustomizePlus\2.2.1.3'
$sqpack = Join-Path $env:FFXIV_GAME_DIR 'sqpack'
$models = Get-Content -LiteralPath 'C:\Pfad\zu\meiner-modellliste.txt'
./Build.ps1 -CustomizePlus $cp -Sqpack $sqpack -Models $models -FaceList 'C:\Pfad\zu\gesichter.txt' -Pipe -Screens -Package
```

Die genaue Modellliste bleibt lokal, damit das Quellpaket keine privaten Modpfade enthält. Andere Eingabedateien oder ausgelassene Optionen ändern die Anzahl der Prüfungen. Die Testdateien `artifacts/build.log` und `artifacts/tests.log` enthalten die Einzelresultate. `-Package` überprüft die ZIP-Einträge durch erneutes Öffnen und Vergleichen mit ihren Eingabedateien. `artifacts/SHA256SUMS.txt` enthält die Prüfsummen der beiden Archive und der ausgelieferten DLL.

## Noch offen

Es fehlen eine tatsächliche Spielaufnahme und eine längere Sitzung mit der persönlichen Figur. Besonders wichtig sind das reale Zusammenspiel mit der geladenen Customize+-Instanz, die Wirkung einzelner Regler und Masken, die Mausweitergabe an die Spielkamera, tatsächliches Einfrieren und Freigeben der Animation, die Kopfansicht, Vorschaubilder, Wechsel von Ausrüstung und Gebiet sowie der Zustand nach dem Entladen. Die [Abnahmeliste](IN_GAME_TEST.md) beschreibt die erwarteten Ergebnisse.
