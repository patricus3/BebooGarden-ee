using BebooGarden.GameCore;
using BebooGarden.GameCore.Item;
using BebooGarden.GameCore.Pet;
using BebooGarden.GameCore.World;
using BebooGarden.MiniGames;
using BebooGarden.Minigame;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BebooGarden.Save;

/// <summary>
/// Puts a loaded save back into the world: the beboos where they were, the things on the ground,
/// the fruit that grew while you were gone.
///
/// Reading the file is only half of loading a game, and this was the other half - written into the
/// Windows Game1 and nowhere else. The Android head read the save perfectly well and then never
/// applied it, so every launch built an empty garden and every beboo appeared to have been lost.
/// The save was never the problem; nothing was reading it back.
///
/// <see cref="SaveCapture"/> is the other side of this, and the two have to agree about what is
/// worth keeping, which is a good reason for them to sit next to each other.
/// </summary>
public static class SaveRestore
{
  /// <summary>
  /// Where a brand new player is put down: a couple of steps from the egg, so the first thing they
  /// ever do is walk to it.
  /// </summary>
  private static readonly Vector3 NewGameStart = new(-2, 0, 0);

  private static readonly Vector3 FirstEggAt = new(2, 0, 0);

  public static void Apply(IGame game)
  {
    if (game.Map is null) return;

    if (game.Save.RaceScores is not null) Race.RaceScores = game.Save.RaceScores;
    Race.TotalWin = game.Save.RaceTotalWin;
    if (game.Save.LastPlayed.Date == DateTime.Today)
    {
      Competition.TodayTries = game.Save.CompetitionTries ?? [];
      // Older saves only carry the race's count.
      if (Competition.TodayTries.Count == 0 && game.Save.RaceTodayTries > 0)
        Competition.TodayTries[CompetitionType.Race] = game.Save.RaceTodayTries;
    }
    else Competition.ResetDay();

    // The bag. Windows restored this in its own content loading and Android never did, so anything
    // picked up on a phone went into a bag that was thrown away at the next launch - it looked for
    // all the world like the item had simply vanished.
    game.Inventory = game.Save.Inventory ?? [];

    // A basket with no entries at all is not the same as an empty one: the feeding menu reads every
    // species out of it, so it has to exist before anybody picks fruit.
    if (game.Save.FruitsBasket is null || game.Save.FruitsBasket.Count == 0)
    {
      game.Save.FruitsBasket = [];
      foreach (FruitSpecies species in Enum.GetValues<FruitSpecies>())
        game.Save.FruitsBasket[species] = 0;
    }

    if (game.Save.Flags.NewGame) StartFreshGarden(game);
    else RestoreGarden(game);

    RepairLeftovers(game);

    game.SoundSystem.LoadMap(game.Map);
    game.ChangeMapMusic();
    game.SoundSystem.MusicVolume = game.Save.MusicLevel ?? 1f;
    game.SoundSystem.MusicMuted = game.Save.MusicMuted;
  }

  private static void StartFreshGarden(IGame game)
  {
    game.PlayerPosition = NewGameStart;
    game.Map!.AddItem(new Egg(game.Save.FavoredColor), FirstEggAt);
  }

  /// <summary>
  /// Tidies up what older builds left in a save, so that opening one gives a sane garden.
  ///
  /// Two shapes of damage, both from taking an item off the wrong map. An item that is in the bag
  /// and still listed on a map is a ghost: every lookup skips items with no position, so it can be
  /// found by the item search, and then cannot be reached, acted on or picked up by anything. And
  /// the bag itself can hold the same object several times over, which is how twenty bubbles fit
  /// in a bag that only ever held three.
  ///
  /// Neither is the player's doing and neither is worth losing anything over: the bag keeps one of
  /// each object, and a ghost the bag does not already have goes into it rather than being thrown
  /// away.
  /// </summary>
  public static void RepairLeftovers(IGame game)
  {
    List<Item> bag = [];
    foreach (Item item in game.Inventory)
      if (!bag.Contains(item)) bag.Add(item);
    game.Inventory = bag;

    foreach (Map map in Map.Maps.Values)
    {
      foreach (Item ghost in map.Items.Where(item => item.Position is null).ToList())
      {
        map.RemoveItem(ghost);
        if (!bag.Contains(ghost)) bag.Add(ghost);
      }
    }
  }

  private static void RestoreGarden(IGame game)
  {
    game.PlayerPosition = new Vector3(0, 0, 0);

    foreach (Map map in Map.Maps.Values)
    {
      if (map.TreeLines.Count > 0)
      {
        // Fruit keeps growing while the game is closed, up to what the trees hold.
        map.TreeLines[0].SetFruitsAfterAWhile(
            game.Save.LastPlayed,
            game.Save.MapInfos.GetValueOrDefault(map.Preset, game.Save.MapInfos[0]).RemainingFruits);
      }

      map.Items = game.Save.MapInfos.TryGetValue(map.Preset, out MapInfo? info) && info is not null
          ? info.Items
          : [];

      // Old saves could contain a second copy of a garden beboo on a competition map.
      if (info is not null && !map.IsRaceMap) RestoreBeboos(game, map, info);

      if (map != game.Map)
      {
        foreach (Beboo asleep in map.Beboos) asleep.Pause();
        game.SoundSystem.Pause(map);
      }
    }
  }

  private static void RestoreBeboos(IGame game, Map map, MapInfo info)
  {
    foreach (BebooInfo saved in info.BebooInfos)
    {
      BebooType type = saved.BebooType != BebooType.Base
          ? saved.BebooType
          : game.Random.Next(2) == 1 && game.Save.FavoredColor != "none"
              ? Util.GetBebooTypeByColor(game.Save.FavoredColor)
              : Util.GetRandomBebooType();

      // LastPlayed, not now: how long it has been alone is what decides its mood, and
      // OfflineProgress slows that right down on a platform that is opened and closed all day.
      Beboo beboo = new(
          saved.Name, type, saved.Age, game.Save.LastPlayed,
          saved.Happiness, saved.Energy, saved.SwimLevel,
          racer: false, saved.Voice, saved.Trait)
      {
        KnowItsName = saved.KnowItsName || saved.Age >= 2,
        ModCreature = saved.ModCreature,
      };

      map.Beboos.Add(beboo);
    }
  }
}
