using BebooGarden.GameCore;
using BebooGarden.Content;
using BebooGarden.GameCore.Pet;
using BebooGarden.Audio;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace BebooGarden.GameCore.Item;

public class Bubble : Item
{
  private System.Numerics.Vector3? position;
  public Bubble()
  {
    MoveBehaviour = new(1200, 1500, false);
    SlowDriftBehaviour = new(20000, 40000, false);
  }
  private System.Numerics.Vector3? Direction { get; set; }
  private TimedBehaviour MoveBehaviour { get; set; }
  private TimedBehaviour SlowDriftBehaviour { get; set; }
  public override string Name => BebooText.bubble_name;
  public override string Description => BebooText.bubble_description;
  public override System.Numerics.Vector3? Position
  {
    get => position;
    set
    {
      if (value == null)
      {
        position = value;
      }
      else
      {
        System.Numerics.Vector3 newPos = ClampToOwnMap(value.Value, out bool hitWall);
        if (hitWall)
        {
          GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.WallSound, newPos);
          Direction = null;
        }
        position = newPos;
      }
    }
  } // position null=in inventory
  // Bubbles can be caught and carried. They are waterproof, so one will sit anywhere you put it,
  // including a garden that has never seen a bubble before.
  public override bool IsTakable { get; set; } = true;
  public override bool IsWaterProof { get; set; } = true;
  public override Channel? Channel { get; set; }

  public override void Take()
  {
    // Caught, not knocked: a bubble in the bag has no drift left over to carry out of it.
    Direction = null;
    base.Take();
  }

  public override void Action()
  {
    // A bubble in the bag has no position to play from. Acting on one used to throw here, and the
    // throw took the whole update with it.
    if (Position is not { } here) return;
    GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.BubbleSounds, here);
    if (GameHost.Current.Random.Next(5) == 1)
    {
      GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.BubblePopSound, here);
      // Its own map, not the one the player happens to be standing on: popping against the wrong
      // list left a bubble in a map it no longer belonged to, silent, and impossible to pop.
      ItemRules.RemoveFromGround(this, GameHost.Current.Map);
      MoveBehaviour.Stop();
      SlowDriftBehaviour.Stop();
    }
    else Direction = Util.DIRECTIONS[GameHost.Current.Random.Next(Util.DIRECTIONS.Length)];
  }
  public override void BebooAction(Beboo beboo)
  {
    base.BebooAction(beboo);
    Action();
  }
  public override void PlaySound() { }
  public override void Pause()
  {
    base.Pause();
    MoveBehaviour.Stop();
    SlowDriftBehaviour.Stop();
  }
  public override void Unpause()
  {
    base.Unpause();
    MoveBehaviour.Start();
    SlowDriftBehaviour.Start();
  }
  public override void Update()
  {
    base.Update();
    if (MoveBehaviour.ItsTime())
    {
      if (Direction == null || Position == null) return;
      Position += Direction;
      GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.BubbleSounds, Position.Value);
      // Bubbles on the map this one is lying on, not the map the player is standing on: a bubble
      // left behind in another realm used to kick whatever was around the player instead.
      var map = OwnerMap ?? GameHost.Current.Map;
      if (map != null)
      {
        foreach (Item candidate in new List<Item>(map.Items))
        {
          if (candidate is not Bubble otherBubble || ReferenceEquals(otherBubble, this)) continue;
          if (otherBubble.Direction == null && otherBubble.Position is { } otherPosition
              && Util.IsInSquare(Position.Value, otherPosition, 1))
          {
            otherBubble.Action();
          }
        }
      }
      if (GameHost.Current.Random.Next(8) == 1) Direction = null;
      MoveBehaviour.Done();
    }
    if (SlowDriftBehaviour.ItsTime()) {
      if (Direction != null || Position == null) return;
      Direction = Util.DIRECTIONS[GameHost.Current.Random.Next(Util.DIRECTIONS.Length)];
      GameHost.Current.SoundSystem.PlaySoundAtPosition(GameHost.Current.SoundSystem.BubbleUpSound, Position.Value);
      SlowDriftBehaviour.Done();
    }
  }
}
