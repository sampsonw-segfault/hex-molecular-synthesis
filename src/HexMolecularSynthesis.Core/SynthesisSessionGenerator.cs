namespace HexMolecularSynthesis.Core;

/// <summary>
/// Deterministically generates a molecular synthesis puzzle board with 1-3 starter rows,
/// inert blank hex blockers, seeded starter atoms guaranteed not to auto-match before firing,
/// oscillating obstacle bumpers, and a streak-capped cannon queue.
/// </summary>
public static class SynthesisSessionGenerator
{
    public static SynthesisSession GenerateSession(
        SynthesisRecipeDef recipe,
        ElementInventory inventory,
        int runSeed)
    {
        var costs = recipe.GetElementCosts();
        var initialStock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string elem in costs.Keys)
        {
            initialStock[elem] = inventory.GetRawElementCount(elem);
        }

        var session = new SynthesisSession(recipe, initialStock, runSeed);
        var rng = new SeededRng(unchecked(runSeed ^ 0x29A7C315));

        int starterRows = Math.Clamp(recipe.StarterRows, 1, 3);
        var slots = new List<(int Col, int Row)>();
        for (int row = 0; row < starterRows; row++)
        {
            int cols = (row & 1) == 0 ? SynthesisSession.EvenRowCols : SynthesisSession.OddRowCols;
            for (int col = 0; col < cols; col++)
            {
                slots.Add((col, row));
            }
        }

        // Leave central pocket openings so players can angle shots into upper rows
        var candidateSlots = slots
            .Where(s => s.Row == 0 || (s.Col != 5 && rng.NextFloat() < 0.72f))
            .ToList();

        // Shuffle slots deterministically
        for (int i = candidateSlots.Count - 1; i > 0; i--)
        {
            int j = rng.NextInt(0, i + 1);
            (candidateSlots[i], candidateSlots[j]) = (candidateSlots[j], candidateSlots[i]);
        }

        // Ensure row=0 neighbor connectivity by filling most of row 0 first
        var row0Slots = candidateSlots.Where(s => s.Row == 0).ToList();
        var lowerSlots = candidateSlots.Where(s => s.Row > 0).ToList();
        var orderedSlots = new List<(int Col, int Row)>(candidateSlots.Count);
        orderedSlots.AddRange(row0Slots);
        orderedSlots.AddRange(lowerSlots);

        int inertRemaining = Math.Max(0, recipe.InertBlockCount);
        var elementPool = recipe.Pattern.Select(p => p.Element).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var (col, row) in orderedSlots)
        {
            var coord = SynthesisSession.OffsetToAxial(col, row);
            if (row > 0 && !coord.Neighbors().Any(n => session.Cells.ContainsKey(n)))
            {
                continue;
            }

            if (row == 0 && rng.NextFloat() < 0.14f && session.Cells.Count >= 4)
            {
                // Occasional empty gap in row 0 for bank shots
                continue;
            }

            if (inertRemaining > 0 && (row > 0 || rng.NextFloat() < 0.22f))
            {
                session.PlaceBoardCell(coord, SynthesisCellKind.Inert, null, isStarter: true);
                inertRemaining--;
                continue;
            }

            // Pick a starter atom that does NOT create any automatic match on the board
            int startIdx = rng.NextInt(0, elementPool.Count);
            bool placed = false;
            for (int attempt = 0; attempt < elementPool.Count; attempt++)
            {
                string elem = elementPool[(startIdx + attempt) % elementPool.Count];
                session.PlaceBoardCell(coord, SynthesisCellKind.Atom, elem, isStarter: true);
                if (!session.ContainsAnyMatchOnBoard())
                {
                    placed = true;
                    break;
                }
                session.Cells.Remove(coord);
            }

            if (!placed && inertRemaining > 0)
            {
                session.PlaceBoardCell(coord, SynthesisCellKind.Inert, null, isStarter: true);
                inertRemaining--;
            }
        }

        // Guarantee at least 2 starter atoms on board for immediate targets
        if (session.Cells.Values.Count(c => c.Kind == SynthesisCellKind.Atom) < 2)
        {
            for (int col = 1; col < SynthesisSession.EvenRowCols - 1; col += 3)
            {
                var c = SynthesisSession.OffsetToAxial(col, 0);
                if (!session.Cells.ContainsKey(c))
                {
                    session.PlaceBoardCell(c, SynthesisCellKind.Atom, elementPool[0], isStarter: true);
                    if (session.ContainsAnyMatchOnBoard())
                    {
                        session.Cells.Remove(c);
                    }
                }
            }
        }

        // Spawn oscillating bumper obstacles between board ceiling and cannon
        int obsCount = Math.Clamp(recipe.MovingObstacleCount, 0, 4);
        for (int i = 0; i < obsCount; i++)
        {
            float y = 245f + i * 68f;
            float rangeX = Math.Clamp(105f + i * 24f, 80f, SynthesisSession.BoardWidth * 0.36f);
            float speed = (1.35f + recipe.Difficulty * 0.32f + i * 0.25f) * (i % 2 == 0 ? 1f : -1f);
            float phase = rng.NextRange(0f, MathF.Tau);
            float centerX = SynthesisSession.BoardWidth * 0.5f;

            session.Obstacles.Add(new SynthesisMovingObstacle
            {
                Id = i + 1,
                CenterX = centerX,
                Y = y,
                RangeX = rangeX,
                Radius = 15f,
                SpeedRad = speed,
                Phase = phase,
                CurrentX = centerX + MathF.Sin(phase) * rangeX,
                VelocityX = MathF.Cos(phase) * rangeX * speed
            });
        }

        session.InitializeCannonQueue();
        return session;
    }
}
