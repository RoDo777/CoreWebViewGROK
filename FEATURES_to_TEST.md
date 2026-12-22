# Umgesetzte Features zur Prüfung

- [14] [ ] Verlässt ein Spieler endgültig das Match, wird er unabhängig von seinen Punkten auf den letzten Platz gesetzt. Ein wieder beigetretener Spieler wird wieder normal gerankt.

- [16] [ ] Replay-Spieler-HUD quadratisch darstellen; Rang und öffentliche Siegpunkte oben, Gesamtzahl der Handkarten als hervorgehobenes quadratisches Feld nahe den Ressourcen. Tooltips für Rang, Siegpunkte, Handkarten und Unsicherheit; das Unsicherheitsfeld bleibt unverändert.

- [17] [x] Bei breitem Fenster Live-/Replay-Spalte und Taktik-Map standardmäßig ungefähr im Verhältnis 2:1 darstellen. Der Trenner muss verschiebbar sein und die Map breit genug für die HUD-Zahlen bleiben; der Zoom des Hauptbretts darf sich dadurch nicht ändern. Protokollausgabe und Layout bei verschiedenen Fenstergrößen prüfen.

- [09] [ ] Austritt eines Spielers im Dashboard sichtbar machen. Prüfen, dass ein Match-Austritt angezeigt wird und der Platz erst nach einer Aktion dieses Sitzes als vom Bot übernommen markiert wird; Wiederbeitritt muss den Status zurücksetzen.

- [33] [x] Live-Spieler-HUDs an die Sitzpositionen der Hauptansicht angleichen: Spieler 0 oben links, 1 unten links, 2 oben rechts und 3 unten rechts. Dabei die Brettgeometrie unverändert lassen.

- [30] [x] Replay-Schritte dürfen nach einem Würfelwurf nicht den alten Wurfhinweis wiederholen, wenn danach eine andere Aktion folgt. Die Aktion darf nicht übersprungen werden: Im geprüften Log ist Schritt 108 `Trade_CancelTrade`; der Hinweis soll stattdessen „Handel abgebrochen“ zeigen.

- [34] [ ] Nach einem abgeschlossenen Multiplayer-Spiel „Spiel beenden“ wählen. Es darf keine `ObjectDisposedException` wegen eines entsorgten `JsonDocument` auftreten; Ergebnis-/ELO-Daten sollen weiterhin verarbeitet werden.

- [35] [ ] Im Replay bei einem abgeschlossenen Spielerhandel die abgegebenen Karten beider Seiten anzeigen, z. B. „Handel: Lila 1We <-> Gelb 1Ho“. Schritt 82 im Log `catan_log_20261221_232235.txt` ist bestätigt; nach Möglichkeit noch einen Handel mit mehreren Ressourcentypen prüfen. Ho=Holz, Le=Lehm, Wo=Wolle, We=Weizen, Er=Erz.

- [37] [ ] Chat rechts neben der Übersicht prüfen: Live-Nachrichten und Emojis (`((emojiId))`) mit Uhrzeit und Spieler/Farbe anzeigen; Nachrichten aus anderen Räumen und Bestätigungen nicht doppelt anzeigen. Im Replay vor- und zurückspulen und prüfen, dass Nachrichten zum passenden Schritt erscheinen und Live-Nachrichten beim Wechsel zurück erhalten bleiben. Das Log `catan_log_20261222_130159.txt` enthält vier Textnachrichten und 18 Emojis. Bei fehlender Match-ID im Log wird angezeigt, dass der Chat nicht zugeordnet werden kann. **Teiltest bestätigt:** Bis Replay-Schritt 111/286 erscheinen Textnachrichten und Emojis mit Uhrzeit und Spieler/Farbe. Replay-Ende, Zurückspulen und Live-Test sind noch offen.
