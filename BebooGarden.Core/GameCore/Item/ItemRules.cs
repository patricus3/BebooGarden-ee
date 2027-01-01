using System.Collections.Generic;

namespace BebooGarden.GameCore.Item;

/// <summary>
/// The rules about where an item is, kept apart from the sounds and the speaking that go with
/// picking one up.
///
/// They used to live inside <see cref="Item.Take"/>, which meant an item could only be moved by
/// running code that also plays a sound and talks - so nothing could check the rules without an
/// audio device, and the rules themselves were easy to get wrong in a way only a player would
/// notice. They are here, they are pure, and tools/GameRulesTests runs them.
/// </summary>
public static class ItemRules
{
  /// <summary>
  /// Takes an item off the ground and puts it in the bag, once.
  ///
  /// Two things were wrong when this lived in Take. It removed the item from the map the PLAYER is
  /// standing on rather than the map the item is actually lying on, so anything taken across a map
  /// boundary - or while the player's map was null - stayed on its map and was written into the
  /// save twice: once lying there, once in the bag. And nothing stopped the same item going into
  /// the bag again, so a second take on one bubble gave the bag two bubbles. That is how a bag can
  /// claim twenty bubbles that are not twenty bubbles.
  ///
  /// Returns false when the item was already in the bag and nothing was done.
  /// </summary>
  public static bool MoveToBag(Item item, World.Map? currentMap, List<Item> bag)
  {
    if (bag.Contains(item)) return false;

    RemoveFromGround(item, currentMap);
    bag.Add(item);
    return true;
  }

  /// <summary>
  /// How many of one kind of thing the bag really holds.
  ///
  /// Counted by the object, not by the line it is written on. A bag that lists the same bubble
  /// twice is holding one bubble, and a menu that counts lines tells the player twenty bubbles
  /// while eighteen are there - which is a number that reads like a bug and gives nothing to check
  /// it against. Nothing should be able to put one object in twice now, but a save written by an
  /// older build can still arrive with a duplicate, and this is what the bag menus ask.
  /// </summary>
  public static int CountInBag(IEnumerable<Item> bag, string name)
  {
    List<Item> distinct = [];
    foreach (Item item in bag)
    {
      if (item.Name != name) continue;
      bool already = false;
      foreach (Item other in distinct)
      {
        if (ReferenceEquals(other, item)) { already = true; break; }
      }
      if (!already) distinct.Add(item);
    }
    return distinct.Count;
  }

  /// <summary>
  /// Takes an item off the ground, whichever map it is really on, and leaves it belonging to no
  /// map. It does not go into the bag: a bubble that pops is gone, not collected.
  ///
  /// <paramref name="currentMap"/> is only a fallback for an item that does not know its map yet,
  /// which is what a save written by an older build can produce.
  /// </summary>
  public static void RemoveFromGround(Item item, World.Map? currentMap)
  {
    World.Map? owner = item.OwnerMap ?? currentMap;
    owner?.RemoveItem(item);
    item.OwnerMap = null;
    item.Position = null;
  }
}
