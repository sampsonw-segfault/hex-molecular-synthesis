namespace HexMolecularSynthesis.Core;

/// <summary>
/// Tracks raw element reservoirs and synthesized compounds with exact lossless conservation.
/// </summary>
public sealed class ElementInventory
{
    public Dictionary<string, int> RawElements { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> Compounds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void AddRawElement(string symbol, int amount)
    {
        if (amount <= 0) return;
        RawElements[symbol] = RawElements.GetValueOrDefault(symbol) + amount;
    }

    public int GetRawElementCount(string symbol) => RawElements.GetValueOrDefault(symbol);

    public bool TryConsumeRawElement(string symbol, int amount)
    {
        if (amount <= 0) return true;
        int have = RawElements.GetValueOrDefault(symbol);
        if (have < amount) return false;
        if (have == amount) RawElements.Remove(symbol);
        else RawElements[symbol] = have - amount;
        return true;
    }

    public int GetCompoundCount(string id) => Compounds.GetValueOrDefault(id);

    public void AddCompound(string id, int amount)
    {
        if (amount <= 0) return;
        Compounds[id] = Compounds.GetValueOrDefault(id) + amount;
    }

    public bool TryConsumeCompound(string id, int amount)
    {
        if (amount <= 0) return true;
        int have = Compounds.GetValueOrDefault(id);
        if (have < amount) return false;
        if (have == amount) Compounds.Remove(id);
        else Compounds[id] = have - amount;
        return true;
    }
}
