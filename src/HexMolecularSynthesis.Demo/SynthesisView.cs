using System.Numerics;
using HexMolecularSynthesis.Core;
using Raylib_cs;

namespace HexMolecularSynthesis.Demo;

/// <summary>
/// Interactive Raylib renderer and input controller for the hex-lattice molecular synthesis puzzle.
/// </summary>
internal sealed class SynthesisView
{
    public void UpdateAndDraw(
        SynthesisController controller,
        float realDt,
        float viewportWidth,
        float viewportHeight,
        Vector2 mousePos,
        bool leftClicked)
    {
        const float topBarHeight = 52f;
        const float bottomBarHeight = 32f;

        DrawTopRecipeBar(controller, viewportWidth, topBarHeight, mousePos, leftClicked);
        DrawBottomStatusBar(controller, viewportWidth, viewportHeight, bottomBarHeight);

        var session = controller.ActiveSession;
        if (session == null)
        {
            RenderHelpers.DrawTextShadowed("Select a recipe above (1-6) to start synthesis.", 32, (int)topBarHeight + 32, 16, Color.LightGray);
            return;
        }

        float playY = topBarHeight;
        float playH = MathF.Max(320f, viewportHeight - topBarHeight - bottomBarHeight);

        const float pad = 18f;
        float boardScale = MathF.Min(
            (viewportWidth - 360f) / SynthesisSession.BoardWidth,
            (playH - pad * 2f) / SynthesisSession.BoardHeight);
        boardScale = Math.Clamp(boardScale, 0.72f, 1.38f);

        float drawBoardW = SynthesisSession.BoardWidth * boardScale;
        float drawBoardH = SynthesisSession.BoardHeight * boardScale;
        float boardX = MathF.Max(272f, (viewportWidth - drawBoardW) * 0.52f);
        float boardY = playY + (playH - drawBoardH) * 0.5f;
        var boardRect = new Rectangle(boardX, boardY, drawBoardW, drawBoardH);

        if (session.Phase == SynthesisPhase.Summary)
        {
            session.Update(realDt, default);
            DrawLeftHudCard(controller, session, new Rectangle(18f, playY + 18f, 236f, MathF.Min(490f, playH - 36f)), mousePos, leftClicked);
            DrawBoard(controller, session, boardRect, boardScale);
            DrawSummaryOverlay(controller, session, viewportWidth, playY, playH, mousePos, leftClicked);
            return;
        }

        float? aimAngle = null;
        float aimDelta = 0f;
        if (Raylib.IsKeyDown(KeyboardKey.Left) || Raylib.IsKeyDown(KeyboardKey.A))
        {
            aimDelta -= 1.85f * realDt;
        }
        if (Raylib.IsKeyDown(KeyboardKey.Right) || Raylib.IsKeyDown(KeyboardKey.D))
        {
            aimDelta += 1.85f * realDt;
        }

        bool mouseOverBoard = Raylib.CheckCollisionPointRec(mousePos, boardRect);
        Vector2 screenCannon = ToScreen(SynthesisSession.CannonPos, boardRect, boardScale);
        if (mouseOverBoard && MathF.Abs(aimDelta) < 0.0001f)
        {
            Vector2 delta = mousePos - screenCannon;
            if (delta.LengthSquared() > 16f)
            {
                aimAngle = MathF.Atan2(delta.Y, delta.X);
            }
        }

        bool fire = (leftClicked && mouseOverBoard) || Raylib.IsKeyPressed(KeyboardKey.Space);
        session.Update(realDt, new SynthesisInputState(aimAngle, fire, aimDelta));

        if (session.PendingCompoundCredits > 0)
        {
            controller.FlushProgress();
        }

        DrawLeftHudCard(controller, session, new Rectangle(18f, playY + 18f, 236f, MathF.Min(490f, playH - 36f)), mousePos, leftClicked);
        DrawBoard(controller, session, boardRect, boardScale);
    }

