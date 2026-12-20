# Forma 2.3.2-dev · Abnahme in FFXIV

**Abnahme offen.** Die folgenden Punkte sind Prüfschritte für den Entwicklungsbuild. Das [Prüfprotokoll](PRUEFPROTOKOLL.md) beschreibt die automatisierten Prüfungen.

## Referenzbilder 2.3.2

1. Öffne unter **Kamera** den Referenzvergleich. Wähle über **Durchsuchen** eine lokale JPG-Datei. Prüfe, dass sie direkt links erscheint. Brich eine zweite Dateiauswahl ab. Das erste Bild soll erhalten bleiben.
2. Ziehe eine PNG-Datei aus dem Explorer auf das linke Bild. Prüfe, dass nur dessen Markierungen verschwinden. Ziehe danach eine Datei über die rechte Seite. Das Bild dort darf sich nicht ändern.
3. Kopiere mit **Win+Umschalt+S** einen Bildausschnitt. Nutze **Bild einfügen** und wiederhole den Test mit **Strg+V** bei fokussiertem Vergleichsfenster. Eine Texteingabe im Spiel darf den Import nicht auslösen.
4. Nimm die eigene Figur von vorn auf. Markiere in beiden Bildern beide Pupillen und beide Nasenflügel. Prüfe die Vorschläge und teste sie auf einer neuen Ebene. Wiederhole die Messung im Körpermodus mit Körperhöhe und Schulterbreite.

## Ganzkörperstudio 2.3.1

Öffne das Ganzkörperstudio mit einer Miqo’te und einem gemeinsam genutzten Oberteil. Prüfe Hals, Gesicht, Knie und Schuhe von vorn, von der Seite und von hinten. Achte beim Drehen auf eine zweite Silhouette und eine sichtbare Lücke am Kragen. Blende unter **Teile** ein Kleidungsstück aus und wieder ein. Die Kleidung in der Spielwelt muss gleich bleiben. Beim Ausrüstungswechsel und beim erneuten Öffnen sollen wieder alle Teile sichtbar sein.

## Ausbau 1.7 bis 2.3

1. Stelle einen Entwurf wieder her. Prüfe eine ältere Assistentenebene vor und nach ihrer Freigabe. Schütze die Augen und versuche eine Änderung an Augen und Nase in einem Schritt. Prüfe die vollständige Ablehnung. Vergleiche zwei zulässige Varianten und mache die Auswahl rückgängig.
2. Erlaube nur Gesicht und automatische Winkel. Fordere alle fünf Gesichtswinkel und anschließend dieselbe Nasenansicht zweimal an. Vergleiche Kamera und `matchedLens`. Prüfe, dass die Ganzkörperansicht gesperrt bleibt.
3. Prüfe in gleicher Haltung die Schnittbreiten vor und nach einer kleinen Änderung. Sieh dir gemeldete Überschneidungen im Studio an. Miss die Lidbewegung bei laufender Animation.
4. Öffne beide Studios. Wechsle Armhaltung, Licht, Hintergrund und Perspektive. Prüfe den Zustand der Spielfigur nach dem Schließen. Wiederhole die Prüfung bei einem Ausrüstungswechsel.
5. Lade ein lokales Foto. Markiere die gleichen Strecken auf beiden Bildern. Prüfe Auswahl, Stärke und Rückgängig. Verändere nach einer Aufnahme die Form und prüfe, ob eine neue Aufnahme nötig ist.
6. Isoliere ein Lid und versuche das andere zu greifen. Prüfe die drei neuen Pinsel mit und ohne Spiegelung. Teste eine Teilvorlage, ihre zweite Version und die Mischung mit einer anderen Form. Kontrolliere unveränderte Partien und Masken.

## Cammy und Kamerawinkel

