using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using BebooGarden.GameCore;
using BebooGarden.GameCore.Pet;
using BebooGarden.GameCore.World;
using BebooGarden.Audio;


using Timer = System.Timers.Timer;

namespace BebooGarden;

public class SoundSystem
{
  /// <summary>Where the sounds are. See <see cref="GamePaths.ContentRoot"/>.</summary>
  public static string CONTENTFOLDER => GamePaths.ContentRoot;
  public const string BEBOOSOUNDSFOLDER = "sounds/beboo/";
  private readonly Timer _ambiTimer;
  private readonly object _ambiGate = new();
  private bool _ambiEnabled, _closed;
  private Sound _grassAmbience;
  private readonly List<Task> Tasks = new();
  public Vector3 Up = new(0, 0, 1), Forward = new(0, 1, 0);

  public SoundSystem(float initialVolume = 0.5f)
  {
    //Creates the FmodSystem object
    System = Fmod.CreateSystem();
    //System object Initialization
    System.Init(4095, InitFlags._3D_RightHanded | InitFlags.Vol0_Becomes_Virtual);
    AdvancedSettings advancedSettings = new()
    {
      Vol0VirtualVol = 0.01f
    };
    System.SetAdvancedSettings(advancedSettings);
    System.Set3DSettings(1.0f, 1.0f, 1.0f);
    Volume = initialVolume;
    //Set the distance Units (Meters/Feet etc)
    System.Set3DListenerAttributes(0, new Vector3(0, 0, 0), default, Forward, Up);
    _ambiTimer = new Timer(2000) { AutoReset = false };
    _ambiTimer.Elapsed += onAmbiTimer;
  }

  public FmodSystem System { get; }
  public List<Sound> AmbiSounds { get; set; } = new();

  public float Volume
  {
    get => System.MasterSoundGroup.GetValueOrDefault().Volume;
    set => System.MasterSoundGroup.GetValueOrDefault().Volume = Math.Clamp(value, 0f, 1f);
  }

  /// <summary>What the track playing now asked to be played at. See <see cref="MusicVolume"/>.</summary>
  private float _musicTrackVolume = 0.5f;
  private float _musicVolume = 1f;
  private bool _musicMuted;

  /// <summary>
  /// The player's music setting, from 0 to 1. Every track asks for its own volume - the sad music
  /// is deliberately faint, the fluff's deliberately less so - which is why this scales what the
  /// track wants instead of replacing it. Replacing it is what the setting used to do, and it was
  /// undone by the next change of map, which is why the music keys appeared to do nothing.
  /// </summary>
  public float MusicVolume
  {
    get => _musicVolume;
    set
    {
      _musicVolume = Math.Clamp(value, 0f, 1f);
      ApplyMusicVolume();
    }
  }

  public bool MusicMuted
  {
    get => _musicMuted;
    set
    {
      _musicMuted = value;
      // A channel whose sound has ended is no longer a channel, and asking it anything throws.
      try { if (Music != null) Music.Mute = value; }
      catch (FmodException) { }
    }
  }

  private void ApplyMusicVolume()
  {
    try { if (Music != null) Music.Volume = _musicTrackVolume * _musicVolume; }
    catch (FmodException) { }
  }

  public Dictionary<string, List<Sound>> BebooCuteSounds { get; private set; }
  public Dictionary<string, List<Sound>> BebooSleepSounds { get; }
  public Dictionary<string, List<Sound>> BebooYawningSounds { get; private set; }
  public List<Sound> BebooChewSounds { get; private set; }
  public Sound WhistleSound { get; set; }
  public Sound Whistle2Sound { get; private set; }
  public Sound CursorSound { get; private set; }
  public Sound WaterCursorSound { get; private set; }
  public Sound TreesShakeSound { get; private set; }
  public Sound WallSound { get; private set; }
  public Dictionary<string, List<Sound>> BebooSleepingSounds { get; private set; }
  public Sound BebooStepSound { get; private set; }
  public Sound BebooStepWaterSound { get; private set; }
  public Sound BebooStepSnowSound { get; private set; }
  public Sound BebooStepSlipSound { get; set; }
  public Sound BebooScreamSound { get; private set; }


