using System.Diagnostics;
using System.Text.Json;

namespace CoreWebView2
{
    public partial class Form1
    {
        private sealed record ChatEntry(string Time, string MatchId, string SenderId, string SenderName, string Text, string EventId, bool IsEmoji);
        private sealed record ReplayChatEntry(int ActionCount, ChatEntry Entry);

        private TextBox _txtChat = null!;
        private Label _lblChat = null!;
        private string _liveChatMatchId = "";
        private readonly List<ChatEntry> _liveChat = new();
        private readonly HashSet<string> _liveChatEventIds = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _liveChatLabelsById = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _liveChatLabelsByName = new(StringComparer.OrdinalIgnoreCase);
        private bool _liveChatPlayersReady;

        private void RememberLiveChatPlayers(bool playerSetup = false)
        {
            if (playerSetup && !_moveViewVisible) _liveChatPlayersReady = true;
            if (!_liveChatPlayersReady) return;
            if (!_moveViewVisible)
            {
                _liveChatLabelsByName.Clear();
                foreach (var player in _players.Values)
                {
                    if (!string.IsNullOrWhiteSpace(player.Name) &&
                        _lastOrderedNames.Contains(player.Name, StringComparer.OrdinalIgnoreCase))
                        _liveChatLabelsByName[player.Name] = $"{CatanBoardControl.GetPlayerColorName(player.Index)} ({player.Name})";
                }
            }
            foreach (var pair in _pendingPlayerUserIds)
            {
                if (_liveChatLabelsByName.TryGetValue(pair.Key, out string? label))
                    _liveChatLabelsById[pair.Value] = label;
            }
        }

        private static string NormalizeMatchId(string id) => id.Trim().TrimEnd('.');

        private static string JoinedMatchId(JsonElement root)
        {
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("match", out var match) && match.ValueKind == JsonValueKind.Object)
                return NormalizeMatchId(TryReadString(match, "match_id", "matchId"));
            return "";
        }

