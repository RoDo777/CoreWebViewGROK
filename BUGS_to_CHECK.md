# Zu prüfende Bugs

- [03] **Ressourcen-Blinken im Live-Spiel (Code-Fix vorhanden; Live-Test offen):**
  - Nach einem Würfelwurf blinken die erhaltenen Ressourcen auf der rechten Taktik-Map weiß/rot.
  - Während eines Handels bleibt die Markierung bestehen.
  - Beim Wechsel zum nächsten Spieler endet die Markierung.

- [20] **Eigene Gebäude und Straßen fehlten auf der Analyse-Map (Live-Tests teilweise bestätigt; Rejoin offen):** Der Parser akzeptiert `gameActionState` und `GAME_ACTION_STATE` auch für eingehende WebSocket-Aktionen. Eigene Bauaktionen waren bereits sichtbar; nun wurde auch die Platzierung des Spielers nach dem Nutzer auf der Taktik-Map bestätigt. Die Wiederherstellung nach Rejoin bleibt noch zu testen.

- [36] **Eigener Handkartenbestand weicht im Live-Spiel ab:** Im Spiel vom 22.12.2026 meldete das KI-Protokoll nach der eigenen Siedlung um 13:36:56 `Hand: 1 (3?)`, obwohl der Nutzer tatsächlich keine Karten mehr hatte. Zuvor standen bei tatsächlich 1 Wolle und 1 Weizen `Hand: 2 (1 Schaf, 1 Weiz, 2?)`. Nach der tatsächlich leeren Hand sah der Nutzer weiterhin Unsicherheit `+3/-2`. Ursache für falsche Gesamtzahl und zusätzliche unbekannte Karten anhand des Spiellogs prüfen; die tatsächliche Hand ist maßgeblich. Der vorhandene Reset beim Verbrauch wird nur bei intern gezählten null Handkarten ausgelöst.
