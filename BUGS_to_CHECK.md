# Zu prüfende Bugs

- [03] **Ressourcen-Blinken im Live-Spiel (Code-Fix vorhanden; Live-Test offen):**
  - Nach einem Würfelwurf blinken die erhaltenen Ressourcen auf der rechten Taktik-Map weiß/rot.
  - Während eines Handels bleibt die Markierung bestehen.
  - Beim Wechsel zum nächsten Spieler endet die Markierung.

- [20] **Eigene Gebäude und Straßen fehlten auf der Analyse-Map (Live-Tests teilweise bestätigt; Rejoin offen):** Der Parser akzeptiert `gameActionState` und `GAME_ACTION_STATE` auch für eingehende WebSocket-Aktionen. Eigene Bauaktionen waren bereits sichtbar; nun wurde auch die Platzierung des Spielers nach dem Nutzer auf der Taktik-Map bestätigt. Die Wiederherstellung nach Rejoin bleibt noch zu testen.
