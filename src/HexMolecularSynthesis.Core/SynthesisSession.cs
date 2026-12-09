using System.Numerics;

namespace HexMolecularSynthesis.Core;

public enum SynthesisPhase
{
    Active,
    Summary
}

public enum SynthesisEndReason
{
    None,
    ManualExit,
    OutOfIngredients,
    NoValidMoves,
    BoardFull
}

public enum SynthesisCellKind
{
    Atom,
    Inert
}

public sealed class SynthesisBoardCell
{
    public HexCoord Coord { get; init; }
    public int Col { get; init; }
    public int Row { get; init; }
    public SynthesisCellKind Kind { get; init; }
    public string? ElementSymbol { get; init; }
    public bool IsStarter { get; set; }
}

public sealed class SynthesisShot
{
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public string ElementSymbol { get; set; } = string.Empty;
    public float ActiveSeconds { get; set; }
    public Dictionary<int, float> ObstacleCooldowns { get; } = new();
}

public sealed class SynthesisMovingObstacle
{
    public int Id { get; init; }
    public float CenterX { get; init; }
    public float Y { get; init; }
    public float RangeX { get; init; }
    public float Radius { get; init; } = 16f;
    public float SpeedRad { get; init; } = 1.8f;
    public float Phase { get; set; }
    public float CurrentX { get; set; }
    public float VelocityX { get; set; }
    public float HitFlashTimer { get; set; }
}

public sealed class SynthesisFallingHex
{
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public SynthesisCellKind Kind { get; init; }
    public string? ElementSymbol { get; init; }
    public bool WasFiredReclaimed { get; init; }
    public float AgeSeconds { get; set; }
    public float DurationSeconds { get; init; } = 0.78f;
}

public sealed class SynthesisMatchBurst
{
    public List<Vector2> CellPositions { get; init; } = new();
    public List<(Vector2 A, Vector2 B)> BondSegments { get; init; } = new();
    public Vector2 Centroid { get; init; }
    public string CompoundLabel { get; init; } = string.Empty;
    public float AgeSeconds { get; set; }
    public float DurationSeconds { get; init; } = 0.95f;
}

public sealed class SynthesisFloatingPopup
{
    public Vector2 Position { get; set; }
    public string Text { get; init; } = string.Empty;
    public string ColorHex { get; init; } = "#4ADE80";
    public float AgeSeconds { get; set; }
    public float DurationSeconds { get; init; } = 1.35f;
}

public readonly record struct SynthesisInputState(
    float? AimAngleRad = null,
    bool FirePressed = false,
    float AimDeltaRad = 0f);

/// <summary>
/// Headless deterministic simulation for the hex-lattice molecular synthesis puzzle.
/// Supports 12-symmetry (6 rotations x 2 mirrors) molecular bond matching,
/// BFS gravity detachment, streak-capped ammo drawing, obstacle deflection, and exact inventory conservation.
/// </summary>
public sealed class SynthesisSession
{
    public const float HexRadius = 22f;
    public const float HexDx = 1.7320508f * HexRadius;
    public const float HexDy = 1.5f * HexRadius;
    public const int EvenRowCols = 11;
    public const int OddRowCols = 10;
    public const int DangerRow = 11;
    public const int MaxRows = 13;
    public const float BoardWidth = EvenRowCols * HexDx;
    public const float BoardHeight = 560f;
    public const float ShotSpeed = 760f;
    public const float ShotRadius = HexRadius * 0.72f;
    public const float MinAimAngleRad = -MathF.PI + 0.22f;
    public const float MaxAimAngleRad = -0.22f;

    public static readonly Vector2 CannonPos = new(BoardWidth * 0.5f, BoardHeight - 40f);

    private readonly SeededRng _rng;
    private readonly List<List<(HexCoord Offset, string Element, int PatternIndex)>> _symmetryVariants;
    private string? _lastDrawnElement;
    private int _drawStreak;
    private long _placementOrderSeq;
    private readonly Dictionary<HexCoord, long> _firedPlacementOrder = new();

