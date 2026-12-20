# Prüfprotokoll · Forma 1.0.1-dev

**20. Dezember 2026** · Privater Release-Build für Windows x64, .NET SDK 10.0.401, Dalamud 15.0.4.3 mit API 15, Customize+ 2.2.1.3 und Spielstand `2026.11.25.0000.0000`. Der Bericht bezieht sich auf den lokalen Prüflauf dieser Ausgabe. Das mit jedem Build erzeugte `validation.json` nennt den Hash der geprüften Assembly und die Prüfungen, die in diesem jeweiligen Lauf eingeschaltet waren.

## Ergebnis

| Gegenstand | Beobachtung |
|---|---|
| Kompilierung | 0 Fehler und 0 Warnungen bei vollständigem Release-Neubau der beiden Projekte |
| Automatisierter Testlauf | 1.445 bestandene Prüfungen, 0 fehlgeschlagene Prüfungen |
| Geometrie in Ruhepose | 3.460 von 3.460 gezielten Strahlen trafen Flächen mit normierten Gewichten |
| Simulierte Bewegung | 5.713 von 5.713 nächstliegenden Trefferpositionen stimmten mit einer unabhängig berechneten Referenz überein, darunter 375 Verdeckungen |
| Modellbestand | 18 Gesichtstypen nach Rasse und Geschlecht sowie 12 Ausrüstungsmodelle aus dem Spielarchiv und 14 lokale Moddateien |
| Gesichtsbereiche | 12.256 von 12.256 Treffern auf 112 Gesichtsdateien aus dem Spielarchiv und 325 lokal unterschiedlichen Moddateien. Bei 6.128 dieser Strahlen lag eine künstliche, an den Kopf gebundene Fläche vor der Haut. |
| Oberfläche | Sechs Modi und sieben Fensterbereiche, Deutsch und Englisch, 460 × 390, 550 × 780 und 720 × 850. Zwei Startzustände zusätzlich. |
| Bestehender Datenbestand | Der SHA-256-Vergleich über die 43 separat erfassten Programm- und Paketdateien ergab keine Inhaltsabweichung. |
| Ingame-Abnahme | Offen. Der zuvor geladene Entwicklungsbuild blieb unangetastet. 1.0.1 wurde separat erstellt und nicht in die laufende Sitzung geladen. |

Die Zahl der Tests bezeichnet einzelne Prüfbedingungen. Viele enthalten jeweils zahlreiche Messungen oder Eingaben. Sie ist keine Zahl realer Spielsitzungen.

## Was bei der Gesichtsauswahl geprüft wurde

- Die Tests bestimmen Hautpunkte aus der aktiven Geometrie jeder Datei. Sie zielen auf Iris, Brauen, Nasenrücken, beide Nasenseiten, Wangen, obere und untere Lippe sowie Kiefer. Für 427 Dateien mit neuerem Skelett sind es je 14 Punkte, für zehn ältere Gesichter je 15 mit den dortigen Augen- und Lid-Bones. Jede Position muss mit der normalen Auswahl und mit dem Filter **Ganzes Gesicht** die erwartete Gruppe treffen. Bei paarigen Zielen wird die Seite, bei den Lippen zusätzlich oben oder unten geprüft.
- Jede Messung läuft einmal ohne zusätzliche Geometrie und einmal mit einem großen, starr an `j_kao` gebundenen Viereck vor dem Gesicht. Bei der zweiten Messung muss der vorderste geometrische Treffer in allen Fällen tatsächlich **Kopf** sein. Das Ziel zum Bearbeiten muss trotzdem die richtige Gesichtspartie sein. Getrennte Tests prüfen verdeckende Hände, einen Treffer von hinten, gestaffelte Flächen im selben Mesh, Drehungen, Skalierung, Zoom und das Ausbleiben einer großflächigen Einfärbung.
- Die ImGui-Prüfung mit einem künstlichen Skelett klickt die Anatomiekarte an und zieht Nase, beide Augen, beide Wangen und beide Mundseiten mit 3 Prozent Nachbareinfluss. Sie überprüft Ziel, betroffene Bones, Rückgängig, Spiegelung, Mausrad, manuelle Trefferwahl und unveränderte Ausgangswerte des simulierten Profils. Ein Speicher- und Ladetest prüft die Beibehaltung der einzelnen Filter.
- Ein gesonderter Offline-Vergleich außerhalb des Buildskripts übertrug je elf ungefähre Positionen aus zwei Bildschirmaufnahmen auf sechs Beispielformen mit je zwei Frisuren. Bei Ausrichtung allein an den Augen fiel der geschätzte Kinnpunkt in 16 von 24 Durchläufen auf die Unterlippe. Nach zusätzlicher Ausrichtung an der Mundhöhe stimmten 264 von 264 Gruppenzuordnungen. Das ist eine Näherung für unterschiedliche Proportionen. Die reale Modkombination und Spielkamera sind damit nicht verifiziert.

