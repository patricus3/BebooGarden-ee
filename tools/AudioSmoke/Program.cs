using System.Numerics;
using BebooGarden.Audio;

// Run with ALSOFT_DRIVERS=null in headless CI. The null device still mixes real queued PCM.
string content = args.Length > 0 ? args[0] : "BebooGarden/Content";
string FileAt(string path) => Path.Combine(content, path);
void Assert(bool ok, string what) { if (!ok) throw new Exception(what); }
void WaitUntil(Func<bool> done, string what, int ms = 3000)
{
  Assert(SpinWait.SpinUntil(done, TimeSpan.FromMilliseconds(ms)), what);
}
var garden = Fmod.CreateSystem();
var memory = Fmod.CreateSystem();
try
{
  garden.Init(4, InitFlags._3D_RightHanded);
  memory.Init(4, InitFlags._3D_RightHanded);
  garden.Set3DListenerAttributes(0, Vector3.Zero, Vector3.Zero, Vector3.UnitY, Vector3.UnitZ);
  garden.SetReverbProperties(1, Preset.Room);
  var master = garden.MasterSoundGroup!.Value;
  master.Volume = 0.4f;
  Assert(master.Volume == 0.4f, "Master volume did not apply");

  var clip = garden.CreateSound(FileAt("sounds/menu/boup.wav"), Mode._3D | Mode.Unique);
  var old = garden.PlaySound(clip, paused: true);
  var cue = garden.PlaySound(clip, paused: true);
  Assert(!old.IsPlaying && cue.IsPlaying, "Unique voice did not recycle the old handle");
  cue.Set3DMinMaxDistance(0, 30);
  cue.Set3DAttributes(new Vector3(2, 0, 0), Vector3.Zero);
  cue.Set3DConeSettings(200, 2001, 0.3f);
  cue.Set3DConeOrientation(Vector3.UnitX);
  cue.Pitch = 1.25f;
  cue.Volume = 2f;
  Assert(cue.Pitch == 1.25f && cue.Volume == 2f, "Channel pitch/gain not retained");
  master.Paused = true;
  cue.Paused = false;
  Thread.Sleep(200);
  Assert(cue.IsPlaying, "Master pause let a cue finish");
  master.Paused = false;
  WaitUntil(() => !cue.IsPlaying, "Buffered cue did not finish without game ticks");

  foreach (var (file, mode) in new[] {
    ("sounds/menu/boup.wav", Mode._3D), ("music/Neutral.mp3", Mode._2D),
    ("sounds/underwater_ambience.ogg", Mode._3D), ("sounds/WaterCalmWide.wav", Mode._3D) })
  {
    var loop = garden.CreateStream(FileAt(file), mode | Mode.Loop_Normal);
    var playing = garden.PlaySound(loop, paused: true);
    playing.SetLoopPoints(TimeUnit.MS, 20, TimeUnit.MS, 100);
    playing.Paused = false;
    Thread.Sleep(450);
    Assert(playing.IsPlaying, $"{file} stopped instead of looping");
    playing.Paused = true;
    playing.SetLoopPoints(TimeUnit.MS, 15, TimeUnit.MS, 75);
    Thread.Sleep(100);
    Assert(playing.IsPlaying && playing.Paused, $"{file} lost its local pause");
    playing.Paused = false;
    Thread.Sleep(120);
    Assert(playing.IsPlaying, $"{file} did not resume");
    loop.Release();
    Assert(!playing.IsPlaying && !loop.HasHandle, $"{file} did not release");
  }

  var scene = memory.CreateStream(FileAt("sounds/menu/boup.wav"));
  var once = Task.Run(() => memory.PlaySound(scene)).GetAwaiter().GetResult();
  garden.Close();
  WaitUntil(() => !once.IsPlaying, "Second mixer did not finish after the first closed");
  Assert(memory.MasterSoundGroup.HasValue, "Closing one mixer closed both");

  if (args.Contains("--all"))
  {
    int count = 0;
    foreach (string path in Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories))
    {
      if (Path.GetExtension(path).ToLowerInvariant() is not (".ogg" or ".wav" or ".mp3")) continue;
      var sound = memory.CreateSound(path, Mode._3D);
      Assert(sound.GetLength(TimeUnit.PCM) > 0, $"{path} has no samples");
      sound.Release();
      count++;
    }
    Console.WriteLine($"Decoded {count} assets.");
  }
  BebooGarden.GamePaths.ContentRoot = Path.GetFullPath(content) + Path.DirectorySeparatorChar;
  var sounds = new BebooGarden.SoundSystem();
  try
  {
    sounds.LoadMainScreen();
    sounds.LoadMap(BebooGarden.GameCore.World.Map.Garden);
    sounds.DisableAmbiTimer();
    sounds.PlayNWelcomeMusic();
    sounds.PlayBeachMusic();
    sounds.PlayCityMusic();
    sounds.PlayNeutralMusic();
    sounds.Whistle(pitch: 1.2f);
    Assert(sounds.Music?.IsPlaying == true, "Garden music setup failed");
  }
  finally { sounds.Close(); }
  Console.WriteLine("Audio smoke test passed.");
}
finally
{
  garden.Close();
  memory.Close();
}
