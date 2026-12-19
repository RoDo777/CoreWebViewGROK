//=========================================================== 18:12 21:44 =
// Volltreffer in Form1.Network.cs – beide Ursachen gefunden und behoben:
// 1. Regex-Bug: (?:\\+|"") passte NICHT auf maskiertes JSON (\"seed\":) -> daher immer Seed:- und falsche Farben.
//    Fix: \\*"" (matcht 0, 1 oder mehr Backslashes vor dem Anfuehrungszeichen) bei Seed, ColorSeed & StartPlayer.
// 2. [OUT]-POST-Bug: ProcessNakamaPostRequest las postData nur per CDP-Abfrage statt direkt aus request.postData
//    und suchte gameActionState nur auf oberster Ebene -> jetzt inline + Fallback + rekursiv/Regex.
// 3. ApplyPlayerNamesAndColors zeigt Wunschfarben bereits vorab und rechnet exakt um, sobald Seed + ColorSeed da sind.
// Komplett per 1-Klick-Copy -> Strg+A -> Strg+V in Form1.Network.cs uebernehmen -> Strg+Shift+B.

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using System.Diagnostics;

namespace CoreWebView2
{
    public partial class Form1
    {
        private void DumpRawPayload(string tag, string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            foreach (var b in _blacklist)
            {
                if (json.Contains(b, StringComparison.OrdinalIgnoreCase)) return;
            }
            if (json.Length > 15000) return;
            LogToFile(tag, json);
        }

        private async void ProcessNakamaPostRequest(string reqJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(reqJson);
                string postData = "";

                // 1. Zuerst direkt inline aus request.postData lesen (schnell & zuverlaessig)
                if (doc.RootElement.TryGetProperty("request", out var reqObj) &&
                    reqObj.ValueKind == JsonValueKind.Object &&
                    reqObj.TryGetProperty("postData", out var inlinePost) &&
                    inlinePost.ValueKind == JsonValueKind.String)
                {
                    postData = inlinePost.GetString() ?? "";
                }

                // 2. Fallback: falls nicht inline, ueber CDP Network.getRequestPostData holen
                if (string.IsNullOrEmpty(postData) &&
                    doc.RootElement.TryGetProperty("requestId", out var reqIdElem))
                {
                    string reqId = reqIdElem.GetString() ?? "";
                    if (!string.IsNullOrEmpty(reqId))
                    {
                        string postRes = await webView21.CoreWebView2.CallDevToolsProtocolMethodAsync(
                            "Network.getRequestPostData", $"{{\"requestId\":\"{reqId}\"}}");
                        using var postDoc = JsonDocument.Parse(postRes);
                        if (postDoc.RootElement.TryGetProperty("postData", out var postDataElem))
                            postData = postDataElem.GetString() ?? "";
                    }
                }

                if (string.IsNullOrEmpty(postData)) return;

                DumpRawPayload("HTTP_REQ_OUT", postData);

                string base64 = "";
                int actionOwner = -1;

                try
                {
                    using var bodyDoc = JsonDocument.Parse(postData);
                    FindActionFieldsRecursive(bodyDoc.RootElement, ref base64, ref actionOwner);
                }
                catch { }

                // Regex-Fallback fuer beliebig tief maskiertes JSON
                if (string.IsNullOrEmpty(base64))
                {
                    var gasMatch = Regex.Match(postData, @"\\*""gameActionState\\*""\s*:\s*\\*""([A-Za-z0-9+/=\\]+)\\*""");
                    if (gasMatch.Success) base64 = gasMatch.Groups[1].Value.Replace("\\/", "/");
                }
                if (actionOwner < 0)
                {
                    var ownerMatch = Regex.Match(postData, @"\\*""ACTION_OWNER_INDEX\\*""\s*:\s*(-?\d+)");
                    if (ownerMatch.Success && int.TryParse(ownerMatch.Groups[1].Value, out int parsedOwner))
                        actionOwner = parsedOwner;
                }

                if (!string.IsNullOrEmpty(base64))
                {
                    if (_myPlayerIndex < 0 && actionOwner >= 0)
                        _myPlayerIndex = actionOwner;

                    if (actionOwner >= 0 && _myPlayerIndex >= 0 && actionOwner != _myPlayerIndex)
                    {
                        var botPlayer = GetOrCreatePlayer(actionOwner);
                        botPlayer.IsBot = true;
                    }

                    if (TryDecodeGameAction(base64, actionOwner, out string actionSummary, "OUT"))
                    {
                        LogToFile("ACTION_OUT", actionSummary);
                    }
                }
            }
            catch { }
        }

