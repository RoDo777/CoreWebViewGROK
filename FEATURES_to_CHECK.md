# Features zur Prüfung

- [30] **Identische Wurf-Anzeige im Replay prüfen:** Der Nutzer sah aufeinanderfolgend „Schritt 107 / 144 Blau Wurf 6+6=12“ und „Schritt 108 / 144 Blau Wurf 6+6=12“. Im geprüften Action-Dump folgt auf `Base_RollDice` häufig `Base_EndTurn`, das keine zusätzlichen Würfelwerte enthält. Prüfen, ob der redundante sichtbare Schritt entfernt oder mit dem Wurf zusammengefasst werden kann, während der Zugwechsel intern erhalten bleibt. Identische Aktions-Payloads/Schritt-IDs werden beim Laden bereits dedupliziert.

- [32] **Spieleraustritte im Log prüfen:** Getrennt testen, ob ein eigener Austritt über den In-Game-Menüpunkt einen Austritts-Eintrag im Log erzeugt und ob der Austritt eines anderen Spielers als eingehendes Netzwerkereignis mitgeschrieben wird. Bei gewaltsamem Beenden der EXE ist erwartungsgemäß kein abschließender Austritts-Eintrag garantiert.