  /// <summary>
  /// The base voice's crying, and nothing else's.
  ///
  /// Kept because mods may use it, but the game does not any more. Passing it to PlayBebooSound
  /// hands over a plain list, which skips the per-voice lookup entirely - so every creature wailed
  /// in the base voice even when it had crying of its own. Pass BebooCrySounds instead: that falls
  /// back to base for anything without its own, which is all this was ever wanted for.
  /// </summary>
  public List<Sound> BebooWailSounds => BebooCrySounds[BebooType.Base.ToString()];
  public Sound ItemPutSound { get; private set; }
  public Sound ItemTakeSound { get; private set; }
  public Sound ItemPutWaterSound { get; private set; }
  public Sound ItemDuckSound { get; private set; }
  public Sound ItemRubberRingSound { get; private set; }
  public Sound ItemTicketPackSound { get; private set; }
  public Sound ItemSnowBallKickSound { get; private set; }
  public List<Sound> EggKrakSounds { get; private set; }
  public Sound GrassSound { get; private set; }
  public Sound UnderWaterSound { get; private set; }
  public Sound ColdWindSound { get; private set; }
  public Sound MenuBipSound { get; private set; }
  public Sound MenuKeySound { get; private set; }
  public Sound MenuKeyDeleteSound { get; private set; }
  public Sound MenuKeyFullSound { get; private set; }
  public Sound MenuBackSound { get; private set; }
  public Sound WarningSound { get; private set; }
  public Sound MenuOkSound { get; private set; }
  public Sound MenuOk2Sound { get; private set; }
  public SoundHandle SeagullStream { get; private set; }
  public Sound LagoonWaterSound { get; private set; }
  public SoundHandle SeaWaterSound { get; private set; }
  public Sound TreeWindSound { get; private set; }
  public Sound JingleComplete { get; private set; }
  public Sound JingleStar { get; private set; }
  public Dictionary<string, List<Sound>> BebooYumySounds { get; private set; }
  private SortedDictionary<FruitSpecies, Sound> FruitsSounds { get; set; }
  public Sound WelcomeMusicStream { get; private set; }
  public Sound NeutralMusicStream { get; private set; }
  public Channel? Music { get; private set; }
  public Sound SadMusicStream { get; private set; }
  public Sound ShopMusicStream { get; private set; }
  public Sound SnowyMusicStream { get; private set; }
  public Sound UnderWaterMusicStream { get; private set; }
  public Sound BeachMusicStream { get; private set; }
  public Sound CityMusicStream { get; private set; }
  public Sound FluffMusicStream { get; private set; }
  public List<Sound> FluffBallHugSounds { get; private set; }
  public List<Sound> FluffBallMurmurSounds { get; private set; }
  public Sound RaceMusicStream { get; private set; }
  public Sound RaceLolMusicStream { get; private set; }
  public Sound RaceStopSound { get; private set; }
  public Sound RaceGoodSound { get; private set; }
  public Sound RaceBadSound { get; private set; }
  public List<Sound> BebooPetSound { get; private set; }
  public Dictionary<string, List<Sound>> BebooCrySounds { get; private set; }
  public Dictionary<string, List<Sound>> BebooDelightSounds { get; private set; }
  public Sound JingleStar2 { get; private set; }
  public Sound JingleWaw { get; private set; }
  public Sound JingleLittleStar { get; private set; }
  public Sound UpSound { get; private set; }
  public Sound DownSound { get; private set; }
  public Sound ShopSound { get; private set; }
  public Dictionary<BebooType, Sound> CinematicsHatch { get; private set; } = new();
  public Sound CinematicElevator { get; private set; }
  public Sound CinematicRaceStart { get; private set; }
  public Sound CinematicRaceEnd { get; private set; }
  public Dictionary<string, List<Sound>> BebooFunSounds { get; private set; }
  public List<Sound> BoingSounds { get; private set; }
  public List<Sound> BubbleSounds { get; private set; }
  public Sound BubblePopSound { get; private set; }
  public Sound BubbleUpSound { get; private set; }
  public Sound FishMoveSound { get; private set; }
  public Sound FishFleeSound { get; private set; }
  public Sound ItemChestSound { get; private set; }
  public Sound ItemChestOpenSound { get; private set; }
  public Sound ItemChestCloseSound { get; private set; }
  public Dictionary<string, List<Sound>> BebooSurpriseSounds { get; private set; }
  public Dictionary<string, List<Sound>> BebooInteractSounds { get; private set; }
  public Dictionary<string, List<Sound>> BebooAngrySounds { get; private set; }
  public Dictionary<string, List<Sound>> BebooSongSounds { get; private set; }

  private void LoadSoundsInList(string[] files, List<Sound> sounds, string prefixe = "")
  {
    foreach (string file in files)
    {
      Sound sound = System.CreateSound(CONTENTFOLDER + prefixe + file,
          Mode._3D | Mode._3D_LinearSquareRolloff);
      sounds.Add(sound);
    }
  }

  private Dictionary<string, List<Sound>> LoadBebooSoundsInList(string folder)
  {
    Dictionary<string, List<Sound>> dict = new();
    foreach (BebooType bebooType in Enum.GetValues(typeof(BebooType)))
      dict[bebooType.ToString()] = LoadVoiceFolder(
          Path.Combine(CONTENTFOLDER, BEBOOSOUNDSFOLDER, bebooType.ToString(), folder));
    // Every discovered mod, enabled or not: a creature you already own keeps its voice while its
    // mod is switched off, and its mod cannot be switched off while you own it.
    foreach (Modding.ModCreature creature in Modding.ModManager.AllCreatures)
      dict[creature.Id] = LoadVoiceFolder(Path.Combine(creature.VoiceFolder, folder));
    return dict;
  }

