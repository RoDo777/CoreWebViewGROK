using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CoreWebView2
{
    public partial class Form1
    {
        private const int WM_SETREDRAW = 0x000B;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private ReplayMatch? _loadedReplay;
        private List<(string Base64, int Owner)> _replayActions = new();
        private int _replayCursor;
        private string? _replayLogPathUsed;

        private sealed class ReplayMatch
        {
            public int Seed;
            public int ColorSeed;
            public int StartPlayer = -1;
            public List<string> Names = new();
            public List<(string Name, int Color)> ColorPrefs = new();
            public List<(string Base64, int Owner)> Actions = new();
            public string MatchId = "";
            public Dictionary<string, string> UserNames = new(StringComparer.OrdinalIgnoreCase);
            public List<ReplayChatEntry> Chat = new();
        }

        private static readonly Regex ReplayActionRegex = new(
            @"game_?action_?state\\*""\s*:\s*\\*""([A-Za-z0-9+/=]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private string ReplayLatestLog(string? explicitPath)
        {
            if (_boardView == null) return "Brett fehlt";
            if (_replayInProgress) return "Nachspielen läuft schon";

            string? path = !string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath)
                ? explicitPath
                : FindLatestLogFile();
            _replayLogPathUsed = path;
            if (path == null)
            {
                SetReplayStatus("Keine Logdatei gefunden");
                return "Keine Logdatei";
            }

            try
            {
                _replayInProgress = true;
                if (_btnReplay != null) _btnReplay.Enabled = false;
                StopMyTurnTimer();

                var blocks = ReadLogBlocks(path);
                ReplayMatch? match = PickReplayMatch(blocks);
                if (match == null || match.Seed == 0)
                {
                    SetReplayStatus("Log ohne Partie-Seed");
                    return "Log ohne Partie-Seed: " + path;
                }

                var actions = DeduplicateReplayActions(match.Actions, out int[] actionCounts);
                match.Chat = PrepareReplayChat(match, actionCounts);
                _loadedReplay = match;
                _replayActions = actions;
                ShowMoveView(true);
                ShowReplayStep(actions.Count);

                int buildings = _boardView.Buildings.Count;
                int roads = _boardView.Roads.Count;
                var sb = new StringBuilder();
                sb.AppendLine("file=" + path);
                sb.AppendLine($"seed={match.Seed} colorSeed={match.ColorSeed} start={match.StartPlayer}");
                sb.AppendLine($"actions={actions.Count} applied={_processedActionKeys.Count} buildings={buildings} roads={roads}");
                foreach (var p in _players.Values.OrderBy(p => p.Index))
                {
                    sb.AppendLine($"p{p.Index} {p.Name} res={string.Join(",", p.Res)} total={p.TotalCards} sied={p.SettlementsCount} stadt={p.CitiesCount}");
                }
                string report = sb.ToString().TrimEnd();
                SetReplayStatus($"Nachspiel: {buildings} Gebäude, {roads} Straßen, {actions.Count} Aktionen");
                ShowReplayStep(0);
                return report;
            }
            catch (Exception ex)
            {
                SetReplayStatus("Nachspielen fehlgeschlagen");
                return ex.ToString();
            }
            finally
            {
                _replayInProgress = false;
                if (_btnReplay != null) _btnReplay.Enabled = true;
            }
        }

        private void ApplyReplaySetup(ReplayMatch match)
        {
            _pendingColorPrefs.Clear();
            foreach (var (name, color) in match.ColorPrefs)
                RememberColorPref(name, color, -1, 0);

            _currentSeed = match.Seed;
            _currentColorSeed = match.ColorSeed;
            var (tiles, harbors) = CatanBoardGenerator.GenerateBoardFromSeed(match.Seed);

            _actionDump.Clear();
            _actionDumpCount = 0;
            ResetMatchState(keepNames: false);

            _boardView.Tiles = tiles;
            _boardView.Harbors = harbors;
            _boardView.ResetPieces();
            _startPlayerIndex = match.StartPlayer;

            if (match.Names.Count >= 3)
                ApplyPlayerNamesAndColors(match.Names);

            MirrorMoveBoard();
            AppendActionDumpLine($"[REPLAY] seed={match.Seed} aktionen={match.Actions.Count}");
        }

        private void ShowMoveView(bool show)
        {
            _moveViewVisible = show;
            if (_moveBoard != null) _moveBoard.Visible = show;
            SetMoveTransportVisible(show);
            if (webView21 != null) webView21.Visible = !show;
            if (_btnZoomOut != null) _btnZoomOut.Visible = !show;
            if (_lblZoom != null) _lblZoom.Visible = !show;
            if (_btnZoomIn != null) _btnZoomIn.Visible = !show;
            ArrangeLayout();
            RefreshChatDisplay();
            if (!show) return;

            _moveBoard?.BringToFront();
            BringMoveTransportToFront();
        }

        private void SetMoveTransportVisible(bool show)
        {
            if (_btnMoveFirst != null) _btnMoveFirst.Visible = show;
            if (_btnMovePrev != null) _btnMovePrev.Visible = show;
            if (_btnMoveNext != null) _btnMoveNext.Visible = show;
            if (_btnMoveLast != null) _btnMoveLast.Visible = show;
            if (_btnMoveLive != null) _btnMoveLive.Visible = show;
            if (_lblMoveStep != null) _lblMoveStep.Visible = show;
            if (_trkMove != null) _trkMove.Visible = show;
        }

        private void BringMoveTransportToFront()
        {
            _trkMove?.BringToFront();
            _btnMoveFirst?.BringToFront();
            _btnMovePrev?.BringToFront();
            _btnMoveNext?.BringToFront();
            _btnMoveLast?.BringToFront();
            _lblMoveStep?.BringToFront();
            _btnMoveLive?.BringToFront();
        }

        private void RequestReplayStep(int cursor)
        {
            if (_loadedReplay == null || _moveSeekTimer == null) return;
            _moveSeekPending = Math.Clamp(cursor, 0, _replayActions.Count);
            if (_lblMoveStep != null)
                _lblMoveStep.Text = $"Schritt {_moveSeekPending} / {_replayActions.Count}";
            _moveSeekTimer.Stop();
            _moveSeekTimer.Start();
        }

        private void ShowReplayStep(int cursor)
        {
            if (_loadedReplay == null || _boardView == null) return;
            if (_replaySeekLock) return;

            _moveSeekTimer?.Stop();
            _moveSeekPending = -1;
            int count = _replayActions.Count;
            int target = Math.Clamp(cursor, 0, count);

            _replaySeekLock = true;
            _replayInProgress = true;
            _suppressActionDump = true;
            StopMyTurnTimer();
            SetBoardRedraw(false);
            try
            {
                ApplyReplaySetup(_loadedReplay);
                SyncBoardPlayerHuds();
                for (int i = 0; i < target; i++)
                {
                    var (base64, owner) = _replayActions[i];
                    string previousActionHint = _lastActionHint;
                    if (TryDecodeGameAction(base64, owner, out string actionSummary, "REPLAY") &&
                        _lastActionHint.Equals(previousActionHint, StringComparison.Ordinal) &&
                        !string.IsNullOrWhiteSpace(actionSummary))
                    {
                        string description = actionSummary switch
                        {
                            "Trade_CancelTrade" => "Handel abgebrochen",
                            "Trade_FinishTrade" => "Handel abgeschlossen",
                            _ => actionSummary.Replace("Base_", "", StringComparison.Ordinal).Replace('_', ' ')
                        };
                        string actor = owner >= 0 ? $"{GetShortPlayerLabel(owner)} " : "";
                        _lastActionHint = actor + description;
                    }
                    SyncBoardPlayerHuds();
                }
                _replayCursor = target;
            }
            finally
            {
                SetBoardRedraw(true);
                _suppressActionDump = false;
                _replayInProgress = false;
                _replaySeekLock = false;
            }

            MirrorMoveBoard();
            UpdateHarborProtocolList();
            SyncBoardPlayerHuds();
            SetTrackWithoutSeek(target, count);
            UpdateMoveCaption();
            UpdateProtocolPreview(force: true);
            RefreshChatDisplay();
        }

        private void SetTrackWithoutSeek(int value, int count)
        {
            if (_trkMove == null) return;
            _replaySeekLock = true;
            int max = Math.Max(1, count);
            if (_trkMove.Value > max) _trkMove.Value = max;
            if (_trkMove.Maximum != max) _trkMove.Maximum = max;
            int clamped = Math.Clamp(value, _trkMove.Minimum, _trkMove.Maximum);
            if (_trkMove.Value != clamped) _trkMove.Value = clamped;
            _replaySeekLock = false;
        }

        private void UpdateMoveCaption()
        {
            if (_lblMoveStep == null) return;
            string hint = _replayCursor <= 0 ? "Anfang" : _lastActionHint;
            _lblMoveStep.Text = $"Schritt {_replayCursor} / {_replayActions.Count}   {hint}";
        }

        private void MirrorMoveBoard()
        {
            if (_moveBoard == null || _boardView == null) return;
            _moveBoard.Tiles = _boardView.Tiles;
            _moveBoard.Buildings = _boardView.Buildings;
            _moveBoard.Roads = _boardView.Roads;
            _moveBoard.Harbors = _boardView.Harbors;
            _moveBoard.PlayerHuds = _boardView.PlayerHuds;
            _moveBoard.MyPlayerId = _boardView.MyPlayerId;
            _moveBoard.ReplayDice1 = _lastDice1;
            _moveBoard.ReplayDice2 = _lastDice2;
            _moveBoard.ReplayDicePlayerId = _lastDicePlayerId == _activePlayerIndex ? _lastDicePlayerId : -1;
            _moveBoard.SetDiceNumberHighlight(_lastDice1 + _lastDice2);
            _moveBoard.TurnCountdownSeconds = -1;
            _moveBoard.TurnCountdownPlayerId = -1;
            _moveBoard.TurnCountdownVisible = false;
        }

        private void SetBoardRedraw(bool on)
        {
            void One(Control? control)
            {
                if (control == null || !control.IsHandleCreated) return;
                SendMessage(control.Handle, WM_SETREDRAW, on ? 1 : 0, 0);
            }

            One(_boardView);
            One(_moveBoard);
            if (!on) return;
            _boardView?.Invalidate();
            _moveBoard?.Invalidate();
            _boardView?.Update();
            _moveBoard?.Update();
        }

        private ReplayMatch? PickReplayMatch(List<(string Tag, string Body, string Time)> blocks)
        {
            var matches = new List<ReplayMatch>();
            ReplayMatch? current = null;
            var early = new List<(string Base64, int Owner)>();
            var earlyChat = new List<ReplayChatEntry>();
            string activeMatchId = "";

            foreach (var (tag, body, time) in blocks)
            {
                if (tag is "ACTION_IN" or "ACTION_OUT") continue;

                if (tag == "WS_FRAME")
                {
                    ReadReplayChatFrame(body, time, activeMatchId, out string joinedMatchId, out var chatEntries);
                    if (!string.IsNullOrEmpty(joinedMatchId))
                    {
                        if (current != null && !string.IsNullOrEmpty(current.MatchId) &&
                            !current.MatchId.Equals(joinedMatchId, StringComparison.OrdinalIgnoreCase))
                        {
                            current = null;
                            early.Clear();
                            earlyChat.Clear();
                        }
                        activeMatchId = joinedMatchId;
                        if (current != null && string.IsNullOrEmpty(current.MatchId))
                            current.MatchId = joinedMatchId;
                    }
                    foreach (var entry in chatEntries)
                    {
                        if (current == null) earlyChat.Add(new ReplayChatEntry(early.Count, entry));
                        else current.Chat.Add(new ReplayChatEntry(current.Actions.Count, entry));
                    }
                }

                bool setup = body.Contains("playerDetails", StringComparison.Ordinal) &&
                             body.Contains("colorSeed", StringComparison.Ordinal);
                if (setup && TryExtractSeed(body, out int seed))
                {
                    if (current == null || current.Seed != seed)
                    {
                        current = new ReplayMatch { Seed = seed, MatchId = activeMatchId };
                        if (early.Count > 0)
                        {
                            current.Actions.AddRange(early);
                            early.Clear();
                        }
                        if (earlyChat.Count > 0)
                        {
                            current.Chat.AddRange(earlyChat);
                            earlyChat.Clear();
                        }
                        matches.Add(current);
                    }
                    if (TryExtractColorSeed(body, out int colorSeed)) current.ColorSeed = colorSeed;
                    if (TryExtractStartPlayer(body, out int startPlayer)) current.StartPlayer = startPlayer;
                    TryReadReplayPlayers(body, current);
                }

                if (tag is not ("WS_FRAME" or "HTTP_REQ_OUT")) continue;
                var found = ExtractReplayActions(body);
                if (found.Count == 0) continue;
                if (current == null) early.AddRange(found);
                else current.Actions.AddRange(found);
            }

            return matches.LastOrDefault(m => m.Seed != 0 && m.Actions.Count > 0);
        }

        private static List<(string Base64, int Owner)> DeduplicateReplayActions(List<(string Base64, int Owner)> actions, out int[] actionCounts)
        {
            var seenPayload = new HashSet<string>();
            var seenStep = new HashSet<string>();
            var result = new List<(string Base64, int Owner)>();
            actionCounts = new int[actions.Count + 1];
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (seenPayload.Add(action.Base64))
                {
                    try
                    {
                        byte[] bytes = Convert.FromBase64String(action.Base64);
                        int actionId = ReadReplayActionId(bytes);
                        int owner = action.Owner >= 0 ? action.Owner : TryExtractThriftPlayerId(bytes);
                        int step = TryExtractUniqueId(bytes);
                        if (step <= 0 || seenStep.Add($"{actionId}:{owner}:{step}"))
                            result.Add(action);
                    }
                    catch (FormatException ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Replay-Aktion konnte nicht gelesen werden: {ex.Message}");
                    }
                }
                actionCounts[i + 1] = result.Count;
            }
            return result;
        }

        private static int ReadReplayActionId(byte[] bytes)
        {
            if (bytes.Length < 10) return -1;
            if (bytes[0] == 0x0C && bytes[1] == 0x00 && bytes[2] == 0x01 &&
                bytes[3] == 0x08 && bytes[4] == 0x00 && bytes[5] == 0x01)
            {
                return (bytes[6] << 24) | (bytes[7] << 16) | (bytes[8] << 8) | bytes[9];
            }
            return -1;
        }

        private static List<(string Base64, int Owner)> ExtractReplayActions(string body)
        {
            var list = new List<(string Base64, int Owner)>();
            if (body.IndexOf("gameActionState", StringComparison.OrdinalIgnoreCase) < 0 &&
                body.IndexOf("GAME_ACTION_STATE", StringComparison.Ordinal) < 0)
                return list;

            int owner = -1;
            var ownerMatch = Regex.Match(body, @"ACTION_OWNER_INDEX\\*""\s*:\s*(-?\d+)", RegexOptions.IgnoreCase);
            if (!ownerMatch.Success)
                ownerMatch = Regex.Match(body, @"actionOwnerId\\*""\s*:\s*(-?\d+)", RegexOptions.IgnoreCase);
            if (ownerMatch.Success) int.TryParse(ownerMatch.Groups[1].Value, out owner);

            foreach (Match match in ReplayActionRegex.Matches(body))
            {
                string b64 = match.Groups[1].Value;
                if (b64.Length >= 16) list.Add((b64, owner));
            }
            return list;
        }

        private static void TryReadReplayPlayers(string body, ReplayMatch match)
        {
            int start = body.IndexOf('{');
            if (start < 0) return;
            try
            {
                using var doc = JsonDocument.Parse(body.Substring(start));
                TryReadReplayPlayers(doc.RootElement, match);
            }
            catch { }
        }

        private static bool TryReadReplayPlayers(JsonElement el, ReplayMatch match)
        {
            if (el.ValueKind == JsonValueKind.Object &&
                el.TryGetProperty("playerDetails", out var details) &&
                details.ValueKind == JsonValueKind.Array)
            {
                var names = new List<string>();
                var prefs = new List<(string Name, int Color)>();
                var userNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var player in details.EnumerateArray())
                {
                    string name = TryReadString(player, "displayName", "name", "playerName");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    names.Add(name);
                    string userId = TryReadString(player, "userId", "user_id");
                    if (!string.IsNullOrEmpty(userId)) userNames[userId] = name;
                    TryReadPlayerColor(player, "playercolor", out int color);
                    prefs.Add((name, color));
                }
                if (names.Count >= 3)
                {
                    match.Names = names;
                    match.ColorPrefs = prefs;
                    match.UserNames = userNames;
                    return true;
                }
            }

            if (el.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in el.EnumerateObject())
                {
                    if (TryReadReplayPlayers(prop.Value, match)) return true;
                }
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                {
                    if (TryReadReplayPlayers(item, match)) return true;
                }
            }
            else if (el.ValueKind == JsonValueKind.String)
            {
                string text = el.GetString() ?? "";
                if (text.Contains("playerDetails", StringComparison.Ordinal) && text.Length > 2 && text[0] == '{')
                {
                    try
                    {
                        using var inner = JsonDocument.Parse(text);
                        return TryReadReplayPlayers(inner.RootElement, match);
                    }
                    catch { }
                }
            }
            return false;
        }

        private static List<(string Tag, string Body, string Time)> ReadLogBlocks(string path)
        {
            var blocks = new List<(string Tag, string Body, string Time)>();
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var body = new StringBuilder();
            string tag = "";
            string time = "";
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var header = Regex.Match(line, @"^===\s*\[(\d{2}:\d{2}:\d{2})\]\s*(\w+)\s*===\s*$");
                if (header.Success)
                {
                    if (tag.Length > 0)
                        blocks.Add((tag, body.ToString(), time));
                    time = header.Groups[1].Value;
                    tag = header.Groups[2].Value;
                    body.Clear();
                }
                else if (tag.Length > 0)
                {
                    body.AppendLine(line);
                }
            }
            if (tag.Length > 0)
                blocks.Add((tag, body.ToString(), time));
            return blocks;
        }

        private string? FindLatestLogFile()
        {
            var roots = new List<string>();
            string? dir = AppContext.BaseDirectory;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                roots.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }

            string? best = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                IEnumerable<string> files;
                try
                {
                    files = Directory.EnumerateFiles(root, "catan_log_*.txt", SearchOption.AllDirectories);
                }
                catch
                {
                    continue;
                }
                foreach (string file in files)
                {
                    DateTime written;
                    try { written = File.GetLastWriteTime(file); }
                    catch { continue; }
                    if (written <= bestTime) continue;
                    bestTime = written;
                    best = file;
                }
            }
            return best;
        }

        private void SetReplayStatus(string text)
        {
            if (_lblQuickStatus == null || _lblQuickStatus.IsDisposed) return;
            _lblQuickStatus.Text = text;
        }
    }
}
