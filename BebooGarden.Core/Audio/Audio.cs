using System;
using System.Numerics;

namespace BebooGarden.Audio;

/// <summary>Audio error. The historical name keeps existing callers' catch blocks working.</summary>
public class FmodException(string message, Exception? inner = null) : Exception(message, inner);

[Flags]
public enum Mode : uint
{
  Default = 0, Loop_Off = 1, Loop_Normal = 2, _2D = 8, _3D = 16,
  CreateStream = 128, Unique = 0x20000, _3D_LinearSquareRolloff = 0x00400000,
  _3D_InverseTaperedRolloff = 0x00800000,
}

[Flags]
public enum InitFlags : uint { Normal = 0, _3D_RightHanded = 4, Vol0_Becomes_Virtual = 0x20000 }
public enum TimeUnit : uint { MS = 1, PCM = 2 }
public sealed class AdvancedSettings { public float Vol0VirtualVol { get; set; } }

internal sealed class Clip(FmodSystem system, string path, Mode mode, int rate, int channels, long frames, uint buffer)
{
  internal readonly FmodSystem System = system;
  internal readonly string Path = path;
  internal readonly Mode Mode = mode;
  internal readonly int Rate = rate, Channels = channels;
  internal readonly long Frames = frames;
  internal readonly uint Buffer = buffer;
  internal volatile bool Released;
  internal float Min = 1, Max = 10000;
  internal (long Start, long End)? Loop;
  internal bool Spatial => Mode.HasFlag(Mode._3D);
  internal bool Loops => Mode.HasFlag(Mode.Loop_Normal) && !Mode.HasFlag(Mode.Loop_Off);

  internal (long, long) LoopFrames(TimeUnit startUnit, uint start, TimeUnit endUnit, uint end)
  {
    long first = Frame(startUnit, start);
    long last = Math.Min(Frames, Frame(endUnit, end) + 1); // caller's end is inclusive
    if (first >= last) throw new FmodException($"Invalid loop points for '{Path}'.");
    return (first, last);
  }
  private long Frame(TimeUnit unit, uint value) => unit == TimeUnit.MS ? (long)value * Rate / 1000 : value;
}

public readonly struct Sound
{
  internal readonly Clip? Handle;
  internal Sound(Clip? handle) => Handle = handle;
  private Clip Valid => HasHandle ? Handle! : throw new FmodException("Sound has been released.");
  public bool HasHandle => Handle is { Released: false };
  public void Set3DMinMaxDistance(float min, float max)
  {
    var clip = Valid;
    lock (clip.System.Gate) (clip.Min, clip.Max) = (Math.Max(0, min), Math.Max(min, max));
  }
  public void SetLoopPoints(TimeUnit startUnit, uint start, TimeUnit endUnit, uint end)
  {
    var clip = Valid;
    lock (clip.System.Gate) clip.Loop = clip.LoopFrames(startUnit, start, endUnit, end);
  }
  public uint GetLength(TimeUnit unit = TimeUnit.MS)
  {
    var clip = Valid;
    return (uint)Math.Min(uint.MaxValue, unit == TimeUnit.MS ? clip.Frames * 1000 / clip.Rate : clip.Frames);
  }
  public void Release() => Handle?.System.Free(Handle);
}

public readonly struct SoundHandle
{
  private readonly Clip? clip;
  private SoundHandle(Clip? clip) => this.clip = clip;
  public static implicit operator Sound(SoundHandle handle) => new(handle.clip);
  public static implicit operator SoundHandle(Sound sound) => new(sound.Handle);
}

public sealed class Channel
{
  internal readonly FmodSystem System;
  internal readonly Clip Clip;
  internal uint Source;
  internal StreamQueue? Stream;
  internal Vector3 Position;
  internal float Min, Max, Gain = 1f, Speed = 1f;
  internal bool HasPosition, LocalPause, Muted, Started;
  internal (long Start, long End)? Loop;

  internal Channel(Clip clip, uint source, bool paused)
  {
    (System, Clip, Source, LocalPause) = (clip.System, clip, source, paused);
    (Min, Max, Loop) = (clip.Min, clip.Max, clip.Loop);
  }