        private static List<ChatEntry> ParseChatEntries(JsonElement root, string time, string matchId)
        {
            var entries = new List<ChatEntry>();
            if (root.ValueKind != JsonValueKind.Object) return entries;

            if (root.TryGetProperty("channel_message", out var channel) && channel.ValueKind == JsonValueKind.Object)
            {
                string room = NormalizeMatchId(TryReadString(channel, "room_name"));
                string raw = TryReadString(channel, "content");
                if (!string.IsNullOrEmpty(raw))
                {
                    try
                    {
                        using var content = JsonDocument.Parse(raw);
                        string text = TryReadString(content.RootElement, "message");
                        if (!string.IsNullOrWhiteSpace(text))
                            entries.Add(new ChatEntry(time, room, TryReadString(channel, "sender_id"),
                                "", text, TryReadString(channel, "message_id"), false));
                    }
                    catch (JsonException ex)
                    {
                        Debug.WriteLine($"Chat-Nachricht konnte nicht gelesen werden: {ex.Message}");
                    }
                }
            }

            if (root.TryGetProperty("notifications", out var wrapper) &&
                wrapper.ValueKind == JsonValueKind.Object &&
                wrapper.TryGetProperty("notifications", out var notifications) &&
                notifications.ValueKind == JsonValueKind.Array)
            {
                foreach (var notification in notifications.EnumerateArray())
                {
                    string raw = TryReadString(notification, "content");
                    if (!raw.Contains("CHAT_EMOJI", StringComparison.Ordinal)) continue;
                    try
                    {
                        using var content = JsonDocument.Parse(raw);
                        var message = content.RootElement;
                        if (TryReadString(message, "extCode") != "CHAT_EMOJI" ||
                            !message.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                            continue;
                        string emoji = TryReadString(data, "emojiId");
                        if (!string.IsNullOrWhiteSpace(emoji))
                            entries.Add(new ChatEntry(time, matchId, TryReadString(data, "playerId"),
                                TryReadString(data, "who"), $"(({emoji}))",
                                TryReadString(notification, "id"), true));
                    }
                    catch (JsonException ex)
                    {
                        Debug.WriteLine($"Chat-Emoji konnte nicht gelesen werden: {ex.Message}");
                    }
                }
            }
            return entries;
        }

        private void HandleLiveChat(JsonElement root)
        {
            string joinedMatchId = JoinedMatchId(root);
            var entries = ParseChatEntries(root, DateTime.Now.ToString("HH:mm:ss"), "");
            if (string.IsNullOrEmpty(joinedMatchId) && entries.Count == 0) return;
            if (IsDisposed || !IsHandleCreated) return;

            BeginInvoke((Action)(() =>
            {
                if (!string.IsNullOrEmpty(joinedMatchId) &&
                    !joinedMatchId.Equals(_liveChatMatchId, StringComparison.OrdinalIgnoreCase))
                {
                    _liveChatMatchId = joinedMatchId;
                    _liveChat.Clear();
                    _liveChatEventIds.Clear();
                    _liveChatLabelsById.Clear();
                    _liveChatLabelsByName.Clear();
                    _liveChatPlayersReady = false;
                }

                foreach (var entry in entries)
                {
                    if (string.IsNullOrEmpty(_liveChatMatchId) ||
                        (!entry.IsEmoji && !entry.MatchId.Equals(_liveChatMatchId, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (entry.IsEmoji &&
                        !_liveChatLabelsById.ContainsKey(entry.SenderId) &&
                        !_liveChatLabelsByName.ContainsKey(entry.SenderName))
                        continue;
                    if (!string.IsNullOrEmpty(entry.EventId) && !_liveChatEventIds.Add(entry.EventId)) continue;
                    _liveChat.Add(entry);
                }
                if (!_moveViewVisible) RefreshChatDisplay();
            }));
        }

        private static void ReadReplayChatFrame(string body, string time, string activeMatchId,
            out string joinedMatchId, out List<ChatEntry> entries)
        {
            joinedMatchId = "";
            entries = new List<ChatEntry>();
            try
            {
                using var frame = JsonDocument.Parse(body);
                var root = frame.RootElement;
                if (!root.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object)
                    return;
                string payload = TryReadString(response, "payloadData");
                if (string.IsNullOrEmpty(payload)) return;
                using var message = JsonDocument.Parse(payload);
                joinedMatchId = JoinedMatchId(message.RootElement);
                string matchId = string.IsNullOrEmpty(joinedMatchId) ? activeMatchId : joinedMatchId;
                entries = ParseChatEntries(message.RootElement, time, matchId);
            }
            catch (JsonException ex)
            {
                Debug.WriteLine($"Replay-Chat-Frame konnte nicht gelesen werden: {ex.Message}");
            }
        }

        private static List<ReplayChatEntry> PrepareReplayChat(ReplayMatch match, int[] actionCounts)
        {
            var result = new List<ReplayChatEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in match.Chat)
            {
                var entry = item.Entry;
                if (string.IsNullOrEmpty(match.MatchId) ||
                    !entry.MatchId.Equals(match.MatchId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (entry.IsEmoji &&
                    !match.UserNames.ContainsKey(entry.SenderId) &&
                    !match.Names.Contains(entry.SenderName, StringComparer.OrdinalIgnoreCase))
                    continue;
                string eventKey = $"{entry.IsEmoji}:{entry.EventId}";
                if (!string.IsNullOrEmpty(entry.EventId) && !seen.Add(eventKey)) continue;
                result.Add(item with { ActionCount = actionCounts[item.ActionCount] });
            }
            return result;
        }

        private string FormatChatEntry(ChatEntry entry, IReadOnlyDictionary<string, string>? replayNames = null)
        {
            if (replayNames == null)
            {
                if (_liveChatLabelsById.TryGetValue(entry.SenderId, out string? liveLabel) ||
                    _liveChatLabelsByName.TryGetValue(entry.SenderName, out liveLabel))
                    return $"[{entry.Time}] {liveLabel}: {entry.Text}";
                return $"[{entry.Time}] Unbekannter Spieler: {entry.Text}";
            }

            string name = entry.SenderName;
            if (!string.IsNullOrEmpty(entry.SenderId) &&
                replayNames.TryGetValue(entry.SenderId, out string? replayName))
                name = replayName;
            var player = _players.Values.FirstOrDefault(p =>
                (!string.IsNullOrEmpty(entry.SenderId) && p.UserId.Equals(entry.SenderId, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(name) && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (player != null)
                name = $"{CatanBoardControl.GetPlayerColorName(player.Index)} ({player.Name})";
            else if (string.IsNullOrEmpty(name))
                name = "Unbekannter Spieler";
            return $"[{entry.Time}] {name}: {entry.Text}";
        }

        private void RefreshChatDisplay()
        {
            if (_txtChat == null || _txtChat.IsDisposed) return;
            IEnumerable<ChatEntry> entries = _liveChat;
            IReadOnlyDictionary<string, string>? names = null;
            if (_moveViewVisible && _loadedReplay != null)
            {
                if (string.IsNullOrEmpty(_loadedReplay.MatchId))
                {
                    _txtChat.Text = "Chat nicht zugeordnet: Match-ID fehlt im Log.";
                    return;
                }
                entries = _loadedReplay.Chat.Where(item => item.ActionCount <= _replayCursor).Select(item => item.Entry);
                names = _loadedReplay.UserNames;
            }
            _txtChat.Text = string.Join(Environment.NewLine, entries.Select(entry => FormatChatEntry(entry, names)));
            _txtChat.SelectionStart = _txtChat.TextLength;
            _txtChat.ScrollToCaret();
        }
    }
}
