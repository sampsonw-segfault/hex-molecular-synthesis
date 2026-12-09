# Hex Molecular Synthesis

[![CI](https://github.com/sampsonw-segfault/hex-molecular-synthesis/actions/workflows/ci.yml/badge.svg)](https://github.com/sampsonw-segfault/hex-molecular-synthesis/actions/workflows/ci.yml)

A deterministic headless C# (.NET 8.0) molecular bonding puzzle engine paired with a thin `Raylib-cs` interactive viewer. Players fire raw element atoms into a hexagonal lattice to assemble target molecular bond topologies under dihedral ($D_6$) symmetry.

## Key Features & Algorithms

- **12-Symmetry Hex Subgraph Matching (`BuildSymmetryVariants`)**: Precomputes canonical normalized transforms across all 6 hexagonal rotations and 2 mirror reflections (`D6`) so any target molecular geometry (`H2O`, `CO2`, `SiO2`, `NH3`, `CH4`, `HeArNe-CHNO`) matches regardless of orientation while rejecting wrong bond angles.
- **BFS Gravity Detachment (`ResolveDetachedCells`)**: After each matched bond clears, breadth-first traversal from row-0 ceiling anchors detaches floating clusters and reclaims uncombined fired atoms.
- **Constraint-Satisfying Board Seeding (`SynthesisSessionGenerator`)**: Deterministically seeds 1-3 starter rows with inert hex blockers and central bank-shot pockets while guaranteeing zero accidental pre-matches across seeds.
- **2D Ballistic Physics & Bumper Deflection**: Sub-stepped projectile simulation with side-wall reflection, oscillating obstacle deflection (preserving minimum vertical speed), and nearest-neighbor hex snapping.
- **Lossless Inventory Conservation (`SynthesisController`)**: Tracks fired vs. starter atoms separately, enforces streak-capped ammo draws, credits compounds at exact stoichiometry, and reclaims uncombined fired atoms on exit.

## Project Structure

- `src/HexMolecularSynthesis.Core/` - Pure headless simulation, generator, inventory, and recipe loader (zero UI dependencies)
- `src/HexMolecularSynthesis.Demo/` - Interactive `Raylib-cs` desktop viewer with recipe switcher (`1`-`6`) and live bond diagram
- `tests/HexMolecularSynthesis.Tests/` - xUnit test suite covering symmetry matching, BFS detachment, inventory conservation, deflection, and deterministic replay
- `data/` - JSON recipe bond graphs (`recipes.json`) and element palette (`elements.json`)

## Quickstart

```bash
dotnet test HexMolecularSynthesis.sln --configuration Release
dotnet run --project src/HexMolecularSynthesis.Demo --configuration Release
```

## Controls (Interactive Demo)

| Input | Action |
| :--- | :--- |
| Mouse / `A` `D` / Left & Right | Aim launcher |
| Left Click / `Space` | Fire atom |
| `1` - `6` | Switch target molecule recipe |
| `R` | Generate new deterministic seed |
| `X` | End run & reclaim uncombined fired atoms |

## License

[MIT](LICENSE)
