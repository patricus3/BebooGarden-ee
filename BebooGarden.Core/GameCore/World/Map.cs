using BebooGarden.GameCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BebooGarden.GameCore.Item;
using BebooGarden.GameCore.Pet;
using BebooGarden.Minigame;
using BebooGarden.Audio;
using Newtonsoft.Json;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using BebooGarden.Content;

namespace BebooGarden.GameCore.World;

public class Map
{
  public static Dictionary<MapPreset, Map> Maps { get; private set; }

  public static Map Garden { get; private set; }
  public static Map Snowy { get; private set; }
  public static Map UnderWater { get; private set; }
  public static Map Beach { get; }
  public static Map Fluff { get; private set; }
  public static Map BasicRace { get; private set; }
  public static Map SnowyRace { get; private set; }

  static Map()
  {
    // 60 by 60, so x and y both run from -30 to 30. The corners are taken: the competition
    // centre at top left and the boutique at bottom right are worked out from the size, so the
    // two exits that are placed by hand take the other two.
    Garden = new Map(MapPreset.garden, 60, 60,
        // Stops short of both right hand corners, leaving the fluff exit and the boutique clear.
        [new TreeLine(new Vector2(30, 25), new Vector2(30, -25))],
        [new WaterRectangle(WaterPreset.Lagoon, new Vector3(-30, 7, 0), 14, 14)],
       [
         new(new(-30, -30, 0), MapPreset.snowy, () => BebooText.path),
         // Inside the lagoon: you go under by swimming down in it.
         new(new(-30, 0, 0), MapPreset.underwater, () => BebooText.underwater),
         new(new(30, 30, 0), MapPreset.fluff, () => BebooText.fluff)
       ],
       Audio.Preset.Plain);
    Snowy = new Map(MapPreset.snowy, 60, 60,
        [new TreeLine(new Vector2(-5, 30), new Vector2(5, 30), 3, [FruitSpecies.Normal, FruitSpecies.Energetic])],
        [],
        [new(new(-30, -30, 0), MapPreset.garden, () => BebooText.path)],
        Audio.Preset.Plain);
    UnderWater = new Map(MapPreset.underwater, 40, 40,
        [],
        [],
        [
          new(new(20, 0, 0), MapPreset.garden, () => BebooText.underwater),
          new(new(-20,0,0), MapPreset.beach, () => BebooText.underwater)
        ],
        Audio.Preset.UnderWater);
    Beach = new Map(MapPreset.beach, 60, 40,
        [new TreeLine(new Vector2(-30, -20), new Vector2(30, -20), 5, [FruitSpecies.Normal, FruitSpecies.Energetic])],
        [new WaterRectangle(WaterPreset.Sea, new Vector3(-30, 20, 0), 60, 20)],
        [new(new(30, 20, 0), MapPreset.underwater, () => BebooText.underwater)],
        Audio.Preset.Off);

    Fluff = new Map(MapPreset.fluff, 24, 24,
        [],
        [],
        [new(new(12, 0, 0), MapPreset.garden, () => BebooText.path)],
        Audio.Preset.Room);

    BasicRace = new Map(MapPreset.basicrace, Race.BASERACELENGTH, 10,
        [], [],
        [/*new WaterRectangle(position: new Vector3(0, -(Race.BASERACELENGTH / 2) - 10, 0))*/], Audio.Preset.StoneCorridor);
    SnowyRace = new Map(MapPreset.snowyrace, Race.BASERACELENGTH, 10,
        [], [],
        [], Audio.Preset.Plain);

    Maps = new Dictionary<MapPreset, Map>{
      { MapPreset.garden, Garden },
      { MapPreset.snowy, Snowy },
      { MapPreset.underwater, UnderWater },
      { MapPreset.beach, Beach },
      { MapPreset.fluff, Fluff },
      { MapPreset.basicrace, BasicRace },
      { MapPreset.snowyrace, SnowyRace }
    };
  }

  private int SizeX { get; set; }
  private int SizeY { get; set; }
  public List<TreeLine> TreeLines { get; }
  public List<MapConnexion> Connexions { get; set; } = [];