## Was tatsächlich ausgeführt wurde

**Quellen und Vertrag mit Customize+** · Die lokale Release- und Entwicklungsfassung von Sculpt+ sowie die installierten Bibliotheken wurden mit den passenden Quellständen abgeglichen. Der Test lädt die echte CustomizePlus-DLL in einen isolierten .NET-Ladekontext. Er prüft die sieben verwendeten IPC-Signaturen und die internen Mitglieder der schreibgeschützten Konfliktprüfung. Die echten Konverter für Vorlagenformat 7, Profil-Datenobjekte und Rückexport verarbeiten synthetische Formen einschließlich einachsiger Änderungen und Kind-Transformationen. Für ältere Formate 4 bis 6 gibt es konstruierte Beispiele. Eine laufende Customize+-Instanz war dabei nicht beteiligt.

**Sitzung und Schutz** · Der echte Forma-Konstruktor wurde mit Dienstattrappen durchlaufen. Registrierung und Freigabe von Befehl, Ereignissen und IPC, die Versionssperre, fremde temporäre Vorschauen, ein geöffneter Vorlageneditor, geänderte Basisdaten, unbekannte Rückgabecodes, fehlende IDs, erneute Bereinigung, Figurenwechsel, A/B und Notfall-Reset wurden kontrolliert. Die IPC-Aufrufe zur eigentlichen Anzeige und Entfernung wurden simuliert. Ein Test prüft den Reset vor dem ersten Framework-Update.

**Eingabe und Layout** · Die Tests erzeugen mit den lokalen Dalamud-Bindings und `cimgui.dll` einen eigenen ImGui-Kontext. Maus- und Tastaturereignisse wählen Modi, Bereiche, Ebenen und Regler aus. Ein künstliches gewichtetes Mesh führt durch die Fensterlogik bis zum simulierten IPC-Aufruf. Weitere Fälle prüfen Tastenumbelegung, fehlenden Fokus, Chat, abgebrochene Mausbewegungen, gesperrte Oberflächen und den Notfallknopf. Die Bildschirmbilder wurden aus den ImGui-Zeichenlisten mit Systemschriften und einem lokalen Symbolfont gerendert. Das Spiel verwendet andere Titelschriften. Der Browserbericht zeigt 74 Ansichten aus den 80 regulären Aufnahmen. Vier zusätzliche Aufnahmen für die Gesichtsauswahl liegen im lokalen Testordner.

**Modellverarbeitung** · Lumina liest Originaldaten direkt aus SqPack. Weitere Dateien kommen von der lokalen Modablage. Zusätzlich zur Einzelprüfung wurden Modellgruppen über die produktive Vorverarbeitung eingelesen. In vier künstlichen Posen je Modell wurde das blockweise Auswählen mit einer separaten Berechnung über alle Dreiecke verglichen. Die zulässige Positionsabweichung beträgt 0,00001 Modelleinheiten. Geprüft wurde die Rechenmethode. Die reale Ruhepose der persönlichen Figur, Modkombination, Materialtransparenz, Kamera und Projektion des Spiels können abweichen.