  /// <summary>
  /// Loads one category folder of one voice. A missing or unreadable folder gives an empty list,
  /// which sends that category back to the base voice rather than anywhere near a crash: mod files
  /// are somebody else's, and they should not be able to stop the game starting.
  /// </summary>
  private List<Sound> LoadVoiceFolder(string path)
  {
    List<Sound> sounds = [];
    // Case-insensitively, because the voice folders are named after the BebooType enum and do not
    // all match its capitals - "base" and "green" against Base and Green. Windows never noticed;
    // Android left most beboos mute, and silently, since a missing folder is tolerated for mods.
    string? resolved = ContentPath.ResolveDirectory(path);
    if (resolved is null) return sounds;
    foreach (string file in Directory.GetFiles(resolved))
    {
      try
      {
        sounds.Add(System.CreateSound(file, Mode._3D | Mode._3D_LinearSquareRolloff));
      }
      catch (Exception)
      {
        // Not something the audio engine can read. Skip the file, keep the rest of the voice.
      }
    }
    return sounds;
  }
  public void LoadMainScreen()
  {
    NeutralMusicStream = System.CreateStream(CONTENTFOLDER + "music/Neutral.mp3", Mode.Loop_Normal);
    SadMusicStream = System.CreateStream(CONTENTFOLDER + "music/Depressed.mp3", Mode.Loop_Normal);
    ShopMusicStream = System.CreateStream(CONTENTFOLDER + "music/Boutique.mp3", Mode.Loop_Normal);
    SnowyMusicStream = System.CreateStream(CONTENTFOLDER + "music/snowy.mp3", Mode.Loop_Normal);
    UnderWaterMusicStream = System.CreateStream(CONTENTFOLDER + "music/Aquatic.mp3", Mode.Loop_Normal);
    BeachMusicStream = System.CreateStream(CONTENTFOLDER + "music/WhiteCity.mp3", Mode.Loop_Normal);
    CityMusicStream = System.CreateStream(CONTENTFOLDER + "music/city.mp3", Mode.Loop_Normal);
    FluffMusicStream = System.CreateStream(CONTENTFOLDER + "music/Hero.mp3", Mode.Loop_Normal);
    LoadRace();
    // Scheduled as individual calls, not permanent loops that accumulate on the beach.
    SeagullStream = System.CreateStream(CONTENTFOLDER + "sounds/beach/seagull.wav");
    LagoonWaterSound = System.CreateStream(CONTENTFOLDER + "sounds/WaterCalmWide.wav",
        Mode.Loop_Normal | Mode._3D | Mode._3D_InverseTaperedRolloff);
    SeaWaterSound = System.CreateStream(CONTENTFOLDER + "sounds/beach/waves_2.mp3",
        Mode.Loop_Normal | Mode._3D | Mode._3D_InverseTaperedRolloff);
    TreeWindSound = System.CreateStream(CONTENTFOLDER + "sounds/Wind_Trees_Cattails_Fienup_001.mp3",
        Mode.Loop_Normal | Mode._3D | Mode._3D_InverseTaperedRolloff);
    JingleComplete = System.CreateStream(CONTENTFOLDER + "music/coplete.wav");
    JingleStar = System.CreateStream(CONTENTFOLDER + "music/star.wav");
    JingleStar2 = System.CreateStream(CONTENTFOLDER + "music/star2.wav");
    JingleWaw = System.CreateStream(CONTENTFOLDER + "music/waw.wav");
    JingleLittleStar = System.CreateStream(CONTENTFOLDER + "music/LittleStar.wav");
    UpSound = System.CreateStream(CONTENTFOLDER + "sounds/menu/up.wav");
    DownSound = System.CreateStream(CONTENTFOLDER + "sounds/menu/down.wav");
    BebooCuteSounds = LoadBebooSoundsInList("cute/");
    BebooYawningSounds = LoadBebooSoundsInList("yawn/");
    BebooSleepingSounds = LoadBebooSoundsInList("sleep/");
    BebooChewSounds = new List<Sound>();
    LoadSoundsInList(["crunch.wav", "crunch2.wav", "EatingApple.wav"], BebooChewSounds, BEBOOSOUNDSFOLDER);
    BebooYumySounds = LoadBebooSoundsInList("yumy/");
    BebooDelightSounds = LoadBebooSoundsInList("pet/");
    BebooPetSound = new List<Sound>();
    LoadSoundsInList(["pet.wav", "pet2.wav"], BebooPetSound, "sounds/character/");
    BebooCrySounds = LoadBebooSoundsInList("cry/");
    BebooSurpriseSounds = LoadBebooSoundsInList("surprise/");
    BebooInteractSounds = LoadBebooSoundsInList("inter/");
    BebooAngrySounds = LoadBebooSoundsInList("angry/");
    BebooFunSounds = LoadBebooSoundsInList("fun/");
    BebooSongSounds = LoadBebooSoundsInList("song/");
    WhistleSound = System.CreateSound(CONTENTFOLDER + "sounds/character/se_sys_whistle_1p.wav", Mode.Unique);
    Whistle2Sound = System.CreateSound(CONTENTFOLDER + "sounds/character/se_sys_whistle_2p.wav", Mode.Unique);
    CursorSound = System.CreateSound(CONTENTFOLDER + "sounds/character/cursor.wav", Mode.Unique);
    WaterCursorSound = System.CreateSound(CONTENTFOLDER + "sounds/character/watercursor.wav", Mode.Unique);
    TreesShakeSound = System.CreateSound(CONTENTFOLDER + "sounds/character/Tree_Shake.wav");
    FruitsSounds = new SortedDictionary<FruitSpecies, Sound>
    {
      [FruitSpecies.Normal] = System.CreateSound(CONTENTFOLDER + "sounds/character/fruit.wav", Mode.Unique),
      [FruitSpecies.Energetic] = JingleLittleStar
    };
    WallSound = System.CreateSound(CONTENTFOLDER + "sounds/wall.wav", Mode._3D | Mode._3D_InverseTaperedRolloff);
    BebooStepSound = System.CreateSound(CONTENTFOLDER + "sounds/beboo/step.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    BebooStepWaterSound = System.CreateSound(CONTENTFOLDER + "sounds/bubble4.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    BebooStepSnowSound = System.CreateSound(CONTENTFOLDER + "sounds/snow/step.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    BebooStepSlipSound = System.CreateSound(CONTENTFOLDER + "sounds/slip.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    BebooScreamSound = System.CreateSound(CONTENTFOLDER + "sounds/beboo/cri.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    LoadHatchCinematics();
    CinematicElevator = System.CreateStream(CONTENTFOLDER + "cinematic/elevator.mp3");
    CinematicRaceStart = System.CreateStream(CONTENTFOLDER + "cinematic/race.mp3");
    CinematicRaceEnd = System.CreateStream(CONTENTFOLDER + "cinematic/Return.mp3");
    LoadItemSound();
    // A fluffball is fabric before it is anything else, so both its noises are built on real
    // blanket rustle. The hug gets a little squeak mixed in so it reads as a hug and not as
    // somebody folding laundry.
    FluffBallHugSounds = [];
    LoadSoundsInList(["blanket-movement-2.wav", "blanket-movement-4.wav", "blanket-movement-6.wav"],
        FluffBallHugSounds, "sounds/fluff/");
    LoadSoundsInList(["cute.wav"], FluffBallHugSounds, "sounds/");
    LoadSoundsInList(["Ftr_Rubberduck_On_1.wav", "Ftr_Rubberduck_On_2.wav"], FluffBallHugSounds,
        "sounds/character/");
    FluffBallMurmurSounds = [];
    LoadSoundsInList(["blanket-movement-1.wav", "blanket-movement-3.wav", "blanket-movement-5.wav"],
        FluffBallMurmurSounds, "sounds/fluff/");
    GrassSound = System.CreateSound(CONTENTFOLDER + "sounds/grass_rustle.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ColdWindSound = System.CreateSound(CONTENTFOLDER + "sounds/snow/winter_day.wav",
    Mode.Loop_Normal | Mode.Unique);
    UnderWaterSound = System.CreateSound(CONTENTFOLDER + "sounds/underwater_ambience.ogg",
        Mode.Loop_Normal | Mode.Unique);
    LoadMenuSounds();
    System.SetReverbProperties(1, Preset.Off);
  }

  private void LoadHatchCinematics()
  {
    CinematicsHatch[BebooType.Green] = System.CreateStream(CONTENTFOLDER + "cinematic/hatch_Green.wav");
    CinematicsHatch[BebooType.Pink] = System.CreateStream(CONTENTFOLDER + "cinematic/hatch_Pink.wav");
    CinematicsHatch[BebooType.Base] = System.CreateStream(CONTENTFOLDER + "cinematic/hatch.wav");
  }

  private void LoadRace()
  {
    RaceMusicStream = System.CreateStream(CONTENTFOLDER + "music/race.mp3", Mode.Loop_Normal);
    RaceLolMusicStream = System.CreateStream(CONTENTFOLDER + "music/race2.mp3", Mode.Loop_Normal);
    RaceStopSound = System.CreateSound(CONTENTFOLDER + "sounds/race/stop.mp3",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    RaceGoodSound = System.CreateSound(CONTENTFOLDER + "sounds/race/good.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
    RaceBadSound = System.CreateSound(CONTENTFOLDER + "sounds/race/bad.wav",
        Mode._3D | Mode._3D_LinearSquareRolloff);
  }

  private void LoadItemSound()
  {
    ItemPutSound = System.CreateSound(CONTENTFOLDER + "sounds/character/item.wav", Mode.Unique);
    ItemTakeSound = System.CreateSound(CONTENTFOLDER + "sounds/pwik.wav", Mode.Unique);
    ItemPutWaterSound = System.CreateSound(CONTENTFOLDER + "sounds/character/itemwaterfall.wav", Mode.Unique);
    ItemDuckSound = System.CreateSound(CONTENTFOLDER + "sounds/kwak.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ItemRubberRingSound = System.CreateSound(CONTENTFOLDER + "sounds/rubberring.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ItemTicketPackSound = System.CreateSound(CONTENTFOLDER + "sounds/ticket.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ItemSnowBallKickSound = System.CreateSound(CONTENTFOLDER + "sounds/character/snowballkick.wav", Mode._3D | Mode._3D_LinearSquareRolloff);
    EggKrakSounds = [];
    LoadSoundsInList(["krak.wav", "krak2.wav"], EggKrakSounds, "sounds/egg/");
    BoingSounds = new List<Sound>();
    LoadSoundsInList(["boing2.wav", "boing.wav"], BoingSounds, "sounds/");
    BubbleSounds = new List<Sound>();
    LoadSoundsInList(["bubble.wav", "bubble2.wav", "bubble3.wav"], BubbleSounds, "sounds/");
    BubblePopSound = System.CreateSound(CONTENTFOLDER + "sounds/bubblepop.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    BubbleUpSound = System.CreateSound(CONTENTFOLDER + "sounds/bubbleup.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    FishFleeSound = System.CreateSound(CONTENTFOLDER + "sounds/fish/Shellfish_Asari_Escape00.wav", Mode._3D | Mode._3D_LinearSquareRolloff);
    FishMoveSound = System.CreateSound(CONTENTFOLDER + "sounds/fish/Fish_Struggle_S.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Loop_Normal);
    ItemChestSound = System.CreateSound(CONTENTFOLDER + "sounds/chest.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ItemChestOpenSound = System.CreateSound(CONTENTFOLDER + "sounds/chestopen.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
    ItemChestCloseSound = System.CreateSound(CONTENTFOLDER + "sounds/chestclose.wav", Mode._3D | Mode._3D_LinearSquareRolloff | Mode.Unique);
  }

  public void LoadMenuSounds()
  {
    MenuBipSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/boup.wav", Mode.Unique);
    MenuOkSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/ok.wav", Mode.Unique);
    MenuOk2Sound = System.CreateSound(CONTENTFOLDER + "sounds/menu/ok2.wav", Mode.Unique);
    MenuKeySound = System.CreateSound(CONTENTFOLDER + "sounds/menu/key.wav", Mode.Unique);
    MenuKeyDeleteSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/keydelete.wav", Mode.Unique);
    MenuKeyFullSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/keyfull.wav", Mode.Unique);
    MenuBackSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/return.wav", Mode.Unique);
    WarningSound = System.CreateSound(CONTENTFOLDER + "sounds/menu/warn.wav", Mode.Unique);
    ShopSound = System.CreateStream(CONTENTFOLDER + "sounds/menu/shop.wav");
  }

  public void LoadMap(Map map)
  {
    if (map == Map.UnderWater)
    {
      map.WaterPoints.ForEach(w => w.Channel?.Stop());
    }
    else
    {
      foreach (var wp in map.WaterPoints)
      {
        Channel waterChannel;
        switch (wp.Preset)
        {
          case WaterPreset.Lagoon:
            waterChannel = System.PlaySound(LagoonWaterSound, paused: true)!;
            waterChannel.SetLoopPoints(TimeUnit.MS, 2780, TimeUnit.MS, 17796);
            waterChannel.Set3DAttributes(wp.TopLeftPoint + new Vector3(0, 0, 10), default, default);
            waterChannel.Set3DMinMaxDistance(30f, 35f);
            waterChannel.Volume = 0.1f;
            break;
          case WaterPreset.Sea:
            waterChannel = System.PlaySound(SeaWaterSound, paused: true)!;
            //waterChannel.SetLoopPoints(TimeUnit.MS, 1961541, TimeUnit.MS, 11889193);
            waterChannel.Set3DAttributes(wp.TopLeftPoint + new Vector3(0, 0, 0), default, default);
            waterChannel.Set3DMinMaxDistance(0f, 100f);
            waterChannel.Volume = 0.5f;
            break;
          default:
            continue;
        }
        waterChannel.Set3DMinMaxDistance(30f, 35f);
        waterChannel.Paused = false;
        try
        {
          wp.Channel?.Stop();
        }
        catch { }
        wp.Channel = waterChannel;
      }
    }
    if (map.TreeLines.Count > 0)
    {
      Channel treeChannel = System.PlaySound(TreeWindSound, paused: true)!;
      treeChannel.SetLoopPoints(TimeUnit.PCM, 668725, TimeUnit.PCM, 2961327);
      Vector2 treePosVector2 = map.TreeLines[0].X;
      Vector3 treePosVector3 = new(treePosVector2.X, treePosVector2.Y, 10);
      treeChannel.Set3DAttributes(treePosVector3, default, default);
      treeChannel.Set3DMinMaxDistance(80f, 80f);
      treeChannel.Set3DConeSettings(200, 2001, 0.3f);
      treeChannel.Set3DConeOrientation(new Vector3(1, 0, 0));
      treeChannel.Volume = 0.2f;
      treeChannel.Paused = false;
      foreach (Channel previous in map.TreesAndAmbientChannels) previous.Stop();
      map.TreesAndAmbientChannels.Clear();
      map.TreesAndAmbientChannels.Add(treeChannel);
    }
    map.BackgroundChannel?.Stop();
    switch (map.Preset)
    {
      case MapPreset.garden:
        if (!_grassAmbience.HasHandle)
          _grassAmbience = System.CreateStream(CONTENTFOLDER + "sounds/Grass_Shake.wav", Mode.Loop_Normal);
        map.BackgroundChannel = System.PlaySound(_grassAmbience, paused: true)!;
        map.BackgroundChannel.SetLoopPoints(TimeUnit.MS, 678, TimeUnit.MS, 6007);
        map.BackgroundChannel.Volume = 0.5f;
        map.BackgroundChannel.Paused = false;
        LoadAmbiSounds();
        break;
      case MapPreset.snowy:
        map.BackgroundChannel = System.PlaySound(ColdWindSound, paused: false)!;
        map.BackgroundChannel.Volume = 1f;
        DisableAmbiTimer();
        break;
      case MapPreset.underwater:
        map.BackgroundChannel = System.PlaySound(UnderWaterSound, paused: true)!;
        map.BackgroundChannel.SetLoopPoints(TimeUnit.PCM, 85488, TimeUnit.PCM, 1265135);
        map.BackgroundChannel.Volume = 0.5f;
        map.BackgroundChannel.Paused = false;
        DisableAmbiTimer();
        break;
    }
    foreach (GameCore.Item.Item item in map.Items) item.Unpause();
    foreach (Beboo beboo in map.Beboos) beboo.Unpause();
    System.SetReverbProperties(1, map.ReverbPreset);
  }

  public void LoadAmbiSounds()
  {
    string? birds = ContentPath.ResolveDirectory(CONTENTFOLDER + "sounds/birds/");
    string[] files = birds is null ? [] : Directory.GetFiles(birds, "*.*");
    if (AmbiSounds.Count == 0)
      foreach (string file in files)
        AmbiSounds.Add(System.CreateSound(file, Mode._3D | Mode._3D_LinearSquareRolloff));

    EnableAmbiTimer();
  }

  private void onAmbiTimer(object? sender, ElapsedEventArgs e)
  {
    lock (_ambiGate)
    {
      if (_closed || !_ambiEnabled || AmbiSounds.Count == 0) return;
      Sound sound = AmbiSounds[GameHost.Current.Random.Next(AmbiSounds.Count)];
      Channel channel = System.PlaySound(sound, paused: true);
      channel.Set3DAttributes(new Vector3(GameHost.Current.Random.Next(-20, 20), GameHost.Current.Random.Next(-20, 20), 5f), default);
      channel.Set3DMinMaxDistance(0, 35);
      channel.Paused = false;
      _ambiTimer.Interval = GameHost.Current.Random.Next(4000, 8000);
      _ambiTimer.Start();
    }
  }

  public void PlayQueue(Sound sound, bool queued = true)
  {
    if (queued)
      Tasks.Add(Task.Factory.StartNew(() =>
      {
        int real;
        do
        {
          System.GetChannelsPlaying(out _, out real);
          if (real > 2) Thread.Sleep(5);
        } while (real > 2);

        Channel? channel = System.PlaySound(sound, paused: false);
        if (channel != null)
        {
          while (channel.IsPlaying) Thread.Sleep(5);
          try
          {
            channel.Stop();
          }
          catch
          {
          }
        }
      }));
    else
      Tasks.Add(Task.Factory.StartNew(() =>
      {
        Channel? channel = System.PlaySound(sound, paused: false);
        if (channel != null)
        {
          while (channel.IsPlaying) Thread.Sleep(5);
          channel.Stop();
        }
      }));
  }

  public void MovePlayerTo(Vector3 newPos)
  {
    System.Set3DListenerAttributes(0, newPos, default, in Forward, in Up);
  }

  /// <summary>Plays one of a fluffball's noises where it is sitting.</summary>
  public void PlayFluffBallSound(List<Sound> sounds, GameCore.Item.FluffBall ball, float volume = -1,
      float pitch = 1)
  {
    if (sounds.Count == 0 || ball.Position == null) return;
    Sound sound = sounds[GameHost.Current.Random.Next(sounds.Count)];
    if (ball.Channel != null && ball.Channel.IsPlaying) ball.Channel.Stop();
    ball.Channel = PlaySoundAtPosition(sound, ball.Position.Value, -0.2, pitch);
    if (volume != -1) ball.Channel.Volume = volume;
  }

  public void PlayBebooSound(Sound sound, Beboo beboo, bool isVoice = true)
      => PlayForBeboo(sound, beboo, isVoice, -1, isVoice ? 0 : -0.1);

  public void PlayBebooSound(List<Sound> sounds, Beboo beboo, bool isVoice = true, float volume = -1)
  {
    if (beboo.Paused || sounds.Count == 0) return;
    PlayForBeboo(sounds[GameHost.Current.Random.Next(sounds.Count)], beboo, isVoice, volume, 0);
  }

  public void PlayBebooSound(
      Dictionary<string, List<Sound>> sounds, Beboo beboo, bool isVoice = true, float volume = -1)
  {
    if (beboo.Paused) return;
    List<Sound> soundsList = GetBebooSounds(sounds, beboo);
    // Silence rather than a crash when a voice has nothing in this category. Random.Next(0) is 0,
    // so an empty list went straight to list[0] and threw - which is what happened every time a
    // beboo tried to chirp while its voice folder had not been found. A missing voice is tolerated
    // on purpose, for mods; it should stay tolerated when the fallback is missing too.
    if (soundsList.Count == 0) return;
    PlayForBeboo(soundsList[GameHost.Current.Random.Next(soundsList.Count)], beboo, isVoice, volume, 0);
  }

  /// <summary>
  /// Plays one sound for one beboo, keeping its voice and its other noises apart.
  ///
  /// A beboo says one thing at a time: a new line replaces whatever it was saying, which is why a
  /// wail cuts a chirp short rather than singing over it. Its footsteps, rustling and sleeping
  /// breath are not its voice and never interrupt it - but they do not stack on themselves either,
  /// so stroking a sleeping beboo answers with one breath rather than a new one every time the
  /// stroke is noticed.
  ///
  /// Both used to share a single channel field, which is where the spamming and the cutting came
  /// from: a footstep overwrote the handle on the voice, so the next line stopped the footstep and
  /// left the previous line playing underneath it.
  /// </summary>
  private void PlayForBeboo(Sound sound, Beboo beboo, bool isVoice, float volume, double volumeModifier)
  {
    if (beboo.Paused) return;

    if (isVoice)
    {
      if (beboo.Channel is { } speaking && speaking.IsPlaying) speaking.Stop();
      beboo.Channel = PlaySoundAtPosition(sound, beboo.VoicePosition, volumeModifier, beboo.VoicePitch);
      if (volume != -1) beboo.Channel.Volume = volume;
      return;
    }

    if (beboo.EffectChannel is { } noise && noise.IsPlaying) return;
    beboo.EffectChannel = PlaySoundAtPosition(sound, beboo.VoicePosition, volumeModifier, beboo.VoicePitch);
    if (volume != -1) beboo.EffectChannel.Volume = volume;
  }

  public static List<Sound> GetBebooSounds(Dictionary<string, List<Sound>> sounds, Beboo beboo)
  {
    // VoiceId is the mod creature's id when there is one, otherwise the built in type's name.
    if (sounds.TryGetValue(beboo.VoiceId, out List<Sound>? soundsList) && soundsList.Count > 0)
      return soundsList;
    // The base voice, if it is there. Indexing it directly threw KeyNotFoundException for any
    // category the base voice does not have, which is a crash where silence would do.
    return sounds.TryGetValue(BebooType.Base.ToString(), out List<Sound>? fallback) ? fallback : [];
  }

  public Channel PlaySoundAtPosition(Sound sound, Vector3 position, double volumeModifier = 0, float pitch = 1)
  {
    Channel channel = System.PlaySound(sound, paused: true)!;
    channel.Set3DMinMaxDistance(0f, 30f);
    channel.Set3DAttributes(position + new Vector3(0, 0, -2), default, default);
    channel.Volume += (float)volumeModifier;
    channel.Pitch = pitch;
    channel.Paused = false;
    return channel;
  }

  public void Whistle(bool alternate = false, float pitch = 1)
  {
    Channel channel;
    if (alternate) channel = System.PlaySound(Whistle2Sound);
    else channel = System.PlaySound(WhistleSound);
    channel.Pitch = pitch;
  }
  public void PlayWaterCursorSound()
  {
    Channel channel = System.PlaySound(WaterCursorSound);
  }
  public void PlayCursorSound()
  {
    Channel channel = System.PlaySound(CursorSound);
    channel.Volume += 1f;
  }

  public void ShakeTrees()
  {
    System.PlaySound(TreesShakeSound);
  }

  public void DropFruitSound(FruitSpecies fruitSpecies)
  {
    System.PlaySound(FruitsSounds[fruitSpecies]);
  }

  public void MusicTransition(Sound music, uint startLoop, uint endLoop, TimeUnit timeUnit, float volume = 0.5f)
  {
    try { Music?.Stop(); }
    catch (FmodException) { }
    _musicTrackVolume = volume;
    Music = System.PlaySound(music, paused: true)!;
    if (endLoop != 0) Music?.SetLoopPoints(timeUnit, startLoop, timeUnit, endLoop);
    // The track's own volume, scaled by the player's setting, and muted if that is where they left
    // it. Carrying both across the transition is what makes the music keys stick between maps.
    ApplyMusicVolume();
    Music.Mute = _musicMuted;
    Music.Paused = false;
  }

  public Channel PlaySoundAtPosition(List<Sound> sounds, Vector3 position, float volumeModifier = 0, float pitch = 1)
  {
    Sound sound = sounds[GameHost.Current.Random.Next(sounds.Count())];
    Channel channel = PlaySoundAtPosition(sound, position, 0, pitch);
    channel.Volume += volumeModifier;
    return channel;
  }

  public void DisableAmbiTimer()
  {
    lock (_ambiGate)
    {
      if (_closed) return;
      _ambiEnabled = false;
      _ambiTimer.Stop();
    }
  }

  public void EnableAmbiTimer()
  {
    lock (_ambiGate)
    {
      if (_closed || AmbiSounds.Count == 0) return;
      _ambiEnabled = true;
      _ambiTimer.Start();
    }
  }

  /// <summary>
  /// Stops or resumes every sound the game is making, in one go.
  ///
  /// Pausing the world is not enough to go quiet. OpenAL mixes on a thread of its own, so a channel
  /// that has already started keeps playing whether or not anything is still calling Update - which
  /// is why locking the screen left the music going. The master channel group is the one switch
  /// that covers music, ambience, voices and everything else at once.
  /// </summary>
  /// <summary>
  /// Shuts the sound engine down and hands the audio device back.
  ///
  /// Matters on a phone, where the process can outlive the thing that built this: without it a
  /// recreated activity left the old engine mixing away and the music played twice.
  /// </summary>
  public void Close()
  {
    try
    {
      lock (_ambiGate)
      {
        if (_closed) return;
        _closed = true;
        _ambiTimer.Dispose();
      }
      SetAllPaused(true);
      System.Close();
    }
    catch (Exception)
    {
      // Going away regardless; nothing here is worth a crash on the way out.
    }
  }

  public void SetAllPaused(bool paused)
  {
    try
    {
      SoundGroup? master = System.MasterSoundGroup;
      if (master is SoundGroup group) group.Paused = paused;
    }
    catch (FmodException)
    {
      // Nothing worth taking the game down for; the world is paused either way.
    }
  }

  public void Pause(Map map)
  {
    map.Paused = true;
    foreach (Channel channel in map.TreesAndAmbientChannels)
      if (channel.IsPlaying) channel.Paused = true;
    foreach (var wp in map.WaterPoints)
      if (wp.Channel?.IsPlaying ?? false) wp.Channel.Paused = true;
    foreach (GameCore.Item.Item item in map.Items) item.Pause();
    try { if (map != null && map.BackgroundChannel != null) map.BackgroundChannel.Paused = true; } catch { }
    foreach (Beboo beboo in map.Beboos)
      beboo.Pause();
    DisableAmbiTimer();
  }

  public void Unpause(Map map)
  {
    map.Paused = false;
    System.SetReverbProperties(1, map.ReverbPreset);
    try
    {
      map.TreesAndAmbientChannels.RemoveAll(channel => !channel.IsPlaying);
      foreach (Channel channel in map.TreesAndAmbientChannels) channel.Paused = false;
      foreach (var wp in map.WaterPoints)
        wp.Channel?.Paused = false;
      foreach (GameCore.Item.Item item in map.Items) item.Unpause();
      map.BackgroundChannel?.Paused = false;
      if (map == Map.Garden) EnableAmbiTimer();
    }
    catch
    {
      LoadMap(map);
    }
    foreach (Beboo beboo in map.Beboos) beboo.Unpause();
  }
  public void PlayCinematic(Sound sound, bool pauseMusic = true)
  {
    //GameHost.Current.GameWindow?.DisableInput();
    if (Music != null) Music.Paused = pauseMusic;
    Channel channel = System.PlaySound(sound)!;
    while (channel.IsPlaying) Thread.Sleep(5);

    if (Music != null) Music.Paused = false;
    //GameHost.Current.GameWindow?.EnableInput();
  }

  public void PlaySadMusic()
  {
    MusicTransition(GameHost.Current.SoundSystem.SadMusicStream, 464375, 4471817, TimeUnit.PCM, 0.1f);
  }
  public void PlayNWelcomeMusic()
  {
    if (!WelcomeMusicStream.HasHandle)
      WelcomeMusicStream = System.CreateStream(CONTENTFOLDER + "music/welcome.mp3", Mode.Loop_Normal);
    MusicTransition(WelcomeMusicStream, 2734439, 9096639, TimeUnit.PCM, 0.3f);
  }
  public void PlayNeutralMusic()
  {
    MusicTransition(NeutralMusicStream, 12, 88369, TimeUnit.MS);
  }
  public void PlayShopMusic()
  {
    MusicTransition(ShopMusicStream, 459264, 8156722, TimeUnit.PCM);
  }
  public void PlayBeachMusic()
  {
    MusicTransition(BeachMusicStream, 3556910, 7437331, TimeUnit.PCM);
  }
  public void PlayCityMusic()
  {
    MusicTransition(CityMusicStream, 1500166, 10572175, TimeUnit.PCM);
  }
  public void PlayFluffMusic()
  {
    MusicTransition(FluffMusicStream, 0, 0, TimeUnit.PCM, 0.35f);
  }
  public void PlayRaceMusic()
  {
    MusicTransition(RaceMusicStream, 0, 0, TimeUnit.PCM);
  }
  public void PlayRaceLolMusic()
  {
    MusicTransition(RaceLolMusicStream, 0, 0, TimeUnit.PCM);
  }
  public void PlaySnowyMusic()
  {
    MusicTransition(SnowyMusicStream, 1922069, 6508548, TimeUnit.PCM);
  }
  public void PlayUnderWaterMusic()
  {
    MusicTransition(UnderWaterMusicStream, 2684920, 6164501, TimeUnit.PCM, 0.3f);
  }
  public void PlayMapMusic(Map map)
  {
    if (map.Beboos.Count == 0 && Music == null) return;
    bool everyoneHappy = true;
    foreach (Beboo beboo in map.Beboos)
    {
      if (everyoneHappy) everyoneHappy = beboo.Happy;
    }
    if (everyoneHappy)
    {
      switch (map.Preset)
      {
        case MapPreset.garden: PlayNeutralMusic(); break;
        case MapPreset.snowy: PlaySnowyMusic(); break;
        case MapPreset.underwater: PlayUnderWaterMusic(); break;
        case MapPreset.beach: PlayBeachMusic(); break;
        case MapPreset.fluff: PlayFluffMusic(); break;
        default: PlayNeutralMusic(); break;
      }
    }
    else PlaySadMusic();
  }
  public void MusicFadeOut(int seconds = 2)
  {
    if (Music != null)
    {
      do
      {
        Music.Volume -= 0.05f;
        Thread.Sleep(250);
      } while (Music.Volume > 0.1f);
      Thread.Sleep(250);
      Music.Paused = true;
    }
  }

  public void UpdateWaterPoints(Map map, Vector3 playerPosition)
  {
    foreach (var wr in map.WaterPoints)
    {
      if (wr.IsInRectangle(playerPosition))
      {
        wr.Channel?.Set3DAttributes(playerPosition, default, default);
      }
      else if (wr.IsWithinX(playerPosition))
      {
        //else if (playerPosition.X > wr.Length1 + wr.TopLeftPoint.X || playerPosition.X < wr.TopLeftPoint.X) {
        var soundPosition = wr.GetMiddlePoint();
        soundPosition.X = playerPosition.X;
        wr.Channel?.Set3DAttributes(soundPosition, default, default);
      }
      else if (wr.IsWithinY(playerPosition))
      {
        //else if (playerPosition.Y > wr.TopLeftPoint.Y || playerPosition.Y < wr.TopLeftPoint.Y - wr.Length2)
        {
          var soundPosition = wr.GetMiddlePoint();
          soundPosition.Y = playerPosition.Y;
          wr.Channel?.Set3DAttributes(soundPosition, default, default);
        }
      }
    }
  }
}