# Forma 2.3.2-dev · Codex, Claude Code und Claude Desktop

## Schnellstart

Entpacke `Forma-2.3.2-dev.zip` vollständig und richte Forma nach der [Installationsanleitung](../README.md#in-fünf-schritten-zur-ersten-form) ein. Für den Assistenten brauchst du PowerShell 7 und einen eigenen Zugang zur gewählten App auf demselben Rechner und unter demselben Windows-Konto. Melde dich dort an. Forma benötigt keine Zugangsdaten.

1. Öffne `/forma` und wähle **Live-Bearbeitung starten** oder **Entwurf wiederherstellen**. Unter **Einstellungen → KI-Assistent einrichten** findest du alle Optionen auf einer Seite.
2. Wähle die App und erteile nur die gewünschten Freigaben. **Assistent · automatische Vorschau für diese Sitzung** erlaubt Bearbeitungen. **Gesicht auf Anfrage zeigen** erlaubt Bilder. Ganzkörperansichten und automatische Kamerawinkel kannst du zusätzlich freigeben.
3. Sobald eine Freigabe aktiv ist, prüft Forma den lokalen Zugang automatisch mit einer Statusabfrage. **LIVE + AI** zeigt den offenen Zugang. Für die App wählst du die passende Schaltfläche.

| Schaltfläche | Nächster Schritt |
|---|---|
| **Codex öffnen** | Forma bereitet das Projekt vor und öffnet über [`codex://new?path=…&prompt=…`](https://learn.chatgpt.com/docs/app/commands) einen lokalen Desktop-Chat. Prüfe den vorgegebenen Starttext und sende ihn selbst. Fehlt die Desktop-App, versucht Forma die Codex-Kommandozeile zu öffnen. |
| **Claude Code öffnen** | Forma startet Claude Code in einem interaktiven Terminal im vorbereiteten Ordner. Gib deine erste Anfrage selbst ein. |
| **In Claude Desktop einrichten** | Forma trägt den lokalen Server wie unten beschrieben ein. Beende Claude Desktop danach vollständig und öffne die App erneut. |

Prüfe die Dateien, bevor du dem Projekt vertraust und den lokalen Forma-Server zulässt. Sende als erste Nachricht „Rufe `forma_status` auf und nenne mir meine Freigaben.“ Forma zeigt die erste Anfrage eines Clients getrennt vom lokalen Test an. Prüfe die Antwort direkt im Chat der gewählten App.

Lass den Editor offen und beschreibe die Änderung, etwa „Mach die Nase etwas schmaler und die Oberlippe minimal voller. Lass die Unterlippe unverändert.“ Unter **Ebenen** kannst du die Stärke der neuen Ebene mit dem Präfix `Assistant ·` regeln oder sie ausblenden. **Rückgängig** entfernt den letzten Schritt. Speichere eine Form nur dann in der Bibliothek, wenn du sie behalten möchtest.

**Trennen** entzieht alle Freigaben und lässt den Editor samt Ebenen offen. Das Ausschalten der letzten Freigabe hat denselben Effekt. Das Beenden der Live-Bearbeitung entfernt die temporäre Vorschau. Die lokale Entwurfssicherung enthält auch die Ebenen aus dem Chat. Bei Gebietswechsel, Charakterwechsel, verlorenem Vorschauzugriff oder Plugin-Neustart endet die Verbindung. In jeder neuen Sitzung sind alle Freigaben zunächst aus.

## Claude Desktop einrichten

Nur der ausdrückliche Klick auf **In Claude Desktop einrichten** erlaubt Forma, die App-Konfiguration unter `%APPDATA%\Claude\claude_desktop_config.json` zu ändern. Vor einer Änderung an einer vorhandenen Datei legt Forma eine Sicherung an. Es ergänzt `forma` unter `mcpServers` und behält andere Einstellungen bei. Ist bereits ein abweichender Eintrag gleichen Namens vorhanden, lässt Forma ihn unverändert. Vergleiche ihn dann mit der Kopiervorlage unter **Manuell einrichten**. Nach einer Änderung musst du Claude Desktop vollständig beenden und neu starten.

Zum Entfernen der Integration lösche ausschließlich den von Forma angelegten Servereintrag und starte Claude Desktop neu. **Trennen** beendet den Zugriff für die Sitzung. Der Servereintrag steht für künftige Sitzungen weiter bereit.

## Manuell einrichten

Unter **Manuell einrichten** kannst du den Ordnerpfad, eine Beispielkonfiguration oder den Starttext kopieren. Öffne den vorbereiteten Ordner in Codex oder Claude Code als lokales Projekt. Bei einer manuellen Konfiguration in Claude Desktop übernimm nur den Eintrag `forma` unter `mcpServers`.

Forma legt für jede App ein eigenes Projekt unter `%LOCALAPPDATA%\Forma\Assistant` an. Dort verbinden `tools/FormaMcp.ps1` und `tools/FormaChat.ps1` die App über das Model Context Protocol (MCP) mit Forma.

| App | Anweisungen | Projektkonfiguration |
|---|---|---|
| [Codex](https://developers.openai.com/codex/mcp/) | `AGENTS.md` | `.codex/config.toml` |
| [Claude Code](https://code.claude.com/docs/en/mcp) | `CLAUDE.md` | `.mcp.json` |
| [Claude Desktop](https://modelcontextprotocol.io/docs/develop/connect-local-servers) | `README.md` | `claude-desktop.example.json` als Kopiervorlage |

Lass den Arbeitsordner an seinem Platz. Nach einem Update oder bei verändertem PowerShell-Pfad bereite ihn erneut vor. Forma verwendet unveränderte Ordner wieder und weicht bei Konflikten auf einen neuen Ordner aus. Aktualisiere dann gegebenenfalls den Eintrag in Claude Desktop.

Gib nur das ursprüngliche ZIP weiter. Die Arbeitsordner enthalten rechnerabhängige Pfade. Jeder richtet seinen eigenen Ordner ein.

## Wenn die Verbindung fehlt

- **PowerShell fehlt.** Prüfe, ob `pwsh.exe` aus PowerShell 7 verfügbar ist. Das vorinstallierte Windows PowerShell 5.1 reicht nicht aus.
- **Lokaler Test scheitert.** Prüfe, ob die Live-Bearbeitung läuft, mindestens eine Freigabe aktiv ist und nur eine Instanz von Forma läuft.
- **Lokaler Test erfolgreich, Werkzeuge fehlen.** Prüfe die Projektfreigabe und den Status des MCP-Servers in der App. Nutze bei Bedarf **Manuell einrichten** und öffne in Codex oder Claude Code den angegebenen Projektordner. Prüfe bei Claude Desktop den Servereintrag und starte die App vollständig neu. Eine reine Websitzung auf einem anderen Rechner erreicht die lokale Verbindung nicht.
- **Sitzung oder Stand geändert.** Lass den Status und die sichtbaren Ebenen erneut prüfen. Eine Änderung nach einem Verbindungsabbruch kann bereits angekommen sein.

## Ebenen gezielt nachbearbeiten

Die Freigabe für Änderungen macht in `forma_controls` auch `style`, `review`, `activeSliders`, `perControlSliderRanges` und `assistantLayers` verfügbar. Nur anhand von `managed` lässt sich erkennen, ob eine Ebene direkt nachbearbeitet werden kann. Ältere oder manuell veränderte Ebenen mit dem Präfix `Assistant ·` oder `Codex ·` kannst du unter **Ebenen** einzeln freigeben. Beim Trennen oder Laden einer Vorlage endet diese Freigabe.

Bei `forma_preview` mit `layerId` ersetzen die angegebenen Werte die bisherigen Werte innerhalb dieser Ebene. Nicht genannte Griffe bleiben erhalten. Bei einem einzelnen Bone musst du alle gewünschten Achsen und Transformationen mitgeben. Mit `strength` zwischen 0 und 1 änderst du die Ebenenstärke. Mit `replace=true` ersetzt du den gesamten Inhalt der freigegebenen Ebene. Ausgeblendete und gesperrte Ebenen lassen sich nicht direkt bearbeiten. Geschützte Bereiche bleiben gesperrt. Die Summe entsprechender Gesichtsregler darf sich über 1,5 pro Seite und Richtung nicht weiter erhöhen.

Für Alternativen ist folgender Inhalt des Feldes `edit` geeignet.

```json
{"title":"Zwei Nasenformen","variants":[{"title":"Dezent","sliders":{"nosewide":-0.08}},{"title":"Schmaler","sliders":{"nosewide":-0.16}}]}
```

Wähle die Variante unter **Ebenen**. Die App kann innerhalb einer vollständig freigegebenen Gruppe auch `title`, `layerId` und `choose=true` senden. Eine Gruppe enthält zwei bis vier Ebenen. Beim Anlegen ist die erste sichtbar.

## Ansichten auf Anfrage

Zeige auf **Gesicht auf Anfrage zeigen**, um den aktuellen Ausschnitt zu prüfen. **Auch die ganze Figur zeigen** erlaubt zusätzlich eine Aufnahme von Kopf bis Fuß. Der Rahmen berücksichtigt sichtbare Ohr- und Schwanzgelenke, soweit Platz ist. Bei einer Anfrage erscheint kurz **Bild angefragt**.

### Kamera wählen

Bei `faceAngles=true` und `camera=forma` stehen für `-View Face` die Winkel `Front`, `FrontLeft`, `Left`, `FrontRight` und `Right` zur Verfügung. Die Ganzkörperfreigabe ist dafür optional. Bei `features=true` kannst du `-Feature Eyes|LeftEye|RightEye|Brows|Nose|Lips|Chin` ergänzen. Ein einzelnes Auge benötigt eine Frontansicht oder einen Winkel auf derselben Seite. Für einen Vergleich wiederholst du Winkel und Partie. Nur `matchedLens=true` bestätigt die Übernahme der Objektiveinstellungen. Licht, Ausdruck und Haltung können sich weiterhin ändern.

**Aktuelle Perspektive (`Current`).** Richte die Kamera selbst auf die Figur und lass etwas Platz am Rand. Ändere den Abstand, wenn die Figur zu klein oder angeschnitten ist. Forma bewegt die Kamera bei dieser Wahl nie. Das gilt auch bei freigegebenen automatischen Kamerawinkeln.

**Aktuelle Perspektive mit Cammy.** Bei geladenem [Cammy](https://github.com/UnknownX7/Cammy/blob/master/FreeCam.cs) kannst du die Freikamera unter **Kamera** mit einer Schaltfläche ein- und ausschalten. Sie führt den festen Befehl `/cammy freecam` aus. Wähle den Blickwinkel in Cammy. Eine freigegebene Ansicht zeigt dann den Ausschnitt aus dieser Perspektive. Beim Schließen von Forma bleibt Cammy in deinem gewählten Zustand. Der Chat kann Cammy weder umschalten noch frei positionieren.

**Automatische Perspektive mit Forma.** Beende Cammy Freecam und aktiviere **Automatische Kamerawinkel erlauben** unter der Gesichtsfreigabe. Bei Brio oder Ktisis prüfe vorab im Kamerabereich, ob die Werkzeuge ruhen. Bitte zum Beispiel um eine Ansicht von hinten (`-View Body -Angle Back`). Forma dreht die Kamera. Ist die Figur zu klein oder zu nah, passt Forma vorübergehend Sichtfeld und Neigung an. Reicht das nicht aus, kann Forma die Kamera innerhalb der Spielgrenzen weiter zurücksetzen.

Während der Fahrt können kurz andere Bereiche der Spielwelt sichtbar sein. Nur wenn der endgültige Ausschnitt gültig ist und die gewünschte Partie hineinpasst, nimmt Forma ein Bild auf. Anschließend kehrt die Kamera zur Ausgangseinstellung zurück. Ziehen mit der Maus bricht die Fahrt ab. Wenn du selbst zoomst, bleibt dein Zoom erhalten.

Forma liefert pro Anfrage höchstens ein JPEG aus der gewählten Perspektive. Das Bild kann neben der Figur auch die Spieloberfläche, Spielernamen, Text und andere Personen im Ausschnitt enthalten. Plugin-Fenster werden nach der Aufnahme gezeichnet. Achte auf den Bildinhalt, bevor du den Zugriff erlaubst. Die automatische Vorschau und die Bildfreigabe lassen sich unabhängig schalten.

Forma speichert die Aufnahme nicht in der Galerie oder als Datei. Das anfragende Programm erhält die Bilddaten und kann sie zur Verarbeitung in die Unterhaltung übertragen. Bei ausgeschalteter Freigabe werden ausstehende Aufnahmen verworfen. Ein bereits übergebenes Bild wird dadurch nicht aus dem Chat entfernt.

## Lokaler Zugriff

Bei aktiver Freigabe können Programme unter demselben Windows-Benutzerkonto über die benannte Pipe `Forma.Codex.v1` die erlaubten Funktionen aufrufen. Sie ist nicht exklusiv für diesen Chat. Sie öffnet keinen TCP-Port und benötigt keinen API-Schlüssel. Eine reine Bildfreigabe erlaubt Status und Ansichten. Eine Bearbeitungsfreigabe erlaubt Status, Kontrollliste, Vorschau und Rücknahme des letzten unveränderten Chat-Schritts.

Die Bearbeitung erfolgt nur in einer offenen Live-Sitzung. Während einer Eingabe, eines laufenden Ziehens oder eines Vergleichs kann eine Anfrage abgewiesen werden oder ablaufen. Eine Änderung am Dokument, eine neue Ebenenauswahl oder ein neu geladenes Skelett machen alte Anfragen ungültig. Eine abgebrochene Verbindung allein beweist nicht, ob die letzte Änderung bereits angenommen wurde. Prüfe bei einem Verbindungsfehler zuerst den Status und die Ebenen.

## Werkzeuge in Codex und Claude Code

| Werkzeug | Funktion |
|---|---|
| `forma_status` | Aktuelle Sitzung, Stand des Dokuments, Bereitschaft und Freigaben prüfen. |
| `forma_controls` | Verfügbare Regler und Bones einschließlich Maskierungen abfragen. |
| `forma_view` | Einen freigegebenen Bildausschnitt anfordern. Die App erhält das Bild direkt über MCP. |
| `forma_preview` | Eine Ebene anlegen, eine freigegebene Ebene nachbearbeiten oder Varianten vergleichen. |
| `forma_undo` | Den letzten unveränderten Chat-Schritt zurücknehmen. |

Für Ansichten, Vorschau und Rücknahme braucht die App die aktuelle `session` und `revision`. Nach einer Änderung bestätigt erst der erneute Status mit derselben Sitzung und der zurückgegebenen Revision bei `pending=false`, dass die Vorschau nicht mehr aussteht.

## Schnittstelle für den lokalen Client

Der mitgelieferte Client `tools/FormaChat.ps1` nutzt PowerShell 7. Alle drei Apps verwenden ihn über den lokalen MCP-Server mit Standardein- und -ausgabe (stdio). Die folgenden Beispiele dienen der manuellen Prüfung und Integration. Bei eingerichtetem Projekt führt die App die Aufrufe selbst aus.

Eine Ansicht erfordert einen frischen Status. `views` kann `off`, `face` oder `face+body` sein. Nur bei `viewReady` eine Ansicht über `-View Face` oder `-View Body` anfordern. Das Feld `jpeg` der Antwort enthält das Base64-kodierte Bild. Das Bild als JPEG an die Unterhaltung übergeben und den Base64-Text aus der Ausgabe heraushalten.

Bei `angles=true` und `camera=forma` akzeptiert `-View Body` zusätzlich `-Angle Front|FrontLeft|Left|BackLeft|Back|BackRight|Right|FrontRight`. Links und rechts beziehen sich auf die Figur. `Current` ist der Standard und bewegt die Kamera nie. Bei `camera=cammy` oder `blocked` kannst du die aktuelle Ansicht weiterhin abfragen. Die Freigabe erlischt mit der Sitzung.

```powershell
$state = & .\tools\FormaChat.ps1 -Status | ConvertFrom-Json
if ($state.ok -and $state.viewReady) {
    $image = & .\tools\FormaChat.ps1 -View Face -Session $state.session -Revision $state.revision | ConvertFrom-Json
}
```

```powershell
# Im Forma-Projektverzeichnis
$state = & .\tools\FormaChat.ps1 -Controls | ConvertFrom-Json
if ($state.ok -and $state.ready -and $state.sliders -contains 'nosewide') {
    $edit = '{"title":"Nase etwas schmaler","sliders":{"nosewide":-0.1}}'
    $result = & .\tools\FormaChat.ps1 -Session $state.session -Revision $state.revision -EditJson $edit | ConvertFrom-Json
}
```

Rufe anschließend `& .\tools\FormaChat.ps1` auf. Ein angenommenes Ergebnis mit `pending=true` wartet auf die reguläre Aktualisierung über Customize+. Prüfe dieselbe Sitzung und Revision mit `pending=false`. `temporary` gibt an, ob Forma gerade eine temporäre Vorschau hält. Der Status bestätigt die technische Verarbeitung. Beurteile die Wirkung separat am Modell. Mit `-Undo -Session $result.session -Revision $result.revision` lässt sich genau dieser Schritt zurücknehmen, sofern er noch der letzte unveränderte Chat-Schritt ist.

Jede Anfrage überträgt eine UTF-8-Zeile mit höchstens 16.384 Byte. `title` ist der kurze Name der neuen Ebene. `sliders` enthält bis zu 64 Reglerwerte zwischen −1 und 1. Die Werte wirken zusätzlich zu den bisherigen Ebenen und auf beide Seiten. `bones` kann bis zu 128 getrennte, ausdrücklich benannte Kontrollen enthalten. Für jede Kontrolle sind folgende Felder möglich.

| Feld | Bedeutung |
|---|---|
| `name` | Pflichtfeld aus der aktuellen Kontrollliste |
| `moveMm` | Drei Werte in Körperachsen, seitlich, aufwärts und vorwärts. Je Achse bis 5 mm im Gesicht oder 20 mm am Körper |
| `turnDeg` | Lokale Drehung in Grad um Y, X und Z, jeweils bis ±15 |
| `scalePct` | Relative Skalierung in lokalen Achsen X, Y, Z, jeweils bis ±20 Prozent |
| `mirror` | Bei `true` den Ausdruck auch auf den passenden Gegenpart spiegeln. Standard ist `false`. Die Symmetrieeinstellung des Editors bleibt erhalten. |

Eine ungültige, geschützte oder nicht verfügbare Kontrolle verwirft die ganze Anfrage. Auch die üblichen Grenzen für das kombinierte Ergebnis und maximal 32 Ebenen gelten weiterhin.
