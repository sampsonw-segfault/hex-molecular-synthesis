namespace HexMolecularSynthesis.Core;

/// <summary>
/// Axial hexagonal coordinate (q, r) supporting 6-way rotation and horizontal reflection.
/// </summary>
public readonly record struct HexCoord(int Q, int R)
{
    public static readonly HexCoord Zero = new(0, 0);

    public static readonly HexCoord[] Directions =
    {
        new(1, 0),
        new(0, 1),
        new(-1, 1),
        new(-1, 0),
        new(0, -1),
        new(1, -1)
    };

    public IEnumerable<HexCoord> Neighbors()
    {
        for (int i = 0; i < 6; i++)
        {
            var d = Directions[i];
            yield return new HexCoord(Q + d.Q, R + d.R);
        }
    }

    public HexCoord RotateCW(int steps)
    {
        int s = ((steps % 6) + 6) % 6;
        int q = Q;
        int r = R;
        for (int i = 0; i < s; i++)
        {
            int nextQ = -r;
            int nextR = q + r;
            q = nextQ;
            r = nextR;
        }
        return new HexCoord(q, r);
    }

    public static HexCoord MirrorHorizontal(HexCoord h) => new(-h.Q, h.R + h.Q);

    public override string ToString() => $"({Q},{R})";
}