  public List<WaterRectangle> WaterPoints { get; } = [];
  private List<Item.Item> items = new();

  /// <summary>
  /// What is lying about on this map. Assigning the list is how a save is poured back in, so that
  /// is also where each item is told which map it is on - it has to know before it moves, or it
  /// clamps itself against the wrong one.
  /// </summary>
  public List<Item.Item> Items
  {
    get => items;
    set
    {
      items = value ?? [];
      foreach (Item.Item item in items) item.OwnerMap = this;
    }
  }
  public bool IsLullabyPlaying { get; set; } = false;
  public bool IsDansePlaying { get; set; } = false;
  public bool IsRaceMap => (this == BasicRace || this == SnowyRace);

  [JsonIgnore]
  public List<Channel> TreesAndAmbientChannels { get; set; } = new();
  [JsonIgnore]
  public Channel? BackgroundChannel { get; set; }
  public ReverbProperties ReverbPreset { get; set; }
  public MapPreset Preset { get; }
  public List<Beboo> Beboos { get; set; } = new();
  public bool Paused { get; set; }
  private TimedBehaviour TicketPopBehaviour { get; set; }
  private TimedBehaviour SnowBallPopBehaviour { get; set; }
  private TimedBehaviour BubblePopBehaviour { get; set; }
  private TimedBehaviour FishSpawnBehaviour { get; set; }
  private TimedBehaviour SeagullSoundBehaviour { get; set; }
  private TimedBehaviour FluffBallPopBehaviour { get; set; }

  // What each map is aiming to hold, and how that number wanders. Not serialised: it is a live
  // parameter of a living map, not part of a save.
  private readonly PopulationTarget BubblePopulation = new(
      start: 15, low: 12, high: 18, cap: 24,
      spurtOneIn: 8, spurtMin: 3, spurtMax: 6, spurtAddMin: 1, spurtAddMax: 3,
      settleMin: 1, settleMax: 3);
  private readonly PopulationTarget SnowBallPopulation = new(
      start: 10, low: 8, high: 12, cap: 16,
      spurtOneIn: 10, spurtMin: 2, spurtMax: 4, spurtAddMin: 1, spurtAddMax: 2,
      settleMin: 1, settleMax: 3);
  private readonly PopulationTarget FishPopulation = new(
      start: 10, low: 8, high: 12, cap: 16,
      spurtOneIn: 10, spurtMin: 2, spurtMax: 4, spurtAddMin: 1, spurtAddMax: 2,
      settleMin: 1, settleMax: 3);

  public Map(MapPreset preset, int sizeX, int sizeY, List<TreeLine> treeLines, List<WaterRectangle> waterPoints, List<MapConnexion> mapConnexions, ReverbProperties reverbPreset)
  {
    this.Preset = preset;
    SizeX = sizeX;
    SizeY = sizeY;
    TreeLines = treeLines;
    WaterPoints = waterPoints;
    Connexions = mapConnexions;
    TicketPopBehaviour = new(30000 * 60, 60000 * 60, true);
    SnowBallPopBehaviour = new(10000, 15000, preset == MapPreset.snowy);
    BubblePopBehaviour = new(10000, 15000, preset == MapPreset.underwater);
    FishSpawnBehaviour = new(2000, 4000, preset == MapPreset.beach);
    SeagullSoundBehaviour = new(1000 * 60 * 2, 1000 * 60 * 3, preset == MapPreset.beach);
    FluffBallPopBehaviour = new(4000, 9000, preset == MapPreset.fluff);
    ReverbPreset = reverbPreset;
  }