    private static void DrawTopRecipeBar(
        SynthesisController controller,
        float viewportWidth,
        float barHeight,
        Vector2 mousePos,
        bool leftClicked)
    {
        Raylib.DrawRectangle(0, 0, (int)viewportWidth, (int)barHeight, new Color((byte)12, (byte)17, (byte)28, (byte)245));
        Raylib.DrawLineEx(new Vector2(0, barHeight), new Vector2(viewportWidth, barHeight), 1.5f, new Color((byte)48, (byte)70, (byte)100, (byte)220));

        float x = 18f;
        RenderHelpers.DrawTextShadowed("HEX SYNTHESIS", (int)x, 16, 16, new Color((byte)110, (byte)215, (byte)255, (byte)255));
        x += 155f;

        float btnW = 128f;
        for (int i = 0; i < controller.Catalog.OrderedRecipes.Count; i++)
        {
            var recipe = controller.Catalog.OrderedRecipes[i];
            bool isActive = controller.ActiveSession != null &&
                string.Equals(controller.ActiveSession.Recipe.Id, recipe.Id, StringComparison.OrdinalIgnoreCase);

            var rect = new Rectangle(x, 11f, btnW, 30f);
            bool hotkey = Raylib.IsKeyPressed((KeyboardKey)((int)KeyboardKey.One + i));
            if (RenderHelpers.DrawButton(rect, $"{i + 1}: {recipe.Formula}", true, isActive, mousePos, leftClicked, fontSize: 12) || hotkey)
            {
                controller.CompleteSession();
                controller.StartSession(recipe.Id);
            }
            x += btnW + 8f;
        }

        var resetRect = new Rectangle(viewportWidth - 130f, 11f, 112f, 30f);
        if (RenderHelpers.DrawButton(resetRect, "New Seed (R)", true, false, mousePos, leftClicked, fontSize: 12) ||
            Raylib.IsKeyPressed(KeyboardKey.R))
        {
            string recipeId = controller.ActiveSession?.Recipe.Id ?? controller.Catalog.OrderedRecipes[0].Id;
            controller.CompleteSession();
            controller.StartSession(recipeId);
        }
    }

    private static void DrawBottomStatusBar(
        SynthesisController controller,
        float viewportWidth,
        float viewportHeight,
        float barHeight)
    {
        float y = viewportHeight - barHeight;
        Raylib.DrawRectangle(0, (int)y, (int)viewportWidth, (int)barHeight, new Color((byte)10, (byte)14, (byte)24, (byte)245));
        Raylib.DrawLineEx(new Vector2(0, y), new Vector2(viewportWidth, y), 1f, new Color((byte)42, (byte)60, (byte)86, (byte)200));

        RenderHelpers.DrawTextShadowed(
            "Aim: Mouse or A/D / Arrows   |   Fire: Left Click or Space   |   Switch Recipe: 1-6   |   New Seed: R   |   End & Reclaim: X",
            18,
            (int)y + 9,
            12,
            new Color((byte)155, (byte)185, (byte)215, (byte)220));
    }