1. Gib Gesicht, ganze Figur und automatische Kamerawinkel frei. Schneide die Füße am Bildrand ab und frage die aktuelle Ganzkörperansicht (`Current`) an. Die Kamera muss stillstehen und die Anfrage ohne Bild enden. Passe die Figur selbst ein und wiederhole die Anfrage. Jetzt soll ein Bild kommen.
2. Wiederhole den Test mit der Cammy-Freikamera unter **Kamera**. Nur die manuell eingerichtete aktuelle Ansicht darf verfügbar sein. Beende die Freikamera über Forma oder Cammy.
3. Beginne mit einer sehr kleinen Figur und fordere eine Seitenansicht an. Gehe anschließend so nah heran, dass die Füße fehlen, und fordere eine Rückansicht an. Prüfe jeweils die gewählte Seite und den Platz für Ohren und Schwanz. Beobachte, wie Forma Sichtfeld, Neigung und bei Bedarf den Kameraabstand anpasst. Vergleiche nach jeder Aufnahme Winkel, Zoom, Neigung und Abstand mit dem jeweiligen Ausgangszustand.
4. Wähle eine Position, bei der die Figur auch nach der Kamerafahrt angeschnitten bleibt. Prüfe, dass kein Bild entsteht und die Kamera zurückkehrt.
5. Unterbrich eine Fahrt durch Ziehen mit der Maus. Zoome bei einer weiteren Fahrt selbst. Prüfe, dass die Fahrt beim Ziehen abbricht und der manuelle Zoom Vorrang hat. Entziehe die Winkelfreigabe. Die selbst eingerichtete aktuelle Ganzkörperansicht muss weiter funktionieren.

## Kurzer erster Test

1. **Vorbereiten** – Bleibe außerhalb von GPose, Ladebildschirmen und Zwischensequenzen. Stelle dich mit etwas freiem Raum vor die Kamera. Merke dir das Ausgangsbild, das aktive Customize+-Profil und die aktuell aktiven Vorlagen. Schließe andere aktive Bearbeitungssitzungen. Die bestehenden Plugins können installiert bleiben.
2. **Laden** – Wähle ausschließlich die `Forma.dll` aus dem privaten Ausgabeordner als Entwicklungspfad. Prüfe im Dalamud-Log, dass Forma einmal geladen ist. Öffne `/forma`. Bei Versionswarnungen oder einer fremden Vorschau hier anhalten. Die Sperre dient dem Profilschutz.
3. **Starten** – Wähle **Live-Bearbeitung starten**. Die Figur sollte im Ausgangszustand bleiben. Prüfe unter **Einstellungen → Kompatibilität und Leistung**, ob Skelett, Modellzahl und verfügbare Regler plausibel sind. Die Fußzeile sollte nach dem Laden eine Dreieckszahl oder die anatomische Auswahl zeigen.
4. **Eine kleine Änderung** – Wähle **Regler** und verändere die Hüftbreite leicht. Halte `Alt`, lasse los, drücke `Strg+Z` und dann `Strg+Y`. Die erwartete Reihenfolge ist Ausgangszustand, bearbeitet, Ausgangszustand und wieder bearbeitet.
5. **Direkt formen** – Zeige mit der Maus auf Wange oder Hüfte, ziehe mit `Strg` ein kleines Stück und drücke während der Geste `Esc`. Der vorherige Wert muss wieder erscheinen. Ziehen über freiem Raum sollte der Spielkamera überlassen bleiben.
6. **Beenden** – Tippe `/forma reset`. Prüfe Figur, Kamera, Bewegung und die zuvor aktiven Customize+-Vorlagen. Eine Meldung über ausstehendes Entfernen muss verschwinden, bevor Forma entladen wird. Die Rückkehr zur vorherigen Form ist das wichtigste Abnahmekriterium.

## Gesichtsauswahl und Hervorhebung

1. Stelle die Kamera frontal ein, möglichst mit derselben Frisur und Kopfbedeckung wie beim Auftreten des Fehlers. Öffne **Direkt → Anatomie → Ganzes Gesicht**. Lass **Nachbarn** zum Vergleich bei 3 Prozent.
2. Zeige ohne Mausrad auf beide Augen, die Brauen, den Nasenrücken, die Nasenflügel, beide Wangen, Oberlippe, Unterlippe und Kinn. Der Hinweis am Zeiger soll die jeweilige Kontrolle benennen. Eine große Dreiecksfläche über dem Gesicht oder ein Treffer auf **Kopf** wäre ein Fehler.
   Fahre vom Nasenrücken zum linken und rechten Nasenflügel. Die vollständige Kontur soll an der Nase bleiben. Fahre quer über die Oberlippe und dann zur Unterlippe. Die beiden Reihen sollen getrennt aufleuchten. Prüfe an jedem Auge Oberlid, Unterlid und Iris einzeln. Wiederhole den Versuch im Gesichtsstudio.
