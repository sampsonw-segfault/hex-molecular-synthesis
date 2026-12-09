using HexMolecularSynthesis.Core;
using HexMolecularSynthesis.Demo;
using Raylib_cs;

var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
var catalog = RecipeCatalog.LoadFromDirectory(dataDir);

var inventory = new ElementInventory();
foreach (string symbol in catalog.Elements.Keys)
{
    inventory.AddRawElement(symbol, 120);
}

var controller = new SynthesisController(catalog, inventory, baseSeed: 4201);
if (catalog.OrderedRecipes.Count > 0)
{
    controller.StartSession(catalog.OrderedRecipes[0].Id);
}

Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
Raylib.InitWindow(1100, 700, "Hex Molecular Synthesis");
Raylib.SetTargetFPS(60);

var view = new SynthesisView();

while (!Raylib.WindowShouldClose())
{
    float dt = Raylib.GetFrameTime();
    int w = Raylib.GetScreenWidth();
    int h = Raylib.GetScreenHeight();
    var mouse = Raylib.GetMousePosition();
    bool leftClick = Raylib.IsMouseButtonPressed(MouseButton.Left);

    Raylib.BeginDrawing();
    Raylib.ClearBackground(new Color((byte)8, (byte)12, (byte)20, (byte)255));
    view.UpdateAndDraw(controller, dt, w, h, mouse, leftClick);
    Raylib.EndDrawing();
}

Raylib.CloseWindow();