    private static void DrawLeftHudCard(
        SynthesisController controller,
        SynthesisSession session,
        Rectangle card,
        Vector2 mousePos,
        bool leftClicked)
    {
        Raylib.DrawRectangleRec(card, new Color((byte)14, (byte)19, (byte)30, (byte)240));
        Raylib.DrawRectangleLinesEx(card, 1.5f, new Color((byte)56, (byte)78, (byte)108, (byte)220));

        float x = card.X + 14f;
        float y = card.Y + 14f;
        float w = card.Width - 28f;

        RenderHelpers.DrawTextShadowed(session.Recipe.Name, (int)x, (int)y, 17, Color.White);
        y += 22f;
        RenderHelpers.DrawTextShadowed($"Target: {session.Recipe.Formula}", (int)x, (int)y, 12, new Color((byte)130, (byte)225, (byte)255, (byte)245));
        y += 22f;

        var diagramRect = new Rectangle(x, y, w, 118f);
        Raylib.DrawRectangleRec(diagramRect, new Color((byte)10, (byte)15, (byte)24, (byte)230));
        Raylib.DrawRectangleLinesEx(diagramRect, 1.0f, new Color((byte)46, (byte)66, (byte)94, (byte)200));
        RenderHelpers.DrawMolecularBondDiagram(
            controller.Catalog,
            session.Recipe,
            new Vector2(diagramRect.X + diagramRect.Width * 0.5f, diagramRect.Y + diagramRect.Height * 0.5f),
            hexSize: 18f);
        y += diagramRect.Height + 14f;

        RenderHelpers.DrawTextShadowed(
            $"Crafted: {session.CompoundsCrafted}",
            (int)x,
            (int)y,
            15,
            new Color((byte)74, (byte)222, (byte)128, (byte)255));
        y += 24f;

        Raylib.DrawLineEx(new Vector2(x, y), new Vector2(x + w, y), 1f, new Color((byte)48, (byte)64, (byte)92, (byte)200));
        y += 12f;

        RenderHelpers.DrawTextShadowed("RESERVE AMMO", (int)x, (int)y, 11, new Color((byte)145, (byte)185, (byte)220, (byte)230));
        y += 18f;

        foreach (var (elem, _) in session.RecipeCosts)
        {
            int reserve = session.GetCannonReserve(elem);
            int totalRem = session.GetRemainingStock(elem);
            Color eCol = RenderHelpers.GetElementColor(controller.Catalog, elem);
            RenderHelpers.DrawTextShadowed(
                $"{elem,-3}: {reserve} ready ({totalRem} total)",
                (int)x,
                (int)y,
                12,
                reserve > 0 ? eCol : Color.Gray);
            y += 18f;
        }

        y += 10f;
        RenderHelpers.DrawTextShadowed("Uncombined fired atoms", (int)x, (int)y, 11, Color.Gray);
        y += 14f;
        RenderHelpers.DrawTextShadowed("return to inventory on exit.", (int)x, (int)y, 11, Color.Gray);

        float btnY = card.Y + card.Height - 42f;
        if (session.Phase == SynthesisPhase.Active)
        {
            if (RenderHelpers.DrawButton(new Rectangle(x, btnY, w, 28f), "End & Reclaim (X)", true, false, mousePos, leftClicked) ||
                Raylib.IsKeyPressed(KeyboardKey.X))
            {
                controller.RequestExit();
            }
        }
    }