3. Deaktiviere die Spiegelung, ziehe eine Wange minimal und prüfe mit `Alt` und `Strg+Z`, dass die andere Seite und der gesamte Kopf stehen bleiben. Wiederhole die Auswahl aus schräger Kamerasicht. Prüfe dieselben Ziele mit deaktiviertem Smart Sculpting.
4. Klicke im Schema nur die Nase an. Über dem Auge darf keine Nasenbewegung beginnen. Wähle **Alle Bereiche** und prüfe, ob die Körperauswahl wieder funktioniert. Sind mehrere Ziele vorhanden, wechsle mit `Strg` und Mausrad und bewege den Zeiger auf einen anderen Bereich.
5. Prüfe anschließend dieselbe Auswahl im Pinselmodus mit kleinem Radius. Der Flächenfilter wird pro Modus gespeichert. Wechsle zurück auf **Direkt** und beende den Versuch mit `/forma stop`.

## KI-Assistent mit Codex, Claude Code und Claude Desktop

Prüfe die Apps nacheinander mit dem entpackten `Forma-2.3.2-dev.zip`. Halte den automatischen lokalen Test und die erste erfolgreiche Anfrage aus der jeweiligen App getrennt fest.

1. Wähle **Live-Bearbeitung starten** oder **Entwurf wiederherstellen**. Öffne **Einstellungen → KI-Assistent einrichten**. Alle Freigaben müssen zu Beginn aus sein. Prüfe, dass die App-Auswahl allein weder Zugriff erteilt noch die App-Einstellungen ändert.
2. Aktiviere nur **Assistent · automatische Vorschau für diese Sitzung**. Oben soll **LIVE + AI** erscheinen. Prüfe, dass der automatische lokale Test weder ein Bild noch eine neue Ebene erzeugt und als eigener Test erkennbar ist.
3. Prüfe je App den passenden Ablauf in der Tabelle. Vergleiche unter **Manuell einrichten** den kopierten Ordnerpfad, die Beispielkonfiguration und den Starttext mit der [Übersicht](CHAT.md).
4. Prüfe die Projektdateien und erlaube den Forma-Server. Sende die Anfrage für `forma_status` selbst. Prüfe die Anzeige der ersten Clientanfrage und vergleiche die Antwort mit der Sitzung. `forma_controls` muss verfügbar sein und `forma_view` ohne Bildfreigabe scheitern.
5. Bitte um eine kleine Änderung an einem verfügbaren Regler. Prüfe, dass `forma_preview` genau eine neue Ebene mit dem Präfix `Assistant ·` anlegt. Warte auf die Vorschau und prüfe, dass `forma_undo` den vorherigen Stand wiederherstellt. Wiederhole den Versuch mit **Rückgängig** im Editor.
6. Bearbeite nach einer weiteren Vorschau etwas von Hand. Die Chat-Funktion zum Rückgängigmachen darf diese Änderung nicht entfernen. Bei einem veralteten Stand muss eine erneute Bearbeitung mit den alten Kennungen scheitern.
7. Aktiviere zusätzlich die Bildfreigabe. Klicke einmal auf **Trennen**. Alle Freigaben müssen erlöschen, der Editor muss offen bleiben und die vorhandenen Ebenen müssen erhalten bleiben. Prüfe das Verhalten auch beim Beenden über **Stopp**. Starte die Live-Bearbeitung erneut und prüfe, dass der Zugriff aus bleibt und die gespeicherten Customize+-Profile unverändert sind.

