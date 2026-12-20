# Forma · Technik und Abgrenzung

## Basis des Forks

Die Arbeitskopie stammt aus [Sculpt+ 0.2.2](https://github.com/Coasted-create/SculptPlus/tree/c6d5782c3507ed1cf830ecb66349d6b2c251cd3c) von Coasted-create und Mitwirkenden. Der installierte Release-Stand war die Basis. Der abweichende [Entwicklungsstand](https://github.com/Coasted-create/SculptPlus/tree/80edee76a48994bc0358971875bfe10b6b9e9d5e) wurde getrennt behandelt. Unveränderte historische Projekthinweise liegen im Quellpaket unter `docs/upstream`. Die früheren Veröffentlichungsabläufe sind dort als Text archiviert. Es gibt keine automatische Veröffentlichung.

Der Projektname, die Assembly, der Dalamud-Name, der Befehl, die Ressourcen, die Einstellungen, der Datenordner und die angebotenen IPC-Kanäle heißen Forma. Das Projekt verwendet .NET 10, x64, API 15 und die vorhandenen Dalamud-Bibliotheken. Die Skalierungsengine bleibt [Customize+ 2.2.1.3](https://github.com/Aether-Tools/CustomizePlus/tree/ff7336169bb176e02b46374eccc136e74ae1c2c7). Die Dokumente `LICENSE` und `NOTICE` enthalten die Lizenz und Urheberhinweise einschließlich der Bone-Tabelle.

## Stand der Entwicklung

| Phase | Ergebnis im Entwicklungsbuild | Nachweis |
|---|---|---|
| 0.1 | Eigene Identität, `/forma`, Begrenzung auf die lokale Spielfigur, temporäre Vorschau, Aufräumen | Build, Registrierung mit Dienstattrappen, echte DLL-Verträge, simulierte Vorschauen |
| 0.2 | Getrennte Umgebung, Darstellungsfläche, Bearbeitung, Dokument, Speicherung und UI | Konstruktion und Freigabe mit Dienstattrappen, ImGui-Fenster |
| 0.3 | Direkte Flächenauswahl, Glanzlicht, anatomische Ersatzauswahl, Punkte und Mehrfachauswahl | Modelldateien, Referenzberechnung, Eingabetests |
| 0.4 | Griffe, Ringe, Achsen, Zahlenfelder, Zusatz-Bones, Regler und Favoriten | Transformations- und Fenstertests |
| 0.5 | Pinsel und individuelle Kombination der Werkzeuge | Gewichtung, Masken, Glätten, Eingaben |
| 0.6 | Anatomische Gruppen, Nachbarn, Seitentrennung, natürliche Grenzen | Referenzskelett und kontrollierte Testposen |
| 0.7 | Ebenen, Stärke, Reihenfolge, Verlauf, Wiederherstellung | Dokument- und Sitzungstests |
| 0.8 | Bibliothek je Figur, Versionen, Galerie, Metadaten, Austausch und A/B | Speicherprüfungen, Konvertierung mit Customize+, ImGui |
| 0.9 | Versionssperren, Konflikterkennung, begrenzte Aktualisierungsrate, Laufzeitanzeigen | Fehlerfälle, Messungen mit lokalen Modellen, synthetische Clientstrukturen |
| 1.0 | Privater Live-Editor mit allen sechs Modi | Offline geprüft. Die [Abnahme im Spiel](IN_GAME_TEST.md) ist offen. |
| 1.0.1 | Gesichtspartien im Direktmodus sowie im Pinsel und bei individuellen Flächenwerkzeugen | Getrennte Treffer für Kopf und Haut, anatomische Filter und Auswahltests an Spiel- und Modmodellen |

## Sichere Vorschau

`Plugin.CurrentActor` prüft Anmeldung, Spielzustand, lokale Content-ID, Objektadresse und Index 0. Während GPose, Charaktererstellung, Abmeldung, Gebietswechseln oder erkannten Zwischensequenzen wird kein neuer Bearbeitungsvorgang für eine Figur begonnen. Ein Wechsel der Identität beendet die laufende Sitzung. Eine ausdrücklich zum Tragen vorgemerkte Form gilt nur für die entsprechende Figurenbibliothek.

Im untersuchten [ProfileManager](https://github.com/Aether-Tools/CustomizePlus/blob/ff7336169bb176e02b46374eccc136e74ae1c2c7/CustomizePlus/Profiles/ProfileManager.cs#L436-L575) ersetzt `AddTemporaryProfile` ein bereits vorhandenes passendes temporäres Profil. `GetActiveProfileByActor` lässt temporäre Profile aus. Auch das allgemeine Standardprofil kann in der öffentlichen Abfrage fehlen. Eine leere Antwort allein ist daher keine Erlaubnis, eine Vorschau zu setzen.

1. `CustomizePlusIpc` prüft, dass genau ein geladenes Customize+ und IPC 6.4 verfügbar sind. Der Adapter liest über `General.GetApiVersion`, `General.IsValid`, `Profile.GetActiveProfileIdOnCharacter`, `Profile.GetByUniqueId` und bei Bedarf `Profile.GetTemplates` im Namensraum `CustomizePlus`.
2. `ProfileObserver` liest über .NET-Reflection den vorhandenen Dienst der exakt bekannten Assemblies. Geprüft werden der aktive Vorlageneditor, die tatsächliche Identität und der temporäre Eintrag, auch wenn dieser ausgeblendet ist. Die Abfrage der wirksamen Profile deckt das allgemeine Standardprofil ab. Unbekannte oder mehrdeutige Zustände sperren das Schreiben. Der Zugriff auf interne Typen ist versionsgebunden.
3. `TemporaryProfileManager` vergleicht Figur, aktive Basis-ID, gespeicherten seriellen Inhalt und Besitz der Vorschau vor jeder Änderung. Er kontrolliert die bestätigte ID erneut nach der Änderung und überprüft die Basis auch ohne Mausbewegung etwa alle 500 ms. Der einzige Aufruf zum Anwenden ist `CustomizePlus.Profile.SetTemporaryProfileOnCharacter`.
4. Eine Vorschau wird ausschließlich mit der von Customize+ bestätigten GUID über `CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId` entfernt. Das gilt auch beim Halten von `Alt`, beim Schließen und bei Fehlern. Scheitert das Entfernen, bleibt die ID bis zum späteren Erfolg im laufenden Plugin. Ein neuer Bearbeitungsstart wird bei ausstehendem Aufräumen blockiert.
5. Die vormals vorhandene Umschaltung dauerhaft gespeicherter Customize+-Templates ist aus dem Schreibpfad entfernt. Die Einstellungen zeigen die Vorlagen schreibgeschützt an. Der Export kopiert Daten in die Zwischenablage. Es gibt keine Übernahme aus den installierten Sculpt+-Konfigurationen ohne expliziten Import.

**Restgrenze** · IPC 6.4 hat keinen atomaren Aufruf, der nur bei unveränderter vorheriger Profil-ID schreibt. Die Lücke zwischen letzter Prüfung und Anwendung lässt sich allein im Fork nicht vollständig schließen. Ein konkurrierendes Plugin, ein Verbindungsabbruch genau beim Schreiben oder ein unerwartetes Entladen kann die sichere Rücknahme verhindern. Ohne bestätigte eigene ID löscht Forma keine Vorschau. Darum beim Test keine parallelen schreibenden Editoren verwenden.

## Versionen und Lebenszyklus

| Prüfung | Erwarteter Wert |
|---|---|
| `ffxivgame.ver` neben dem Prozess | `2026.11.25.0000.0000` |
| FFXIVClientStructs MVID | `cfd419eb-aaa1-42d9-9bb4-9a80b8bbe038` |
| CustomizePlus MVID | `03526fd5-f2de-4ab4-a110-2e53140511d3` |
| ECommonsLite MVID im selben Ladekontext | `402f3040-f3a5-47d6-b4dd-6242e94d3194` |

MVID bezeichnet die Modulkennung des konkreten .NET-Builds. Eine neue Datei mit derselben sichtbaren Versionsnummer kann eine andere Kennung haben. Nach Updates müssen die Datenstrukturen und Verträge erneut geprüft werden. Der allgemeine Versionswert im Manifest erlaubt die Anzeige der Kompatibilitätsmeldung.

Das Hauptfenster, der Befehl, die IPC-Anbieter und die Ereignisabonnements werden beim Entladen abgemeldet. Ein ausbleibender UI-Aufruf über etwa 2,5 Sekunden beendet die aktive Sitzung. Kamerawerte gehen an das zuvor identifizierte Kameraobjekt zurück. Die Geschwindigkeitssteuerung wird beim ersten tatsächlichen Einsatz angefordert und beim Freigeben abgeschaltet. Für Animationen werden die vorherigen Werte der Figur und ihrer einzelnen Animationsspuren erfasst. Eine verschwundene Figur wird nicht über eine alte Adresse beschrieben.

## Bearbeitungsweg

- `IEditorEnvironment` liefert das Skelett, den Speicherort und die Steuerung der Sitzung. `IEditorViewport` trennt Mausstrahl, Projektionsfunktion und Eingabestatus. Die ausgelieferte Umgebung ist das Live-Spiel. Diese Schnittstellen erlauben später separate Ansichten.
- `LiveModels` erfasst Pfade der tatsächlich geladenen Modelle sowie Attribut- und Formmasken. `LiveSurface` lässt Modelldateien im Hintergrund einlesen und auswerten. Eingelesen werden das lokale Spielarchiv oder absolute lokale MDL-Dateien. Die Anwendung schreibt keine Modelldateien.
- `SurfacePicker` unterteilt Dreiecke räumlich. Bei der Auswahl werden die betroffenen Eckpunkte entsprechend ihren Bone-Gewichten an die momentane Pose angepasst. Der Treffer liefert Position, Tiefe und aus den drei Eckpunkten interpolierte Gewichte. Eine Rückprojektion überprüft die Position. Die Hervorhebung folgt bis zu 160 benachbarten Dreiecken pro Ziel. Übergroße Dreiecke außerhalb des lokalen Radius bleiben ungetönt.
- `SurfaceTargets` erhält die Treffertiefe je Mesh und unterscheidet bei Kopftreffern zusätzliche Gesichtseinflüsse. Aus der vorderen Gesichtsschicht werden lokale Kontrollen vor den tragenden Kopf-Bones angeboten. Bei ähnlichen Gewichten wird die Entfernung zum bewegten Hautpunkt berücksichtigt. Eine Hand vor dem Gesicht begrenzt die Suche. Mit `Strg` und Mausrad lassen sich die weiteren erlaubten Ziele wählen. Die Taste ist umbelegbar.
- Bei starr an den Kopf gebundenen Flächen prüft Forma den Abstand wirklicher Gesichtspunkte zum Mausstrahl. Der Augenabstand bestimmt die Reichweite in Modellkoordinaten. Ein solcher Treffer erhält nur einen Lichtkreis. Die Lage der Hautpunkte berücksichtigt die Dreiecksfläche, damit die vielen kleinen Dreiecke an Zähnen oder Augen die Auswahl weniger verzerren. Für nicht geladene Modelle bleibt die Punktprojektion verfügbar.
- Die Anatomieauswahl gilt für Mausziele und mitbewegte Nachbarn. Im Direktmodus bleiben automatisch verknüpfte Gesichts-Bones im gewählten anatomischen Bereich. Das Werkzeug kann nur vorhandene Bones bewegen. Eine vollständig starre Modoberfläche ohne passende Hautgewichte kann daher trotz richtig erkanntem Ziel unverändert bleiben.
- Die Grenzen betragen 32 MiB pro Modelldatei und 128 MiB je Modell-Ladevorgang, höchstens 450.000 Eckpunkte und 800.000 Dreiecke im Flächenwähler. Ein Abgleich der geladenen Modelle erfolgt in der Regel alle 1,2 Sekunden. Bei fehlenden Bindungen oder ungültiger Ruhepose greifen die anatomischen Punkte. Kleidung, LOD, Materialtransparenz und abweichende Mod-Skelette können die Genauigkeit beeinflussen.
- `SmartSculptService` kombiniert anatomische Zuordnungen, Oberflächenanteile und Nachbarschaft. `BrushEngine` verwendet Radius, Härte, Stärke, Maske und das aktuelle Werkzeug. Spiegelpaare werden einmal pro Änderung verarbeitet. Die Auswirkung bleibt durch das vorhandene Skelett und die Customize+-Transformationen begrenzt.
- `EditorModeManager` wechselt die Werkzeuge. `Sculptor` hält das gemeinsame Dokument. `LayerComposer` addiert Verschiebungen, verkettet Rotationen per Quaternion und multipliziert Skalierungen entsprechend der Ebenenstärke. Diskrete Vererbungsoptionen greifen ab 50 Prozent. Natürliche Grenzen sind anfangs aktiv. Zusätzliche feste Begrenzungen schützen vor extremen Werten.
- `EditorSession` bündelt Änderungen und sendet höchstens alle 50 ms eine veränderte Vorschau. Die normale Änderung enthält die Basis und die momentan verwendbaren Ergebnisse. Masken und Ebenen gehören zur Forma-Datei.

## Eigene Daten und Dienste

Eine Forma-Sitzung enthält bis zu 32 Ebenen und 100 Rückgängig-Schritte mit begrenztem Speicher. Die Bibliothek hält bis zu 1.000 Formen und je 20 frühere Versionen. Bis zu 24 Sicherungspunkte stehen zusätzlich zur letzten Entwurfsdatei bereit. Entwürfe werden bei Änderungen nach etwa 1,5 Sekunden, weitere Sicherungen etwa alle drei Minuten sowie bei manuellem Speichern oder Beenden geschrieben. Identische Folgestände werden übersprungen.

Die Dokumentversion ist 2. Ältere unterstützte Forma-Daten werden beim Einlesen umgewandelt. Unbekannte neuere Versionen sperren das Laden. Speichern verwendet eine temporäre Datei im Zielverzeichnis und atomaren Austausch mit `.bak`. Bei der Wiederherstellung bleibt ein defekter Hauptstand als `.damaged` erhalten. Ein defekter Hauptstand und eine defekte Sicherung werden nicht durch leere Vorgaben ersetzt.

Für eine lokale Integration gibt es `Forma.ApiVersion` mit Rückgabewert 1, `Forma.GetShapes` und `Forma.GetWornShape`. Die Aufrufe `Forma.WearShape(string)` und `Forma.TakeShapeOff` liefern einen booleschen Status. Schreibende Aufrufe erfordern eine explizite Freigabe in den Einstellungen, den Framework-Thread und eine geschlossene Bearbeitung. Eine automatische Outfitzuordnung sowie zusätzliche Plugin-Integrationen sind spätere Erweiterungen.