    public SynthesisRecipeDef Recipe { get; }
    public int Seed { get; }
    public IReadOnlyDictionary<string, int> InitialStock { get; }
    public IReadOnlyDictionary<string, int> RecipeCosts { get; }

    public SynthesisPhase Phase { get; set; } = SynthesisPhase.Active;
    public SynthesisEndReason EndReason { get; set; } = SynthesisEndReason.None;

    public Dictionary<HexCoord, SynthesisBoardCell> Cells { get; } = new();
    public List<SynthesisMovingObstacle> Obstacles { get; } = new();
    public List<SynthesisFallingHex> FallingHexes { get; } = new();
    public List<SynthesisMatchBurst> MatchBursts { get; } = new();
    public List<SynthesisFloatingPopup> Popups { get; } = new();

    public SynthesisShot? ActiveShot { get; set; }
    public float AimAngleRad { get; set; } = -MathF.PI * 0.5f;
    public string? CurrentAtom { get; private set; }
    public string? NextAtom { get; private set; }

    public int CompoundsCrafted { get; private set; }
    public int PendingCompoundCredits { get; set; }
    public Dictionary<string, int> ReclaimedFiredElements { get; } = new(StringComparer.OrdinalIgnoreCase);

    public SynthesisSession(
        SynthesisRecipeDef recipe,
        IReadOnlyDictionary<string, int> initialStock,
        int seed)
    {
        Recipe = recipe;
        Seed = seed;
        _rng = new SeededRng(seed);
        InitialStock = new Dictionary<string, int>(initialStock, StringComparer.OrdinalIgnoreCase);
        RecipeCosts = recipe.GetElementCosts();
        _symmetryVariants = BuildSymmetryVariants(recipe);
    }

    public static HexCoord OffsetToAxial(int col, int row) =>
        new(col - ((row - (row & 1)) / 2), row);

    public static (int Col, int Row) AxialToOffset(HexCoord h) =>
        (h.Q + ((h.R - (h.R & 1)) / 2), h.R);

    public static bool IsValidBoardCell(int col, int row)
    {
        if (row < 0 || row >= MaxRows) return false;
        int cols = (row & 1) == 0 ? EvenRowCols : OddRowCols;
        return col >= 0 && col < cols;
    }

    public static bool IsValidBoardCell(HexCoord coord)
    {
        var (col, row) = AxialToOffset(coord);
        return IsValidBoardCell(col, row);
    }

    public static Vector2 CellToBoardPos(int col, int row)
    {
        float x = (col + ((row & 1) == 1 ? 1.0f : 0.5f)) * HexDx;
        float y = HexRadius + row * HexDy;
        return new Vector2(x, y);
    }

    public static Vector2 CellToBoardPos(HexCoord coord)
    {
        var (col, row) = AxialToOffset(coord);
        return CellToBoardPos(col, row);
    }

    public int GetRemainingStock(string element) =>
        Math.Max(0, InitialStock.GetValueOrDefault(element) - CompoundsCrafted * RecipeCosts.GetValueOrDefault(element));