| Aktion | Erwartung |
|---|---|
| **Codex öffnen** | Die Desktop-App öffnet einen lokalen Chat im vorbereiteten Projekt mit einem ungesendeten Starttext. Bei fehlender Desktop-App und vorhandener Codex-Kommandozeile öffnet sich die Kommandozeile. |
| **Claude Code öffnen** | Ein interaktives Terminal öffnet sich im vorbereiteten Ordner. Es wird keine Nachricht automatisch gesendet. |
| **In Claude Desktop einrichten** | Nur dieser ausdrückliche Klick darf die vorhandene App-Konfiguration nach einer Sicherung ergänzen. Andere Einstellungen und abweichende gleichnamige Einträge müssen erhalten bleiben. Prüfe die Wirkung nach dem vollständigen Beenden und manuellen Neustart der App. |

## Bildfreigabe

1. Aktiviere nur **Gesicht auf Anfrage zeigen**. Prüfe den Rahmen durch Zeigen auf die Option. Fordere im Chat mit `forma_view` eine Gesichtsansicht an und vergleiche das Bild mit der aktuellen Spielperspektive.
2. Prüfe, dass Ganzkörperanfragen und Bearbeitungen in dieser Einstellung abgewiesen werden. Schalte **Auch die ganze Figur zeigen** ein und prüfe eine Ansicht mit vollständig sichtbarer Figur.
3. Halte den Kopf an den Bildrand. Ist der Rahmen angeschnitten, soll die Anfrage ohne Bild enden. Prüfe nach dem Abschalten und beim nächsten Start, dass keine Freigabe mehr besteht.

## Details und Kamera

Prüfe in einer Dreiviertelansicht und im Profil, dass das gegenüberliegende Auge nur im sichtbaren Bereich aufleuchtet. Vergrößere die Partie, bis ein Gelenk knapp außerhalb des Fensters liegt. Die sichtbare Haut soll sich weiter greifen lassen.

1. Vergrößere die Augenpartie über **Kamera → Gesicht einpassen**. Fahre langsam über Lid, Braue und Nasenrücken. Achte auf weiche Übergänge, auch bei schrägem Blick und großem Zoom. Probiere 0 und 36 Prozent Deckkraft unter **Einstellungen → Darstellung** aus. Die Treffer sollen an derselben Stelle bleiben.
2. Wähle eine Oberlippe aus und stelle **Feinjustierung** auf 0,2 mm. Gehe zwei Schritte zur Kamera, wechsle zur Unterlippe und gehe einen Schritt zurück. Prüfe zwei getrennte Rückgängig-Schritte. Achte auf die jeweils andere Lippenreihe und eine eventuelle Spiegelung.
3. Speichere die Perspektive mit **Ansicht merken**. Wechsle zur Seitenansicht, dann zu **Abrufen**. Prüfe die Rückkehr zur gemerkten Ansicht und danach mit **Normale Kamera** zur Ausgangsansicht.
4. Öffne das **Gesichtsstudio**. Prüfe alle drei Lichtvoreinstellungen und den Hintergrund. Nur die Vorschau im Fenster soll ihre Beleuchtung ändern. Ziehe an einer Gesichtspartie, prüfe die Wirkung an der Figur und mache den Schritt rückgängig.

## Vertiefte Prüfung

