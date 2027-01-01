using System.Numerics;
using BebooGarden;
using BebooGarden.GameCore;
using BebooGarden.GameCore.Item;
using BebooGarden.GameCore.Pet;
using BebooGarden.GameCore.World;
using BebooGarden.MiniGames;
using BebooGarden.Save;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

// Rules that a player can feel but that no window has to be open for: where a thing may be put,
// and where it goes when it is picked up or popped. Run with `dotnet run --project tools/GameRulesTests`.
//
// The sound system is not built here on purpose. Item.Take does nothing but run ItemRules and then
// make a noise, so the rules are what these check; that keeps this runnable in CI with no audio
// device at all, the same way AudioSmoke runs with ALSOFT_DRIVERS=null.

int failures = 0;
void Check(bool ok, string what)
{
  Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
  if (!ok) failures++;
}

// --- a game with no audio and no windows ------------------------------------------------

Map NewMap(MapPreset preset, int size, int sizeY = -1) =>
    new(preset, size, sizeY < 0 ? size : sizeY, [], [], [], BebooGarden.Audio.Preset.Plain);

var game = new FakeGame();
GameHost.Use(game);

// --- 1. things are not put on top of each other -----------------------------------------
Console.WriteLine("placement");
{
  var map = NewMap(MapPreset.garden, 60);
  game.Map = map;

  var placed = new List<Vector3>();
  for (int i = 0; i < 200; i++)
  {
    Vector3 position = map.GenerateRandomUnoccupedPosition();
    map.AddItem(new Bubble(), position);
    placed.Add(position);
  }

  bool anyTooClose = false;
  for (int i = 0; i < placed.Count && !anyTooClose; i++)
    for (int j = i + 1; j < placed.Count; j++)
      if (Util.IsInSquare(placed[i], placed[j], 1)) { anyTooClose = true; break; }
  Check(!anyTooClose, "200 bubbles on a 60 by 60 map: no two within reach of each other");

  bool inBounds = placed.All(p => Math.Abs(p.X) <= 30 && Math.Abs(p.Y) <= 30);
  Check(inBounds, "every position is inside the map");
}

// a crowded map still never hands back a taken tile while a free one exists
Console.WriteLine("placement when the map is nearly full");
{
  var map = NewMap(MapPreset.fluff, 10);
  game.Map = map;
  for (int i = 0; i < 4; i++) map.AddItem(new SnowBall(), map.GenerateRandomUnoccupedPosition());
  Vector3 next = map.GenerateRandomUnoccupedPosition();
  Check(map.IsFreeForItem(next), "the next item goes somewhere genuinely free");
}

// --- 2. taking something ---------------------------------------------------------------
Console.WriteLine("taking an item");
{
  var map = NewMap(MapPreset.garden, 20);
  game.Map = map;
  var bag = new List<Item>();
  var bubble = new Bubble();
  map.AddItem(bubble, new Vector3(0, 0, 0));

  bool first = ItemRules.MoveToBag(bubble, map, bag);
  Check(first, "the first take succeeds");
  Check(map.Items.Count == 0, "the bubble is off the map");
  Check(bag.Count == 1, "the bag holds one bubble");
  Check(bubble.OwnerMap is null && bubble.Position is null, "it belongs to no map and has no position");

  bool second = ItemRules.MoveToBag(bubble, map, bag);
  Check(!second && bag.Count == 1, "taking the same bubble again does not add a second one");
}

// an item listed twice by an older build leaves nothing behind
Console.WriteLine("an item written into a map twice");
{
  var map = NewMap(MapPreset.garden, 20);
  game.Map = map;
  var bag = new List<Item>();
  var bubble = new Bubble();
  map.AddItem(bubble, new Vector3(1, 1, 0));
  map.Items.Add(bubble);

  ItemRules.MoveToBag(bubble, map, bag);
  Check(map.Items.Count == 0, "both copies leave the map");
  Check(bag.Count == 1, "and the bag still holds one");
}

// --- 3. the map an item is on is not the map the player is on ---------------------------
Console.WriteLine("taking and popping across maps");
{
  var here = NewMap(MapPreset.garden, 20);
  var there = NewMap(MapPreset.underwater, 20);
  game.Map = here;

  var bubble = new Bubble();
  there.AddItem(bubble, new Vector3(0, 0, 0));

  var bag = new List<Item>();
  ItemRules.MoveToBag(bubble, here, bag);
  Check(there.Items.Count == 0, "a bubble taken while the player was elsewhere leaves its own map");
  Check(here.Items.Count == 0, "and never appears on the map the player is standing on");
  Check(bag.Count == 1, "it goes into the bag once");

  var popped = new Bubble();
  there.AddItem(popped, new Vector3(2, 2, 0));
  ItemRules.RemoveFromGround(popped, here);
  Check(there.Items.Count == 0, "a bubble that pops is removed from its own map");
  Check(popped.Position is null, "and stops having a position");
}

