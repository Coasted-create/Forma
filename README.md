# Forma 1.0.1 · Privater Entwicklungsbuild

**Forma ist ein eigenständiger Live-Editor für die eigene FFXIV-Figur.** Die Form entsteht in bearbeitbaren Ebenen. Customize+ übernimmt die Darstellung im Spiel. Du kannst dieselbe Form mit der Maus, mit Kontrollpunkten und mit Reglern bearbeiten.

Der Build wurde lokal kompiliert und offline geprüft. Die Abnahme in FFXIV steht aus. Lies vor dem ersten Start die [kurze Ingame-Prüfung](docs/IN_GAME_TEST.md).

## Gesicht direkt bearbeiten

Wähle **Direkt → Anatomie → Ganzes Gesicht**. Zeige nacheinander auf Nasenrücken, Wange, Auge, Braue, Oberlippe, Unterlippe und Kinn. Die Beschriftung am Mauszeiger zeigt das nächste Ziel. Die Überschrift links zeigt den zuletzt ausgewählten Bereich. Ein kurzes Ziehen und `Strg+Z` eignen sich zum Ausprobieren.

- Klickst du im Gesichtsschema auf die Nase, kannst du nur deren Bereiche greifen. **Ganzes Gesicht** gibt alle Gesichtspartien wieder frei. **Alle Bereiche** schaltet die Körperauswahl wieder ein.
- **Nachbarn** steuert die Stärke der gemeinsamen Bearbeitung. Die Erkennung der Gesichtspartien arbeitet auch bei 0 Prozent und bei ausgeschaltetem Smart Sculpting. Für Änderungen an nur einer Seite schalte **Beide Seiten zusammen** aus.
- Mit `Strg` und Mausrad wechselst du zwischen überlappenden Zielen. Der gesamte Kopf bleibt bei **Alle Bereiche** verfügbar. Der Gesichtsfilter schützt vor einem versehentlichen Griff am Kopf.

Wenn bereits eine ältere Forma-Version läuft, beende zuerst die Vorschau mit `/forma stop`. Deaktiviere die alte Forma-Version, wechsle den bisherigen Entwicklungspfad zur neuen DLL und aktiviere nur diese eine Version. Der bisherige Ausgabeordner kann für die Rückkehr zur alten Version erhalten bleiben.

## In fünf Schritten zur ersten Form

1. Verwende den separaten Ordner `Forma-1.0.1-dev`. Wenn du das ZIP nutzt, entpacke es vollständig. Die Dateien `Forma.dll` und `Forma.json` müssen im selben Ordner bleiben.
2. Füge bei den experimentellen Einstellungen von Dalamud unter den Entwicklungspfaden den **genauen Pfad zur Forma.dll** hinzu. Aktiviere ausschließlich Forma als Entwicklungsplugin. Das Quellverzeichnis enthält auch Testausgaben und eignet sich nicht als Suchpfad. Bestehende Installationen brauchen keinen Austausch.
3. Melde dich mit deiner Figur in der normalen Spielwelt an. Customize+ muss aktiv sein. Schließe vor einer Bearbeitung andere aktive Vorschauen und den Vorlageneditor von Customize+. Eine erkannte fremde Vorschau lässt Forma unangetastet.
4. Öffne `/forma` und wähle **Live-Bearbeitung starten**. Stelle das Fenster neben deine Figur. Wähle **Regler**, probiere einen kleinen Wert für die Hüfte und halte `Alt` zum Vergleich. Wechsle zu **Direkt**, zeige auf den Nasenbereich und ziehe mit gedrückter `Strg`-Taste ein kleines Stück.
5. Mit `Strg+S` öffnest du die Vorlagen und springst zum Namensfeld. Gib einen Namen ein und drücke die Eingabetaste. Schließe anschließend mit `/forma stop`. Beim nächsten Öffnen kannst du den Entwurf wiederherstellen oder eine Vorlage laden.

**Notfall-Reset** über `/forma reset` beendet die Bearbeitung, fordert die Entfernung der eigenen temporären Vorschau an und schaltet das automatische Tragen für die aktuelle verfügbare Figur ab. Das gespeicherte Customize+-Profil und die Forma-Vorlagen bleiben erhalten. Bei einem ausstehenden Entfernen lass Forma geladen, bis die Erfolgsmeldung erscheint. Die ID wird bei einem IPC-Ausfall im laufenden Plugin für neue Versuche aufgehoben.

## Sechs gleichwertige Modi