**Clientstrukturen** · In eigens angelegten Testdaten mit den echten Typen von FFXIVClientStructs wurden zwei Teilskelette, Gesichtsansatz, Orientierung, Elternbeziehungen, Zusatz-Bones, defekte Rotationen und zyklische Elternbeziehungen geprüft. Eine synthetische Kamera prüft Fokus, Zoom, sieben wiederhergestellte Werte und Wechsel des Kameraobjekts. Es wurde keine Speicherstelle eines Spielprozesses gelesen oder verändert.

**Bearbeitung und Daten** · Die Prüfungen enthalten unter anderem 5.000 Rotationen einschließlich kritischer Winkel, Symmetrie, Mehrfachauswahl, Regler pro Seite, alle 66 Regler auf einem Referenzskelett, Masken, Glätten, Ebenenreihenfolge und Sperren. Speicherprüfungen in temporären Ordnern decken abgeschnittene Dateien, Wiederherstellung aus Sicherungen, Versionsgrenzen und die Ablehnung unbekannter neuerer Daten ab. Ein zweites Einlesen vor dem Beenden simuliert die Wiederaufnahme nach einem Abbruch.

**Unveränderter Bestand** · Der Vergleich erfasst die installierten Verzeichnisse von Sculpt+ und Customize+, den Sculpt+-Entwicklungsordner, die bisherigen Forma-Dateien in `bin/Release` und das entpackte Paket 1.0.0. Es wurden keine vorhandenen Profile, Plugin-Einstellungen oder Entwicklungspfade bearbeitet. Der Testlauf schreibt seine Daten in eigene temporäre Verzeichnisse. Im ZIP liegen weder fremde DLLs noch Originalmodelle oder Profile.

## Reproduzieren im Quellpaket

Starte PowerShell 7.2 oder neuer im entpackten Quellordner. Die Grundprüfung setzt lokale Dalamud-Referenzen voraus. Für die Oberflächentests werden zusätzlich `cimgui.dll`, die Segoe-UI-Schriften von Windows und `FontAwesomeFreeSolid.otf` aus den lokalen Dalamud-Ressourcen verwendet.

```powershell
./Build.ps1 -Screens -Package
```

Für den erweiterten Lauf sind der konkrete Customize+-Ordner, die Spielarchive und optional eigene MDL-Pfade erforderlich. Das folgende Beispiel nutzt je eine Liste mit absoluten Pfaden für die allgemeinen Geometrietests und für Gesichtsmodelle mit der Endung `_fac.mdl`. Die Gesichtsprüfung zählt identische Dateiinhalte nur einmal.

```powershell
$cp = Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\CustomizePlus\2.2.1.3'
$sqpack = Join-Path $env:FFXIV_GAME_DIR 'sqpack'
$models = Get-Content -LiteralPath 'C:\Pfad\zu\meiner-modellliste.txt'
./Build.ps1 -CustomizePlus $cp -Sqpack $sqpack -Models $models -FaceList 'C:\Pfad\zu\gesichter.txt' -Screens -Package
```

Die genaue Modellliste bleibt lokal, damit das Quellpaket keine privaten Modpfade enthält. Andere Eingabedateien oder ausgelassene Optionen ändern die Anzahl der Prüfungen. Die Testdateien `artifacts/build.log` und `artifacts/tests.log` enthalten die Einzelresultate. `-Package` überprüft die ZIP-Einträge durch erneutes Öffnen und Vergleichen mit ihren Eingabedateien. `artifacts/SHA256SUMS.txt` enthält die Prüfsummen der beiden Archive und der ausgelieferten DLL.

## Noch offen

Es fehlen eine tatsächliche Spielaufnahme und eine längere Sitzung mit der persönlichen Figur. Besonders wichtig sind das reale Zusammenspiel mit der geladenen Customize+-Instanz, die Wirkung einzelner Regler und Masken, die Mausweitergabe an die Spielkamera, tatsächliches Einfrieren und Freigeben der Animation, die Kopfansicht, Vorschaubilder, Wechsel von Ausrüstung und Gebiet sowie der Zustand nach dem Entladen. Die [Abnahmeliste](IN_GAME_TEST.md) beschreibt die erwarteten Ergebnisse.