// --- 4. what older builds left in a save ----------------------------------------------
Console.WriteLine("repairing a save from an older build");
{
  var garden = Map.Garden;
  var bag = new List<Item>();
  var twice = new Bubble();
  bag.Add(twice);
  bag.Add(twice);
  game.Inventory = bag;

  var ghost = new Bubble();
  garden.AddItem(ghost, new Vector3(3, 3, 0));
  ghost.Position = null;              // what a take against the wrong map used to leave behind

  var ghostAlreadyHeld = new Bubble();
  garden.AddItem(ghostAlreadyHeld, new Vector3(5, 5, 0));
  ghostAlreadyHeld.Position = null;
  bag.Add(ghostAlreadyHeld);

  SaveRestore.RepairLeftovers(game);

  Check(game.Inventory.Count(i => ReferenceEquals(i, twice)) == 1, "the bag keeps one copy of an object it held twice");
  Check(!garden.Items.Contains(ghost), "a ghost leaves the map");
  Check(game.Inventory.Contains(ghost), "and goes into the bag, so it is not lost");
  Check(!garden.Items.Contains(ghostAlreadyHeld), "a ghost the bag already had leaves the map too");
  Check(game.Inventory.Count(i => ReferenceEquals(i, ghostAlreadyHeld)) == 1, "without doubling it in the bag");

  garden.RemoveItem(ghost);
  garden.RemoveItem(ghostAlreadyHeld);
  game.Inventory = [];
}

// --- 5. what a bag and a square are said to hold ---------------------------------------
Console.WriteLine("counting what is really there");
{
  var first = new Bubble();
  var second = new Bubble();
  var listedTwice = new List<Item> { first, first, second };
  Check(ItemRules.CountInBag(listedTwice, first.Name) == 2,
      "two bubbles in the bag, one of them written twice, are counted as two");
  Check(ItemRules.CountInBag([first], first.Name) == 1, "one bubble is counted as one");
  Check(ItemRules.CountInBag([], first.Name) == 0, "an empty bag holds none");

  // The square the player stands in is three by three, and everything in it has to be announced.
  var room = NewMap(MapPreset.garden, 20);
  var here = new Vector3(2, 2, 0);
  var one = new Bubble();
  var two = new Bubble();
  var far = new Bubble();
  room.AddItem(one, here);
  room.AddItem(two, new Vector3(3, 2, 0));
  room.AddItem(far, new Vector3(9, 9, 0));
  List<Item> around = room.GetItemsArroundPosition(here);
  Check(around.Count == 2, "two bubbles sharing the player's square are both found");
  Check(!around.Contains(far), "and one across the garden is not");
  Check(around.GroupBy(item => item.Name).Single().Count() == 2, "they read as one kind of thing, counted twice");
}

// --- 6. a save can be read and written again ------------------------------------------
// The first argument is a save file; without one this is skipped.
Console.WriteLine("writing a save back out");
if (args.Length > 0 && File.Exists(args[0]))
{
  var settings = new JsonSerializerSettings
  {
    ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
    NullValueHandling = NullValueHandling.Ignore,
    DefaultValueHandling = DefaultValueHandling.Populate,
    TypeNameHandling = TypeNameHandling.All,
    SerializationBinder = SaveTypeBinder.Instance,
  };
  try
  {
    SaveParameters? loaded = JsonConvert.DeserializeObject<SaveParameters>(File.ReadAllText(args[0]), settings);
    Check(loaded is not null, "the save reads");
    int mapsBefore = loaded?.MapInfos?.Count ?? 0;
    int itemsBefore = loaded?.MapInfos?.Values.Sum(info => info.Items.Count) ?? 0;

    string written = JsonConvert.SerializeObject(loaded, settings);
    SaveParameters? again = JsonConvert.DeserializeObject<SaveParameters>(written, settings);
    Check(again is not null, "what was written reads back");
    Check(again?.MapInfos?.Count == mapsBefore, "the same maps survive a round trip");
    Check((again?.MapInfos?.Values.Sum(info => info.Items.Count) ?? -1) == itemsBefore,
        $"the same {itemsBefore} items survive a round trip");

    // Anything two tiles or closer is one thing to a player: report it, it is not a failure.
    foreach ((MapPreset preset, MapInfo info) in loaded!.MapInfos)
    {
      var positions = info.Items.Where(i => i.Position is not null).Select(i => i.Position!.Value).ToList();
      int shared = 0;
      for (int i = 0; i < positions.Count; i++)
        for (int j = i + 1; j < positions.Count; j++)
          if (Util.IsInSquare(positions[i], positions[j], 1)) shared++;
      if (shared > 0) Console.WriteLine($"  note {preset}: {shared} pair(s) of items share a reachable square");
    }
  }
  catch (Exception error)
  {
    Check(false, "the save round trip threw: " + error);
  }
}
else
{
  Console.WriteLine("  skip no save file given");
}

Console.WriteLine(failures == 0 ? "all checks passed" : $"{failures} check(s) failed");
return failures == 0 ? 0 : 1;

/// <summary>A game with no sound device, no window and no menus: only what the rules touch.</summary>
sealed class FakeGame : IGame
{
  public SoundSystem SoundSystem => null!;
  public Map? Map { get; set; }
  public Random Random { get; } = new(12345);
  public SaveParameters Save { get; } = new();
  public Vector3 PlayerPosition { get; set; }
  public Beboo? BebooInArms { get; set; }
  public Item? ItemInHand { get; set; }
  public IMiniGame? CurrentPlayingMiniGame { get; set; }
  public List<Item> Inventory { get; set; } = [];
  public IGameUi Ui => null!;
  public void GainTicket(int amount) { }
  public void ChangeMapMusic() { }
  public void ChangeMap(Map map, bool backup = true) { Map = map; }
  public void LoadBackedMap() { }
  public void Pause() { }
  public void Unpause() { }
  public void SwitchToScreen(GameScreen screen) { }
}