        private static void FindActionFieldsRecursive(JsonElement el, ref string base64, ref int actionOwner)
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                string s = el.GetString() ?? "";
                if ((s.StartsWith("{") || s.StartsWith("[")) && s.Contains("gameActionState"))
                {
                    try
                    {
                        using var sub = JsonDocument.Parse(s);
                        FindActionFieldsRecursive(sub.RootElement, ref base64, ref actionOwner);
                    }
                    catch { }
                }
                return;
            }

            if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                    FindActionFieldsRecursive(item, ref base64, ref actionOwner);
                return;
            }

            if (el.ValueKind == JsonValueKind.Object)
            {
                if (actionOwner < 0 && TryReadInt(el, "ACTION_OWNER_INDEX", out int ao))
                    actionOwner = ao;

                if (string.IsNullOrEmpty(base64) &&
                    el.TryGetProperty("gameActionState", out var gasElem) &&
                    gasElem.ValueKind == JsonValueKind.String)
                {
                    string b = gasElem.GetString() ?? "";
                    if (!string.IsNullOrEmpty(b)) base64 = b;
                }

                foreach (var prop in el.EnumerateObject())
                {
                    FindActionFieldsRecursive(prop.Value, ref base64, ref actionOwner);
                }
            }
        }

        private async void CoreWebView2_WebResourceResponseReceived(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
        {
            try
            {
                string uri = e.Request.Uri;
                if (!uri.Contains("nakamacloud.io") && !uri.Contains("catanuniverse.com")) return;
                if (!uri.Contains("/v2/rpc/")) return;

                var stream = await e.Response.GetContentAsync();
                if (stream == null) return;

                using var reader = new System.IO.StreamReader(stream);
                string body = await reader.ReadToEndAsync();
                if (string.IsNullOrWhiteSpace(body)) return;

                if (uri.Contains("GAME_GET_GAMESTATE_AND_ACTIONS_V3"))
                {
                    LogToFile("HTTP_REJOIN", body.Length > 8000 ? body.Substring(0, 8000) + "..." : body);
                    ProcessRejoinPayload(body);
                    return;
                }

                if (body.Length < 500000)
                {
                    if (uri.Contains("GAME_ACTION_V3"))
                        LogToFile("ACTION_RESP", body);
                    else
                        DumpRawPayload("HTTP_RESP", $"{uri}\n{body}");

                    if (TryExtractSeed(body, out int httpSeed) && httpSeed != _currentSeed)
                    {
                        ApplyMatchSeed(httpSeed, "SEED-HTTP");
                    }
                    CaptureTurnTimers(body);
                    CapturePlayerColorPrefs(body);
                    if (TryExtractColorSeed(body, out int httpColorSeed) && httpColorSeed != _currentColorSeed)
                    {
                        _currentColorSeed = httpColorSeed;
                        AppendActionDumpLine($"[COLOR-SEED-HTTP] {httpColorSeed}");
                        this.BeginInvoke((Action)(() =>
                        {
                            if (_lastOrderedNames.Count >= 3) ApplyPlayerNamesAndColors(_lastOrderedNames);
                        }));
                    }
                }
            }
            catch (System.Runtime.InteropServices.COMException) { }
            catch { }
        }

        private void ProcessIncomingData(string jsonPayload)
        {
            try
            {
                using var doc = JsonDocument.Parse(jsonPayload);
                var root = doc.RootElement;
                if (root.TryGetProperty("response", out var resp) && resp.TryGetProperty("payloadData", out var pd))
                {
                    string rawText = pd.GetString() ?? "";
                    if (!string.IsNullOrEmpty(rawText))
                    {
                        ParseMessage(rawText);
                    }
                }
            }
            catch { }
        }

        private void ParseMessage(string text)
        {
            try
            {
                CaptureTurnTimers(text);
                CapturePlayerColorPrefs(text);
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.TryGetProperty("notifications", out var notifWrap) &&
                    notifWrap.TryGetProperty("notifications", out var notifs) &&
                    notifs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var n in notifs.EnumerateArray())
                    {
                        if (n.TryGetProperty("content", out var contentElem))
                        {
                            string contentStr = contentElem.GetString() ?? "";
                            if (!string.IsNullOrEmpty(contentStr))
                            {
                                ParseInnerPayload(contentStr);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static bool TryExtractSeed(string text, out int seed)
        {
            seed = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var m = Regex.Match(text, @"\\*""seed\\*""\s*:\s*(-?\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out seed) && seed != 0;
        }

        private static bool TryExtractColorSeed(string text, out int colorSeed)
        {
            colorSeed = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var m = Regex.Match(text, @"\\*""colorSeed\\*""\s*:\s*(-?\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out colorSeed) && colorSeed != 0;
        }

        private static bool TryExtractStartPlayer(string text, out int startPlayer)
        {
            startPlayer = -1;
            if (string.IsNullOrEmpty(text)) return false;
            var m = Regex.Match(text, @"\\*""startPlayer\\*""\s*:\s*(\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out startPlayer) && startPlayer >= 0 && startPlayer <= 5;
        }

        private static bool TryReadInt(JsonElement obj, string prop, out int val)
        {
            val = 0;
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el))
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out val)) return true;
                if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out val)) return true;
            }
            return false;
        }

        private static bool TryReadDouble(JsonElement obj, string prop, out double val)
        {
            val = 0;
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el))
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out val)) return true;
                if (el.ValueKind == JsonValueKind.String && double.TryParse(el.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out val)) return true;
            }
            return false;
        }

        private void CaptureTurnTimers(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            if (json.IndexOf("turnTime", StringComparison.OrdinalIgnoreCase) < 0 &&
                json.IndexOf("turntimers", StringComparison.OrdinalIgnoreCase) < 0)
                return;

            try
            {
                using var doc = JsonDocument.Parse(json);
                CaptureTurnTimers(doc.RootElement);
            }
            catch { }
        }

        private void CaptureTurnTimers(JsonElement el)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("gameInfo", out var gameInfo) && gameInfo.ValueKind == JsonValueKind.Object)
                    ApplyMatchTurnTimers(gameInfo);

                if (el.TryGetProperty("turntimers", out var catalog) && catalog.ValueKind == JsonValueKind.Object)
                    RememberTurnTimerCatalog(catalog);

                foreach (var prop in el.EnumerateObject())
                    CaptureTurnTimers(prop.Value);
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                    CaptureTurnTimers(item);
            }
            else if (el.ValueKind == JsonValueKind.String)
            {
                string text = el.GetString() ?? "";
                if (text.Length > 2 && text[0] == '{' &&
                    (text.IndexOf("turnTime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     text.IndexOf("turntimers", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    CaptureTurnTimers(text);
                }
            }
        }

        private void ApplyMatchTurnTimers(JsonElement gameInfo)
        {
            if (gameInfo.TryGetProperty("expansions", out var expansions) && expansions.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in expansions.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) continue;
                    string name = item.GetString() ?? "";
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    _matchExpansion = name;
                    break;
                }
            }

            if (TryReadInt(gameInfo, "turnTimerPlayer", out int playerSeconds) && playerSeconds > 0)
            {
                _ownTurnSeconds = playerSeconds;
                _ownTurnSecondsFromMatch = true;
            }
            else if (TryReadInt(gameInfo, "turnTime", out int turnSeconds) && turnSeconds > 0)
            {
                _ownTurnSeconds = turnSeconds;
                _ownTurnSecondsFromMatch = true;
            }

            ApplyExpansionTurnTimers();
        }

        private void RememberTurnTimerCatalog(JsonElement turntimers)
        {
            ReadTurnTimerMap(turntimers, "default", _defaultTurnSeconds);
            ReadTurnTimerMap(turntimers, "start", _startTurnSecondsByExpansion);
            ApplyExpansionTurnTimers();
        }

        private static void ReadTurnTimerMap(JsonElement turntimers, string phase, Dictionary<string, int> target)
        {
            if (!turntimers.TryGetProperty(phase, out var map) || map.ValueKind != JsonValueKind.Object) return;
            foreach (var entry in map.EnumerateObject())
            {
                if (entry.Value.ValueKind == JsonValueKind.Number && entry.Value.TryGetInt32(out int seconds) && seconds > 0)
                    target[entry.Name] = seconds;
            }
        }

        private void ApplyExpansionTurnTimers()
        {
            if (string.IsNullOrEmpty(_matchExpansion)) return;

            if (!_ownTurnSecondsFromMatch &&
                _defaultTurnSeconds.TryGetValue(_matchExpansion, out int normalSeconds) &&
                normalSeconds > 0)
            {
                _ownTurnSeconds = normalSeconds;
            }

            if (_startTurnSecondsByExpansion.TryGetValue(_matchExpansion, out int setupSeconds) && setupSeconds > 0)
                _startTurnSeconds = setupSeconds;
        }

        private static string TryReadString(JsonElement obj, params string[] props)
        {
            if (obj.ValueKind != JsonValueKind.Object) return "";
            foreach (var p in props)
            {
                if (obj.TryGetProperty(p, out var el) && el.ValueKind == JsonValueKind.String)
                {
                    string s = el.GetString() ?? "";
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
            }
            return "";
        }

        private void ApplyPlayerNamesAndColors(List<string> orderedNames)
        {
            if (orderedNames.Count < 3) return;
            _lastOrderedNames.Clear();
            _lastOrderedNames.AddRange(orderedNames);

            for (int i = 0; i < orderedNames.Count; i++)
            {
                var p = GetOrCreatePlayer(i);
                p.Name = orderedNames[i];
                if (_pendingColorPrefs.TryGetValue(p.Name, out var info) && info.elo > 0)
                {
                    p.Elo = info.elo;
                }
                if (p.Name.Equals("sommerbreze", StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Equals("Led Zeppelin 1965", StringComparison.OrdinalIgnoreCase))
                {
                    _myPlayerIndex = i;
                }
            }

            var prefArr = new (int prefColor, bool isAi)[orderedNames.Count];
            for (int i = 0; i < orderedNames.Count; i++)
            {
                if (_pendingColorPrefs.TryGetValue(orderedNames[i], out var info))
                    prefArr[i] = (info.prefColor, false);
                else
                    prefArr[i] = (-1, true);
            }

            if (_currentColorSeed != 0 && _currentSeed != 0)
            {
                int[] assignedColors = CatanBoardGenerator.ComputePlayerColors(_currentSeed, _currentColorSeed, prefArr);
                for (int i = 0; i < assignedColors.Length; i++)
                {
                    CatanBoardControl.PlayerColorMap[i] = assignedColors[i];
                }
            }
            else
            {
                int[] assignedColors = CatanBoardGenerator.ComputePlayerColors(0, 0, prefArr);
                for (int i = 0; i < assignedColors.Length; i++)
                {
                    CatanBoardControl.PlayerColorMap[i] = assignedColors[i];
                }
            }

            var dbg = string.Join(", ", orderedNames.Select((n, idx) =>
                $"{idx}={n}(pref={prefArr[idx].prefColor}->{CatanBoardControl.GetPlayerColorName(idx)})"));
            AppendActionDumpLine($"[PLAYERS] cSeed={_currentColorSeed} | {dbg}");
        }

        private void RememberColorPref(string name, int prefColor, int altColor, double elo)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            if (_pendingColorPrefs.TryGetValue(name, out var existing))
            {
                if (prefColor < 0) prefColor = existing.prefColor;
                if (altColor < 0) altColor = existing.altColor;
                if (elo <= 0) elo = existing.elo;
            }
            if (prefColor < 0 && altColor < 0 && elo <= 0) return;
            _pendingColorPrefs[name] = (prefColor, altColor, elo);
        }

        private void CapturePlayerColorPrefs(string json)
        {
            if (TryCapturePlayerColorPrefs(json) && _lastOrderedNames.Count >= 3)
            {
                this.BeginInvoke((Action)(() => ApplyPlayerNamesAndColors(_lastOrderedNames)));
            }
        }

        private bool TryCapturePlayerColorPrefs(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            if (json.IndexOf("playercolor", StringComparison.OrdinalIgnoreCase) < 0 &&
                json.IndexOf("COLOR_PLAYER_", StringComparison.Ordinal) < 0)
                return false;

            try
            {
                using var doc = JsonDocument.Parse(json);
                return CapturePlayerColorPrefs(doc.RootElement);
            }
            catch
            {
                return false;
            }
        }

        private bool CapturePlayerColorPrefs(JsonElement el)
        {
            bool changed = false;
            if (el.ValueKind == JsonValueKind.Object)
            {
                string name = TryReadString(el, "displayName", "name", "playerName");
                if (!string.IsNullOrWhiteSpace(name) && TryReadPlayerColor(el, "playercolor", out int pref))
                {
                    int previous = _pendingColorPrefs.TryGetValue(name, out var existing) ? existing.prefColor : -1;
                    RememberColorPref(name, pref, -1, 0);
                    if (previous != pref) changed = true;
                }

                foreach (var prop in el.EnumerateObject())
                {
                    if (CapturePlayerColorPrefs(prop.Value)) changed = true;
                }
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                {
                    if (CapturePlayerColorPrefs(item)) changed = true;
                }
            }
            else if (el.ValueKind == JsonValueKind.String)
            {
                string text = el.GetString() ?? "";
                if (text.Length > 2 && text[0] == '{' &&
                    (text.IndexOf("playercolor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     text.IndexOf("COLOR_PLAYER_", StringComparison.Ordinal) >= 0))
                {
                    if (TryCapturePlayerColorPrefs(text)) changed = true;
                }
            }
            return changed;
        }

        private static bool TryReadPlayerColor(JsonElement obj, string property, out int color)
        {
            color = -1;
            if (!obj.TryGetProperty(property, out var el)) return false;
            if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int numeric) && numeric >= 0)
            {
                color = numeric;
                return true;
            }
            if (el.ValueKind == JsonValueKind.String)
                return TryParsePlayerColorToken(el.GetString(), out color);
            return false;
        }

        private static bool TryParsePlayerColorToken(string? text, out int color)
        {
            color = -1;
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (int.TryParse(text, out int numeric) && numeric >= 0)
            {
                color = numeric;
                return true;
            }

            switch (text.Trim().ToUpperInvariant())
            {
                case "COLOR_PLAYER_RED": color = 0; return true;
                case "COLOR_PLAYER_BLUE": color = 1; return true;
                case "COLOR_PLAYER_ORANGE": color = 2; return true;
                case "COLOR_PLAYER_CREMEWHITE":
                case "COLOR_PLAYER_WHITE":
                case "COLOR_PLAYER_SILVER": color = 3; return true;
                case "COLOR_PLAYER_BROWN": color = 4; return true;
                case "COLOR_PLAYER_GREEN": color = 5; return true;
                case "COLOR_PLAYER_PINK": color = 12; return true;
                case "COLOR_PLAYER_PURPLE": color = 13; return true;
                default: return false;
            }
        }

        private bool TryParseParticipants(JsonElement root, out List<string> orderedNames)
        {
            orderedNames = new List<string>();
            if (!root.TryGetProperty("participants", out var parts) || parts.ValueKind != JsonValueKind.Array)
                return false;

            foreach (var part in parts.EnumerateArray())
            {
                string name = TryReadString(part, "displayName", "name", "userName");
                if (string.IsNullOrWhiteSpace(name)) continue;
                orderedNames.Add(name);

                int prefColor = -1;
                int altColor = -1;
                double elo = 0;

                if (part.TryGetProperty("scriptData", out var sd) && sd.ValueKind == JsonValueKind.Object)
                {
                    if (sd.TryGetProperty("elo", out var eloObj) && eloObj.ValueKind == JsonValueKind.Object)
                    {
                        TryReadDouble(eloObj, "CatanBaseGame", out elo);
                    }
                    if (sd.TryGetProperty("equipmentItems", out var eq) &&
                        eq.ValueKind == JsonValueKind.Object &&
                        eq.TryGetProperty("BoardPieces", out var bp) &&
                        bp.ValueKind == JsonValueKind.Object)
                    {
                        TryReadPlayerColor(bp, "colorId", out prefColor);
                        TryReadPlayerColor(bp, "alternativeColorId", out altColor);
                    }
                    TryReadPlayerColor(sd, "playercolor", out int detailColor);
                    if (prefColor < 0) prefColor = detailColor;
                }
                RememberColorPref(name, prefColor, altColor, elo);
            }
            return orderedNames.Count >= 3;
        }

        private bool TryParseMultiplayerResult(JsonElement dataElem)
        {
            if (dataElem.ValueKind != JsonValueKind.Object) return false;
            if (!dataElem.TryGetProperty("win_lose", out var wlArr) || wlArr.ValueKind != JsonValueKind.Array)
                return false;

            bool anyUpdated = false;
            foreach (var item in wlArr.EnumerateArray())
            {
                string pName = TryReadString(item, "playerName", "displayName", "name");
                if (string.IsNullOrWhiteSpace(pName)) continue;

                var target = _players.Values.FirstOrDefault(p => p.Name.Equals(pName, StringComparison.OrdinalIgnoreCase));
                if (target == null) continue;

                if (TryReadDouble(item, "eloBefore", out double eloBefore) && eloBefore > 0)
                    target.Elo = eloBefore;
                if (TryReadDouble(item, "increaseElo", out double incElo))
                    target.EloDelta = incElo;

                anyUpdated = true;
            }
            return anyUpdated;
        }

        private void ParseInnerPayload(string innerJson)
        {
            try
            {
                if (TryExtractSeed(innerJson, out int wsSeed) && wsSeed != _currentSeed)
                {
                    ApplyMatchSeed(wsSeed, "SEED-WS");
                }
                if (TryExtractColorSeed(innerJson, out int wsColorSeed) && wsColorSeed != _currentColorSeed)
                {
                    _currentColorSeed = wsColorSeed;
                    AppendActionDumpLine($"[COLOR-SEED] {wsColorSeed}");
                    this.BeginInvoke((Action)(() =>
                    {
                        if (_lastOrderedNames.Count >= 3) ApplyPlayerNamesAndColors(_lastOrderedNames);
                        UpdateProtocolPreview(force: true);
                    }));
                }
                if (TryExtractStartPlayer(innerJson, out int spIdx))
                {
                    _startPlayerIndex = spIdx;
                }

                using var doc = JsonDocument.Parse(innerJson);
                var root = doc.RootElement;

                string msgType = TryReadString(root, "@class", "extCode");

                if (TryParseParticipants(root, out var partNames))
                {
                    this.BeginInvoke((Action)(() =>
                    {
                        ApplyPlayerNamesAndColors(partNames);
                        UpdateProtocolPreview(force: true);
                    }));
                }

                if (root.TryGetProperty("extCode", out var extElem) && extElem.GetString() == "GAME_MULTIPLAYER_RESULT" &&
                    root.TryGetProperty("data", out var resData) && resData.ValueKind == JsonValueKind.Object)
                {
                    this.BeginInvoke((Action)(() =>
                    {
                        if (TryParseMultiplayerResult(resData))
                        {
                            StopMyTurnTimer();
                            _lastActionHint = "Spielende";
                            UpdateProtocolPreview(force: true);
                        }
                    }));
                    return;
                }

                if (root.TryGetProperty("extCode", out var extStartElem) && extStartElem.GetString() == "GAME_START_GAMELOGIC")
                {
                    this.BeginInvoke((Action)(() =>
                    {
                        if (_startPlayerIndex >= 0 && _startPlayerIndex == _myPlayerIndex)
                        {
                            StartMyTurnTimer(_startTurnSeconds);
                        }
                    }));
                }

                if (root.TryGetProperty("data", out var dataElem) && dataElem.ValueKind == JsonValueKind.Object)
                {
                    if (TryExtractSeed(dataElem.ToString(), out int dSeed) && dSeed != _currentSeed)
                    {
                        ApplyMatchSeed(dSeed, "SEED-DATA");
                    }

                    if (dataElem.TryGetProperty("matchData", out var md) && md.ValueKind == JsonValueKind.Object)
                    {
                        if (md.TryGetProperty("gameSetup", out var gs) && gs.ValueKind == JsonValueKind.Object)
                        {
                            if (TryReadInt(gs, "seed", out int gsSeed) && gsSeed != 0 && gsSeed != _currentSeed)
                                ApplyMatchSeed(gsSeed, "SEED-GS");
                            if (TryReadInt(gs, "colorSeed", out int gsColSeed) && gsColSeed != 0 && gsColSeed != _currentColorSeed)
                                _currentColorSeed = gsColSeed;
                            if (TryReadInt(gs, "startPlayer", out int gsStart))
                                _startPlayerIndex = gsStart;
                        }

                        if (md.TryGetProperty("players", out var pArr) && pArr.ValueKind == JsonValueKind.Array)
                        {
                            var mdNames = new List<string>();
                            foreach (var pl in pArr.EnumerateArray())
                            {
                                string pn = TryReadString(pl, "displayName", "name", "playerName");
                                if (!string.IsNullOrWhiteSpace(pn)) mdNames.Add(pn);
                            }
                            if (mdNames.Count >= 3)
                            {
                                this.BeginInvoke((Action)(() =>
                                {
                                    ApplyPlayerNamesAndColors(mdNames);
                                    UpdateProtocolPreview(force: true);
                                }));
                            }
                        }
                    }

                    int actionOwner = -1;
                    if (dataElem.TryGetProperty("ACTION_OWNER_INDEX", out var aoElem) && aoElem.ValueKind == JsonValueKind.Number)
                        actionOwner = aoElem.GetInt32();

                    if (dataElem.TryGetProperty("gameActionState", out var gasElem) && gasElem.ValueKind == JsonValueKind.String)
                    {
                        string base64 = gasElem.GetString() ?? "";
                        if (!string.IsNullOrEmpty(base64))
                        {
                            if (TryDecodeGameAction(base64, actionOwner, out string actionSummary, "IN"))
                            {
                                LogToFile("ACTION_IN", actionSummary);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void ProcessRejoinPayload(string body)
        {
            try
            {
                if (TryExtractSeed(body, out int rSeed) && rSeed != _currentSeed)
                {
                    ApplyMatchSeed(rSeed, "SEED-REJOIN");
                }
                if (TryExtractColorSeed(body, out int rColSeed) && rColSeed != _currentColorSeed)
                {
                    _currentColorSeed = rColSeed;
                }
                if (TryExtractStartPlayer(body, out int rStart))
                {
                    _startPlayerIndex = rStart;
                }

                using var doc = JsonDocument.Parse(body);
                var actions = new List<(string base64, int owner)>();
                var names = new List<string>();
                CollectRejoinData(doc.RootElement, actions, names);

                this.BeginInvoke((Action)(() =>
                {
                    if (names.Count >= 3) ApplyPlayerNamesAndColors(names);

                    int replayed = 0;
                    foreach (var (base64, owner) in actions)
                    {
                        if (TryDecodeGameAction(base64, owner, out _, "REJOIN"))
                            replayed++;
                    }
                    if (replayed > 0)
                    {
                        AppendActionDumpLine($"[REJOIN-SYNC] {replayed} Aktionen nachgeladen");
                        UpdateProtocolPreview(force: true);
                    }
                }));
            }
            catch { }
        }

        private void CollectRejoinData(JsonElement el, List<(string base64, int owner)> actions, List<string> names)
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                string s = el.GetString() ?? "";
                if ((s.StartsWith("{") || s.StartsWith("[")) && s.Contains("gameActionState"))
                {
                    try
                    {
                        using var sub = JsonDocument.Parse(s);
                        CollectRejoinData(sub.RootElement, actions, names);
                    }
                    catch { }
                }
                return;
            }

            if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                    CollectRejoinData(item, actions, names);
                return;
            }

            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("gameActionState", out var gas) && gas.ValueKind == JsonValueKind.String)
                {
                    string b64 = gas.GetString() ?? "";
                    int owner = -1;
                    TryReadInt(el, "ACTION_OWNER_INDEX", out owner);
                    if (!string.IsNullOrEmpty(b64)) actions.Add((b64, owner));
                }

                if (names.Count == 0 && el.TryGetProperty("players", out var pArr) && pArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pl in pArr.EnumerateArray())
                    {
                        string pn = TryReadString(pl, "displayName", "name", "playerName");
                        if (!string.IsNullOrWhiteSpace(pn)) names.Add(pn);
                    }
                }

                foreach (var prop in el.EnumerateObject())
                {
                    CollectRejoinData(prop.Value, actions, names);
                }
            }
        }
    }
}
// Naechster Schritt: Strg+Shift+B -> Testlauf (Seed, echte Farben & deine [OUT]-Zuege sollten jetzt alle sofort da sein).
// Danach erst alle funktionierenden Dateien sauber auf GitHub pushen.
//======================================================================