| Taste | Modus | Einstieg |
|---|---|---|
| 1 | Direkt | Mit der linken Maustaste eine markierte Fläche greifen. Smart Sculpting bezieht passende Nachbarn ein. |
| 2 | Punkte | Nach Körperregion filtern. Mit `Strg` weitere Punkte auswählen und gemeinsam verschieben, drehen oder skalieren. |
| 3 | Präzision | Bone im Baum wählen. Achsen oder Ringe ziehen, Achsen sperren, lokale Werte eingeben oder Transformation kopieren. Für Griffe sind lokale, Körper- und Weltachsen verfügbar. |
| 4 | Pinsel | Ziehen, aufweiten, verkleinern, glätten, maskieren oder freigeben. Radius, Härte und Stärke bestimmen den Einfluss. |
| 5 | Regler | Nach Körperbereich suchen, Sterne setzen, Zahlen eingeben oder einzelne Regler zurücksetzen. Von 66 Reglern erscheinen die zum Skelett passenden. |
| 6 | Individuell | Zum Beispiel Flächen, Rotationsgriffe und Gesichtsregler gemeinsam anzeigen. Der Pinsel nutzt seine eigene Gewichtung. |

Beim Wechsel bleiben Figur, Kamera, Auswahl, Ebenen und Bearbeitungsverlauf gemeinsam. Unter **Einstellungen** kannst du Farbe, Sprache, Kürzel, Startmodus, Symmetrie, natürliche Grenzen und Anzeigen ändern. Standardmäßig merkt sich Forma den letzten Modus. Deaktiviere diese Option für einen festen Startmodus. Über die Titelleiste lässt sich das Fenster auf die Werkzeugleiste verkleinern.

| Eingabe | Wirkung |
|---|---|
| Linksklick und Ziehen | Auswählen und mit dem aktuellen Werkzeug formen |
| Mausrad über dem Ziel | Skalieren |
| `Strg` und Mausrad | Zwischen übereinanderliegenden Bereichen wechseln |
| `Umschalt` und Ziehen | Tiefe bei einer freien Verschiebung ändern |
| `Strg` und Ziehen | In Zehntelschritten arbeiten |
| Rechtsklick oder Rechtsziehen | Kontextmenü öffnen oder drehen |
| Doppelklick | Bereich fokussieren, wenn die Kamerasteuerung verfügbar ist |
| `Esc` | Laufende Geste abbrechen oder Auswahl aufheben |
| `Strg+Z` und `Strg+Y` | Rückgängig machen und wiederholen |
| `Alt` und `Alt+B`, jeweils halten | Ausgangszustand oder gewählte Vergleichsvorlage anzeigen |
| `Strg+M` | Symmetrie umschalten |
| `Alt+F` und `Alt+H` | Bewegung anhalten oder den gewählten Kontrollpunkt ausblenden |
| `Alt` und Pfeiltasten | Auswahl in kleinen Schritten verschieben |
| `Strg+Tab` | Kompaktansicht umschalten |
| `Strg+Umschalt+Ende` | Notfall-Reset |

Kürzel sind nur in einer aktiven Sitzung mit Fokus auf Forma oder einem aktiven Ziel verfügbar. Beim Schreiben im Chat oder in Textfeldern ist die normale Tastaturbedienung ausgesetzt. Die Belegung lässt sich unter **Einstellungen → Tastenkürzel** ändern. Im Zweifel funktioniert der Chatbefehl `/forma reset` unabhängig von der Tastenbelegung.

## Ebenen, Formen und Vergleich

- Unter **Ebenen** kannst du die Proportionen auf der ersten Ebene behalten und für das Gesicht eine zweite Ebene erstellen. Über Stärke und Sichtbarkeit vergleichst du den Einfluss. Die Sperre verhindert direkte Bearbeitung. Eine Maske schützt ausgewählte Bones bei weiteren Werkzeugbewegungen.
- Unter **Vorlagen** speichert **Neu speichern** eine weitere Form. **Als nächste Version speichern** bewahrt bis zu 20 frühere Versionen. Kategorie, Schlagwörter und Favoriten helfen beim Wiederfinden.
- **Laden** ersetzt die Editor-Ebenen, **Kombinieren** fügt Ebenen hinzu. Beides lässt sich rückgängig machen. Markiere für `Alt+B` zuerst eine gespeicherte Form über **A/B**.
- **Varianten** bietet Zufallsauswahl nach Regionen, Generationen, Spiegeln und Mischen. Beim Mischen entsteht eine eigene Ebene.
- **Verlauf** zeigt Bearbeitungen der Sitzung und lokale Sicherungen. Ein geänderter Entwurf wird etwa alle 1,5 Sekunden gesichert. Nach einem Absturz steht die letzte vollständig geschriebene Fassung zur Auswahl.
- **Kamera** enthält Ansichten, Zoom, Bewegung und die drehbare Kopfansicht. Die Schaltflächen für Gesichtsausdrücke lösen echte Spiel-Emotes aus. Andere Spieler in der Nähe können diese sehen.
- Die einzeln aktivierbare Funktion **Beim Anmelden anlegen** trägt eine Forma-Vorlage auch außerhalb der Bearbeitung. Sie ist standardmäßig aus. `/forma stop` lässt diese Wahl bestehen. `/forma reset` hebt sie für die aktuelle Figur auf.