    private static void DrawBoard(
        SynthesisController controller,
        SynthesisSession session,
        Rectangle boardRect,
        float scale)
    {
        Raylib.DrawRectangleRec(boardRect, new Color((byte)12, (byte)18, (byte)30, (byte)242));
        Raylib.DrawRectangleLinesEx(boardRect, 2.0f, new Color((byte)68, (byte)102, (byte)142, (byte)235));

        Raylib.BeginScissorMode((int)boardRect.X, (int)boardRect.Y, (int)boardRect.Width, (int)boardRect.Height);

        float hexR = SynthesisSession.HexRadius * scale;

        // 1. Subtle background hex lattice slots
        for (int row = 0; row < SynthesisSession.DangerRow; row++)
        {
            int cols = (row & 1) == 0 ? SynthesisSession.EvenRowCols : SynthesisSession.OddRowCols;
            for (int col = 0; col < cols; col++)
            {
                Vector2 sc = ToScreen(SynthesisSession.CellToBoardPos(col, row), boardRect, scale);
                RenderHelpers.DrawPointyHexOutline(sc, hexR - 1f, 1.0f, new Color((byte)30, (byte)42, (byte)64, (byte)95));
            }
        }

        // 2. Danger line above cannon
        float dangerY = ToScreen(new Vector2(0f, SynthesisSession.HexRadius + (SynthesisSession.DangerRow - 0.5f) * SynthesisSession.HexDy), boardRect, scale).Y;
        RenderHelpers.DrawDashedLine(
            new Vector2(boardRect.X + 6f, dangerY),
            new Vector2(boardRect.X + boardRect.Width - 6f, dangerY),
            8f,
            6f,
            1.5f,
            new Color((byte)235, (byte)90, (byte)90, (byte)170));

        // 3. Moving obstacles (oscillating bumper tracks)
        foreach (var obs in session.Obstacles)
        {
            Vector2 leftEnd = ToScreen(new Vector2(obs.CenterX - obs.RangeX, obs.Y), boardRect, scale);
            Vector2 rightEnd = ToScreen(new Vector2(obs.CenterX + obs.RangeX, obs.Y), boardRect, scale);
            Raylib.DrawLineEx(leftEnd, rightEnd, 2.0f, new Color((byte)56, (byte)78, (byte)108, (byte)135));

            Vector2 obsPos = ToScreen(new Vector2(obs.CurrentX, obs.Y), boardRect, scale);
            float r = obs.Radius * scale;
            bool flashing = obs.HitFlashTimer > 0f;
            Color fill = flashing
                ? new Color((byte)145, (byte)245, (byte)255, (byte)245)
                : new Color((byte)44, (byte)62, (byte)90, (byte)235);
            Color rim = flashing
                ? Color.White
                : new Color((byte)130, (byte)195, (byte)245, (byte)235);
            Raylib.DrawCircleV(obsPos, r, fill);
            Raylib.DrawCircleLinesV(obsPos, r, rim);
            Raylib.DrawCircleV(obsPos, r * 0.38f, rim);
        }

        // 4. Stuck board cells
        foreach (var cell in session.Cells.Values)
        {
            Vector2 sc = ToScreen(SynthesisSession.CellToBoardPos(cell.Coord), boardRect, scale);
            if (cell.Kind == SynthesisCellKind.Inert)
            {
                RenderHelpers.DrawPointyHexFill(sc, hexR - 1.5f, new Color((byte)46, (byte)54, (byte)68, (byte)240));
                RenderHelpers.DrawPointyHexOutline(sc, hexR - 1.5f, 1.5f, new Color((byte)92, (byte)106, (byte)128, (byte)215));
                Raylib.DrawLineEx(sc + new Vector2(-6f * scale, -6f * scale), sc + new Vector2(6f * scale, 6f * scale), 1.4f, new Color((byte)110, (byte)126, (byte)150, (byte)160));
                Raylib.DrawLineEx(sc + new Vector2(6f * scale, -6f * scale), sc + new Vector2(-6f * scale, 6f * scale), 1.4f, new Color((byte)110, (byte)126, (byte)150, (byte)160));
            }
            else if (!string.IsNullOrEmpty(cell.ElementSymbol))
            {
                Color col = RenderHelpers.GetElementColor(controller.Catalog, cell.ElementSymbol);
                byte alpha = (byte)(cell.IsStarter ? 185 : 230);
                RenderHelpers.DrawPointyHexFill(sc, hexR - 1.5f, new Color(col.R, col.G, col.B, alpha));
                Color rim = cell.IsStarter
                    ? RenderHelpers.ScaleBrightness(col, 0.95f, 200)
                    : RenderHelpers.ScaleBrightness(col, 1.38f, 255);
                RenderHelpers.DrawPointyHexOutline(sc, hexR - 1.5f, cell.IsStarter ? 1.3f : 2.1f, rim);

                int fontSz = Math.Max(10, (int)(13 * scale));
                int tw = RenderHelpers.MeasureText(cell.ElementSymbol, fontSz);
                RenderHelpers.DrawTextShadowed(cell.ElementSymbol, (int)(sc.X - tw * 0.5f), (int)(sc.Y - fontSz * 0.5f), fontSz, Color.White);
            }
        }

        // 5. Falling detached hexes
        foreach (var fh in session.FallingHexes)
        {
            float fade = 1f - Math.Clamp(fh.AgeSeconds / fh.DurationSeconds, 0f, 1f);
            byte a = (byte)(230 * fade);
            Vector2 sc = ToScreen(fh.Position, boardRect, scale);
            Color col = fh.Kind == SynthesisCellKind.Inert || string.IsNullOrEmpty(fh.ElementSymbol)
                ? new Color((byte)70, (byte)82, (byte)102, a)
                : RenderHelpers.GetElementColor(controller.Catalog, fh.ElementSymbol);
            col = new Color(col.R, col.G, col.B, a);
            RenderHelpers.DrawPointyHexFill(sc, (hexR - 2f) * (0.75f + 0.25f * fade), col);
        }

        // 6. Match bursts
        foreach (var burst in session.MatchBursts)
        {
            float t = Math.Clamp(burst.AgeSeconds / burst.DurationSeconds, 0f, 1f);
            byte a = (byte)(255 * (1f - t));
            foreach (var (segA, segB) in burst.BondSegments)
            {
                Raylib.DrawLineEx(
                    ToScreen(segA, boardRect, scale),
                    ToScreen(segB, boardRect, scale),
                    5.0f * (1f - t * 0.5f),
                    new Color((byte)120, (byte)255, (byte)185, a));
            }
            foreach (var cp in burst.CellPositions)
            {
                Vector2 sc = ToScreen(cp, boardRect, scale);
                RenderHelpers.DrawPointyHexOutline(sc, hexR * (1f + t * 0.45f), 2.5f, new Color((byte)130, (byte)255, (byte)195, a));
            }
        }

        // 7. Dotted aim ray
        if (session.Phase == SynthesisPhase.Active && session.ActiveShot == null && !string.IsNullOrEmpty(session.CurrentAtom))
        {
            var pts = session.ComputeAimPreviewPoints();
            for (int i = 0; i < pts.Count - 1; i++)
            {
                RenderHelpers.DrawDashedLine(
                    ToScreen(pts[i], boardRect, scale),
                    ToScreen(pts[i + 1], boardRect, scale),
                    7f,
                    7f,
                    1.6f,
                    new Color((byte)130, (byte)220, (byte)255, (byte)155));
            }
        }

        // 8. Active shot projectile
        if (session.ActiveShot is { } shot)
        {
            Vector2 sc = ToScreen(shot.Position, boardRect, scale);
            Color col = RenderHelpers.GetElementColor(controller.Catalog, shot.ElementSymbol);
            RenderHelpers.DrawPointyHexFill(sc, hexR - 2f, col);
            RenderHelpers.DrawPointyHexOutline(sc, hexR - 2f, 2.0f, Color.White);
            int fontSz = Math.Max(10, (int)(13 * scale));
            int tw = RenderHelpers.MeasureText(shot.ElementSymbol, fontSz);
            RenderHelpers.DrawTextShadowed(shot.ElementSymbol, (int)(sc.X - tw * 0.5f), (int)(sc.Y - fontSz * 0.5f), fontSz, Color.White);
        }

        // 9. Cannon turret (Current + Next 1 atom)
        Vector2 cannonSc = ToScreen(SynthesisSession.CannonPos, boardRect, scale);
        Vector2 barrelTip = cannonSc + new Vector2(MathF.Cos(session.AimAngleRad), MathF.Sin(session.AimAngleRad)) * (32f * scale);
        Raylib.DrawLineEx(cannonSc, barrelTip, 7f * scale, new Color((byte)82, (byte)128, (byte)176, (byte)235));
        Raylib.DrawCircleV(cannonSc, 20f * scale, new Color((byte)22, (byte)32, (byte)50, (byte)245));
        Raylib.DrawCircleLinesV(cannonSc, 20f * scale, new Color((byte)96, (byte)195, (byte)245, (byte)235));

        if (!string.IsNullOrEmpty(session.CurrentAtom))
        {
            Color cCol = RenderHelpers.GetElementColor(controller.Catalog, session.CurrentAtom);
            RenderHelpers.DrawPointyHexFill(cannonSc, 15f * scale, cCol);
            RenderHelpers.DrawPointyHexOutline(cannonSc, 15f * scale, 1.8f, Color.White);
            int fontSz = Math.Max(10, (int)(12 * scale));
            int tw = RenderHelpers.MeasureText(session.CurrentAtom, fontSz);
            RenderHelpers.DrawTextShadowed(session.CurrentAtom, (int)(cannonSc.X - tw * 0.5f), (int)(cannonSc.Y - fontSz * 0.5f), fontSz, Color.White);
        }

        if (!string.IsNullOrEmpty(session.NextAtom))
        {
            Vector2 nextSc = cannonSc + new Vector2(56f * scale, 4f * scale);
            RenderHelpers.DrawTextShadowed("NEXT", (int)(nextSc.X - 15f), (int)(nextSc.Y - 24f * scale), 10, new Color((byte)155, (byte)190, (byte)225, (byte)220));
            Color nCol = RenderHelpers.GetElementColor(controller.Catalog, session.NextAtom);
            RenderHelpers.DrawPointyHexFill(nextSc, 12f * scale, new Color(nCol.R, nCol.G, nCol.B, (byte)220));
            RenderHelpers.DrawPointyHexOutline(nextSc, 12f * scale, 1.3f, RenderHelpers.ScaleBrightness(nCol, 1.3f, 235));
            int fontSz = Math.Max(9, (int)(10 * scale));
            int tw = RenderHelpers.MeasureText(session.NextAtom, fontSz);
            RenderHelpers.DrawTextShadowed(session.NextAtom, (int)(nextSc.X - tw * 0.5f), (int)(nextSc.Y - fontSz * 0.5f), fontSz, Color.White);
        }

        // 10. Floating popups
        foreach (var pop in session.Popups)
        {
            float t = Math.Clamp(pop.AgeSeconds / pop.DurationSeconds, 0f, 1f);
            byte a = (byte)(255 * (1f - t));
            Vector2 sc = ToScreen(pop.Position, boardRect, scale);
            Color pCol = RenderHelpers.ParseHex(pop.ColorHex, a);
            int pw = RenderHelpers.MeasureText(pop.Text, 14);
            RenderHelpers.DrawTextShadowed(pop.Text, (int)(sc.X - pw * 0.5f), (int)(sc.Y - 8f), 14, pCol);
        }

        Raylib.EndScissorMode();
    }