    public int GetFiredOnBoardCount(string element)
    {
        int count = 0;
        foreach (var cell in Cells.Values)
        {
            if (cell.Kind == SynthesisCellKind.Atom &&
                !cell.IsStarter &&
                string.Equals(cell.ElementSymbol, element, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }
        if (ActiveShot != null &&
            string.Equals(ActiveShot.ElementSymbol, element, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }
        return count;
    }

    public int GetCannonReserve(string element) =>
        Math.Max(0, GetRemainingStock(element) - GetFiredOnBoardCount(element));

    public bool HasStockForOneMoreCompound()
    {
        foreach (var (elem, cost) in RecipeCosts)
        {
            if (GetRemainingStock(elem) < cost)
            {
                return false;
            }
        }
        return true;
    }

    public void InitializeCannonQueue()
    {
        CurrentAtom = DrawNextAmmoElement(queuedExisting: null);
        NextAtom = DrawNextAmmoElement(queuedExisting: CurrentAtom);
    }

    public bool PlaceBoardCell(int col, int row, SynthesisCellKind kind, string? elementSymbol, bool isStarter)
    {
        if (!IsValidBoardCell(col, row)) return false;
        var coord = OffsetToAxial(col, row);
        return PlaceBoardCell(coord, kind, elementSymbol, isStarter);
    }

    public bool PlaceBoardCell(HexCoord coord, SynthesisCellKind kind, string? elementSymbol, bool isStarter)
    {
        if (!IsValidBoardCell(coord)) return false;
        var (col, row) = AxialToOffset(coord);
        Cells[coord] = new SynthesisBoardCell
        {
            Coord = coord,
            Col = col,
            Row = row,
            Kind = kind,
            ElementSymbol = elementSymbol,
            IsStarter = isStarter
        };
        if (kind == SynthesisCellKind.Atom && !isStarter)
        {
            _firedPlacementOrder[coord] = ++_placementOrderSeq;
        }
        else
        {
            _firedPlacementOrder.Remove(coord);
        }
        return true;
    }

    public void Update(float realDt, SynthesisInputState input)
    {
        float dt = Math.Clamp(realDt, 0f, 0.05f);

        UpdateObstacles(dt);
        UpdateEffects(dt);

        if (Phase != SynthesisPhase.Active)
        {
            return;
        }

        if (input.AimAngleRad.HasValue)
        {
            AimAngleRad = Math.Clamp(input.AimAngleRad.Value, MinAimAngleRad, MaxAimAngleRad);
        }
        else if (MathF.Abs(input.AimDeltaRad) > 0.0001f)
        {
            AimAngleRad = Math.Clamp(AimAngleRad + input.AimDeltaRad, MinAimAngleRad, MaxAimAngleRad);
        }

        if (input.FirePressed && ActiveShot == null && !string.IsNullOrEmpty(CurrentAtom))
        {
            FireCurrentAtom();
        }

        if (ActiveShot != null)
        {
            StepActiveShot(dt);
        }
    }

    public bool FireCurrentAtom()
    {
        if (Phase != SynthesisPhase.Active || ActiveShot != null || string.IsNullOrEmpty(CurrentAtom))
        {
            return false;
        }

        string firedElem = CurrentAtom;
        Vector2 dir = new(MathF.Cos(AimAngleRad), MathF.Sin(AimAngleRad));
        ActiveShot = new SynthesisShot
        {
            Position = CannonPos + dir * (HexRadius * 0.9f),
            Velocity = dir * ShotSpeed,
            ElementSymbol = firedElem
        };

        CurrentAtom = NextAtom;
        NextAtom = DrawNextAmmoElement(queuedExisting: CurrentAtom);
        RevalidateQueue();
        return true;
    }

    public void EndSession(SynthesisEndReason reason)
    {
        if (Phase == SynthesisPhase.Summary)
        {
            return;
        }

        ActiveShot = null;
        ReclaimedFiredElements.Clear();
        foreach (var cell in Cells.Values)
        {
            if (cell.Kind == SynthesisCellKind.Atom && !cell.IsStarter && !string.IsNullOrEmpty(cell.ElementSymbol))
            {
                ReclaimedFiredElements[cell.ElementSymbol] =
                    ReclaimedFiredElements.GetValueOrDefault(cell.ElementSymbol) + 1;
            }
        }
        Phase = SynthesisPhase.Summary;
        EndReason = reason;
    }

    public List<Vector2> ComputeAimPreviewPoints()
    {
        var points = new List<Vector2> { CannonPos };
        Vector2 pos = CannonPos;
        Vector2 dir = Vector2.Normalize(new Vector2(MathF.Cos(AimAngleRad), MathF.Sin(AimAngleRad)));
        const float step = 6f;
        const float maxDist = 720f;
        int bounces = 0;

        for (float d = 0f; d < maxDist; d += step)
        {
            Vector2 next = pos + dir * step;
            if (next.X <= ShotRadius)
            {
                if (bounces >= 1)
                {
                    points.Add(new Vector2(ShotRadius, next.Y));
                    break;
                }
                points.Add(new Vector2(ShotRadius, next.Y));
                next.X = ShotRadius + (ShotRadius - next.X);
                dir.X = MathF.Abs(dir.X);
                bounces++;
            }
            else if (next.X >= BoardWidth - ShotRadius)
            {
                if (bounces >= 1)
                {
                    points.Add(new Vector2(BoardWidth - ShotRadius, next.Y));
                    break;
                }
                points.Add(new Vector2(BoardWidth - ShotRadius, next.Y));
                next.X = (BoardWidth - ShotRadius) - (next.X - (BoardWidth - ShotRadius));
                dir.X = -MathF.Abs(dir.X);
                bounces++;
            }

            if (next.Y <= HexRadius)
            {
                points.Add(new Vector2(next.X, HexRadius));
                break;
            }

            bool hitBoardHex = false;
            foreach (var cell in Cells.Values)
            {
                Vector2 cp = CellToBoardPos(cell.Coord);
                if (Vector2.DistanceSquared(next, cp) <= (HexRadius * 1.66f) * (HexRadius * 1.66f))
                {
                    hitBoardHex = true;
                    break;
                }
            }

            pos = next;
            if (hitBoardHex)
            {
                points.Add(pos);
                break;
            }
        }

        if (points.Count == 1 || points[^1] != pos)
        {
            points.Add(pos);
        }
        return points;
    }

    public bool ContainsAnyMatchOnBoard()
    {
        foreach (var cell in Cells.Values)
        {
            if (cell.Kind != SynthesisCellKind.Atom) continue;
            if (TryFindMatchContaining(cell.Coord, out _, out _))
            {
                return true;
            }
        }
        return false;
    }

    public bool TryFindMatchContaining(
        HexCoord placedCoord,
        out List<HexCoord> matchedCoords,
        out List<(HexCoord A, HexCoord B)> matchedBonds)
    {
        matchedCoords = new List<HexCoord>();
        matchedBonds = new List<(HexCoord A, HexCoord B)>();

        if (!Cells.TryGetValue(placedCoord, out var placedCell) ||
            placedCell.Kind != SynthesisCellKind.Atom ||
            string.IsNullOrEmpty(placedCell.ElementSymbol))
        {
            return false;
        }

        foreach (var variant in _symmetryVariants)
        {
            for (int anchorIdx = 0; anchorIdx < variant.Count; anchorIdx++)
            {
                if (!string.Equals(variant[anchorIdx].Element, placedCell.ElementSymbol, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var anchorOffset = variant[anchorIdx].Offset;
                var origin = new HexCoord(placedCoord.Q - anchorOffset.Q, placedCoord.R - anchorOffset.R);

                bool allValid = true;
                var candidateCoords = new HexCoord[variant.Count];
                for (int k = 0; k < variant.Count; k++)
                {
                    var target = new HexCoord(origin.Q + variant[k].Offset.Q, origin.R + variant[k].Offset.R);
                    if (!Cells.TryGetValue(target, out var cell) ||
                        cell.Kind != SynthesisCellKind.Atom ||
                        !string.Equals(cell.ElementSymbol, variant[k].Element, StringComparison.OrdinalIgnoreCase))
                    {
                        allValid = false;
                        break;
                    }
                    candidateCoords[variant[k].PatternIndex] = target;
                }

                if (allValid)
                {
                    matchedCoords.AddRange(candidateCoords);
                    foreach (int[] bond in Recipe.Bonds)
                    {
                        if (bond.Length >= 2 &&
                            bond[0] >= 0 && bond[0] < candidateCoords.Length &&
                            bond[1] >= 0 && bond[1] < candidateCoords.Length)
                        {
                            matchedBonds.Add((candidateCoords[bond[0]], candidateCoords[bond[1]]));
                        }
                    }
                    return true;
                }
            }
        }

        return false;
    }

    public int ResolvePlacedAtom(HexCoord placedCoord)
    {
        int craftedNow = 0;
        if (HasStockForOneMoreCompound() &&
            TryFindMatchContaining(placedCoord, out var matchedCoords, out var matchedBonds))
        {
            var positions = new List<Vector2>(matchedCoords.Count);
            Vector2 centroid = Vector2.Zero;
            foreach (var mc in matchedCoords)
            {
                Vector2 p = CellToBoardPos(mc);
                positions.Add(p);
                centroid += p;
                Cells.Remove(mc);
                _firedPlacementOrder.Remove(mc);
            }
            centroid /= MathF.Max(1, matchedCoords.Count);

            var bondSegments = new List<(Vector2 A, Vector2 B)>(matchedBonds.Count);
            foreach (var (a, b) in matchedBonds)
            {
                bondSegments.Add((CellToBoardPos(a), CellToBoardPos(b)));
            }

            MatchBursts.Add(new SynthesisMatchBurst
            {
                CellPositions = positions,
                BondSegments = bondSegments,
                Centroid = centroid,
                CompoundLabel = $"+1 {Recipe.Name} ({Recipe.Formula})"
            });
            Popups.Add(new SynthesisFloatingPopup
            {
                Position = centroid,
                Text = $"+1 {Recipe.Formula}",
                ColorHex = "#4ADE80"
            });

            CompoundsCrafted++;
            PendingCompoundCredits++;
            craftedNow++;

            ResolveDetachedCells();
            ReconcileExcessFiredAtoms();
        }

        RevalidateQueue();
        return craftedNow;
    }

    public int ResolveDetachedCells()
    {
        var anchored = new HashSet<HexCoord>();
        var queue = new Queue<HexCoord>();

        foreach (var cell in Cells.Values)
        {
            if (cell.Row == 0)
            {
                anchored.Add(cell.Coord);
                queue.Enqueue(cell.Coord);
            }
        }

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var nb in cur.Neighbors())
            {
                if (Cells.ContainsKey(nb) && anchored.Add(nb))
                {
                    queue.Enqueue(nb);
                }
            }
        }

        var detachedCoords = Cells.Keys.Where(c => !anchored.Contains(c)).ToList();
        foreach (var dc in detachedCoords)
        {
            var cell = Cells[dc];
            Cells.Remove(dc);
            _firedPlacementOrder.Remove(dc);

            bool reclaimed = cell.Kind == SynthesisCellKind.Atom && !cell.IsStarter;
            Vector2 pos = CellToBoardPos(dc);
            FallingHexes.Add(new SynthesisFallingHex
            {
                Position = pos,
                Velocity = new Vector2(_rng.NextRange(-45f, 45f), _rng.NextRange(40f, 110f)),
                Kind = cell.Kind,
                ElementSymbol = cell.ElementSymbol,
                WasFiredReclaimed = reclaimed
            });
        }

        return detachedCoords.Count;
    }

    private void ReconcileExcessFiredAtoms()
    {
        foreach (var elem in RecipeCosts.Keys)
        {
            int maxAllowed = GetRemainingStock(elem);
            int onBoard = GetFiredOnBoardCount(elem);
            if (onBoard <= maxAllowed) continue;

            int excess = onBoard - maxAllowed;
            var firedCells = Cells.Values
                .Where(c => c.Kind == SynthesisCellKind.Atom &&
                            !c.IsStarter &&
                            string.Equals(c.ElementSymbol, elem, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => _firedPlacementOrder.GetValueOrDefault(c.Coord, long.MaxValue))
                .ToList();

            foreach (var fc in firedCells)
            {
                if (excess <= 0) break;
                fc.IsStarter = true;
                _firedPlacementOrder.Remove(fc.Coord);
                excess--;
            }
        }
    }

    private void UpdateObstacles(float dt)
    {
        foreach (var obs in Obstacles)
        {
            obs.Phase += obs.SpeedRad * dt;
            obs.CurrentX = obs.CenterX + MathF.Sin(obs.Phase) * obs.RangeX;
            obs.VelocityX = MathF.Cos(obs.Phase) * obs.RangeX * obs.SpeedRad;
            if (obs.HitFlashTimer > 0f)
            {
                obs.HitFlashTimer = MathF.Max(0f, obs.HitFlashTimer - dt);
            }
        }
    }

    private void UpdateEffects(float dt)
    {
        for (int i = FallingHexes.Count - 1; i >= 0; i--)
        {
            var fh = FallingHexes[i];
            fh.AgeSeconds += dt;
            fh.Velocity = new Vector2(fh.Velocity.X, fh.Velocity.Y + 620f * dt);
            fh.Position += fh.Velocity * dt;
            if (fh.AgeSeconds >= fh.DurationSeconds)
            {
                FallingHexes.RemoveAt(i);
            }
        }

        for (int i = MatchBursts.Count - 1; i >= 0; i--)
        {
            MatchBursts[i].AgeSeconds += dt;
            if (MatchBursts[i].AgeSeconds >= MatchBursts[i].DurationSeconds)
            {
                MatchBursts.RemoveAt(i);
            }
        }

        for (int i = Popups.Count - 1; i >= 0; i--)
        {
            var p = Popups[i];
            p.AgeSeconds += dt;
            p.Position = new Vector2(p.Position.X, p.Position.Y - 26f * dt);
            if (p.AgeSeconds >= p.DurationSeconds)
            {
                Popups.RemoveAt(i);
            }
        }
    }

    private void StepActiveShot(float dt)
    {
        var shot = ActiveShot!;
        shot.ActiveSeconds += dt;

        foreach (int key in shot.ObstacleCooldowns.Keys.ToList())
        {
            float rem = shot.ObstacleCooldowns[key] - dt;
            if (rem <= 0f) shot.ObstacleCooldowns.Remove(key);
            else shot.ObstacleCooldowns[key] = rem;
        }

        float remainingDist = shot.Velocity.Length() * dt;
        const float maxSubStep = 4.5f;
        int steps = Math.Max(1, (int)MathF.Ceiling(remainingDist / maxSubStep));
        float subDt = dt / steps;

        for (int s = 0; s < steps; s++)
        {
            shot.Position += shot.Velocity * subDt;

            // Side wall bounces
            if (shot.Position.X <= ShotRadius)
            {
                shot.Position = new Vector2(ShotRadius, shot.Position.Y);
                shot.Velocity = new Vector2(MathF.Abs(shot.Velocity.X), shot.Velocity.Y);
            }
            else if (shot.Position.X >= BoardWidth - ShotRadius)
            {
                shot.Position = new Vector2(BoardWidth - ShotRadius, shot.Position.Y);
                shot.Velocity = new Vector2(-MathF.Abs(shot.Velocity.X), shot.Velocity.Y);
            }

            // Moving obstacle deflection
            foreach (var obs in Obstacles)
            {
                if (shot.ObstacleCooldowns.ContainsKey(obs.Id)) continue;

                Vector2 obsPos = new(obs.CurrentX, obs.Y);
                Vector2 delta = shot.Position - obsPos;
                float minDist = ShotRadius + obs.Radius;
                float distSq = delta.LengthSquared();
                if (distSq <= minDist * minDist)
                {
                    float dist = MathF.Sqrt(MathF.Max(0.001f, distSq));
                    Vector2 normal = delta / dist;
                    Vector2 reflected = Vector2.Reflect(shot.Velocity, normal);
                    reflected.X += obs.VelocityX * 0.45f;
                    if (reflected.LengthSquared() < 1f)
                    {
                        reflected = normal * ShotSpeed;
                    }
                    Vector2 dir = Vector2.Normalize(reflected);
                    if (MathF.Abs(dir.Y) < 0.28f)
                    {
                        dir.Y = dir.Y >= 0f ? 0.28f : -0.28f;
                        dir = Vector2.Normalize(dir);
                    }
                    shot.Velocity = dir * ShotSpeed;
                    shot.Position = obsPos + normal * (minDist + 1.5f);
                    shot.ObstacleCooldowns[obs.Id] = 0.12f;
                    obs.HitFlashTimer = 0.22f;
                    break;
                }
            }

            // Shot deflected downward below the board returns safely to cannon reserve
            if (shot.Position.Y > BoardHeight + 24f || shot.ActiveSeconds > 6.5f)
            {
                ActiveShot = null;
                RevalidateQueue();
                return;
            }

            // Check ceiling or occupied cell collision
            bool hitCeiling = shot.Position.Y <= HexRadius;
            HexCoord? hitCell = null;
            float hitRadiusSq = (HexRadius * 1.66f) * (HexRadius * 1.66f);
            foreach (var cell in Cells.Values)
            {
                Vector2 cp = CellToBoardPos(cell.Coord);
                if (Vector2.DistanceSquared(shot.Position, cp) <= hitRadiusSq)
                {
                    hitCell = cell.Coord;
                    break;
                }
            }

            if (hitCeiling || hitCell.HasValue)
            {
                SnapActiveShotToGrid(shot, hitCell);
                return;
            }
        }
    }

    private void SnapActiveShotToGrid(SynthesisShot shot, HexCoord? hitCell)
    {
        HexCoord? snapCoord = FindBestSnapCell(shot.Position, hitCell);
        string elem = shot.ElementSymbol;
        ActiveShot = null;

        if (!snapCoord.HasValue)
        {
            RevalidateQueue();
            return;
        }

        PlaceBoardCell(snapCoord.Value, SynthesisCellKind.Atom, elem, isStarter: false);
        int crafted = ResolvePlacedAtom(snapCoord.Value);

        if (crafted == 0 && Cells.TryGetValue(snapCoord.Value, out var placed) && placed.Row >= DangerRow)
        {
            EndSession(SynthesisEndReason.BoardFull);
            return;
        }

        if (!HasStockForOneMoreCompound())
        {
            EndSession(SynthesisEndReason.OutOfIngredients);
            return;
        }

        RevalidateQueue();
        if (ActiveShot == null && string.IsNullOrEmpty(CurrentAtom))
        {
            EndSession(SynthesisEndReason.NoValidMoves);
        }
    }

    private HexCoord? FindBestSnapCell(Vector2 shotPos, HexCoord? hitCell)
    {
        var candidates = new HashSet<HexCoord>();

        if (hitCell.HasValue)
        {
            foreach (var nb in hitCell.Value.Neighbors())
            {
                if (IsValidBoardCell(nb) && !Cells.ContainsKey(nb))
                {
                    candidates.Add(nb);
                }
            }
        }

        if (candidates.Count == 0 && shotPos.Y <= HexRadius * 1.8f)
        {
            for (int col = 0; col < EvenRowCols; col++)
            {
                var c = OffsetToAxial(col, 0);
                if (!Cells.ContainsKey(c))
                {
                    candidates.Add(c);
                }
            }
        }

        if (candidates.Count == 0)
        {
            for (int col = 0; col < EvenRowCols; col++)
            {
                var c = OffsetToAxial(col, 0);
                if (!Cells.ContainsKey(c)) candidates.Add(c);
            }
            foreach (var cell in Cells.Values)
            {
                foreach (var nb in cell.Coord.Neighbors())
                {
                    if (IsValidBoardCell(nb) && !Cells.ContainsKey(nb))
                    {
                        candidates.Add(nb);
                    }
                }
            }
        }

        HexCoord? best = null;
        float bestDistSq = float.MaxValue;
        foreach (var cand in candidates)
        {
            float dSq = Vector2.DistanceSquared(shotPos, CellToBoardPos(cand));
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = cand;
            }
        }

        return best;
    }

    private void RevalidateQueue()
    {
        int totalNeeded(string e) =>
            (string.Equals(CurrentAtom, e, StringComparison.OrdinalIgnoreCase) ? 1 : 0) +
            (string.Equals(NextAtom, e, StringComparison.OrdinalIgnoreCase) ? 1 : 0);

        if (!string.IsNullOrEmpty(CurrentAtom) && totalNeeded(CurrentAtom) > GetCannonReserve(CurrentAtom))
        {
            CurrentAtom = NextAtom;
            NextAtom = null;
        }

        if (!string.IsNullOrEmpty(CurrentAtom) && GetCannonReserve(CurrentAtom) < 1)
        {
            CurrentAtom = null;
        }

        if (!string.IsNullOrEmpty(NextAtom) && totalNeeded(NextAtom) > GetCannonReserve(NextAtom))
        {
            NextAtom = null;
        }

        if (string.IsNullOrEmpty(CurrentAtom))
        {
            CurrentAtom = !string.IsNullOrEmpty(NextAtom) && GetCannonReserve(NextAtom) >= 1
                ? NextAtom
                : DrawNextAmmoElement(queuedExisting: null);
            NextAtom = null;
        }

        if (string.IsNullOrEmpty(NextAtom))
        {
            NextAtom = DrawNextAmmoElement(queuedExisting: CurrentAtom);
        }
    }

    private string? DrawNextAmmoElement(string? queuedExisting)
    {
        var eligible = new List<(string Element, int Available, int Weight)>();
        foreach (var (elem, cost) in RecipeCosts)
        {
            int reserve = GetCannonReserve(elem);
            int alreadyQueued = string.Equals(queuedExisting, elem, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            int available = reserve - alreadyQueued;
            if (available > 0)
            {
                eligible.Add((elem, available, Math.Max(1, cost)));
            }
        }

        if (eligible.Count == 0)
        {
            return null;
        }

        if (eligible.Count == 1)
        {
            string only = eligible[0].Element;
            RecordDrawStreak(only);
            return only;
        }

        // Cap streak at max(2, recipeCost) whenever alternative recipe elements remain available
        var filtered = eligible;
        if (!string.IsNullOrEmpty(_lastDrawnElement))
        {
            int cap = Math.Max(2, RecipeCosts.GetValueOrDefault(_lastDrawnElement, 1));
            if (_drawStreak >= cap && eligible.Any(e => !string.Equals(e.Element, _lastDrawnElement, StringComparison.OrdinalIgnoreCase)))
            {
                filtered = eligible
                    .Where(e => !string.Equals(e.Element, _lastDrawnElement, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
        }

        int totalWeight = filtered.Sum(e => e.Weight);
        int roll = _rng.NextInt(0, totalWeight);
        int acc = 0;
        string picked = filtered[0].Element;
        foreach (var item in filtered)
        {
            acc += item.Weight;
            if (roll < acc)
            {
                picked = item.Element;
                break;
            }
        }

        RecordDrawStreak(picked);
        return picked;
    }

    private void RecordDrawStreak(string element)
    {
        if (string.Equals(_lastDrawnElement, element, StringComparison.OrdinalIgnoreCase))
        {
            _drawStreak++;
        }
        else
        {
            _lastDrawnElement = element;
            _drawStreak = 1;
        }
    }

    private static List<List<(HexCoord Offset, string Element, int PatternIndex)>> BuildSymmetryVariants(SynthesisRecipeDef recipe)
    {
        var variants = new List<List<(HexCoord Offset, string Element, int PatternIndex)>>();
        var seenSignatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int mirror = 0; mirror < 2; mirror++)
        {
            for (int rot = 0; rot < 6; rot++)
            {
                var transformed = new List<(HexCoord Offset, string Element, int PatternIndex)>(recipe.Pattern.Count);
                for (int i = 0; i < recipe.Pattern.Count; i++)
                {
                    var atom = recipe.Pattern[i];
                    var h = new HexCoord(atom.Q, atom.R);
                    if (mirror == 1)
                    {
                        h = HexCoord.MirrorHorizontal(h);
                    }
                    h = h.RotateCW(rot);
                    transformed.Add((h, atom.Element, i));
                }

                // Canonical signature normalized by minimum (Q, R) so duplicate symmetries are skipped
                int minQ = transformed.Min(t => t.Offset.Q);
                int minR = transformed.Where(t => t.Offset.Q == minQ).Min(t => t.Offset.R);
                string sig = string.Join(";", transformed
                    .OrderBy(t => t.Offset.Q)
                    .ThenBy(t => t.Offset.R)
                    .Select(t => $"{t.Offset.Q - minQ},{t.Offset.R - minR}:{t.Element}"));

                if (seenSignatures.Add(sig))
                {
                    variants.Add(transformed);
                }
            }
        }

        return variants;
    }
}