## Datenaustausch und Speicherort

**Forma-Code kopieren** überträgt Ebenen, Masken, Regler und das berechnete Ergebnis. **Customize+-Vorlage exportieren** kopiert das zusammengeführte Ergebnis im Vorlagenformat 7. Diese Ausgabe enthält die einbezogenen Werte des Ausgangsprofils. Prüfe vor dem Weitergeben, welche Änderungen enthalten sind. Bilder und die lokale Charakter-ID gehören nicht zum Forma-Code.

**Form einfügen** liest die Zwischenablage. Unterstützt werden `FORMA2:`, Ergebnisse aus `SCULPT1:` und passende Customize+-Vorlagen der Versionen 4 bis 7. Importieren legt eine eigene Forma-Vorlage an. Wähle sie anschließend aus und lade sie. Nicht abbildbare oder beschädigte Werte werden abgewiesen. Fehlende Bones überspringt die Vorschau. Die Kompatibilität der älteren Vorlagen hängt vom enthaltenen Datenformat ab.

Die normalen Speicherorte unter `%APPDATA%\XIVLauncher\pluginConfigs` sind `Forma.json` für Bedienung und `Forma\characters\<Content-ID in Hex>\` für `library.json`, `recovery.json`, Sicherungen und optionale lokale Vorschaubilder. Beim Speichern ist der Gesichtsausschnitt als JPEG voreingestellt. Unter **Einstellungen → Vorschaubilder lokal speichern** lässt sich das abschalten. Der Ausschnitt kann auch sichtbare Umgebung enthalten. Es gibt keinen Upload.

## Voraussetzungen und Grenzen

- Windows x64, Dalamud API 15, .NET 10, Customize+ 2.2.1.3 mit IPC 6.4. Dieser Build wurde auf den Clientstand `2026.11.25.0000.0000` und die zugehörigen lokalen Bibliotheken begrenzt. Nach Updates kann eine neue Prüfung nötig sein.
- Bei Brio oder Ktisis bleiben Kamera und Animationssteuerung gesperrt, bis du sie bei inaktiven anderen Werkzeugen ausdrücklich für die Sitzung freigibst.
- Die Bearbeitung verändert das vorhandene Skelett. Fehlen verwertbare Modellgewichte oder eine passende Ruhepose, verwendet Forma anatomische Punkte. Die Fußzeile und **Kompatibilität und Leistung** zeigen den Zustand. Stark abweichende Mods, Kleidung und transparente Flächen können die Auswahl beeinflussen.
- Keine Bearbeitung anderer Figuren, kein GPose, kein separates Ganzkörperstudio. Die drehbare Kopfansicht ist als Teil des Live-Editors verfügbar.
- Customize+ bietet keine atomare Reservierung für Vorschauen. Verwende pro Figur jeweils nur einen aktiv schreibenden Editor. Einzelheiten stehen in der [Architektur](docs/ARCHITEKTUR.md).
- Beachte vor der Nutzung die [Hinweise des Spielbetreibers zu Drittanbieterwerkzeugen](https://na.finalfantasyxiv.com/lodestone/topics/detail/36c4d699763603fadd2e61482b0c5d56cb2e4547).

## Entwicklung

Im Quellpaket startet `./Build.ps1 -Ui -Package` mit PowerShell 7.2 oder neuer den Release-Build und die lokalen Prüfungen. Mit `-Screens` entsteht zusätzlich unter `artifacts/Forma-Vorschau.html` eine durchblätterbare Sammlung der offline gerenderten Testfenster. Die Referenzen kommen aus `DALAMUD_HOME` oder `%APPDATA%\XIVLauncher\addon\Hooks\dev`. Das [Prüfprotokoll](docs/PRUEFPROTOKOLL.md) beschreibt den zusätzlichen Abgleich mit den installierten Bibliotheken und Modelldateien. Der Build schreibt seine Ergebnisse unter `artifacts` und registriert kein Plugin.

Forma basiert auf Sculpt+ von Coasted-create und Mitwirkenden. Für Quellcode, Bone-Tabelle und Änderungen gelten die Hinweise in [LICENSE](LICENSE) und [NOTICE](NOTICE).
