namespace HexMolecularSynthesis.Core;

/// <summary>
/// Headless controller coordinating synthesis sessions, exact recipe-cost inventory deduction,
/// compound crediting, and lossless compound stripping.
/// </summary>
public sealed class SynthesisController
{
    private int _sessionSeq;

    public RecipeCatalog Catalog { get; }
    public ElementInventory Inventory { get; }
    public int BaseSeed { get; }
    public SynthesisSession? ActiveSession { get; private set; }
    public string LastStatusMessage { get; private set; } = "Ready.";

    public SynthesisController(RecipeCatalog catalog, ElementInventory inventory, int baseSeed = 4201)
    {
        Catalog = catalog;
        Inventory = inventory;
        BaseSeed = baseSeed;
    }

    public bool StartSession(string recipeId, int? seedOverride = null)
    {
        if (!Catalog.Recipes.TryGetValue(recipeId, out var recipe))
        {
            LastStatusMessage = $"Unknown recipe '{recipeId}'.";
            return false;
        }

        var costs = recipe.GetElementCosts();
        foreach (var (elem, needed) in costs)
        {
            if (Inventory.GetRawElementCount(elem) < needed)
            {
                LastStatusMessage = $"Need {needed} {elem} to synthesize {recipe.Name} ({recipe.Formula}).";
                return false;
            }
        }

        int runSeed = seedOverride ?? unchecked(BaseSeed ^ recipe.Id.GetHashCode(StringComparison.Ordinal) ^ (++_sessionSeq * 16777619));
        ActiveSession = SynthesisSessionGenerator.GenerateSession(recipe, Inventory, runSeed);
        LastStatusMessage = $"Synthesis active: {recipe.Name} ({recipe.Formula}).";
        return true;
    }

    public int FlushProgress()
    {
        var session = ActiveSession;
        if (session == null || session.PendingCompoundCredits <= 0)
        {
            return 0;
        }

        int pending = session.PendingCompoundCredits;
        int credited = 0;
        for (int i = 0; i < pending; i++)
        {
            bool canPay = session.RecipeCosts.All(kv => Inventory.GetRawElementCount(kv.Key) >= kv.Value);
            if (!canPay) break;

            foreach (var (elem, cost) in session.RecipeCosts)
            {
                Inventory.TryConsumeRawElement(elem, cost);
            }
            Inventory.AddCompound(session.Recipe.Id, 1);
            credited++;
        }

        session.PendingCompoundCredits -= credited;
        if (credited > 0)
        {
            LastStatusMessage = $"Synthesized +{credited} {session.Recipe.Name} ({session.Recipe.Formula}).";
        }
        return credited;
    }

    public void RequestExit()
    {
        if (ActiveSession == null) return;
        FlushProgress();
        ActiveSession.EndSession(SynthesisEndReason.ManualExit);
    }

    public void CompleteSession()
    {
        var session = ActiveSession;
        if (session == null) return;

        FlushProgress();
        if (session.Phase != SynthesisPhase.Summary)
        {
            session.EndSession(SynthesisEndReason.ManualExit);
        }

        int reclaimedTotal = session.ReclaimedFiredElements.Values.Sum();
        string reclaimNote = reclaimedTotal > 0
            ? $" Reclaimed {reclaimedTotal} uncombined atom(s)."
            : string.Empty;

        ActiveSession = null;
        LastStatusMessage = $"Synthesis complete: +{session.CompoundsCrafted} {session.Recipe.Name} ({session.Recipe.Formula}).{reclaimNote}";
    }

    public bool StripCompound(string compoundId, bool stripAll = false)
    {
        if (!Catalog.Recipes.TryGetValue(compoundId, out var recipe))
        {
            return false;
        }

        int have = Inventory.GetCompoundCount(recipe.Id);
        if (have <= 0)
        {
            return false;
        }

        int count = stripAll ? have : 1;
        if (!Inventory.TryConsumeCompound(recipe.Id, count))
        {
            return false;
        }

        var returned = new List<string>();
        foreach (var (elem, perUnit) in recipe.GetElementCosts())
        {
            int totalElem = count * perUnit;
            Inventory.AddRawElement(elem, totalElem);
            returned.Add($"+{totalElem} {elem}");
        }

        LastStatusMessage = $"Stripped {count}x {recipe.Name} ({recipe.Formula}): {string.Join(", ", returned)}.";
        return true;
    }
}
