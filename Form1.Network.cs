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
                    var gasMatch = Regex.Match(
                        postData,
                        @"\\*""(?:gameActionState|GAME_ACTION_STATE)\\*""\s*:\s*\\*""([A-Za-z0-9+/=\\]+)\\*""",
                        RegexOptions.IgnoreCase);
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
                        if (botPlayer.HasLeftGame && !botPlayer.IsBot)
                        {
                            botPlayer.IsBot = true;
                            AppendActionDumpLine($"[BOT-REPLACEMENT] Bot übernimmt Spieler {botPlayer.Index} ({botPlayer.Name})");
                            UpdateProtocolPreview(force: true);
                        }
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
                bool containsActionState =
                    s.IndexOf("gameActionState", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("GAME_ACTION_STATE", StringComparison.OrdinalIgnoreCase) >= 0;
                if ((s.StartsWith("{") || s.StartsWith("[")) && containsActionState)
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

                if (string.IsNullOrEmpty(base64))
                    TryGetGameActionState(el, out base64);

                foreach (var prop in el.EnumerateObject())
                {
                    FindActionFieldsRecursive(prop.Value, ref base64, ref actionOwner);
                }
            }
        }

        private static bool TryGetGameActionState(JsonElement element, out string base64)
        {
            base64 = string.Empty;
            if (element.ValueKind != JsonValueKind.Object) return false;

            foreach (var property in element.EnumerateObject())
            {
                if (!property.Name.Equals("gameActionState", StringComparison.OrdinalIgnoreCase) &&
                    !property.Name.Equals("GAME_ACTION_STATE", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (property.Value.ValueKind != JsonValueKind.String) return false;
                base64 = property.Value.GetString() ?? string.Empty;
                return !string.IsNullOrEmpty(base64);
            }

            return false;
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

                CapturePlayerUserIds(body);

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
                        CapturePlayerUserIds(rawText);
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
                CapturePlayerColorPrefs(text);
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                HandleMatchPresenceEvent(root);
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
                HandleLiveChat(root);
            }
            catch { }
        }

        private void CapturePlayerUserIds(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;

            var identities = new List<(string Name, string UserId)>();
            try
            {
                using var doc = JsonDocument.Parse(json);
                CollectPlayerUserIds(doc.RootElement, identities);
            }
            catch (JsonException)
            {
                return;
            }

            if (identities.Count == 0 || IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)(() =>
            {
                bool changed = false;
                foreach (var (name, userId) in identities)
                {
                    _pendingPlayerUserIds[name] = userId;
                    var player = _players.Values.FirstOrDefault(p =>
                        p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (player == null) continue;

                    player.UserId = userId;
                    if (_pendingMatchLeaveUserIds.Contains(userId) && !player.HasLeftGame)
                    {
                        player.HasLeftGame = true;
                        changed = true;
                        AppendActionDumpLine($"[MATCH-LEAVE] Spieler {player.Index} ({player.Name}) hat das Spiel verlassen");
                    }
                }

                RememberLiveChatPlayers();
                if (changed) UpdateProtocolPreview(force: true);
                if (!_moveViewVisible) RefreshChatDisplay();
            }));
        }

        private static void CollectPlayerUserIds(JsonElement element, List<(string Name, string UserId)> identities)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                string name = TryReadString(element, "displayName", "playerName", "name", "userName");
                string userId = TryReadString(element, "userId", "user_id");
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(userId))
                    identities.Add((name, userId));

                foreach (var property in element.EnumerateObject())
                    CollectPlayerUserIds(property.Value, identities);
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                    CollectPlayerUserIds(item, identities);
            }
            else if (element.ValueKind == JsonValueKind.String)
            {
                string text = element.GetString() ?? "";
                if (text.Length > 2 && (text[0] == '{' || text[0] == '['))
                {
                    try
                    {
                        using var inner = JsonDocument.Parse(text);
                        CollectPlayerUserIds(inner.RootElement, identities);
                    }
                    catch (JsonException)
                    {
                    }
                }
            }
        }

        private void HandleMatchPresenceEvent(JsonElement root)
        {
            if (!root.TryGetProperty("match_presence_event", out var presence) ||
                presence.ValueKind != JsonValueKind.Object)
                return;

            var departedUserIds = ReadPresenceUserIds(presence, "leaves");
            var joinedUserIds = ReadPresenceUserIds(presence, "joins");
            if (departedUserIds.Count == 0 && joinedUserIds.Count == 0) return;
            if (IsDisposed || !IsHandleCreated) return;

            BeginInvoke((Action)(() =>
            {
                bool changed = false;
                foreach (string userId in departedUserIds)
                {
                    _pendingMatchLeaveUserIds.Add(userId);
                    var player = _players.Values.FirstOrDefault(p =>
                        p.UserId.Equals(userId, StringComparison.OrdinalIgnoreCase));
                    if (player == null || player.HasLeftGame) continue;

                    player.HasLeftGame = true;
                    changed = true;
                    AppendActionDumpLine($"[MATCH-LEAVE] Spieler {player.Index} ({player.Name}) hat das Spiel verlassen und wird auf den letzten Platz gesetzt");
                }

                foreach (string userId in joinedUserIds)
                {
                    _pendingMatchLeaveUserIds.Remove(userId);
                    var player = _players.Values.FirstOrDefault(p =>
                        p.UserId.Equals(userId, StringComparison.OrdinalIgnoreCase));
                    if (player == null || (!player.HasLeftGame && !player.IsBot)) continue;

                    player.HasLeftGame = false;
                    player.IsBot = false;
                    changed = true;
                    AppendActionDumpLine($"[MATCH-JOIN] Spieler {player.Index} ({player.Name}) wieder aktiv");
                }

                if (changed) UpdateProtocolPreview(force: true);
            }));
        }

        private static List<string> ReadPresenceUserIds(JsonElement presence, string propertyName)
        {
            var userIds = new List<string>();
            if (!presence.TryGetProperty(propertyName, out var presences) || presences.ValueKind != JsonValueKind.Array)
                return userIds;

            foreach (var item in presences.EnumerateArray())
            {
                string userId = TryReadString(item, "user_id", "userId");
                if (!string.IsNullOrWhiteSpace(userId)) userIds.Add(userId);
            }
            return userIds;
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
                if (_pendingPlayerUserIds.TryGetValue(p.Name, out string? userId))
                {
                    p.UserId = userId;
                    p.HasLeftGame = _pendingMatchLeaveUserIds.Contains(userId);
                }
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
            RememberLiveChatPlayers(playerSetup: true);
            RefreshChatDisplay();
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
                    JsonElement resultData = resData.Clone();
                    this.BeginInvoke((Action)(() =>
                    {
                        if (TryParseMultiplayerResult(resultData))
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
                        if (_startPlayerIndex >= 0)
                        {
                            _activePlayerIndex = _startPlayerIndex;
                            StartMyTurnTimer();
                            UpdateProtocolPreview(force: true);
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

                    if (TryGetGameActionState(dataElem, out string base64))
                    {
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
                bool containsActionState =
                    s.IndexOf("gameActionState", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("GAME_ACTION_STATE", StringComparison.OrdinalIgnoreCase) >= 0;
                if ((s.StartsWith("{") || s.StartsWith("[")) && containsActionState)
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
                if (TryGetGameActionState(el, out string b64))
                {
                    int owner = -1;
                    TryReadInt(el, "ACTION_OWNER_INDEX", out owner);
                    actions.Add((b64, owner));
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