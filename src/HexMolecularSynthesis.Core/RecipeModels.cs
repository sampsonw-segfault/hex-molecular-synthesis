using System.Text.Json;

namespace HexMolecularSynthesis.Core;

public sealed class SynthesisRecipeAtomDef
{
    public int Q { get; set; }
    public int R { get; set; }
    public string Element { get; set; } = string.Empty;
}

/// <summary>
/// Data-driven molecular synthesis recipe defining real hex-grid bond geometry,
/// board hazard difficulty, and constituent raw element costs.
/// </summary>
public sealed class SynthesisRecipeDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Formula { get; set; } = string.Empty;
    public int Difficulty { get; set; } = 1;
    public int StarterRows { get; set; } = 1;
    public int InertBlockCount { get; set; } = 2;
    public int MovingObstacleCount { get; set; } = 1;
    public List<SynthesisRecipeAtomDef> Pattern { get; set; } = new();
    public List<int[]> Bonds { get; set; } = new();

    public Dictionary<string, int> GetElementCosts()
    {
        var costs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var atom in Pattern)
        {
            if (string.IsNullOrWhiteSpace(atom.Element)) continue;
            costs[atom.Element] = costs.GetValueOrDefault(atom.Element) + 1;
        }
        return costs;
    }
}

public sealed class ElementPaletteEntry
{
    public string Symbol { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#8CA5C3";
}

/// <summary>
/// Loads and indexes molecular synthesis recipes and element color palettes from JSON.
/// </summary>
public sealed class RecipeCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public Dictionary<string, SynthesisRecipeDef> Recipes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SynthesisRecipeDef> OrderedRecipes { get; } = new();
    public Dictionary<string, ElementPaletteEntry> Elements { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static RecipeCatalog LoadFromDirectory(string dataDir)
    {
        var catalog = new RecipeCatalog();

        string recipesPath = Path.Combine(dataDir, "recipes.json");
        if (File.Exists(recipesPath))
        {
            var recipes = JsonSerializer.Deserialize<List<SynthesisRecipeDef>>(File.ReadAllText(recipesPath), JsonOptions) ?? new();
            foreach (var r in recipes)
            {
                if (!string.IsNullOrWhiteSpace(r.Id))
                {
                    catalog.Recipes[r.Id] = r;
                    catalog.OrderedRecipes.Add(r);
                }
            }
        }

        string elementsPath = Path.Combine(dataDir, "elements.json");
        if (File.Exists(elementsPath))
        {
            var elements = JsonSerializer.Deserialize<List<ElementPaletteEntry>>(File.ReadAllText(elementsPath), JsonOptions) ?? new();
            foreach (var e in elements)
            {
                if (!string.IsNullOrWhiteSpace(e.Symbol))
                {
                    catalog.Elements[e.Symbol] = e;
                }
            }
        }

        return catalog;
    }
}
