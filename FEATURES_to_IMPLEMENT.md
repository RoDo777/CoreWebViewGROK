# Features zur Umsetzung

- [01] Spielchat in der Catan-Dashboard-Ansicht gut lesbar anzeigen, ohne zum kleinen spielinternen Chatfeld wechseln zu muessen.

- [02] Anzeige der erhaltenen Ressourcen pruefen und korrigieren; aktuell werden bei mir keine Werte angezeigt.

- [05] Statistikwerte in der Dashboard-/Taktikansicht mit dem tatsächlichen Spielstand abgleichen und Abweichungen korrigieren; im angehaengten Screenshot stimmen die angezeigten Werte nicht.

- [07] Räuberposition auf der Taktik-Insel prüfen und korrigieren; der Marker wird aktuell auf einem falschen Feld angezeigt.

- [19] **Seltene Replay-Inferenz vormerken:** Wenn das Opfer vor einem Raub nachweislich nur Karten einer einzigen bekannten Ressource hatte, kann die geraubte Karte dem Räuber eindeutig als diese Ressource zugerechnet werden. Die direkte Ein-Ressourcentyp-Erkennung ist bereits im Code vorhanden und soll erhalten bleiben; bei mehreren möglichen Typen oder vorheriger Unsicherheit nichts erraten.

- [21] **Startspieler am Replay-Anfang anzeigen:** Bereits bei Zug 0 (z. B. 0/144) soll erkennbar sein, wer der Startspieler ist, bevor dessen erste Aktion oder sein erster Wurf im Replay erscheint.

- [22] **Entwicklungskarten-Anzahl je Spieler anzeigen:** In der Taktik-Map neben den öffentlichen Siegpunkten die Anzahl der Entwicklungskarten auf der Hand jedes Spielers anzeigen, ohne die Kartenarten oder verdeckte Siegpunkte offenzulegen.

- [23] **Spielerwechsel vor dem Würfelwurf im Replay markieren:** Beim Wechsel zum nächsten Spieler vor dessen Wurf ein rotes, leicht abgerundetes Rechteck an der Würfelposition anzeigen. Die Würfel sollen bei den oberen Spieler-HUDs darunter und bei den unteren HUDs darüber erscheinen, sodass der Rahmen um den Würfelbereich passt. So ist auch die Phase sichtbar, in der der Spieler vor dem Wurf noch eine Entwicklungskarte spielen kann.

- [24] **Ausgespielte Entwicklungskarten im Replay anzeigen:** Den Kartentyp aus den verfügbaren Aktionsdaten erkennen und neben dem HUD des ausspielenden Spielers als Kartenfeld darstellen. Das Feld soll so hoch wie das HUD und halb so breit sein; den Kartentyp (Ritter, Straßenbau, Erfindung oder Monopol) oben in größerer, bei Bedarf umgebrochener Schrift anzeigen. Zuerst prüfen, ob der Kartentyp aus dem aufgezeichneten Netzwerk-/Aktionsdaten zuverlässig hervorgeht.

- [25] **Kauf einer Entwicklungskarte im Replay anzeigen:** Beim Kauf neben dem HUD des kaufenden Spielers ein Kartenfeld mit „Entwicklungskarte gekauft“ anzeigen. Da der Kartentyp unbekannt ist, keinen Typ erraten; das Feld rot umranden, damit der Erhalt klar vom Ausspielen einer Karte unterscheidbar ist.

- [26] **Bauaktionen im Replay neben dem Spieler-HUD anzeigen:** Aktionen des gerade ziehenden Spielers am selben Platz wie die Entwicklungskarten-Anzeigen textuell darstellen. Dazu gehören mindestens „Straße gebaut“, „Gebäude gebaut“ und „Stadt ausgebaut“.

- [27] **Banktausch im Replay anzeigen:** Den Tausch am selben Platz als Text darstellen, mit Menge und Typ beiderseits, zum Beispiel: „3 Weizen gegen 1 Erz getauscht“.

- [28] **Ritter-Opfer im Replay anzeigen:** Unter der Ritter-Anzeige den beraubten Spieler nennen, falls ein Spieler beraubt wurde (rot). Falls niemand beraubt wurde, dort blau „keiner beraubt“ anzeigen.

- [29] **Kartenabwurf nach einer Sieben im Replay anzeigen:** Wenn bei einer Sieben ein Spieler mit mehr als sieben Handkarten abwerfen muss, Spielerfarbe oder -name und die abgeworfene Anzahl textuell anzeigen, z. B. „Blau wirft 6 Karten ab“. Die Ressourcenaufteilung nur ergänzen, wenn sie aus den Aktionsdaten bekannt ist, z. B. „2 Holz, 3 Weizen, 1 Erz“; nichts erraten.

- [31] **Spielerhandel im Replay bei beiden Partnern anzeigen:** Den Handelshinweis (z. B. „Handel Blau – Rot“) neben beiden beteiligten Spieler-HUDs ausgeben. Zusätzlich bei jedem Spieler die Ressource anzeigen, die er durch den abgeschlossenen Tausch erhält, z. B. beim Verkäufer „erhält 1 Holz“ und beim Käufer „erhält 1 Erz“. Der Spieler am Zug kann ein Angebot machen und jederzeit selbst abbrechen. Andere Spieler können es annehmen, ablehnen, ein Gegenangebot machen oder ignorieren; ignorierte Angebote laufen bis zum Abbruch durch den Anbieter oder bis zum Zugende. Der Anbieter muss ein Gegenangebot nicht akzeptieren. Ein Tausch gilt erst als vollzogen, wenn Anbieter und Interessent die endgültigen Bedingungen akzeptiert haben und die Aktionsdaten den Abschluss bestätigen. `Trade_CancelTrade` bedeutet, dass der Anbieter das Angebot beendet hat, nicht automatisch, dass alle anderen Spieler abgelehnt haben. Ignorieren, ausdrückliche Ablehnung, Gegenangebot und Annahme als unterschiedliche Zustände behandeln; einzelne Antworten nur anzeigen, wenn sie semantisch eindeutig aus den aufgezeichneten `GAME_TRADE`-Daten hervorgehen. Partner, Ressourcen und Status nicht erraten.
