# Forma 2.3.2 · Entwicklungsbuild

## Install via Dalamud

Enable **Customize+** first. In `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, paste this URL, press **+**, enable the entry and save.

```text
https://raw.githubusercontent.com/Coasted-create/FormaPlugins/main/repo.json
```

Open `/xlplugins`, search for **Forma**, install it and run `/forma`. For automatic updates, right-click the installed plugin and select **Always auto-update**. Disable any development copy before installing from the repository. This feed also includes [Forma Closet](https://github.com/Coasted-create/FormaCloset), which can be installed independently.

This development build targets Dalamud API 15, game version `2026.11.25.0000.0000` and Customize+ 2.2.1.3. End a preview with `/forma stop`. See [release publishing](scripts/README.md) for feed maintenance.

**Forma ist ein eigenständiger Live-Editor für die eigene FFXIV-Figur.** Die Form entsteht in bearbeitbaren Ebenen. Customize+ übernimmt die Darstellung im Spiel. Du kannst dieselbe Form mit der Maus, mit Kontrollpunkten und mit Reglern bearbeiten.

Die Abnahme in FFXIV steht aus. Lies vor dem ersten Start die [kurze Ingame-Prüfung](docs/IN_GAME_TEST.md).

## Reference images in 2.3.2

Open **Camera → Match a reference**. Select **Browse files**, drag a single JPG or PNG from Explorer onto the left pane, or copy a picture and click **Paste image**. **Ctrl+V** works while this window has focus. You can also paste a local path and press Enter. Files may be up to 16 MB. A screenshot from **Win+Shift+S** works directly from the clipboard.

For a nose comparison, start with two straight-on views. Click **Capture current view** for your character. In each picture click the two pupil centres, then the outer edges of the nostrils. The eye spacing sets the scale. Review the nose-width suggestion, choose a strength and press **Try on a new layer**. No adjustment is applied until you choose it. See **How it works** for the body workflow.

## Body Studio fix in 2.3.1

The studio excludes the game's low-detail duplicate body. Shared equipment is fitted to the character's skeleton before posing, picking and measurement. **Camera → Open body studio → Parts** lets you inspect individual pieces. A hidden piece can include skin. **Show all** restores the preview. Neither action changes your outfit.

## New in 2.3

This development build combines the 1.7–2.3 milestones. Keep the existing Dalamud path. After a reload, open `/forma` and choose **Restore draft** to continue a previous session. Open the **AI** setup again to prepare the new version of the Codex or Claude workspace. Existing projects keep their old tools. For Claude Desktop use the setup button and restart the app.

| What you want to do | Where to start |
|---|---|
| Refine a previous edit | **Layers → Allow assistant to refine this layer** for a restored or manually changed assistant layer. New assistant edits can be refined within this session. Each change supports undo. |
| Compare proposals | Ask for two to four variations, then choose one in **Layers → Compare variations**. Under **Settings → Style and protected features**, select styles, enter custom guidance or mask areas. Masks also constrain manual tools. |
| Compare portraits | Enable face sharing and automatic angles. Ask for the same feature and angle before and after the edit. The client reports whether it reused the lens. Front, both three-quarter views and both profiles are supported. |
| Review changes | **Camera → Character review** shows joint distances, left/right differences and stacked edits. Scan for intersections and pin widths, then scan again in the same pose. The scan lists geometric crossings between meshes, including intentional seams. Expressions are measured over six seconds using available skin landmarks. |
| Inspect the entire model | **Camera → Open body studio** shows a live clay preview. Drag to orbit, use the wheel to zoom and middle-drag to pan. Change the light, backdrop and arm pose without changing the in-game animation. |
| Work from a photo | **Camera → Match a reference**. Load a local JPG or PNG and capture the current character from the front. Mark the same pairs of points in both images, starting with pupil spacing or total height. Review the suggested slider changes, choose a strength and try them on a new layer. The fit is approximate and uses the available rig. These two pictures stay local. |
| Sculpt one area | Pick a feature in **Direct** or **Sculpt**, then use **Isolate surface**. Check symmetry before dragging. **Pinch**, **Spread** and **Relax** augment the brushes. Select **Feature** to keep lids and lips separate. |
| Reuse one feature | Choose a **Save scope** in **Presets**, or select a full preset and open **Mix a feature**. Choose the grid icon for larger pictures. Compare historical versions with the live preview via **Compare versions** and hold **A/B**. |

## Quick start · Codex, Claude Code and Claude Desktop

1. Extract **Forma-2.3.2-dev.zip** in full. Enable Customize+ 2.2.1.3 and add the exact path to `Forma.dll` to Dalamud’s development plugin paths. Keep only one copy active. The assistant uses PowerShell 7 and a local app under the same Windows account.
2. In the normal game world, open `/forma`, choose **Start live editing** or **Restore draft**, then click **AI** on the toolbar or **Settings → AI Assistant setup**. Choose your app. Enable **Assistant · automatic previews this session** for edits. Face, full body and automatic camera access are optional. Forma checks the local connection automatically.
3. Use the button for your app. Review any project trust and Forma MCP approval prompts yourself.

| Button | What happens |
|---|---|
| **Open Codex** | Opens a [local chat](https://learn.chatgpt.com/docs/app/commands) in the prepared project with an unsent status prompt. If the desktop app is missing, Forma tries the Codex CLI. |
| **Open Claude Code** | Opens an interactive terminal in the prepared folder. You send the first message. |
| **Install in Claude Desktop** | Backs up an existing config and adds the `forma` server. A conflicting entry is preserved. Fully quit and reopen Claude Desktop yourself. |

Send “Call `forma_status` and report my permissions.” Forma shows the first client request separately from its local check. **Manual setup** lets you copy the folder path, example configuration or starter prompt. **Disconnect** revokes session access and leaves the editor open.

**Privacy and sharing.** Apps running under your Windows account can use any permissions you enable for this session. Requested views can include nearby players and game UI and may reach the AI service. Share the original release ZIP only. Keep your generated workspace, drafts and profiles private.

## Save a preset to Customize+

Under **Presets**, select a saved shape, choose **Create C+ template**, enter a new name and confirm. Look for it in Customize+ → Templates. This copies the entire saved snapshot, including the starting proportions. It leaves the active profile and existing templates alone. If you want to wear it later, stop the Forma preview and use the new template on its own in a separate Customize+ profile to avoid doubling the original adjustments.

Direct creation uses the internal template manager of the verified Customize+ 2.2.1.3 build. Close the Customize+ template editor first. If unavailable, choose **Copy preset for Customize+** and use the clipboard import button under Customize+ → Templates.

## KI-Assistent einrichten

Öffne `/forma`, wähle **Live-Bearbeitung starten** oder **Entwurf wiederherstellen** und gehe zu **Einstellungen → KI-Assistent einrichten**. Wähle auf derselben Seite deine App und die gewünschten Freigaben. Für Änderungen brauchst du **Assistent · automatische Vorschau für diese Sitzung**. Forma prüft die lokale Verbindung automatisch.

Klicke auf **Codex öffnen** oder **Claude Code öffnen**. Bei **In Claude Desktop einrichten** ergänzt Forma die Konfiguration nach einer Sicherung. Starte Claude Desktop danach vollständig neu. Prüfe die Projekt- und Serverfreigaben selbst. Sende die Anfrage für `forma_status` und probiere dann „Mach die Nase etwas schmaler und lass den Mund unverändert“. Neue Vorschläge erhalten eigene Ebenen. Der Assistent kann freigegebene Ebenen nachbearbeiten. **Rückgängig** entfernt den letzten Schritt. **Trennen** beendet alle Freigaben und lässt den Editor offen. [Einrichtung und Fehlerhilfe](docs/CHAT.md)

**Zum Weitergeben** eignet sich das unveränderte Paket `Forma-2.3.2-dev.zip`. Jeder erstellt auf dem eigenen Rechner einen eigenen Arbeitsordner. Behalte deinen Arbeitsordner, deine Entwürfe und deine Profile für dich.

## Ansichten im Chat

Aktiviere **Einstellungen → Gesicht auf Anfrage zeigen**. Optional gibt **Auch die ganze Figur zeigen** die Ganzkörperansicht frei. Zeige auf die Option, um den Rahmen zu prüfen. Du kannst im Chat um eine Ansicht bitten, ohne ein Bild anzuhängen. Alle Freigaben gelten nur für die laufende Sitzung. Der Spielausschnitt kann auch andere Figuren und die Spieloberfläche zeigen.

Für die aktuelle Ansicht (`Current`) wählst du den Bildausschnitt immer selbst. Das gilt auch für die Freikamera von [Cammy](https://github.com/UnknownX7/Cammy), die du unter **Kamera** starten und beenden kannst. Beende sie vor einer automatischen Kamerafahrt. [Details und Zugriffsrechte](docs/CHAT.md).

Für eine der acht festen Ganzkörperansichten aktiviere zusätzlich **Automatische Kamerawinkel erlauben**. Bitte im Chat etwa um eine Rückansicht. Ist die Figur zu klein oder zu nah, passt Forma vorübergehend Sichtfeld und Neigung an und erhöht bei Bedarf den Kameraabstand. Nur wenn die ganze Figur ins Bild passt und der Ausschnitt gültig ist, entsteht eine Aufnahme. Danach stellt Forma die Kamera zurück. Ziehen mit der Maus bricht die Kamerafahrt ab. Dein eigener Zoom hat Vorrang.

## Neuerungen in 2.3

- **Einstellungen → Stil und geschützte Partien** kombiniert Stilvorgaben und Masken. Unter **Ebenen** kannst du eine ältere Assistentenebene zur Nachbearbeitung freigeben. Bitte im Chat um zwei bis vier Varianten und wähle anschließend eine davon aus.
- **Kamera → Figur prüfen** zeigt asymmetrische Änderungen und mehrfach bearbeitete Stellen. Suche Überschneidungen und merke dir die Breiten für einen zweiten Durchlauf mit derselben Pose. Nähte und Haare können sich absichtlich überschneiden. Für die Mimikmessung brauchst du Oberflächenpunkte und eine laufende Animation.
- **Kamera → Ganzkörperstudio öffnen** zeigt ein drehbares Tonmodell mit Licht, neutralem Hintergrund und drei Armhaltungen. Ziehen dreht, die mittlere Maustaste verschiebt, das Mausrad zoomt.
- **Kamera → Referenz angleichen** verwendet ein lokales Foto und eine aktuelle Frontalansicht. Markiere in beiden Bildern zuerst die Pupillenmitten oder die Strecke vom Scheitel zur Sohle. Markiere dann die gewünschten Strecken in der angezeigten Reihenfolge. Prüfe die Vorschläge und übernimm sie mit einstellbarer Stärke auf eine eigene Ebene.
- **Direkt** und **Pinsel** bieten nach der Auswahl **Fläche isolieren**. Spiegelung bleibt aktiv. Beim Pinseln begrenzt **Partie** die Wirkung etwa auf ein einzelnes Lid. **Verbunden** berücksichtigt angrenzende Gelenke.
- **Vorlagen** bietet einen Speicherumfang, ein Bilderraster, einen Vergleich früherer Versionen und das Mischen einzelner Partien. Ein Teilpreset enthält nur gespeicherte Werte der gewählten Partie. Das gilt auch beim Erstellen einer neuen Customize+-Vorlage.

## Gesicht direkt bearbeiten

Wähle **Direkt → Anatomie → Ganzes Gesicht**. Zeige nacheinander auf Nasenrücken, Wange, Auge, Braue, Oberlippe, Unterlippe und Kinn. Die Beschriftung am Mauszeiger zeigt das nächste Ziel. Die Überschrift links zeigt den zuletzt ausgewählten Bereich. Ein kurzes Ziehen und `Strg+Z` eignen sich zum Ausprobieren.

- Klickst du im Gesichtsschema auf die Nase, kannst du nur deren Bereiche greifen. **Ganzes Gesicht** gibt alle Gesichtspartien wieder frei. **Alle Bereiche** schaltet die Körperauswahl wieder ein.
- **Nachbarn** steuert die Stärke der gemeinsamen Bearbeitung. Die Erkennung der Gesichtspartien arbeitet auch bei 0 Prozent und bei ausgeschaltetem Smart Sculpting. Für Änderungen an nur einer Seite schalte **Beide Seiten zusammen** aus.
- Mit `Strg` und Mausrad wechselst du zwischen überlappenden Zielen. Der gesamte Kopf bleibt bei **Alle Bereiche** verfügbar. Der Gesichtsfilter schützt vor einem versehentlichen Griff am Kopf.
- In **Direkt** leuchtet die ganze Partie entlang ihrer Form auf. Nasenrücken und beide Nasenflügel bilden eine Fläche. Oberlippe, Unterlippe und jedes Lid haben eigene Konturen. Beim Ziehen bearbeitest du weiter den gewählten Kontrollpunkt mit deinen Einstellungen für Spiegelung und Nachbarn. Im Pinselmodus zeigt die Fläche den Pinselradius.
- Unter **Einstellungen → Darstellung → Deckkraft der Hervorhebung** lässt sich die Deckkraft von 0 bis 100 Prozent einstellen. Die Voreinstellung ist 36 Prozent. Bei 0 Prozent bleiben Auswahl, Beschriftung und Pinselränder aktiv.
- Klicke eine Gesichtspartie an und öffne **Feinjustierung**. Wähle die einzelne Kontrolle aus der Liste und stelle die Schrittweite zwischen 0,05 und 2 mm ein. Die vier Pfeile verschieben parallel zum Bildschirm. **Zur Kamera** und **Von der Kamera weg** ändern die Tiefe. Wiederholte Schritte in dieselbe Richtung lassen sich gemeinsam rückgängig machen.

## Gesichtsstudio und Kamera

Über **Kamera → Gesichtsstudio öffnen** erscheint dein Kopf als drehbares Tonmodell. Mit **Licht** wählst du weiches Licht, Seitenlicht oder Licht von oben. Richtung, Höhe, Aufhelllicht und Hintergrund sind einzeln einstellbar. Die Beleuchtung gilt nur im Studio. Ziehen an der Haut bearbeitet die laufende Vorschau deiner Figur. **Einpassen** zentriert den Kopf bei gleichbleibendem Winkel.

Mit **Kamera → Gesicht einpassen** richtest du die Spielkamera auf das Gesicht. Ein Rechtsklick behält den Blickwinkel bei. **Ansicht merken** und **Abrufen** speichern innerhalb der Sitzung eine Perspektive. **Normale Kamera** stellt die Ausgangsansicht wieder her und löscht die gemerkte Perspektive.

## Vorhandenen Entwicklungspfad behalten

Für ein Update am gleichen Ort bleibt der Dalamud-Eintrag erhalten. Beende eine laufende Vorschau mit `/forma stop`. Sichere den bisherigen Build außerhalb des überwachten Ordners und aktualisiere die Dateien im eingetragenen Verzeichnis. Bei aktivierter automatischer Aktualisierung lädt Dalamud Forma nach einer Änderung der DLL neu.

## Manuelle Installation und erste Schritte

1. Für eine Erstinstallation entpacke das ZIP `Forma-2.3.2-dev.zip` vollständig. Die Dateien `Forma.dll` und `Forma.json` müssen im selben Ordner bleiben.
2. Registriere bei den experimentellen Einstellungen von Dalamud unter den Entwicklungspfaden einmalig den **genauen Pfad zur Forma.dll**. Aktiviere nur eine Forma-Version. Das Quellverzeichnis enthält auch Testausgaben und eignet sich nicht als Suchpfad.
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
- Für die direkte Übernahme wähle eine gespeicherte Form und **C+-Vorlage erstellen**. Gib einen neuen Namen ein und bestätige. Die Vorlage enthält die gespeicherten Ausgangsproportionen. Ein bestehendes Profil bleibt unverändert. Verwende die Vorlage am besten allein in einem separaten Profil. Schließe vorher den Vorlageneditor von Customize+. Der Direktimport gilt für die geprüfte Version 2.2.1.3. Als Alternative bleibt der Import über die Zwischenablage.
- **Laden** ersetzt die Editor-Ebenen, **Kombinieren** fügt Ebenen hinzu. Beides lässt sich rückgängig machen. Markiere für `Alt+B` zuerst eine gespeicherte Form über **A/B**.
- **Varianten** bietet Zufallsauswahl nach Regionen, Generationen, Spiegeln und Mischen. Beim Mischen entsteht eine eigene Ebene.
- **Verlauf** zeigt Bearbeitungen der Sitzung und lokale Sicherungen. Ein geänderter Entwurf wird etwa alle 1,5 Sekunden gesichert. Nach einem Absturz steht die letzte vollständig geschriebene Fassung zur Auswahl.
- **Kamera** enthält Ansichten, Zoom, Bewegung und die drehbare Kopfansicht. Die Schaltflächen für Gesichtsausdrücke lösen echte Spiel-Emotes aus. Andere Spieler in der Nähe können diese sehen.
- Die einzeln aktivierbare Funktion **Beim Anmelden anlegen** trägt eine Forma-Vorlage auch außerhalb der Bearbeitung. Sie ist standardmäßig aus. `/forma stop` lässt diese Wahl bestehen. `/forma reset` hebt sie für die aktuelle Figur auf.

## Datenaustausch und Speicherort

**Forma-Code kopieren** überträgt Ebenen, Masken, Regler und das berechnete Ergebnis. **Customize+-Vorlage exportieren** kopiert das zusammengeführte Ergebnis im Vorlagenformat 7. Diese Ausgabe enthält die einbezogenen Werte des Ausgangsprofils. Prüfe vor dem Weitergeben, welche Änderungen enthalten sind. Bilder und die lokale Charakter-ID gehören nicht zum Forma-Code.

**Form einfügen** liest die Zwischenablage. Unterstützt werden `FORMA2:`, Ergebnisse aus `SCULPT1:` und passende Customize+-Vorlagen der Versionen 4 bis 7. Importieren legt eine eigene Forma-Vorlage an. Wähle sie anschließend aus und lade sie. Nicht abbildbare oder beschädigte Werte werden abgewiesen. Fehlende Bones überspringt die Vorschau. Die Kompatibilität der älteren Vorlagen hängt vom enthaltenen Datenformat ab.

Die normalen Speicherorte unter `%APPDATA%\XIVLauncher\pluginConfigs` sind `Forma.json` für Bedienung und `Forma\characters\<Content-ID in Hex>\` für `library.json`, `recovery.json`, Sicherungen und optionale lokale Vorschaubilder. Beim Speichern ist der Gesichtsausschnitt als JPEG voreingestellt. Unter **Einstellungen → Vorschaubilder lokal speichern** lässt sich das abschalten. Der Ausschnitt kann auch sichtbare Umgebung enthalten. Die Galerie bleibt lokal. Wenn du im Chat eine Ansicht freigibst, kann die App den angeforderten Spielausschnitt an den KI-Dienst übertragen.

## Voraussetzungen und Grenzen

- Windows x64, Dalamud API 15, .NET 10, Customize+ 2.2.1.3 mit IPC 6.4. Dieser Build wurde auf den Clientstand `2026.11.25.0000.0000` und die zugehörigen lokalen Bibliotheken begrenzt. Nach Updates kann eine neue Prüfung nötig sein.
- Bei Brio oder Ktisis bleiben Kamera und Animationssteuerung gesperrt, bis du sie bei inaktiven anderen Werkzeugen ausdrücklich für die Sitzung freigibst.
- Die Bearbeitung verändert das vorhandene Skelett. Fehlen verwertbare Modellgewichte oder eine passende Ruhepose, verwendet Forma anatomische Punkte. Die Fußzeile und **Kompatibilität und Leistung** zeigen den Zustand. Stark abweichende Mods, Kleidung und transparente Flächen können die Auswahl beeinflussen.
- Der Live-Editor unterstützt nur die eigene Figur außerhalb von GPose. Beide Studios zeigen ein Tonmodell. Die Armposen im Ganzkörperstudio verändern die Figur im Spiel nicht.
- Customize+ bietet keine atomare Reservierung für Vorschauen. Verwende pro Figur jeweils nur einen aktiv schreibenden Editor. Einzelheiten stehen in der [Architektur](docs/ARCHITEKTUR.md).
- Beachte vor der Nutzung die [Hinweise des Spielbetreibers zu Drittanbieterwerkzeugen](https://na.finalfantasyxiv.com/lodestone/topics/detail/36c4d699763603fadd2e61482b0c5d56cb2e4547).

## Entwicklung

Im Quellpaket startet `./Build.ps1 -Ui -Package` mit PowerShell 7.2 oder neuer den Release-Build und die lokalen Prüfungen. Mit `-Screens` entsteht zusätzlich unter `artifacts/Forma-Vorschau.html` eine durchblätterbare Sammlung der offline gerenderten Testfenster. Die Referenzen kommen aus `DALAMUD_HOME` oder `%APPDATA%\XIVLauncher\addon\Hooks\dev`. Das [Prüfprotokoll](docs/PRUEFPROTOKOLL.md) beschreibt den zusätzlichen Abgleich mit den installierten Bibliotheken und Modelldateien. Der Build schreibt seine Ergebnisse unter `artifacts` und registriert kein Plugin.

Forma basiert auf Sculpt+ von Coasted-create und Mitwirkenden. Für Quellcode, Bone-Tabelle und Änderungen gelten die Hinweise in [LICENSE](LICENSE) und [NOTICE](NOTICE).
