using System;

namespace BebooGarden.GameCore.World;

/// <summary>
/// How many of one kind of thing a map should be growing, and how that number wanders.
///
/// It used to be a fixed ceiling: every ten to fifteen seconds the map added one bubble until it
/// held fifteen, and then the number sat there until the player took some. A realm that is
/// supposed to be alive cannot have a number that never moves. This holds a target instead, which
/// drifts inside a band and now and then spurts above it, so a realm reads as something growing
/// rather than a shelf being restocked.
///
/// The rules live here, away from the map and the sound system, so tools/GameRulesTests can run
/// thousands of cycles with no window open and check the bounds still hold.
/// </summary>
public sealed class PopulationTarget
{
  /// <summary>The lowest and the highest number of them a map normally holds.</summary>
  public int Low { get; }
  public int High { get; }

  /// <summary>The most a spurt may push the target to, before it has to come back down.</summary>
  public int Cap { get; }

  /// <summary>What the map is aiming for right now.</summary>
  public int Target { get; private set; }

  private readonly int _spurtOneIn;
  private readonly int _spurtMin;
  private readonly int _spurtMax;
  private readonly int _spurtAddMin;
  private readonly int _spurtAddMax;
  private readonly int _settleMin;
  private readonly int _settleMax;
  private readonly int _drift;

  /// <param name="start">What the map aims for before anything has happened.</param>
  /// <param name="low">The bottom of the band the target normally moves in.</param>
  /// <param name="high">The top of that band.</param>
  /// <param name="cap">The most a spurt can reach. Above <paramref name="high"/>, it only comes down.</param>
  /// <param name="spurtOneIn">One cycle in this many is a spurt instead of a drift.</param>
  /// <param name="spurtMin">Smallest jump a spurt adds to the target.</param>
  /// <param name="spurtMax">Largest jump a spurt adds to the target.</param>
  /// <param name="spurtAddMin">Fewest that may appear at once in a spurt cycle.</param>
  /// <param name="spurtAddMax">Most that may appear at once in a spurt cycle.</param>
  /// <param name="settleMin">Smallest step back down while the target is above the band.</param>
  /// <param name="settleMax">Largest step back down while the target is above the band.</param>
  /// <param name="drift">How far a normal cycle may move the target inside the band.</param>
  public PopulationTarget(int start, int low, int high, int cap, int spurtOneIn,
      int spurtMin, int spurtMax, int spurtAddMin, int spurtAddMax,
      int settleMin, int settleMax, int drift = 2)
  {
    Low = low;
    High = high;
    Cap = cap;
    Target = Math.Clamp(start, low, cap);
    _spurtOneIn = Math.Max(1, spurtOneIn);
    _spurtMin = spurtMin;
    _spurtMax = Math.Max(spurtMin, spurtMax);
    _spurtAddMin = spurtAddMin;
    _spurtAddMax = Math.Max(spurtAddMin, spurtAddMax);
    _settleMin = settleMin;
    _settleMax = Math.Max(settleMin, settleMax);
    _drift = Math.Max(0, drift);
  }

  /// <summary>
  /// Moves the target on by one replenish cycle, and says how many may appear at once this time.
  ///
  /// One normally. More during a spurt, so that a spurt is something a player notices happening
  /// rather than something that trickles in over the next half minute and looks like nothing.
  /// </summary>
  public int NextCycle(Random random)
  {
    if (random.Next(_spurtOneIn) == 0)
    {
      Target = Math.Min(Cap, Target + random.Next(_spurtMin, _spurtMax + 1));
      return random.Next(_spurtAddMin, _spurtAddMax + 1);
    }

    if (Target > High)
    {
      // Above the band it always comes down, and by more than a drift would move it, so a spurt
      // thins out over the next few cycles instead of becoming the new normal.
      Target = Math.Max(Low, Target - random.Next(_settleMin, _settleMax + 1));
      return 1;
    }

    Target = Math.Clamp(Target + random.Next(-_drift, _drift + 1), Low, High);
    return 1;
  }
}
