using System.Numerics;
using HexMolecularSynthesis.Core;

namespace HexMolecularSynthesis.Tests;

public class SynthesisTests
{
    private static RecipeCatalog LoadCatalog() =>
        RecipeCatalog.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "data"));

    private static SynthesisController CreateControllerWithStock(int seed = 4201)
    {
        var catalog = LoadCatalog();
        var inv = new ElementInventory();
        foreach (string symbol in catalog.Elements.Keys)
        {
            inv.AddRawElement(symbol, 100);
        }
        return new SynthesisController(catalog, inv, seed);
    }

    [Fact]
    public void CatalogLoadsAllSixRecipesWithValidBondGraphs()
    {
        var catalog = LoadCatalog();
        var expectedIds = new[] { "H2O", "CO2", "SiO2", "NH3", "CH4", "noble_catalyst" };
        Assert.Equal(expectedIds.Length, catalog.OrderedRecipes.Count);
        foreach (string id in expectedIds)
        {
            Assert.True(catalog.Recipes.TryGetValue(id, out var recipe));
            Assert.NotEmpty(recipe.Pattern);
            Assert.All(recipe.Bonds, b =>
            {
                Assert.Equal(2, b.Length);
                Assert.InRange(b[0], 0, recipe.Pattern.Count - 1);
                Assert.InRange(b[1], 0, recipe.Pattern.Count - 1);
            });
        }
    }

    [Fact]
    public void StarterBoardGenerationNeverAutoMatchesAcrossSeedsAndRecipes()
    {
        var catalog = LoadCatalog();
        var inv = new ElementInventory();
        foreach (string symbol in catalog.Elements.Keys)
        {
            inv.AddRawElement(symbol, 40);
        }

        foreach (var recipe in catalog.OrderedRecipes)
        {
            for (int seed = 100; seed < 120; seed++)
            {
                var session = SynthesisSessionGenerator.GenerateSession(recipe, inv, seed);
                Assert.False(session.ContainsAnyMatchOnBoard(),
                    $"Starter board for {recipe.Id} seed {seed} unexpectedly contained an automatic match.");
                Assert.InRange(session.Cells.Values.Max(c => c.Row), 0, Math.Max(0, recipe.StarterRows - 1));
                Assert.Equal(recipe.MovingObstacleCount, session.Obstacles.Count);
                Assert.NotNull(session.CurrentAtom);
                Assert.NotNull(session.NextAtom);
            }
        }
    }

    [Fact]
    public void MolecularBondMatchingRespectsRealGeometryRotationsAndRejectsWrongAngles()
    {
        var catalog = LoadCatalog();
        var h2o = catalog.Recipes["H2O"];
        var co2 = catalog.Recipes["CO2"];
        var stock = new Dictionary<string, int> { ["H"] = 10, ["O"] = 10, ["C"] = 10 };

        static HexCoord AddHex(HexCoord a, HexCoord b) => new(a.Q + b.Q, a.R + b.R);

        // H2O bent 120 deg must match in all 6 rotations
        for (int rot = 0; rot < 6; rot++)
        {
            var sess = new SynthesisSession(h2o, stock, 1000 + rot);
            var anchor = new HexCoord(4, 3);
            sess.PlaceBoardCell(anchor, SynthesisCellKind.Atom, "O", isStarter: true);
            var arm1 = AddHex(anchor, new HexCoord(1, 0).RotateCW(rot));
            var arm2 = AddHex(anchor, new HexCoord(-1, 1).RotateCW(rot));
            sess.PlaceBoardCell(arm1, SynthesisCellKind.Atom, "H", isStarter: true);
            sess.PlaceBoardCell(arm2, SynthesisCellKind.Atom, "H", isStarter: false);

            int crafted = sess.ResolvePlacedAtom(arm2);
            Assert.Equal(1, crafted);
            Assert.Empty(sess.Cells);
        }

        // H2O must NOT match a linear 180 deg H - O - H placement
        var linearSess = new SynthesisSession(h2o, stock, 2001);
        var center = new HexCoord(4, 3);
        linearSess.PlaceBoardCell(AddHex(center, new HexCoord(-1, 0)), SynthesisCellKind.Atom, "H", isStarter: true);
        linearSess.PlaceBoardCell(center, SynthesisCellKind.Atom, "O", isStarter: true);
        linearSess.PlaceBoardCell(AddHex(center, new HexCoord(1, 0)), SynthesisCellKind.Atom, "H", isStarter: false);
        Assert.Equal(0, linearSess.ResolvePlacedAtom(AddHex(center, new HexCoord(1, 0))));

        // CO2 linear 180 deg must match along rotated axis
        var co2Sess = new SynthesisSession(co2, stock, 2002);
        co2Sess.PlaceBoardCell(center, SynthesisCellKind.Atom, "C", isStarter: true);
        co2Sess.PlaceBoardCell(AddHex(center, new HexCoord(0, -1)), SynthesisCellKind.Atom, "O", isStarter: true);
        co2Sess.PlaceBoardCell(AddHex(center, new HexCoord(0, 1)), SynthesisCellKind.Atom, "O", isStarter: false);
        Assert.Equal(1, co2Sess.ResolvePlacedAtom(AddHex(center, new HexCoord(0, 1))));
    }

    [Fact]
    public void ExitingReclaimsAllUncombinedFiredAtomsAndNeverGrantsStarterAtoms()
    {
        var controller = CreateControllerWithStock();
        int hStart = controller.Inventory.GetRawElementCount("H");
        int oStart = controller.Inventory.GetRawElementCount("O");
        int h2oStart = controller.Inventory.GetCompoundCount("H2O");

        Assert.True(controller.StartSession("H2O"));
        var sess = controller.ActiveSession!;

        // Clear generated cells and seed a known starter atom + 2 fired uncombined atoms
        sess.Cells.Clear();
        sess.PlaceBoardCell(2, 0, SynthesisCellKind.Atom, "O", isStarter: true);
        sess.PlaceBoardCell(4, 0, SynthesisCellKind.Atom, "H", isStarter: false);
        sess.PlaceBoardCell(6, 0, SynthesisCellKind.Atom, "O", isStarter: false);

        controller.RequestExit();
        Assert.Equal(SynthesisPhase.Summary, sess.Phase);
        Assert.Equal(1, sess.ReclaimedFiredElements.GetValueOrDefault("H"));
        Assert.Equal(1, sess.ReclaimedFiredElements.GetValueOrDefault("O"));

        controller.CompleteSession();
        Assert.Null(controller.ActiveSession);

        // Starter O was NOT added; uncombined fired H and O remained untouched in inventory
        Assert.Equal(hStart, controller.Inventory.GetRawElementCount("H"));
        Assert.Equal(oStart, controller.Inventory.GetRawElementCount("O"));
        Assert.Equal(h2oStart, controller.Inventory.GetCompoundCount("H2O"));
    }

    [Fact]
    public void CombiningWithStarterAtomsDeductsExactRecipeCostAndDetachedAtomsDropCleanly()
    {
        var controller = CreateControllerWithStock();
        int hStart = controller.Inventory.GetRawElementCount("H");
        int oStart = controller.Inventory.GetRawElementCount("O");
        int h2oStart = controller.Inventory.GetCompoundCount("H2O");

        Assert.True(controller.StartSession("H2O"));
        var sess = controller.ActiveSession!;
        sess.Cells.Clear();

        // Anchor row=0 starter O + starter H, attach a hanging inert block and hanging fired H underneath
        var cO = SynthesisSession.OffsetToAxial(5, 0);
        var cH1 = SynthesisSession.OffsetToAxial(6, 0);
        var cH2 = SynthesisSession.OffsetToAxial(4, 1);
        var cInertHang = SynthesisSession.OffsetToAxial(4, 2);
        var cFiredHang = SynthesisSession.OffsetToAxial(4, 3);

        sess.PlaceBoardCell(cO, SynthesisCellKind.Atom, "O", isStarter: true);
        sess.PlaceBoardCell(cH1, SynthesisCellKind.Atom, "H", isStarter: true);
        sess.PlaceBoardCell(cInertHang, SynthesisCellKind.Inert, null, isStarter: true);
        sess.PlaceBoardCell(cFiredHang, SynthesisCellKind.Atom, "H", isStarter: false);

        // Firing H2 into cH2 completes H2O and severs cInertHang + cFiredHang from ceiling
        sess.PlaceBoardCell(cH2, SynthesisCellKind.Atom, "H", isStarter: false);
        int crafted = sess.ResolvePlacedAtom(cH2);
        Assert.Equal(1, crafted);
        Assert.Empty(sess.Cells);
        Assert.Equal(2, sess.FallingHexes.Count);
        Assert.Contains(sess.FallingHexes, f => f.Kind == SynthesisCellKind.Inert && !f.WasFiredReclaimed);
        Assert.Contains(sess.FallingHexes, f => f.Kind == SynthesisCellKind.Atom && f.WasFiredReclaimed);

        controller.CompleteSession();

        // Exact recipe cost (2 H, 1 O) subtracted; +1 H2O credited; detached fired H reclaimed cleanly
        Assert.Equal(hStart - 2, controller.Inventory.GetRawElementCount("H"));
        Assert.Equal(oStart - 1, controller.Inventory.GetRawElementCount("O"));
        Assert.Equal(h2oStart + 1, controller.Inventory.GetCompoundCount("H2O"));
    }

    [Fact]
    public void CannonFallsBackToRemainingElementWhenOneElementRunsOut()
    {
        var catalog = LoadCatalog();
        var h2o = catalog.Recipes["H2O"];
        var stock = new Dictionary<string, int> { ["H"] = 2, ["O"] = 4 };
        var sess = new SynthesisSession(h2o, stock, 9001);

        // Occupy both H units as already-fired on the board so CannonReserve("H") == 0
        sess.PlaceBoardCell(1, 0, SynthesisCellKind.Atom, "H", isStarter: false);
        sess.PlaceBoardCell(2, 0, SynthesisCellKind.Atom, "H", isStarter: false);

        sess.InitializeCannonQueue();
        Assert.Equal("O", sess.CurrentAtom);
        Assert.Equal("O", sess.NextAtom);
        Assert.Equal(0, sess.GetCannonReserve("H"));
        Assert.Equal(4, sess.GetCannonReserve("O"));
    }

    [Fact]
    public void MovingObstacleDeflectsShotTrajectoryAndPreservesVerticalMotion()
    {
        var catalog = LoadCatalog();
        var h2o = catalog.Recipes["H2O"];
        var stock = new Dictionary<string, int> { ["H"] = 10, ["O"] = 10 };
        var sess = new SynthesisSession(h2o, stock, 3001);
        sess.InitializeCannonQueue();

        var obs = new SynthesisMovingObstacle
        {
            Id = 1,
            CenterX = SynthesisSession.CannonPos.X,
            Y = SynthesisSession.CannonPos.Y - 90f,
            RangeX = 0f,
            Radius = 18f,
            SpeedRad = 0f,
            Phase = 0f,
            CurrentX = SynthesisSession.CannonPos.X,
            VelocityX = 120f
        };
        sess.Obstacles.Add(obs);

        // Aim slightly off-center at obstacle and fire
        sess.Update(0.01f, new SynthesisInputState(AimAngleRad: -MathF.PI * 0.5f + 0.08f, FirePressed: true));
        Assert.NotNull(sess.ActiveShot);
        Vector2 initialVel = sess.ActiveShot!.Velocity;

        for (int i = 0; i < 15; i++)
        {
            sess.Update(0.02f, default);
            if (obs.HitFlashTimer > 0f) break;
        }

        Assert.True(obs.HitFlashTimer > 0f);
        if (sess.ActiveShot != null)
        {
            Assert.NotEqual(initialVel, sess.ActiveShot.Velocity);
            Assert.True(MathF.Abs(sess.ActiveShot.Velocity.Y) >= SynthesisSession.ShotSpeed * 0.25f);
        }
    }

    [Fact]
    public void StrippingCompoundReturnsAllConstituentElementsLosslessly()
    {
        var controller = CreateControllerWithStock();
        controller.Inventory.AddCompound("NH3", 2);
        int nBefore = controller.Inventory.GetRawElementCount("N");
        int hBefore = controller.Inventory.GetRawElementCount("H");

        Assert.True(controller.StripCompound("NH3", stripAll: false));
        Assert.Equal(1, controller.Inventory.GetCompoundCount("NH3"));
        Assert.Equal(nBefore + 1, controller.Inventory.GetRawElementCount("N"));
        Assert.Equal(hBefore + 3, controller.Inventory.GetRawElementCount("H"));

        // Strip remaining
        Assert.True(controller.StripCompound("NH3", stripAll: true));
        Assert.Equal(0, controller.Inventory.GetCompoundCount("NH3"));
        Assert.Equal(nBefore + 2, controller.Inventory.GetRawElementCount("N"));
        Assert.Equal(hBefore + 6, controller.Inventory.GetRawElementCount("H"));
    }

    [Fact]
    public void DeterministicReplayProducesIdenticalBoardAndQueue()
    {
        var c1 = CreateControllerWithStock(seed: 7777);
        var c2 = CreateControllerWithStock(seed: 7777);

        c1.StartSession("noble_catalyst", seedOverride: 999);
        c2.StartSession("noble_catalyst", seedOverride: 999);

        var s1 = c1.ActiveSession!;
        var s2 = c2.ActiveSession!;

        for (int step = 0; step < 180; step++)
        {
            var input = step == 5 || step == 85
                ? new SynthesisInputState(AimAngleRad: -1.3f + step * 0.002f, FirePressed: true)
                : new SynthesisInputState(AimAngleRad: -1.3f + step * 0.002f, FirePressed: false);
            s1.Update(0.016f, input);
            s2.Update(0.016f, input);
        }

        Assert.Equal(s1.CurrentAtom, s2.CurrentAtom);
        Assert.Equal(s1.NextAtom, s2.NextAtom);
        Assert.Equal(s1.CompoundsCrafted, s2.CompoundsCrafted);
        Assert.Equal(s1.Cells.Count, s2.Cells.Count);
        foreach (var (coord, cell1) in s1.Cells)
        {
            Assert.True(s2.Cells.TryGetValue(coord, out var cell2));
            Assert.Equal(cell1.Kind, cell2.Kind);
            Assert.Equal(cell1.ElementSymbol, cell2.ElementSymbol);
            Assert.Equal(cell1.IsStarter, cell2.IsStarter);
        }
    }
}