  public bool IsPlaying { get { lock (System.Gate) return Source != 0; } }
  public bool Paused { get => Get(() => LocalPause); set => Change(() => { LocalPause = value; System.SyncPause(this); }); }
  public float Volume { get => Get(() => Gain); set => Change(() => { Gain = Math.Max(0, value); System.SetGain(this); }); }
  public bool Mute { get => Get(() => Muted); set => Change(() => { Muted = value; System.SetGain(this); }); }
  public float Pitch
  {
    get => Get(() => Speed);
    set => Change(() => Al.alSourcef(Source, Al.Pitch, Speed = Math.Clamp(value, 0.01f, 8f)));
  }

  public void Set3DAttributes(Vector3 position, Vector3 velocity, Vector3 alternatePanPosition = default)
      => Change(() =>
      {
        if (!Clip.Spatial) return;
        (Position, HasPosition) = (position, true);
        Al.alSourcei(Source, Al.Relative, Al.False);
        Al.alSource3f(Source, Al.Position, position.X, position.Y, position.Z);
        Al.alSource3f(Source, Al.Velocity, velocity.X, velocity.Y, velocity.Z);
        System.SetGain(this);
      });

  public void Set3DMinMaxDistance(float min, float max)
      => Change(() => { (Min, Max) = (Math.Max(0, min), Math.Max(min, max)); System.SetGain(this); });

  public void Set3DConeSettings(float insideAngle, float outsideAngle, float outsideVolume)
      => Change(() =>
      {
        float inside = Math.Clamp(insideAngle, 0, 360);
        Al.alSourcef(Source, Al.InnerCone, inside);
        Al.alSourcef(Source, Al.OuterCone, Math.Clamp(outsideAngle, inside, 360));
        Al.alSourcef(Source, Al.OuterGain, Math.Clamp(outsideVolume, 0, 1));
      });

  public void Set3DConeOrientation(Vector3 orientation)
      => Change(() => Al.alSource3f(Source, Al.Direction, orientation.X, orientation.Y, orientation.Z));

  public void SetLoopPoints(TimeUnit startUnit, uint start, TimeUnit endUnit, uint end)
      => Change(() => System.SetLoop(this, Clip.LoopFrames(startUnit, start, endUnit, end)));

  public void Stop() => System.Stop(this);

  private T Get<T>(Func<T> read)
  {
    lock (System.Gate)
    {
      if (Source == 0) throw new FmodException("Audio channel has finished.");
      return read();
    }
  }

  private void Change(Action change)
  {
    lock (System.Gate)
    {
      if (Source == 0) throw new FmodException("Audio channel has finished.");
      using var context = System.Bind();
      change();
      Al.Check("set channel attributes");
    }
  }
}

public readonly struct SoundGroup
{
  private readonly FmodSystem? system;
  internal SoundGroup(FmodSystem system) => this.system = system;
  public bool Paused { get => system?.Paused ?? false; set => system?.Pause(value); }
  public float Volume { get => system?.Volume ?? 1f; set => system?.SetVolume(value); }
}

public readonly record struct ReverbProperties(float Decay, float Gain, float HighFrequencyGain, float Diffusion);

/// <summary>Approximate room settings, tuned for a quiet wet mix alongside spatial cues.</summary>
public static class Preset
{
  public static ReverbProperties Off => default;
  public static ReverbProperties Generic => new(1.49f, 0.25f, 0.70f, 1f);
  public static ReverbProperties Plain => new(1.50f, 0.04f, 0.35f, 0.21f);
  public static ReverbProperties Room => new(0.40f, 0.27f, 0.60f, 1f);
  public static ReverbProperties StoneCorridor => new(0.27f, 0.32f, 0.55f, 1f);
  public static ReverbProperties UnderWater => new(1.50f, 0.45f, 0.10f, 1f);
  public static ReverbProperties Cave => new(2.90f, 0.25f, 0.80f, 1f);
  public static ReverbProperties Forest => new(1.50f, 0.12f, 0.30f, 0.79f);
  public static ReverbProperties Mountains => new(1.50f, 0.06f, 0.15f, 0.27f);
}

// Historical entry point. No vendor types cross the game-facing interface.
public static class Fmod { public static FmodSystem CreateSystem() => new(); }
