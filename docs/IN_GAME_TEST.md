# Forma · Abnahme in FFXIV

**Status am 20. Dezember 2026** · Der private Build liegt separat vor. Es wurde kein Ingame-Test durchgeführt. Die folgenden Punkte sind offene Prüfschritte. Die automatisierten Ergebnisse stehen im [Prüfprotokoll](PRUEFPROTOKOLL.md).

## Kurzer erster Test

1. **Vorbereiten** – Bleibe außerhalb von GPose, Ladebildschirmen und Zwischensequenzen. Stelle dich mit etwas freiem Raum vor die Kamera. Merke dir das Ausgangsbild, das aktive Customize+-Profil und die aktuell aktiven Vorlagen. Schließe andere aktive Bearbeitungssitzungen. Die bestehenden Plugins können installiert bleiben.
2. **Laden** – Wähle ausschließlich die `Forma.dll` aus dem privaten Ausgabeordner als Entwicklungspfad. Prüfe im Dalamud-Log, dass Forma einmal geladen ist. Öffne `/forma`. Bei Versionswarnungen oder einer fremden Vorschau hier anhalten. Die Sperre dient dem Profilschutz.
3. **Starten** – Wähle **Live-Bearbeitung starten**. Die Figur sollte im Ausgangszustand bleiben. Prüfe unter **Einstellungen → Kompatibilität und Leistung**, ob Skelett, Modellzahl und verfügbare Regler plausibel sind. Die Fußzeile sollte nach dem Laden eine Dreieckszahl oder die anatomische Auswahl zeigen.
4. **Eine kleine Änderung** – Wähle **Regler** und verändere die Hüftbreite leicht. Halte `Alt`, lasse los, drücke `Strg+Z` und dann `Strg+Y`. Die erwartete Reihenfolge ist Ausgangszustand, bearbeitet, Ausgangszustand und wieder bearbeitet.
5. **Direkt formen** – Zeige mit der Maus auf Wange oder Hüfte, ziehe mit `Strg` ein kleines Stück und drücke während der Geste `Esc`. Der vorherige Wert muss wieder erscheinen. Ziehen über freiem Raum sollte der Spielkamera überlassen bleiben.
6. **Beenden** – Tippe `/forma reset`. Prüfe Figur, Kamera, Bewegung und die zuvor aktiven Customize+-Vorlagen. Eine Meldung über ausstehendes Entfernen muss verschwinden, bevor Forma entladen wird. Die Rückkehr zur vorherigen Form ist das wichtigste Abnahmekriterium.

## Gesichtsauswahl in 1.0.1

1. Stelle die Kamera frontal ein, möglichst mit derselben Frisur und Kopfbedeckung wie beim Auftreten des Fehlers. Öffne **Direkt → Anatomie → Ganzes Gesicht**. Lass **Nachbarn** zum Vergleich bei 3 Prozent.
2. Zeige ohne Mausrad auf beide Augen, die Brauen, den Nasenrücken, die Nasenflügel, beide Wangen, Oberlippe, Unterlippe und Kinn. Der Hinweis am Zeiger soll die jeweilige Kontrolle benennen. Eine große Dreiecksfläche über dem Gesicht oder ein Treffer auf **Kopf** wäre ein Fehler.
3. Deaktiviere die Spiegelung, ziehe eine Wange minimal und prüfe mit `Alt` und `Strg+Z`, dass die andere Seite und der gesamte Kopf stehen bleiben. Wiederhole die Auswahl aus schräger Kamerasicht. Prüfe dieselben Ziele mit deaktiviertem Smart Sculpting.
4. Klicke im Schema nur die Nase an. Über dem Auge darf keine Nasenbewegung beginnen. Wähle **Alle Bereiche** und prüfe, ob die Körperauswahl wieder funktioniert. Sind mehrere Ziele vorhanden, wechsle mit `Strg` und Mausrad und bewege den Zeiger auf einen anderen Bereich.
5. Prüfe anschließend dieselbe Auswahl im Pinselmodus mit kleinem Radius. Der Flächenfilter wird pro Modus gespeichert. Wechsle zurück auf **Direkt** und beende den Versuch mit `/forma stop`.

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
