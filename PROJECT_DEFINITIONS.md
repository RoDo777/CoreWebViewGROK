# Projektverfahren, Vereinbarungen und Festlegungen

Dieses Dokument hält projektweite Arbeitsweisen und bestätigte fachliche Entscheidungen fest. Feature- und Bugdetails bleiben in den jeweiligen Listen dokumentiert.

## Projekt und maßgeblicher Arbeitsordner

- GitHub-Projekt: `RoDo777/CoreWebViewGROK`, Branch `main`.
- Der maßgebliche Checkout für Änderungen und GitHub-Commits ist `CoreWebViewGROK-source`.
- Builds, Tests und Änderungen müssen sich auf diesen Checkout beziehen. Ein gleichnamiger oder älterer Arbeitsordner ist kein Ersatz dafür.
- Die Anwendung ist eine Windows-Forms-App für `net10.0-windows` und verwendet WebView2. Framework- und Paket-Upgrades sind eigene Änderungen und erfolgen nicht nebenbei.

## Arbeitsvereinbarungen

1. **Anforderung erfassen:** Neue Arbeit wird als Feature, Bug, Prüfung oder Überarbeitung eingeordnet. Bugs und Features werden nicht vermischt.
2. **Änderung begrenzen:** Es wird nur der gewünschte Umfang umgesetzt. Bestehendes Verhalten – besonders im Live-Spiel – bleibt erhalten, sofern eine Änderung nicht ausdrücklich gewünscht ist.
3. **Vorhandene Arbeit schützen:** Uncommittete Änderungen, Logs, Screenshots und andere lokale Dateien werden weder überschrieben noch entfernt, außer der Nutzer beauftragt dies ausdrücklich.
4. **Prüfen und dokumentieren:** Änderungen werden mit dem kleinstmöglichen passenden Build oder Test geprüft. Manuelle Prüfungen werden in den Testlisten festgehalten; ein Feature gilt erst nach erfolgreicher Prüfung als abgeschlossen.
5. **App-Ausgabe:** Eine laufende App darf nicht überschrieben werden. Vor einem Build in ihren Ausgabeordner muss sie geschlossen sein; andernfalls wird eine separate Build-Ausgabe verwendet.
6. **GitHub:** Änderungen werden nicht automatisch committet oder gepusht. Vor einem Check-in sind der maßgebliche Checkout und dessen Änderungen zu prüfen.

## Ablage der Arbeitslisten

- `FEATURES_to_IMPLEMENT.md`: gewünschte, noch nicht umgesetzte Features.
- `FEATURES_to_TEST.md`: umgesetzte Features, die noch manuell geprüft werden müssen.
- `FEATURES_to_CHECK.md`: Feature-Fragen oder Verhalten, das noch untersucht werden muss.
- `FEATURES_Tests_finished.md`: erfolgreich geprüfte Features.
- `BUGS_to_CHECK.md`: beobachtete Fehler, die noch untersucht oder behoben werden müssen.
- `FEATURES_to_REFACTOR.md`: vorgemerkte strukturelle Überarbeitungen ohne beabsichtigte Verhaltensänderung.

Ein Eintrag wird zwischen Listen verschoben, wenn sich sein Status ändert; er wird nicht als erledigt markiert, nur weil Code geändert oder gebaut wurde.

## Fachliche und UI-Festlegungen

- **Live-Spiel und Replay:** Replay-spezifische Darstellung und Steuerung werden auf die Replay-Ansicht begrenzt. Die Live-Ansicht wird dadurch nicht unbeabsichtigt verändert.
- **Öffentliche Siegpunkte:** Im Spieler-Badge werden öffentliche Siegpunkte angezeigt. Verdeckte Siegpunkt-Entwicklungskarten werden nicht in dieser Anzeige offengelegt.
- **Rang bei Spieleraustritt:** Ein Spieler, der das Match endgültig verlässt, wird unabhängig von seiner Punktzahl als Letzter gewertet. Kehrt er zurück, bevor er vollständig durch einen Bot ersetzt wurde, wird er wieder normal gerankt. Bloße Channel-Abgänge gelten nicht automatisch als endgültiger Match-Austritt.
- **Replay-Spieleranzeigen:** Das Replay-HUD soll quadratisch sein. Der Rang steht links oben; die Handkartenzahl liegt nahe bei den Ressourcenfeldern. Die Unsicherheit wird mit vorangestelltem Minuszeichen dargestellt und erhält einen eigenen Hover-Tipp. Sie ist nicht mit dem weißen Siegpunkte-Badge auf schwarzem Grund zu verwechseln.
- **Replay-Würfel:** Nach dem Zugende wird die Würfelanzeige beim Wechsel zum nächsten Spieler ausgeblendet und erst nach dessen Wurf wieder angezeigt.

## Replay starten

Die Anwendung unterstützt den Start mit `--replay` und optional einem Logdateipfad:

```text
CoreWebViewGROK.exe --replay "Pfad\zur\catan_log-Datei.txt"
```

Wird kein Pfad angegeben, sucht die Anwendung selbst nach einer passenden Logdatei. Für reproduzierbare Vergleiche sollte der gewünschte Logpfad explizit angegeben werden.

## Umgang mit Spiel- und Diagnosedaten

- Logs, Action-Dumps und Screenshots können Spiel- oder Nutzerdaten enthalten. Sie werden nur dann eingecheckt, wenn sie als erforderliche Projektdateien bestätigt wurden.
- Temporäre Build-Ausgaben und erzeugte Laufzeitdateien gehören nicht in einen Check-in.
- Originale Replay-Logs werden bei Analyse oder Tests nicht verändert.

## Änderungen an diesen Festlegungen

Neue projektweite Regeln oder Änderungen an bestehenden Entscheidungen werden hier ergänzt. Ungeklärte fachliche Fragen bleiben offen, bis der Nutzer eine Entscheidung trifft; eine technische Zwischenlösung ist keine dauerhafte Festlegung.