  /// <summary>
  /// Grows one kind of thing towards what this map is aiming for, or thins it out when there are
  /// more than that.
  ///
  /// The target wanders (see <see cref="PopulationTarget"/>), so the number moves on its own; the
  /// cycle's allowance says how many may appear at once, which is how a spurt is felt; and when
  /// there are more than the target one goes, because without that the count only ever climbs to
  /// the highest number ever rolled and stays there, which is exactly the fixed ceiling this
  /// replaces.
  /// </summary>
  private void GrowPopulation<T>(PopulationTarget population, Func<Item.Item> make,
      bool excludeWater = false, bool onlyWater = false, Action<Item.Item>? onGone = null) where T : Item.Item
  {
    int allowance = population.NextCycle(GameHost.Current.Random);
    List<Item.Item> here = Items.FindAll(item => item is T);
    int count = here.Count;

    for (int added = 0; added < allowance && count < population.Target; added++)
    {
      if (!AddItem(make(), GenerateRandomUnoccupedPosition(excludeWater, onlyWater))) break;
      count++;
    }

    if (count <= population.Target || here.Count == 0) return;

    Item.Item extra = here[GameHost.Current.Random.Next(here.Count)];
    onGone?.Invoke(extra);
    RemoveItem(extra);
  }

  /// <summary>A bubble thinned out of the water bursts where it floats.</summary>
  private static void BurstBubble(Item.Item item)
  {
    if (item.Position is { } position)
      GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.BubblePopSound, position);
  }

  private void PopTicketPack()
  {
    if (!Items.OfType<TicketPack>().Any())
    {
      Vector3 randPos = GenerateRandomUnoccupedPosition();
      AddItem(new TicketPack(GameHost.Current.Random.Next(4)), randPos);
    }
  }

  /// <summary>
  /// Somewhere to put something that is not already within reach of something else.
  ///
  /// This used to be called unoccupied and only avoided water and trees, so two snowballs could be
  /// put on the same tile and two bubbles on top of each other - and after ten tries it returned
  /// whatever it had last rolled, occupied or not. Ada's save has two snowballs on (-8, 8). The
  /// retry count is higher now and the last resort is the first genuinely free tile rather than a
  /// position known to be taken.
  /// </summary>
  public Vector3 GenerateRandomUnoccupedPosition(bool excludeWater = false, bool onlyWater = false)
  {
    for (int attempt = 0; attempt < 200; attempt++)
    {
      Vector3 candidate = new(GameHost.Current.Random.Next(-SizeX / 2, SizeX / 2), GameHost.Current.Random.Next(-SizeY / 2, SizeY / 2), 0);
      if (IsSuitableForItem(candidate, excludeWater, onlyWater)) return candidate;
    }
    return FirstSuitablePosition(excludeWater, onlyWater);
  }

  private bool IsSuitableForItem(Vector3 position, bool excludeWater, bool onlyWater)
  {
    if (!IsFreeForItem(position)) return false;
    if (GetTreeLineAtPosition(position) != null) return false;
    bool inWater = IsInWater(position);
    if (excludeWater && inWater) return false;
    if (onlyWater && !inWater) return false;
    return true;
  }

  /// <summary>
  /// The first free tile, for when there are too many things about for a random throw to find one.
  /// Walks the map from one corner; if every tile is taken it gives up and returns the middle,
  /// which is at least a real position on this map.
  /// </summary>
  private Vector3 FirstSuitablePosition(bool excludeWater, bool onlyWater)
  {
    for (int x = -SizeX / 2; x <= SizeX / 2; x++)
    {
      for (int y = -SizeY / 2; y <= SizeY / 2; y++)
      {
        Vector3 candidate = new(x, y, 0);
        if (IsSuitableForItem(candidate, excludeWater, onlyWater)) return candidate;
      }
    }
    return new Vector3(0, 0, 0);
  }

  public Vector3 Clamp(Vector3 value)
  {
    float x = Math.Clamp(value.X, SizeX / 2 * -1, SizeX / 2);
    float y = Math.Clamp(value.Y, SizeY / 2 * -1, SizeY / 2);
    float z = value.Z;
    Vector3 newPos = new(x, y, z);
    return newPos;
  }
  public bool IsInWater(Vector3 position)
  {
    if (this == UnderWater)
    {
      return true;
    }
    else
    {
      foreach (var waterPoint in WaterPoints)
      {
        if (waterPoint.IsInRectangle(position))
        {
          return true;
        }
      }
    }
    return false;
  }

  public TreeLine? GetTreeLineAtPosition(Vector3 position)
  {
    return TreeLines.FirstOrDefault(
        treeLine => treeLine != null && treeLine.IsOnLine(position),
        null);
  }

  public bool AddItem(Item.Item item, Vector3 position)
  {
    if (GetTreeLineAtPosition(position) != null) return false;
    Items.Add(item);
    // Before the position, not after: setting the position is what clamps it, and clamping needs
    // to know which map it is being clamped to.
    item.OwnerMap = this;
    item.Position = position;
    if (Paused) item.Pause();
    return true;
  }

  /// <summary>
  /// Takes one item off this map, wherever in the list it is.
  ///
  /// RemoveAll rather than Remove: the same item can appear twice in a list written by an older
  /// build, and leaving the second copy behind gives you something lying on the ground that is
  /// also in the bag - invisible, un-poppable, and counted twice.
  /// </summary>
  public void RemoveItem(Item.Item item)
  {
    items.RemoveAll(here => ReferenceEquals(here, item));
  }

  /// <summary>
  /// Whether anything is close enough to a spot that something put there could be told apart from
  /// it. Items are heard and reached through a three by three square, so two things a tile apart
  /// are one thing to the player: only the first is ever announced or acted on.
  /// </summary>
  public bool IsFreeForItem(Vector3 position)
  {
    foreach (Item.Item item in items)
    {
      if (item?.Position is { } itemPosition && Util.IsInSquare(itemPosition, position, 1)) return false;
    }
    foreach (Beboo beboo in Beboos)
    {
      if (beboo is not null && Util.IsInSquare(beboo.Position, position, 1)) return false;
    }
    return true;
  }


  /// <summary>
  /// The nearest item you could pick up. Plain GetItemArroundPosition returns whatever happens to
  /// be first, so a snowball sharing a tile with an egg could not be reached.
  /// </summary>
  public Item.Item? GetTakableItemArroundPosition(Vector3 position)
  {
    return Items?.FirstOrDefault(item => item != null && item.IsTakable && item.Position != null
        && Util.IsInSquare(item.Position.Value, position, 1), null);
  }

  /// <summary>
  /// Everything sharing a square with a spot: the same three by three square the player hears and
  /// reaches an item through. GetItemArroundPosition answers with the first of them, which is all
  /// taking or acting on one needs, and not enough to say how many are there.
  /// </summary>
  public List<Item.Item> GetItemsArroundPosition(Vector3 position)
  {
    return Items?.FindAll(item => item != null && item.Position != null
        && Util.IsInSquare(item.Position.Value, position, 1)) ?? [];
  }

  public Item.Item? GetItemArroundPosition(Vector3 position)
  {
    return Items == null || Items.Count == 0
      ? null
      : Items.FirstOrDefault(item => item != null && item.Position != null && Util.IsInSquare(item.Position.Value, position, 1),
            null);
  }
  public List<Beboo> GetBeboosArround(Vector3 position)
  {
    return Beboos.FindAll(beboo => beboo != null && beboo.Position != null && Util.IsInSquare(beboo.Position, position, 1));
  }
  public bool IsArroundShop(Vector3 position)
  {
    return Util.IsInSquare(new Vector3(SizeX / 2, -SizeY / 2, 0), position, 1);
  }
  public bool IsArroundRaceGate(Vector3 position)
  {
    return Util.IsInSquare(new Vector3(-SizeX / 2, SizeY / 2, 0), position, 1);
  }

  public override bool Equals(object? obj)
  {
    return obj is Map map &&
           Preset == map.Preset;
  }
  public void Update()
  {
    foreach (var trelline in TreeLines.ToList())
    {
      trelline.Update();
    }
    if (TicketPopBehaviour.ItsTime())
    {
      PopTicketPack();
      TicketPopBehaviour.Done();
    }
    if (SeagullSoundBehaviour.ItsTime() && this == Beach)
    {
      TreesAndAmbientChannels.RemoveAll(channel => !channel.IsPlaying);
      var SeaguleChannel = GameHost.Current.SoundSystem.System.PlaySound(GameHost.Current.SoundSystem.SeagullStream);
      TreesAndAmbientChannels.Add(SeaguleChannel);
      SeagullSoundBehaviour.Done();
    }
    if (SnowBallPopBehaviour.ItsTime())
    {
      GrowPopulation<SnowBall>(SnowBallPopulation, () => new SnowBall());
      SnowBallPopBehaviour.Done();
    }
    if (BubblePopBehaviour.ItsTime())
    {
      // A bubble that is thinned out bursts where it floats. A snowball or a fish just is not
      // there any more: they have no sound of their own for going away.
      GrowPopulation<Bubble>(BubblePopulation, () => new Bubble(), onGone: BurstBubble);
      BubblePopBehaviour.Done();
    }
    // Every map, every frame, not only the one you are standing on: a fluffball left behind has to
    // be able to get bored and go home with nobody there to see it.
    FluffBall.WatchTheLonely(this);
    if (FluffBallPopBehaviour.ItsTime())
    {
      if (Items.FindAll(x => x is FluffBall).Count < 8)
        AddItem(new FluffBall(), GenerateRandomUnoccupedPosition());
      FluffBallPopBehaviour.Done();
    }
    if (FishSpawnBehaviour.ItsTime() && this == Beach)
    {
      // Done() used to sit inside the "there are too few" branch, so once the beach was full this
      // ran on every frame instead of every few seconds, and the first fish taken was replaced at
      // once. The timer is the timer; what the map holds is a separate question.
      GrowPopulation<Fish>(FishPopulation, () => new Fish(), onlyWater: true);
      FishSpawnBehaviour.Done();
    }
  }
  public static void CheckUnlocks(IGame game, Beboo beboo, Action<string> announce)
  {
    if (beboo.Racer || game.Map?.IsRaceMap == true) return;

    var flags = game.Save.Flags;
    if (beboo.Age >= 3 && !flags.UnlockSnowyMap)
    {
      flags.UnlockSnowyMap = true;
      flags.UnlockEggInShop = true;
      Snowy.AddItem(new Egg("none"), new(0, 0, 0));
      game.SoundSystem.System.PlaySound(game.SoundSystem.JingleComplete);
      announce(BebooText.unlocksnowy);
    }
    if (beboo.Happiness >= 8 && !flags.UnlockFluffMap)
    {
      flags.UnlockFluffMap = true;
      Fluff.AddItem(new Egg("none"), new(0, 0, 0));
      game.SoundSystem.System.PlaySound(game.SoundSystem.JingleComplete);
      announce(string.Format(BebooText.unlockfluff, beboo.Name));
    }
    if (beboo.SwimLevel >= 10 && !flags.UnlockUnderwaterMap)
    {
      flags.UnlockPerfectSwimming = true;
      flags.UnlockUnderwaterMap = true;
      flags.UnlockEggInShop = true;
      UnderWater.AddItem(new Egg("blue"), new(0, 0, 0));
      game.SoundSystem.System.PlaySound(game.SoundSystem.JingleComplete);
      announce(string.Format(BebooText.unlockswimming, beboo.Name));
    }
  }

  public bool IsUnlocked()
  {
    return (Preset == MapPreset.garden)
      || (Preset == MapPreset.underwater && GameHost.Current.Save.Flags.UnlockUnderwaterMap)
      || (Preset == MapPreset.snowy && GameHost.Current.Save.Flags.UnlockSnowyMap)
      || (Preset == MapPreset.beach && GameHost.Current.Save.Flags.UnlockBeachMap)
      || (Preset == MapPreset.fluff && GameHost.Current.Save.Flags.UnlockFluffMap
      );
  }
  public MapConnexion? GetConnexionArroundPosition(Vector3 position)
  {
    return Connexions.FirstOrDefault(connexion => connexion != null && Util.IsInSquare(connexion.Position, position, 1), null);
  }
  public override int GetHashCode()
  => Preset.GetHashCode();
}