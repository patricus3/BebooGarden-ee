using Android.App;
using Android.Content;
using Android.Text;
using Android.Widget;
using BebooGarden.Content;
using BebooGarden.GameCore;
using BebooGarden.GameCore.Pet;
using BebooGarden.GameCore.Speech;
using BebooGarden.MiniGames;
using BebooGarden.Minigame;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BebooGarden.Droid;

/// <summary>
/// The phone's <see cref="IGameUi"/>.
///
/// Where the Windows head draws these with Myra widgets that exist only to carry screen-reader
/// focus, this uses real Android dialogs. That is the point of doing it natively: TalkBack already
/// knows how to read an AlertDialog and its list, in the player's own voice, at their own rate, on
/// their braille display, and none of that had to be built again.
///
/// The wording is the shared BebooText, so every translation the desktop has, the phone has.
/// </summary>
public sealed class AndroidGameUi : IGameUi
{
  private readonly Func<Activity?> _activity;

  public AndroidGameUi(Func<Activity?> activity) => _activity = activity;

  /// <summary>
  /// Not built on this head yet. Said out loud rather than passed over in silence: on a game
  /// played by ear those are the same thing, and one of them is a bug report.
  /// </summary>
  public void ShowShop() => Voice.Current.Say(
      $"{BebooText.shop}. Not on the phone yet.", interrupt: true);

  /// <summary>The opening sequence. See <see cref="AndroidWelcome"/>.</summary>
  public void ShowWelcome()
  {
    Activity? activity = _activity();
    if (activity is null) return;
    new AndroidWelcome(activity).Run();
  }

  /// <summary>
  /// A beboo has hatched: say which colour came out of the shell - the one moment the player is
  /// told - and then ask for a name, exactly as NewBebooScene does.
  /// </summary>
  public void ShowNewBeboo(Beboo beboo)
  {
    string colorLine = "";
    string? color = Util.ColorOfBebooType(beboo.BebooType);
    if (color != null)
      colorLine = string.Format(BebooText.ui_hatchcolor, Util.LocalizedColor(color)) + " ";

    Voice.Current.Say(colorLine + BebooText.ui_letsname, interrupt: true);
    AskForName(beboo);
  }

  private void AskForName(Beboo beboo)
  {
    Activity? activity = _activity();
    if (activity is null) return;

    activity.RunOnUiThread(() =>
    {
      var input = new EditText(activity)
      {
        Hint = BebooText.ui_bebooname,
        ContentDescription = BebooText.ui_bebooname,
      };
      input.SetSingleLine(true);
      input.SetFilters([new InputFilterLengthFilter(12)]);

      new AlertDialog.Builder(activity)
          .SetTitle(BebooText.ui_bebooname)!
          .SetView(input)!
          .SetPositiveButton(Android.Resource.String.Ok, (_, _) =>
          {
            string name = input.Text?.Trim() ?? "";
            if (name.Length == 0) return;
            beboo.Name = name;
            if (!GameHost.Current.Save.Flags.TipsShown)
            {
              Voice.Current.Say(string.Format(Controls.QuickTips, name));
              GameHost.Current.Save.Flags.TipsShown = true;
            }
          })!
          .SetCancelable(false)!
          .Show();
    });
  }

  /// <summary>
  /// The podium. Spoken rather than drawn - on Windows this is a panel whose text only the screen
  /// reader ever reads, so there is nothing to lose by saying it directly.
  /// </summary>
  public void ShowRaceResult(
      (int, double) third,
      (int, double) second,
      (int, double) first,
      Beboo mainBeboo,
      RaceType raceType)
  {
    var beboos = GameHost.Current.Map?.Beboos;
    string NameAt(int index) =>
        beboos is not null && index >= 0 && index < beboos.Count ? beboos[index].Name : mainBeboo.Name;

    if (third.Item1 >= 0)
      Voice.Current.Say(string.Format(BebooText.race_third, NameAt(third.Item1)), interrupt: true);
    if (second.Item1 >= 0)
      Voice.Current.Say(string.Format(BebooText.race_second, NameAt(second.Item1), second.Item2));
    if (first.Item1 >= 0)
      Voice.Current.Say(string.Format(BebooText.race_first, NameAt(first.Item1), first.Item2));

    // The spoken result has no scene to return the player from the track, unlike Windows.
    var game = GameHost.Current;
    if (beboos is not null)
    {
      foreach (Beboo beboo in beboos)
        if (beboo.Racer) beboo.Pause();
      beboos.Clear();
    }
    game.LoadBackedMap();
    mainBeboo.Position = new(0, 0, 0);
    mainBeboo.Destination = mainBeboo.Position;
    game.PlayerPosition = mainBeboo.Position;
    game.SoundSystem.MovePlayerTo(game.PlayerPosition);
    game.ChangeMapMusic();
    if (first.Item1 == 0)
    {
      game.GainTicket(raceType == RaceType.Snowy ? 3 : 2);
      Race.TotalWin++;
      mainBeboo.Happiness += 2;
      mainBeboo.Energy -= 1;
    }
    else
    {
      mainBeboo.Happiness--;
      mainBeboo.Energy -= 2;
    }
    Competition.IsRunning = false;
  }

  public void Choose<T>(
      string title,
      Dictionary<string, T> choices,
      Action<T?> onChosen,
      bool allowCancel = true)
  {
    Activity? activity = _activity();
    if (activity is null)
    {
      onChosen(default);
      return;
    }

    string[] labels = [.. choices.Keys];
    T[] values = [.. choices.Values];

    AudioMenu.Show(
        activity,
        title,
        labels,
        i => OnGameThread(() => onChosen(values[i])),
        allowCancel ? () => OnGameThread(() => onChosen(default)) : null);
  }

  /// <summary>
  /// Answers come back on the UI thread, and what the game does with them may block on a sound.
  /// </summary>
  private static void OnGameThread(Action work)
  {
    if (GameHost.Current is AndroidGame game) game.Post(work);
    else work();
  }

  private sealed class CancelListener(Action onCancel)
      : Java.Lang.Object, IDialogInterfaceOnCancelListener
  {
    public void OnCancel(IDialogInterface? dialog) => onCancel();
  }
}
