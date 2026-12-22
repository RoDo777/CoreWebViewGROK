//=========================================================== 18:12 19:26 =
// CatanBoardControl.cs (komplett - 1-Klick-Copy -> Strg+A -> Strg+V)

using System.Drawing.Drawing2D;
using System.ComponentModel;
using System.Diagnostics;

namespace CoreWebView2
{
    public class CatanHexTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string TerrainType { get; set; } = string.Empty;
        public int DiceNumber { get; set; }
        public bool HasRobber { get; set; }
    }

    public class CatanBuilding
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int CornerIndex { get; set; } // 0=R-O, 1=R-U, 2=U, 3=L-U, 4=L-O, 5=O
        public int PlayerId { get; set; }
        public bool IsCity { get; set; }
        public string VertexKey { get; set; } = string.Empty;
        public string ProtocolLabel { get; set; } = string.Empty;
    }

    public class CatanRoad
    {
        public int X1 { get; set; }
        public int Y1 { get; set; }
        public int CornerIndex1 { get; set; }
        public int CornerIndex2 { get; set; }
        public int PlayerId { get; set; }
        public string EdgeKey { get; set; } = string.Empty;
        public string VertexKey1 { get; set; } = string.Empty;
        public string VertexKey2 { get; set; } = string.Empty;
        public string ProtocolLabel { get; set; } = string.Empty;
    }

    public class CatanHarbor
    {
        public int LandX { get; set; }
        public int LandY { get; set; }
        public int WaterX { get; set; }
        public int WaterY { get; set; }
        public string HarborType { get; set; } = string.Empty; // "Generic", "Wood", "Clay", "Sheep", "Wheat", "Ore"
    }

    public class CatanPlayerHudInfo
    {
        public int PlayerId { get; set; }
        public int Rank { get; set; } = 1;
        public int VictoryPoints { get; set; }
        public bool IsCurrentPlayer { get; set; }
        public int[] Res { get; set; } = new int[5]; // 0=Holz, 1=Lehm, 2=Schaf/Wolle, 3=Weizen, 4=Erz
        public bool HandUncertain { get; set; }
        public int TotalCards { get; set; }
        public int UnknownGained { get; set; }
    }

    public class CatanBoardControl : Control
    {
        private static readonly string[] CornerNames = { "R-O", "R-U", "U", "L-U", "L-O", "O" };

        private static readonly (int dx, int dy, int c1, int c2, string edgeName)[] NeighborDirs =
        {
            ( 1,  0, 0, 1, "R"),
            ( 0,  1, 1, 2, "R-U"),
            (-1,  1, 2, 3, "L-U"),
            (-1,  0, 3, 4, "L"),
            ( 0, -1, 4, 5, "L-O"),
            ( 1, -1, 5, 0, "R-O")
        };

        public static readonly Dictionary<int, int> PlayerColorMap = new()
        {
            { 0, 0 }, // Rot
            { 1, 4 }, // Braun
            { 2, 1 }, // Blau
            { 3, 5 }  // Grün
        };

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<CatanHexTile> Tiles { get; set; } = new();

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<CatanBuilding> Buildings { get; set; } = new List<CatanBuilding>();

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<CatanHarbor> Harbors { get; set; } = new List<CatanHarbor>();

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<CatanRoad> Roads { get; set; } = new List<CatanRoad>();

        private List<CatanPlayerHudInfo> _playerHuds = new List<CatanPlayerHudInfo>();
        private readonly HashSet<(int playerId, int resourceIndex)> _highlightedResourceSquares = new();
        private readonly System.Windows.Forms.Timer _resourceHighlightTimer = new() { Interval = 1000 };
        private bool _resourceHighlightsRed;
        private readonly System.Windows.Forms.Timer _diceNumberHighlightTimer = new() { Interval = 1000 };
        private int _highlightedDiceNumber;
        private bool _diceNumberHighlightsRed;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<CatanPlayerHudInfo> PlayerHuds
        {
            get => _playerHuds;
            set => SetPlayerHuds(value);
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int MyPlayerId { get; set; } = 0;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int TurnCountdownSeconds { get; set; } = -1;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int TurnCountdownPlayerId { get; set; } = -1;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool TurnCountdownVisible { get; set; } = true;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ReplayDice1 { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ReplayDice2 { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ReplayDicePlayerId { get; set; } = -1;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsReplayView { get; set; }

        public event Action<int, int>? OwnResourceAdjusted;
        private readonly RectangleF[] _ownResSquareRects = new RectangleF[5];
        private readonly List<(RectangleF Bounds, string Text)> _hudToolTipRegions = new();
        private readonly ToolTip _hudToolTip = new()
        {
            AutoPopDelay = 10000,
            InitialDelay = 500,
            ReshowDelay = 100,
            ShowAlways = true
        };
        private string _activeHudToolTip = string.Empty;

        public CatanBoardControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.FromArgb(70, 130, 180);
            MouseClick += CatanBoardControl_MouseClick;
            _resourceHighlightTimer.Tick += (_, _) =>
            {
                _resourceHighlightsRed = !_resourceHighlightsRed;
                Invalidate();
            };
            _diceNumberHighlightTimer.Tick += (_, _) =>
            {
                _diceNumberHighlightsRed = !_diceNumberHighlightsRed;
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _resourceHighlightTimer.Dispose();
                _diceNumberHighlightTimer.Dispose();
                _hudToolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        public void ResetPieces()
        {
            Buildings.Clear();
            Roads.Clear();
            _playerHuds = new List<CatanPlayerHudInfo>();
            ClearResourceChangeHighlights();
            TurnCountdownSeconds = -1;
            TurnCountdownPlayerId = -1;
            Invalidate();
        }

        public void ClearResourceChangeHighlights()
        {
            _highlightedResourceSquares.Clear();
            _resourceHighlightTimer.Stop();
            _resourceHighlightsRed = false;
            Invalidate();
        }

        public void SetDiceNumberHighlight(int number)
        {
            int highlightedNumber = number >= 2 && number <= 12 && number != 7 ? number : 0;
            if (_highlightedDiceNumber == highlightedNumber) return;

            _highlightedDiceNumber = highlightedNumber;
            _diceNumberHighlightsRed = false;
            if (highlightedNumber == 0)
                _diceNumberHighlightTimer.Stop();
            else
                _diceNumberHighlightTimer.Start();
            Invalidate();
        }

        private void SetPlayerHuds(List<CatanPlayerHudInfo>? playerHuds)
        {
            var updatedHuds = playerHuds ?? new List<CatanPlayerHudInfo>();
            bool hasChanges = false;

            foreach (var updatedHud in updatedHuds)
            {
                var previousHud = _playerHuds.FirstOrDefault(hud => hud.PlayerId == updatedHud.PlayerId);
                if (previousHud?.Res == null || updatedHud.Res == null) continue;

                int resourceCount = Math.Min(5, Math.Min(previousHud.Res.Length, updatedHud.Res.Length));
                for (int resourceIndex = 0; resourceIndex < resourceCount; resourceIndex++)
                {
                    if (previousHud.Res[resourceIndex] == updatedHud.Res[resourceIndex]) continue;
                    _highlightedResourceSquares.Add((updatedHud.PlayerId, resourceIndex));
                    hasChanges = true;
                }
            }

            _playerHuds = updatedHuds;
            if (hasChanges)
            {
                if (!_resourceHighlightTimer.Enabled)
                {
                    _resourceHighlightsRed = false;
                    _resourceHighlightTimer.Start();
                }
                Invalidate();
            }
        }

        private bool IsResourceHighlighted(int playerId, int resourceIndex) =>
            _highlightedResourceSquares.Contains((playerId, resourceIndex));

        private void CatanBoardControl_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || PlayerHuds == null) return;
            var ownHud = PlayerHuds.FirstOrDefault(h => h.PlayerId == MyPlayerId);
            if (ownHud == null || ownHud.Res == null || ownHud.Res.Length < 5) return;

            int unknownOut = Math.Max(0, (ownHud.Res.Sum() + ownHud.UnknownGained) - ownHud.TotalCards);
            if (unknownOut == 0 && ownHud.UnknownGained == 0) return;

            for (int i = 0; i < 5; i++)
            {
                if (_ownResSquareRects[i].Contains(e.Location))
                {
                    if (unknownOut > 0 && ownHud.Res[i] > 0)
                        OwnResourceAdjusted?.Invoke(i, -1);
                    else if (ownHud.UnknownGained > 0)
                        OwnResourceAdjusted?.Invoke(i, +1);
                    return;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string text = string.Empty;
            foreach (var region in _hudToolTipRegions)
            {
                if (!region.Bounds.Contains(e.Location)) continue;
                text = region.Text;
                break;
            }

            if (text == _activeHudToolTip) return;
            _activeHudToolTip = text;
            _hudToolTip.SetToolTip(this, text);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _activeHudToolTip = string.Empty;
            _hudToolTip.SetToolTip(this, string.Empty);
        }

        public void MoveRobberTo(int targetX, int targetY)
        {
            foreach (var tile in Tiles)
            {
                tile.HasRobber = (tile.X == targetX && tile.Y == targetY);
            }
            Invalidate();
        }

        public static bool TryMapAxialToRowCol(int x, int y, out int row, out int col)
        {
            row = 0;
            col = 0;
            if (y < -2 || y > 2) return false;

            row = y + 3;
            int minX = Math.Max(-2, -2 - y);
            int maxX = Math.Min(2, 2 - y);
            if (x < minX || x > maxX) return false;

            col = x - minX + 1;
            return true;
        }

        public static string ToProtocolResource(string terrainType) => terrainType switch
        {
            "Wood" => "Holz",
            "Clay" => "Lehm",
            "Brick" => "Lehm",
            "Sheep" => "Schaf",
            "Wheat" => "Weiz",
            "Ore" => "Erz",
            "Desert" => "Wüst",
            _ => "?"
        };

        public static int GetColorIdForPlayer(int playerId)
        {
            if (PlayerColorMap.TryGetValue(playerId, out int cId)) return cId;
            return playerId % 6;
        }

        public static string GetPlayerColorName(int playerId) => GetColorIdForPlayer(playerId) switch
        {
            0 => "Rot",
            1 => "Blau",
            2 => "Gelb",
            3 => "Silber",
            4 => "Braun",
            5 => "Grün",
            12 => "Pink",
            13 => "Lila",
            _ => $"Sp{playerId}"
        };

        public static Color GetPlayerDrawingColor(int playerId) => GetColorIdForPlayer(playerId) switch
        {
            0 => Color.FromArgb(220, 35, 35),   // Rot
            1 => Color.FromArgb(30, 120, 215),  // Blau
            2 => Color.FromArgb(240, 165, 20),  // Gelb/Orange
            3 => Color.FromArgb(145, 150, 158), // Silber (GameColor.CremeWhite)
            4 => Color.FromArgb(145, 78, 36),   // Braun
            5 => Color.FromArgb(40, 165, 55),   // Grün
            12 => Color.FromArgb(230, 55, 165), // Pink
            13 => Color.FromArgb(145, 65, 205), // Lila
            _ => Color.Gray
        };

        public static string MakeVertexKey((int x, int y) h1, (int x, int y) h2, (int x, int y) h3)
        {
            var arr = new[] { h1, h2, h3 };
            Array.Sort(arr, (a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return $"{arr[0].x},{arr[0].y}|{arr[1].x},{arr[1].y}|{arr[2].x},{arr[2].y}";
        }

        public static string MakeEdgeKey((int x, int y) a, (int x, int y) b)
        {
            bool aFirst = a.y < b.y || (a.y == b.y && a.x <= b.x);
            var p1 = aFirst ? a : b;
            var p2 = aFirst ? b : a;
            return $"{p1.x},{p1.y}~{p2.x},{p2.y}";
        }

        public static bool TryVertexToLandCorner(
            (int x, int y) h1, (int x, int y) h2, (int x, int y) h3,
            out int landX, out int landY, out int cornerIndex, out string protocolLabel)
        {
            landX = 0; landY = 0; cornerIndex = 0; protocolLabel = "";

            var list = new[] { h1, h2, h3 };
            var landCandidates = list
                .Where(h => TryMapAxialToRowCol(h.x, h.y, out _, out _))
                .OrderBy(h => h.y).ThenBy(h => h.x)
                .ToList();

            if (landCandidates.Count == 0) return false;

            var anchor = landCandidates[0];
            var others = list.Where(h => h != anchor).ToArray();
            if (others.Length != 2) return false;

            int sumDx = (others[0].x - anchor.x) + (others[1].x - anchor.x);
            int sumDy = (others[0].y - anchor.y) + (others[1].y - anchor.y);

            cornerIndex = (sumDx, sumDy) switch
            {
                (2, -1) => 0,
                (1, 1) => 1,
                (-1, 2) => 2,
                (-2, 1) => 3,
                (-1, -1) => 4,
                (1, -2) => 5,
                _ => -1
            };

            if (cornerIndex < 0) return false;

            landX = anchor.x;
            landY = anchor.y;
            TryMapAxialToRowCol(landX, landY, out int row, out int col);
            protocolLabel = $"T({row}-{col}) {CornerNames[cornerIndex]}";
            return true;
        }

        public static bool TryEdgeToLandCorners(
            (int x, int y) a, (int x, int y) b,
            out int landX, out int landY, out int c1, out int c2,
            out string vertexKey1, out string vertexKey2, out string protocolLabel)
        {
            landX = 0; landY = 0; c1 = 0; c2 = 0;
            vertexKey1 = ""; vertexKey2 = ""; protocolLabel = "";

            bool aLand = TryMapAxialToRowCol(a.x, a.y, out _, out _);
            bool bLand = TryMapAxialToRowCol(b.x, b.y, out _, out _);
            if (!aLand && !bLand) return false;

            (int x, int y) anchor;
            (int x, int y) other;
            if (aLand && bLand)
            {
                bool aFirst = a.y < b.y || (a.y == b.y && a.x <= b.x);
                anchor = aFirst ? a : b;
                other = aFirst ? b : a;
            }
            else
            {
                anchor = aLand ? a : b;
                other = aLand ? b : a;
            }

            int dx = other.x - anchor.x;
            int dy = other.y - anchor.y;

            int dirIdx = -1;
            for (int i = 0; i < NeighborDirs.Length; i++)
            {
                if (NeighborDirs[i].dx == dx && NeighborDirs[i].dy == dy)
                {
                    dirIdx = i;
                    break;
                }
            }
            if (dirIdx < 0) return false;

            var dPrev = NeighborDirs[(dirIdx + 5) % 6];
            var dNext = NeighborDirs[(dirIdx + 1) % 6];
            var common1 = (anchor.x + dPrev.dx, anchor.y + dPrev.dy);
            var common2 = (anchor.x + dNext.dx, anchor.y + dNext.dy);

            vertexKey1 = MakeVertexKey(anchor, other, common1);
            vertexKey2 = MakeVertexKey(anchor, other, common2);

            landX = anchor.x;
            landY = anchor.y;
            c1 = NeighborDirs[dirIdx].c1;
            c2 = NeighborDirs[dirIdx].c2;

            TryMapAxialToRowCol(landX, landY, out int row, out int col);
            protocolLabel = $"T({row}-{col}) {NeighborDirs[dirIdx].edgeName}";
            return true;
        }

        public static (string v1, string v2) GetHarborVertexKeys(CatanHarbor h)
        {
            if (TryEdgeToLandCorners((h.LandX, h.LandY), (h.WaterX, h.WaterY),
                out _, out _, out _, out _, out string v1, out string v2, out _))
            {
                return (v1, v2);
            }
            return ("", "");
        }

        public List<string> GetPlayerHarbors(int playerId)
        {
            var result = new List<string>();
            if (Harbors == null || Buildings == null) return result;

            var playerVertices = new HashSet<string>(
                Buildings.Where(b => b.PlayerId == playerId && !string.IsNullOrEmpty(b.VertexKey))
                         .Select(b => b.VertexKey));

            if (playerVertices.Count == 0) return result;

            foreach (var h in Harbors)
            {
                var (v1, v2) = GetHarborVertexKeys(h);
                if ((!string.IsNullOrEmpty(v1) && playerVertices.Contains(v1)) ||
                    (!string.IsNullOrEmpty(v2) && playerVertices.Contains(v2)))
                {
                    string label = h.HarborType == "Generic"
                        ? "3:1"
                        : $"2:1 {ToProtocolResource(h.HarborType)}";
                    if (!result.Contains(label)) result.Add(label);
                }
            }
            return result;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            _hudToolTipRegions.Clear();
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (Tiles == null || Tiles.Count == 0) return;

            float padding = 20f;
            float availW = Math.Max(100f, Width - padding * 2f);
            float availH = Math.Max(100f, Height - padding * 2f);

            float radiusByW = availW / (5.95f * (float)Math.Sqrt(3));
            float radiusByH = availH / 8.95f;
            float radius = Math.Max(16f, Math.Min(radiusByW, radiusByH));

            // Insel leicht nach links verschieben, damit die rechten Haefen sauber ins Feld passen
            float originX = Width / 2f - radius * 0.28f;
            float originY = Height / 2f;

            var tileCenters = new Dictionary<(int x, int y), PointF>();

            foreach (var tile in Tiles)
            {
                float cx = originX + radius * ((float)Math.Sqrt(3) * tile.X + (float)Math.Sqrt(3) / 2f * tile.Y);
                float cy = originY + radius * (1.5f * tile.Y);
                tileCenters[(tile.X, tile.Y)] = new PointF(cx, cy);

                PointF[] corners = GetHexCorners(cx, cy, radius);

                using var brush = new SolidBrush(GetTerrainColor(tile.TerrainType));
                g.FillPolygon(brush, corners);

                using var pen = new Pen(Color.FromArgb(40, 40, 40), Math.Max(1.2f, radius * 0.03f));
                g.DrawPolygon(pen, corners);

                if (tile.DiceNumber > 0)
                {
                    DrawNumberChit(
                        g,
                        cx,
                        cy,
                        tile.DiceNumber,
                        radius,
                        tile.DiceNumber == _highlightedDiceNumber,
                        _diceNumberHighlightsRed);
                }

                if (tile.HasRobber)
                {
                    DrawRobber(g, cx, cy, radius);
                }
            }

            if (Harbors != null)
            {
                foreach (var harbor in Harbors)
                {
                    DrawHarbor(g, harbor, originX, originY, radius);
                }
            }

            if (Roads != null && Roads.Count > 0)
            {
                float outerW = Math.Max(6f, radius * 0.17f);
                float innerW = Math.Max(3.5f, radius * 0.10f);

                foreach (var road in Roads)
                {
                    if (!tileCenters.TryGetValue((road.X1, road.Y1), out var center)) continue;
                    if (road.CornerIndex1 < 0 || road.CornerIndex1 > 5 || road.CornerIndex2 < 0 || road.CornerIndex2 > 5) continue;

                    PointF[] corners = GetHexCorners(center.X, center.Y, radius);
                    using var outline = new Pen(Color.FromArgb(230, 20, 20, 20), outerW) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    using var fill = new Pen(GetPlayerDrawingColor(road.PlayerId), innerW) { StartCap = LineCap.Round, EndCap = LineCap.Round };

                    g.DrawLine(outline, corners[road.CornerIndex1], corners[road.CornerIndex2]);
                    g.DrawLine(fill, corners[road.CornerIndex1], corners[road.CornerIndex2]);
                }
            }

            if (Buildings != null && Buildings.Count > 0)
            {
                foreach (var b in Buildings)
                {
                    if (!tileCenters.TryGetValue((b.X, b.Y), out var center)) continue;
                    if (b.CornerIndex < 0 || b.CornerIndex > 5) continue;

                    PointF pt = GetHexCorners(center.X, center.Y, radius)[b.CornerIndex];
                    Color pCol = GetPlayerDrawingColor(b.PlayerId);

                    using var fill = new SolidBrush(pCol);
                    using var border = new Pen(Color.Black, Math.Max(1.8f, radius * 0.04f));

                    if (b.IsCity)
                    {
                        float half = Math.Max(7f, radius * 0.23f);
                        var rect = new RectangleF(pt.X - half, pt.Y - half, half * 2f, half * 2f);
                        g.FillRectangle(fill, rect);
                        g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);
                        using var innerWhite = new Pen(Color.White, 1.3f);
                        g.DrawRectangle(innerWhite, rect.X + 2.2f, rect.Y + 2.2f, Math.Max(2f, rect.Width - 4.4f), Math.Max(2f, rect.Height - 4.4f));
                    }
                    else
                    {
                        float r = Math.Max(5.5f, radius * 0.17f);
                        g.FillEllipse(fill, pt.X - r, pt.Y - r, r * 2f, r * 2f);
                        g.DrawEllipse(border, pt.X - r, pt.Y - r, r * 2f, r * 2f);
                    }
                }
            }

            // HUD-Ecken entsprechen den Sitzpositionen: 0 oben links, 1 unten links,
            // 2 oben rechts und 3 unten rechts.
            float hudBoxW = IsReplayView
                ? Math.Clamp(Math.Min(Width, Height) * 0.23f, 132f, 178f)
                : Math.Clamp(Width * 0.24f, 132f, 178f);
            float hudBoxH = IsReplayView ? hudBoxW : Math.Clamp(Height * 0.18f, 68f, 84f);
            float hudMargin = 8f;
            RectangleF countdownHudRect = RectangleF.Empty;
            int countdownHudSlot = -1;

            if (PlayerHuds != null && PlayerHuds.Count > 0)
            {
                var ordered = PlayerHuds.OrderBy(h => h.PlayerId).ToList();
                int[] playerSlots = { 0, 3, 1, 2 };

                RectangleF[] cornerRects =
                {
                    new RectangleF(hudMargin, hudMargin, hudBoxW, hudBoxH),
                    new RectangleF(Width - hudBoxW - hudMargin, hudMargin, hudBoxW, hudBoxH),
                    new RectangleF(Width - hudBoxW - hudMargin, Height - hudBoxH - hudMargin, hudBoxW, hudBoxH),
                    new RectangleF(hudMargin, Height - hudBoxH - hudMargin, hudBoxW, hudBoxH)
                };

                if (ordered.Any(h => h.PlayerId == 2) && ordered.Any(h => h.PlayerId == 3))
                {
                    float rightCenterX = cornerRects[1].Left + cornerRects[1].Width * 0.5f;
                    float rightX = rightCenterX + (Width - hudMargin - rightCenterX) / 3f;
                    float arrowStartY = cornerRects[1].Bottom;
                    float arrowEndY = cornerRects[2].Top;
                    float arrowTrim = (arrowEndY - arrowStartY) * 0.1f;
                    DrawDirectionArrow(
                        g,
                        new PointF(rightX, arrowStartY + arrowTrim),
                        new PointF(rightX, arrowEndY - arrowTrim));
                }
                if (ordered.Any(h => h.PlayerId == 0) && ordered.Any(h => h.PlayerId == 1))
                {
                    float leftCenterX = cornerRects[0].Left + cornerRects[0].Width * 0.5f;
                    float leftX = leftCenterX - (leftCenterX - hudMargin) / 3f;
                    float arrowStartY = cornerRects[3].Top;
                    float arrowEndY = cornerRects[0].Bottom;
                    float arrowTrim = (arrowStartY - arrowEndY) * 0.1f;
                    DrawDirectionArrow(
                        g,
                        new PointF(leftX, arrowStartY - arrowTrim),
                        new PointF(leftX, arrowEndY + arrowTrim));
                }

                foreach (var hud in ordered.Where(h => h.PlayerId >= 0 && h.PlayerId < playerSlots.Length))
                {
                    int slot = playerSlots[hud.PlayerId];
                    DrawPlayerCornerHud(g, hud, cornerRects[slot]);
                    if (hud.PlayerId == TurnCountdownPlayerId)
                    {
                        countdownHudRect = cornerRects[slot];
                        countdownHudSlot = slot;
                    }
                    if (hud.PlayerId == ReplayDicePlayerId)
                        DrawReplayDice(g, cornerRects[slot], slot);
                }
            }

            if (TurnCountdownSeconds >= 0 && TurnCountdownVisible && countdownHudSlot >= 0)
            {
                Color timerColor = TurnCountdownSeconds >= 16 ? Color.FromArgb(15, 110, 35) :
                                   TurnCountdownSeconds >= 10 ? Color.FromArgb(245, 210, 30) :
                                   Color.FromArgb(225, 30, 30);

                float fontSize = Math.Max(26f, Math.Min(52f, Height * 0.12f));
                using var font = new Font("Arial Black", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
                using var shadowBrush = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
                using var textBrush = new SolidBrush(timerColor);

                string txt = TurnCountdownSeconds.ToString();
                SizeF sz = g.MeasureString(txt, font);
                float tx = countdownHudRect.X + 4f;
                float ty = countdownHudSlot < 2
                    ? countdownHudRect.Bottom + 2f
                    : countdownHudRect.Top - sz.Height - 2f;

                g.DrawString(txt, font, shadowBrush, tx + 2.5f, ty + 2.5f);
                g.DrawString(txt, font, textBrush, tx, ty);
            }
        }

        private static void DrawDirectionArrow(Graphics g, PointF start, PointF end)
        {
            using var outlinePen = new Pen(Color.FromArgb(190, 0, 0, 0), 3.2f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            using var arrowPen = new Pen(Color.FromArgb(235, 255, 255, 255), 1.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };

            g.DrawLine(outlinePen, start, end);
            g.DrawLine(arrowPen, start, end);

            float direction = Math.Sign(end.Y - start.Y);
            float headLength = 21f;
            float headHalfWidth = headLength * MathF.Tan(MathF.PI / 6f);
            PointF leftWing = new(end.X - headHalfWidth, end.Y - direction * headLength);
            PointF rightWing = new(end.X + headHalfWidth, end.Y - direction * headLength);
            g.DrawLine(outlinePen, end, leftWing);
            g.DrawLine(outlinePen, end, rightWing);
            g.DrawLine(arrowPen, end, leftWing);
            g.DrawLine(arrowPen, end, rightWing);
        }

        private void DrawReplayDice(Graphics g, RectangleF playerHud, int slot)
        {
            if (ReplayDice1 is < 1 or > 6 || ReplayDice2 is < 1 or > 6) return;

            float dieSize = Math.Clamp(playerHud.Height * 0.68f, 44f, 56f);
            float dieGap = Math.Max(8f, dieSize * 0.16f);
            float diceX = playerHud.Left + (playerHud.Width - dieSize * 2f - dieGap) * 0.5f;
            bool bottomCorner = slot is 2 or 3;
            float diceY = bottomCorner
                ? playerHud.Top - dieSize - 7f
                : playerHud.Bottom + 7f;

            DrawDie(g, diceX, diceY, dieSize, ReplayDice1);
            DrawDie(g, diceX + dieSize + dieGap, diceY, dieSize, ReplayDice2);
        }

        private static void DrawDie(Graphics g, float x, float y, float size, int value)
        {
            var shadowBounds = new RectangleF(x + 1.5f, y + 2f, size, size);
            using (var shadowPath = CreateRoundedRect(shadowBounds, size * 0.17f))
            using (var shadowBrush = new SolidBrush(Color.FromArgb(95, 0, 0, 0)))
                g.FillPath(shadowBrush, shadowPath);

            var bounds = new RectangleF(x, y, size, size);
            using var path = CreateRoundedRect(bounds, size * 0.17f);
            using var fill = new SolidBrush(Color.FromArgb(250, 250, 246));
            using var border = new Pen(Color.FromArgb(35, 35, 35), Math.Max(1.2f, size * 0.055f));
            using var pipBrush = new SolidBrush(Color.FromArgb(30, 30, 30));

            g.FillPath(fill, path);
            g.DrawPath(border, path);

            (int Column, int Row)[] pips = value switch
            {
                1 => new[] { (1, 1) },
                2 => new[] { (0, 0), (2, 2) },
                3 => new[] { (0, 0), (1, 1), (2, 2) },
                4 => new[] { (0, 0), (2, 0), (0, 2), (2, 2) },
                5 => new[] { (0, 0), (2, 0), (1, 1), (0, 2), (2, 2) },
                _ => new[] { (0, 0), (2, 0), (0, 1), (2, 1), (0, 2), (2, 2) }
            };

            float pipSize = size * 0.15f;
            foreach (var (column, row) in pips)
            {
                float pipX = x + size * (0.25f + column * 0.25f);
                float pipY = y + size * (0.25f + row * 0.25f);
                g.FillEllipse(pipBrush, pipX - pipSize * 0.5f, pipY - pipSize * 0.5f, pipSize, pipSize);
            }
        }

        private void DrawPlayerCornerHud(Graphics g, CatanPlayerHudInfo hud, RectangleF rect)
        {
            if (IsReplayView)
            {
                DrawReplayPlayerCornerHud(g, hud, rect);
                return;
            }

            Color pCol = GetPlayerDrawingColor(hud.PlayerId);
            Color bgCol = Color.FromArgb(232, pCol.R, pCol.G, pCol.B);

            using var path = CreateRoundedRect(rect, 10f);
            using var bgBrush = new SolidBrush(bgCol);
            Color borderColor = hud.IsCurrentPlayer
                ? Color.FromArgb(255, 235, 70)
                : Color.FromArgb(220, 20, 20, 20);
            float borderWidth = hud.IsCurrentPlayer ? 5f : 1.8f;
            using var borderPen = new Pen(borderColor, borderWidth);
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);

            // Prominenter Rang oben mittig in Spielerfarbe auf heller Plakette
            float pillH = Math.Clamp(rect.Height * 0.34f, 22f, 28f);
            float pillW = Math.Min(rect.Width - 20f, pillH * 1.15f);
            float rankAndPointsWidth = pillW * 2f + 4f;
            var pillRect = new RectangleF(rect.X + (rect.Width - rankAndPointsWidth) * 0.5f, rect.Y + 5f, pillW, pillH);
            using (var pillPath = CreateRoundedRect(pillRect, 6f))
            using (var pillBrush = new SolidBrush(Color.FromArgb(245, 245, 240)))
            using (var pillBorder = new Pen(Color.FromArgb(120, 0, 0, 0), 1f))
            {
                g.FillPath(pillBrush, pillPath);
                g.DrawPath(pillBorder, pillPath);
            }

            float rankFontSize = Math.Max(13f, pillH * 0.68f);
            using (var rankFont = new Font("Arial Black", rankFontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var rankBrush = new SolidBrush(pCol))
            {
                var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString($"{hud.Rank}.", rankFont, rankBrush, pillRect, sfCenter);
            }

            var victoryPointsRect = new RectangleF(pillRect.Right + 4f, pillRect.Y, pillW, pillH);
            using (var pointsPath = CreateRoundedRect(victoryPointsRect, 6f))
            using (var pointsBrush = new SolidBrush(Color.Black))
            using (var pointsFont = new Font("Arial Black", rankFontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var pointsTextBrush = new SolidBrush(Color.White))
            {
                g.FillPath(pointsBrush, pointsPath);
                var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(hud.VictoryPoints.ToString(), pointsFont, pointsTextBrush, victoryPointsRect, sfCenter);
            }

            float sideBadgeW = Math.Max(28f, pillH * 1.35f);
            float sideBadgeH = pillH * 0.82f;
            float badgeY = pillRect.Y + (pillH - sideBadgeH) * 0.5f;

            // 2. Links vom Rang: Reale Handkarten-Gesamtzahl aus dem Spiel
            var leftRect = new RectangleF(rect.X + 6f, badgeY, sideBadgeW, sideBadgeH);
            using (var lPath = CreateRoundedRect(leftRect, 5f))
            using (var lBrush = new SolidBrush(Color.FromArgb(245, 245, 240)))
            using (var lBorder = new Pen(Color.FromArgb(100, 0, 0, 0), 1f))
            using (var lFont = new Font("Consolas", Math.Max(10f, sideBadgeH * 0.65f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lTxtBrush = new SolidBrush(Color.FromArgb(30, 30, 30)))
            {
                g.FillPath(lBrush, lPath);
                g.DrawPath(lBorder, lPath);
                var sfBadge = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(hud.TotalCards.ToString(), lFont, lTxtBrush, leftRect, sfBadge);
            }

            // 3. Rechts vom Rang (ueber Erz): Unsicherheits-Differenz (+X, -X oder +X/-Y)
            int totalKnown = (hud.Res != null) ? hud.Res.Sum() : 0;
            int unknownIn = Math.Max(0, hud.UnknownGained);
            int unknownOut = Math.Max(0, (totalKnown + unknownIn) - hud.TotalCards);
            if (unknownIn > 0 || unknownOut > 0)
            {
                string diffStr = (unknownIn > 0 && unknownOut > 0) ? $"+{unknownIn}/-{unknownOut}" :
                                 (unknownIn > 0 ? $"+{unknownIn}" : $"-{unknownOut}");

                float rW = (unknownIn > 0 && unknownOut > 0) ? sideBadgeW * 1.35f : sideBadgeW;
                var rightRect = new RectangleF(rect.Right - rW - 6f, badgeY, rW, sideBadgeH);

                Color badgeBg = (unknownIn > 0 && unknownOut > 0) ? Color.FromArgb(242, 232, 250) :
                                (unknownOut > 0 ? Color.FromArgb(250, 225, 225) : Color.FromArgb(225, 240, 250));
                Color badgeTxt = (unknownIn > 0 && unknownOut > 0) ? Color.FromArgb(120, 45, 165) :
                                 (unknownOut > 0 ? Color.FromArgb(190, 25, 25) : Color.FromArgb(20, 95, 170));

                using var rPath = CreateRoundedRect(rightRect, 5f);
                using var rBrush = new SolidBrush(badgeBg);
                using var rBorder = new Pen(badgeTxt, 1.2f);
                float fSize = (unknownIn > 0 && unknownOut > 0) ? Math.Max(8.5f, sideBadgeH * 0.52f) : Math.Max(10f, sideBadgeH * 0.65f);
                using var rFont = new Font("Consolas", fSize, FontStyle.Bold, GraphicsUnit.Pixel);
                using var rTxtBrush = new SolidBrush(badgeTxt);

                g.FillPath(rBrush, rPath);
                g.DrawPath(rBorder, rPath);

                var sfBadge = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(diffStr, rFont, rTxtBrush, rightRect, sfBadge);
            }

            // 1 gemeinsame Reihe mit 5 grossen Quadraten (Zahl IM Quadrat):
            // [Holz][Lehm]  <-- Abstand -->  [Schaf][Weiz]  <-- gleicher Abstand -->  [Erz]
            int[] res = (hud.Res != null && hud.Res.Length >= 5) ? hud.Res : new int[5];
            float availRowH = rect.Bottom - pillRect.Bottom - 8f;
            float maxSqByW = (rect.Width - 26f) / 5.7f;
            float sq = Math.Max(15f, Math.Min(availRowH * 0.88f, maxSqByW));
            float centerY = pillRect.Bottom + 3f + availRowH * 0.5f;

            float pairGap = Math.Max(2.5f, sq * 0.16f);
            float groupGap = Math.Max(8f, sq * 0.48f);
            float totalW = sq * 5f + pairGap * 2f + groupGap * 2f;
            float startX = rect.X + (rect.Width - totalW) * 0.5f;

            float xWood = startX;
            float xClay = xWood + sq + pairGap;
            float xSheep = xClay + sq + groupGap;
            float xWheat = xSheep + sq + pairGap;
            float xOre = xWheat + sq + groupGap;

            DrawResSquare(g, xWood, centerY, sq, GetTerrainColor("Wood"), res[0], IsResourceHighlighted(hud.PlayerId, 0), _resourceHighlightsRed);
            DrawResSquare(g, xClay, centerY, sq, GetTerrainColor("Clay"), res[1], IsResourceHighlighted(hud.PlayerId, 1), _resourceHighlightsRed);
            DrawResSquare(g, xSheep, centerY, sq, GetTerrainColor("Sheep"), res[2], IsResourceHighlighted(hud.PlayerId, 2), _resourceHighlightsRed);
            DrawResSquare(g, xWheat, centerY, sq, GetTerrainColor("Wheat"), res[3], IsResourceHighlighted(hud.PlayerId, 3), _resourceHighlightsRed);
            DrawResSquare(g, xOre, centerY, sq, Color.FromArgb(165, 175, 185), res[4], IsResourceHighlighted(hud.PlayerId, 4), _resourceHighlightsRed);

            if (hud.PlayerId == MyPlayerId)
            {
                float halfSq = sq * 0.5f;
                _ownResSquareRects[0] = new RectangleF(xWood, centerY - halfSq, sq, sq);
                _ownResSquareRects[1] = new RectangleF(xClay, centerY - halfSq, sq, sq);
                _ownResSquareRects[2] = new RectangleF(xSheep, centerY - halfSq, sq, sq);
                _ownResSquareRects[3] = new RectangleF(xWheat, centerY - halfSq, sq, sq);
                _ownResSquareRects[4] = new RectangleF(xOre, centerY - halfSq, sq, sq);
            }
        }

        private void DrawReplayPlayerCornerHud(Graphics g, CatanPlayerHudInfo hud, RectangleF rect)
        {
            Color pCol = GetPlayerDrawingColor(hud.PlayerId);
            Color bgCol = Color.FromArgb(232, pCol.R, pCol.G, pCol.B);

            using var path = CreateRoundedRect(rect, 10f);
            using var bgBrush = new SolidBrush(bgCol);
            Color borderColor = hud.IsCurrentPlayer
                ? Color.FromArgb(255, 235, 70)
                : Color.FromArgb(220, 20, 20, 20);
            using var borderPen = new Pen(borderColor, hud.IsCurrentPlayer ? 5f : 1.8f);
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);

            float headerHeight = Math.Clamp(rect.Height * 0.17f, 21f, 27f);
            float headerY = rect.Y + 7f;
            float rankWidth = Math.Max(40f, headerHeight * 1.55f);
            var rankRect = new RectangleF(rect.X + 8f, headerY, rankWidth, headerHeight);
            using (var rankPath = CreateRoundedRect(rankRect, 5f))
            using (var rankBackground = new SolidBrush(Color.FromArgb(245, 245, 240)))
            using (var rankBorder = new Pen(Color.FromArgb(120, 0, 0, 0), 1f))
            using (var rankFont = new Font("Arial Black", Math.Max(12f, headerHeight * 0.62f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var rankText = new SolidBrush(pCol))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(rankBackground, rankPath);
                g.DrawPath(rankBorder, rankPath);
                g.DrawString($"{hud.Rank}.", rankFont, rankText, rankRect, format);
            }
            _hudToolTipRegions.Add((rankRect, $"Aktueller Rang: {hud.Rank}."));

            var pointsRect = new RectangleF(rankRect.Right + 4f, headerY, rankWidth, headerHeight);
            using (var pointsPath = CreateRoundedRect(pointsRect, 5f))
            using (var pointsBackground = new SolidBrush(Color.Black))
            using (var pointsFont = new Font("Arial Black", Math.Max(12f, headerHeight * 0.62f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var pointsText = new SolidBrush(Color.White))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(pointsBackground, pointsPath);
                g.DrawString(hud.VictoryPoints.ToString(), pointsFont, pointsText, pointsRect, format);
            }
            _hudToolTipRegions.Add((pointsRect, $"Öffentliche Siegpunkte: {hud.VictoryPoints}."));

            int[] res = hud.Res != null && hud.Res.Length >= 5 ? hud.Res : new int[5];
            float resourceSquare = Math.Clamp((rect.Width - 22f) / 5.9f, 15f, 24f);
            float pairGap = Math.Max(2f, resourceSquare * 0.12f);
            float groupGap = Math.Max(4f, resourceSquare * 0.32f);
            float resourcesWidth = resourceSquare * 5f + pairGap * 2f + groupGap * 2f;
            float resourcesX = rect.X + (rect.Width - resourcesWidth) * 0.5f;
            float cardsSquare = Math.Clamp(rect.Width * 0.25f, 34f, 46f);
            float cardsY = rect.Bottom - 8f - cardsSquare;
            float resourcesCenterY = cardsY - 6f - resourceSquare * 0.5f;
            float statusHeight = Math.Clamp(resourceSquare * 0.82f, 16f, 21f);
            var cardsRect = new RectangleF(rect.X + 8f, cardsY, cardsSquare, cardsSquare);
            using (var cardsBackground = new SolidBrush(Color.FromArgb(255, 235, 150)))
            using (var cardsBorder = new Pen(Color.FromArgb(40, 35, 20), 2f))
            using (var cardsFont = new Font("Arial Black", Math.Max(20f, cardsSquare * 0.68f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var cardsText = new SolidBrush(Color.FromArgb(25, 25, 25)))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillRectangle(cardsBackground, cardsRect);
                g.DrawRectangle(cardsBorder, cardsRect.X, cardsRect.Y, cardsRect.Width, cardsRect.Height);
                g.DrawString(hud.TotalCards.ToString(), cardsFont, cardsText, cardsRect, format);
            }
            _hudToolTipRegions.Add((cardsRect, $"Karten auf der Hand insgesamt: {hud.TotalCards}."));

            int unknownCards = Math.Max(0, hud.TotalCards - res.Sum());
            float uncertaintyY = cardsY + (cardsSquare - statusHeight) * 0.5f;
            var uncertaintyRect = new RectangleF(rect.Right - resourceSquare * 2f - 8f, uncertaintyY, resourceSquare * 2f, statusHeight);
            using (var uncertaintyBackground = new SolidBrush(Color.FromArgb(245, 250, 225, 225)))
            using (var uncertaintyBorder = new Pen(Color.FromArgb(190, 25, 25), 1.2f))
            using (var uncertaintyFont = new Font("Consolas", Math.Max(10f, statusHeight * 0.62f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var uncertaintyText = new SolidBrush(Color.FromArgb(150, 20, 20)))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillRectangle(uncertaintyBackground, uncertaintyRect);
                g.DrawRectangle(uncertaintyBorder, uncertaintyRect.X, uncertaintyRect.Y, uncertaintyRect.Width, uncertaintyRect.Height);
                g.DrawString($"-{unknownCards}", uncertaintyFont, uncertaintyText, uncertaintyRect, format);
            }
            _hudToolTipRegions.Add((uncertaintyRect, $"Unsicherheit: {unknownCards} Handkarte(n) ohne eindeutig bekannte Ressource."));

            float centerY = resourcesCenterY;
            float xWood = resourcesX;
            float xClay = xWood + resourceSquare + pairGap;
            float xSheep = xClay + resourceSquare + groupGap;
            float xWheat = xSheep + resourceSquare + pairGap;
            float xOre = xWheat + resourceSquare + groupGap;
            DrawResSquare(g, xWood, centerY, resourceSquare, GetTerrainColor("Wood"), res[0], IsResourceHighlighted(hud.PlayerId, 0), _resourceHighlightsRed);
            DrawResSquare(g, xClay, centerY, resourceSquare, GetTerrainColor("Clay"), res[1], IsResourceHighlighted(hud.PlayerId, 1), _resourceHighlightsRed);
            DrawResSquare(g, xSheep, centerY, resourceSquare, GetTerrainColor("Sheep"), res[2], IsResourceHighlighted(hud.PlayerId, 2), _resourceHighlightsRed);
            DrawResSquare(g, xWheat, centerY, resourceSquare, GetTerrainColor("Wheat"), res[3], IsResourceHighlighted(hud.PlayerId, 3), _resourceHighlightsRed);
            DrawResSquare(g, xOre, centerY, resourceSquare, Color.FromArgb(165, 175, 185), res[4], IsResourceHighlighted(hud.PlayerId, 4), _resourceHighlightsRed);

            if (hud.PlayerId == MyPlayerId)
            {
                float halfSquare = resourceSquare * 0.5f;
                _ownResSquareRects[0] = new RectangleF(xWood, centerY - halfSquare, resourceSquare, resourceSquare);
                _ownResSquareRects[1] = new RectangleF(xClay, centerY - halfSquare, resourceSquare, resourceSquare);
                _ownResSquareRects[2] = new RectangleF(xSheep, centerY - halfSquare, resourceSquare, resourceSquare);
                _ownResSquareRects[3] = new RectangleF(xWheat, centerY - halfSquare, resourceSquare, resourceSquare);
                _ownResSquareRects[4] = new RectangleF(xOre, centerY - halfSquare, resourceSquare, resourceSquare);
            }
        }

        private static void DrawResSquare(Graphics g, float x, float centerY, float sq, Color resColor, int count, bool highlighted, bool blinkRed)
        {
            var sqRect = new RectangleF(x, centerY - sq * 0.5f, sq, sq);
            using var fill = new SolidBrush(resColor);
            using var border = new Pen(Color.Black, 1.3f);
            g.FillRectangle(fill, sqRect);
            g.DrawRectangle(border, sqRect.X, sqRect.Y, sqRect.Width, sqRect.Height);
            if (highlighted)
            {
                using var highlightPen = new Pen(Color.White, 4.8f);
                using var blinkingPen = new Pen(blinkRed ? Color.Red : Color.White, 4.8f);
                float padding = 3f;
                var highlightRect = new RectangleF(
                    sqRect.X - padding,
                    sqRect.Y - padding,
                    sqRect.Width + padding * 2f,
                    sqRect.Height + padding * 2f);
                g.DrawRectangle(highlightPen, highlightRect.X, highlightRect.Y, highlightRect.Width, highlightRect.Height);
                g.DrawLine(blinkingPen, highlightRect.Left, highlightRect.Top, highlightRect.Right, highlightRect.Top);
                g.DrawLine(blinkingPen, highlightRect.Left, highlightRect.Bottom, highlightRect.Right, highlightRect.Bottom);
            }

            bool lightSq = (resColor.R * 0.299 + resColor.G * 0.587 + resColor.B * 0.114) > 148;
            Color txtCol = lightSq ? Color.Black : Color.White;

            float fontSize = count >= 10 ? Math.Max(8.5f, sq * 0.48f) : Math.Max(9.5f, sq * 0.58f);
            using var font = new Font("Consolas", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var txtBrush = new SolidBrush(txtCol);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(count.ToString(), font, txtBrush, sqRect, sf);
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private PointF[] GetHexCorners(float cx, float cy, float radius)
        {
            var points = new PointF[6];
            for (int i = 0; i < 6; i++)
            {
                double deg = 60 * i - 30;
                double rad = Math.PI / 180.0 * deg;
                points[i] = new PointF(
                    cx + radius * (float)Math.Cos(rad),
                    cy + radius * (float)Math.Sin(rad)
                );
            }
            return points;
        }

        private void DrawHarbor(Graphics g, CatanHarbor h, float originX, float originY, float radius)
        {
            var (c1, c2) = (h.WaterX - h.LandX, h.WaterY - h.LandY) switch
            {
                (1, 0) => (0, 1),
                (0, 1) => (1, 2),
                (-1, 1) => (2, 3),
                (-1, 0) => (3, 4),
                (0, -1) => (4, 5),
                (1, -1) => (5, 0),
                _ => (-1, -1)
            };
            if (c1 < 0) return;

            float cx = originX + radius * ((float)Math.Sqrt(3) * h.LandX + (float)Math.Sqrt(3) / 2f * h.LandY);
            float cy = originY + radius * (1.5f * h.LandY);

            PointF[] corners = GetHexCorners(cx, cy, radius);
            PointF p1 = corners[c1 % 6];
            PointF p2 = corners[c2 % 6];

            float midX = (p1.X + p2.X) * 0.5f;
            float midY = (p1.Y + p2.Y) * 0.5f;

            float vx = midX - cx;
            float vy = midY - cy;
            float len = (float)Math.Sqrt(vx * vx + vy * vy);
            if (len < 0.001f) return;

            float nx = vx / len;
            float ny = vy / len;

            float hx = midX + nx * (radius * 0.44f);
            float hy = midY + ny * (radius * 0.44f);

            PointF dock1 = new PointF(p1.X + (p2.X - p1.X) * 0.25f, p1.Y + (p2.Y - p1.Y) * 0.25f);
            PointF dock2 = new PointF(p1.X + (p2.X - p1.X) * 0.75f, p1.Y + (p2.Y - p1.Y) * 0.75f);

            using (var pierPen = new Pen(Color.FromArgb(145, 95, 50), Math.Max(2f, radius * 0.055f)))
            {
                pierPen.StartCap = LineCap.Round;
                pierPen.EndCap = LineCap.Round;
                g.DrawLine(pierPen, dock1, new PointF(hx, hy));
                g.DrawLine(pierPen, dock2, new PointF(hx, hy));
            }

            float hr = radius * 0.27f;
            var badgeRect = new RectangleF(hx - hr, hy - hr, hr * 2f, hr * 2f);

            bool isGeneric = h.HarborType == "Generic";
            Color fillColor = isGeneric ? Color.FromArgb(245, 238, 218) : GetTerrainColor(h.HarborType);
            Color textColor = (h.HarborType == "Wood" || h.HarborType == "Clay" || h.HarborType == "Ore")
                ? Color.White
                : Color.Black;
            string label = isGeneric ? "3:1" : "2:1";

            using var bgBrush = new SolidBrush(fillColor);
            using var borderPen = new Pen(Color.FromArgb(45, 45, 45), Math.Max(1.3f, radius * 0.03f));
            g.FillEllipse(bgBrush, badgeRect);
            g.DrawEllipse(borderPen, badgeRect);

            using var font = new Font("Arial", Math.Max(7f, radius * 0.18f), FontStyle.Bold);
            using var textBrush = new SolidBrush(textColor);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(label, font, textBrush, hx, hy + 0.5f, sf);
        }

        private void DrawNumberChit(Graphics g, float cx, float cy, int number, float radius, bool highlighted, bool blinkRed)
        {
            int strength = 6 - Math.Abs(7 - number);
            float circleFactor = strength switch
            {
                5 => 0.45f,
                4 => 0.41f,
                3 => 0.37f,
                2 => 0.33f,
                _ => 0.29f
            };
            float chitRadius = radius * circleFactor;
            var chitRect = new RectangleF(cx - chitRadius, cy - chitRadius, chitRadius * 2f, chitRadius * 2f);

            float scale = Math.Max(0.75f, radius / 60f);
            float borderWidth = Math.Max(1f, strength * scale);

            using var bgBrush = new SolidBrush(Color.FromArgb(245, 238, 218));
            using var borderPen = new Pen(Color.FromArgb(65, 55, 45), borderWidth);
            g.FillEllipse(bgBrush, chitRect);
            g.DrawEllipse(borderPen, chitRect);

            float baseFontSize = strength switch
            {
                5 => 15f,
                4 => 13f,
                3 => 11f,
                2 => 10f,
                _ => 9f
            };

            bool isHotNumber = (number == 6 || number == 8);
            Color textColor = isHotNumber ? Color.Crimson : Color.Black;

            using var font = new Font("Arial", baseFontSize * scale, FontStyle.Bold);
            using var textBrush = new SolidBrush(textColor);

            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(number.ToString(), font, textBrush, cx, cy + 0.5f, sf);

            if (highlighted)
            {
                float lineY = chitRadius * 0.55f;
                float lineHalfWidth = chitRadius * 0.55f;
                float lineWidth = Math.Max(2.4f, scale * 3.5f);
                using var outlinePen = new Pen(Color.White, lineWidth + 2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                using var blinkingPen = new Pen(blinkRed ? Color.Red : Color.White, lineWidth)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };

                g.DrawLine(outlinePen, cx - lineHalfWidth, cy - lineY, cx + lineHalfWidth, cy - lineY);
                g.DrawLine(outlinePen, cx - lineHalfWidth, cy + lineY, cx + lineHalfWidth, cy + lineY);
                g.DrawLine(blinkingPen, cx - lineHalfWidth, cy - lineY, cx + lineHalfWidth, cy - lineY);
                g.DrawLine(blinkingPen, cx - lineHalfWidth, cy + lineY, cx + lineHalfWidth, cy + lineY);
            }
        }

        private void DrawRobber(Graphics g, float cx, float cy, float radius)
        {
            float robberRadius = radius * 0.78f;
            float ringThickness = Math.Max(4f, radius * 0.11f);

            using var pen = new Pen(Color.FromArgb(235, 15, 15, 15), ringThickness);
            pen.LineJoin = LineJoin.Miter;
            g.DrawPolygon(pen, GetHexCorners(cx, cy, robberRadius));
        }

        private Color GetTerrainColor(string terrain) => terrain switch
        {
            "Wood" => Color.FromArgb(34, 112, 34),
            "Clay" => Color.FromArgb(196, 88, 45),
            "Sheep" => Color.FromArgb(144, 214, 82),
            "Wheat" => Color.FromArgb(245, 204, 55),
            "Ore" => Color.FromArgb(120, 130, 140),
            "Desert" => Color.FromArgb(235, 215, 165),
            _ => Color.White
        };

        public void LoadDemoBoard()
        {
            Tiles.Clear();
            Buildings.Clear();
            Roads.Clear();
            Harbors.Clear();
            TurnCountdownSeconds = -1;
            TurnCountdownVisible = true;

            (int x, int y, string res, int num)[] demo = {
                (0, -2, "Wood", 5), (1, -2, "Clay", 10), (2, -2, "Sheep", 8),
                (-1, -1, "Sheep", 2), (0, -1, "Wheat", 9), (1, -1, "Wheat", 11), (2, -1, "Wood", 4),
                (-2, 0, "Wheat", 6), (-1, 0, "Ore", 4), (0, 0, "Desert", 0), (1, 0, "Sheep", 3), (2, 0, "Ore", 11),
                (-2, 1, "Clay", 3), (-1, 1, "Clay", 5), (0, 1, "Wood", 6), (1, 1, "Wheat", 12),
                (-2, 2, "Ore", 8), (-1, 2, "Wood", 10), (0, 2, "Sheep", 9)
            };

            foreach (var d in demo)
            {
                Tiles.Add(new CatanHexTile
                {
                    X = d.x,
                    Y = d.y,
                    TerrainType = d.res,
                    DiceNumber = d.num,
                    HasRobber = (d.res == "Desert")
                });
            }

            (int lx, int ly, int wx, int wy, string type)[] demoHarbors = {
                ( 2, -1,  3, -2, "Generic"),
                ( 1, -2,  2, -3, "Sheep"),
                ( 0, -2,  0, -3, "Generic"),
                (-1, -1, -2, -1, "Ore"),
                (-2,  1, -3,  1, "Wheat"),
                (-2,  2, -3,  3, "Generic"),
                (-1,  2, -1,  3, "Wood"),
                ( 1,  1,  1,  2, "Clay"),
                ( 2,  0,  3,  0, "Generic")
            };

            foreach (var h in demoHarbors)
            {
                Harbors.Add(new CatanHarbor
                {
                    LandX = h.lx,
                    LandY = h.ly,
                    WaterX = h.wx,
                    WaterY = h.wy,
                    HarborType = h.type
                });
            }

            PlayerHuds = new List<CatanPlayerHudInfo>
            {
                new() { PlayerId = 0, Rank = 1, Res = new[] { 0, 0, 0, 0, 0 } },
                new() { PlayerId = 1, Rank = 1, Res = new[] { 0, 0, 0, 0, 0 } },
                new() { PlayerId = 2, Rank = 1, Res = new[] { 0, 0, 0, 0, 0 } },
                new() { PlayerId = 3, Rank = 1, Res = new[] { 0, 0, 0, 0, 0 } }
            };
            MyPlayerId = 1;

            Invalidate();
        }
    }
}
// Naechste Datei: Form1.cs (bitte "weiter" senden)
//======================================================================