| Prüffall | Erwartung |
|---|---|
| Moduswechsel 1 bis 6 | Die aktuelle Form, der Stand der Kamera und die Auswahl bleiben erhalten. Ein gemeinsamer Verlauf reicht über mehrere Modi. |
| Direkt und Punkte | Kleidung, Gesicht, Stirn und Hände treffen. Überlappungen mit `Strg` und Rad wechseln. Durch `Strg` und Klick im Punktmodus zwei Punkte auswählen. |
| Präzision | Je eine Achse sperren, Pfeil bewegen, Ring drehen und einen lokalen Wert setzen. Mit und ohne Spiegelung prüfen. Zusatz-Bones können über die Hierarchie gewählt werden, sofern vorhanden. |
| Pinsel | Radius, Härte und Stärke verändern. Ziehen, Aufweiten, Verkleinern und Glätten prüfen. Eine Maske setzen, die geschützte Stelle überstreichen und wieder freigeben. |
| Regler und Individuell | Favorit setzen, links und rechts getrennt bearbeiten, einen Wert zurücksetzen. Nur Gesichtsschieber und einen frei gewählten Griff im eigenen Modus kombinieren. |
| Eingaben | Kürzel neu belegen. Im Chat, in Namensfeldern, in einem anderen Fenster und bei ausgeblendeter Oberfläche auf ungewollte Wechsel oder Spielaktionen prüfen. |
| Ebenen | Zwei Ebenen anlegen, eine sperren, die andere auf 50 Prozent stellen. Sichtbarkeit, Reihenfolge, Duplizieren und Verlauf prüfen. Der Ausgangsstand bleibt schreibgeschützt. |
| Galerie | Eigene Testform mit lokalem Vorschaubild speichern, Version 2 erzeugen und Version 1 laden. A/B, Suchen, Kategorie, Tags, Favoriten, Kombinieren und Mischen ausprobieren. |
| Austausch | Den Forma-Code als Kopie einfügen. Eine Customize+-Vorlage exportieren und in Forma als Kopie einfügen. Prüfen, dass weder Import noch Kopieren das aktive Profil wechseln. |
| Direkte Vorlage | Speichere eine Form und ändere danach einen Regler. Wähle die gespeicherte Form und „C+-Vorlage erstellen“. Beim Abbrechen bleibt die Vorlagenliste unverändert. Nach Bestätigung mit einem neuen Namen erscheint eine einzelne Vorlage mit dem gespeicherten Stand. Kontrolliere nach dem Neustart, dass sie erhalten bleibt. Prüfe gleiche Namen, aktiven C+-Editor und unveränderte Profile. |
| Kamera und Kopfansicht | Fokus und Zoom, Front, Profil, Hut ausblenden, Kopfansicht und Rückgabe prüfen. Bei Brio oder Ktisis die standardmäßige Sperre respektieren. Einfrieren und Zeitlupe nur ohne konkurrierende Steuerung prüfen. |
| Entwurf und Neustart | Eine kleine Änderung mindestens zwei Sekunden belassen, mit `/forma stop` schließen, erneut öffnen und **Entwurf wiederherstellen** wählen. Keine absichtlichen Spielabstürze verursachen. |
| Wechsel des Gebiets oder der Figur | Beim natürlichen Wechsel endet die Bearbeitung. Eine andere Figur zeigt ihre eigene Galerie. Ohne ausdrückliche Trageregel erscheint keine Form im Hintergrund. |
| Konflikt | Nur falls bereits eine fremde temporäre Vorschau vorliegt, den Startversuch prüfen. Forma muss mit Hinweis abbrechen und die fremde Vorschau erhalten. Keinen Schreibwettlauf zwischen Editoren erzeugen. |
| Abschluss | `/forma reset` und bei wiederhergestelltem Zustand Forma entladen. `/forma` sollte danach abgemeldet sein. Bestehende Plugins, Vorlagen und deren Aktivierung kontrollieren. |

## Wenn eine Prüfung fehlschlägt

- **Vorschau blockiert** – Die konkrete Meldung auf der Startseite lesen. Ein anderer Editor, eine abweichende Bibliothek, ein deaktiviertes Customize+ oder eine nicht eindeutige Figur können den Start verhindern.
- **Anatomische Auswahl** – Unter Kompatibilität Modellzahl, fehlende Bindungen und Ruhepose prüfen. Nach einem vollständigen Neuzeichnen der Figur **Modell neu laden** wählen. Die Punkt- und Regleransicht dienen als Alternative.
- **Vorschau bleibt sichtbar** – `/forma reset` bei angemeldeter eigener Figur ausführen. Bei ausstehender Bereinigung den IPC-Dienst abwarten. Keine fremden temporären Einträge auf Verdacht entfernen. Wenn keine bestätigte eigene ID vorliegt, darf der Editor keine unbekannte Vorschau löschen.
- **Fehler dokumentieren** – Build-Kennung, Modus, Körperbereich, genaue Aktion, erwartete und beobachtete Wirkung sowie den zugehörigen Forma-Logausschnitt festhalten. Persönliche Namen, Kennungen und Modpfade vor dem Weitergeben entfernen.

Die Freigabe als im Spiel geprüft setzt eine erfolgreiche Live-Sitzung, die Rückgabe des ursprünglichen Zustands sowie eine Kontrolle der gespeicherten Profile voraus.