    private static void DrawSummaryOverlay(
        SynthesisController controller,
        SynthesisSession session,
        float viewportWidth,
        float playY,
        float playH,
        Vector2 mousePos,
        bool leftClicked)
    {
        Raylib.DrawRectangle(0, (int)playY, (int)viewportWidth, (int)playH, new Color((byte)6, (byte)10, (byte)18, (byte)165));

        float w = 390f;
        float h = 230f;
        var box = new Rectangle((viewportWidth - w) * 0.5f, playY + (playH - h) * 0.5f, w, h);
        Raylib.DrawRectangleRec(box, new Color((byte)14, (byte)20, (byte)32, (byte)248));
        Raylib.DrawRectangleLinesEx(box, 2.0f, new Color((byte)88, (byte)215, (byte)165, (byte)245));

        float ix = box.X + 20f;
        float iy = box.Y + 18f;
        float iw = box.Width - 40f;

        RenderHelpers.DrawTextShadowed("SYNTHESIS COMPLETE", (int)ix, (int)iy, 18, Color.White);
        iy += 28f;

        string reasonTxt = session.EndReason switch
        {
            SynthesisEndReason.OutOfIngredients => "Ingredients depleted for another bond.",
            SynthesisEndReason.BoardFull => "Lattice reached safety limit.",
            SynthesisEndReason.NoValidMoves => "No remaining bond moves available.",
            _ => "Chamber exited cleanly."
        };
        RenderHelpers.DrawTextShadowed(reasonTxt, (int)ix, (int)iy, 12, new Color((byte)175, (byte)205, (byte)230, (byte)235));
        iy += 26f;

        RenderHelpers.DrawTextShadowed(
            $"Synthesized: +{session.CompoundsCrafted} {session.Recipe.Name} ({session.Recipe.Formula})",
            (int)ix,
            (int)iy,
            14,
            new Color((byte)74, (byte)222, (byte)128, (byte)255));
        iy += 24f;

        int reclaimedTotal = session.ReclaimedFiredElements.Values.Sum();
        string reclaimStr = reclaimedTotal > 0
            ? $"Reclaimed: {string.Join(", ", session.ReclaimedFiredElements.Select(kv => $"{kv.Value} {kv.Key}"))}"
            : "Reclaimed: 0 uncombined atoms";
        RenderHelpers.DrawTextShadowed(reclaimStr, (int)ix, (int)iy, 12, new Color((byte)135, (byte)215, (byte)255, (byte)240));
        iy += 34f;

        bool restart = RenderHelpers.DrawButton(new Rectangle(ix, box.Y + box.Height - 50f, iw, 28f), "Start New Run (Enter / Space)", true, true, mousePos, leftClicked) ||
            Raylib.IsKeyPressed(KeyboardKey.Enter) ||
            Raylib.IsKeyPressed(KeyboardKey.Space);
        if (restart)
        {
            string recipeId = session.Recipe.Id;
            controller.CompleteSession();
            controller.StartSession(recipeId);
        }
    }

    private static Vector2 ToScreen(Vector2 boardPos, Rectangle boardRect, float scale) =>
        new(boardRect.X + boardPos.X * scale, boardRect.Y + boardPos.Y * scale);
}
