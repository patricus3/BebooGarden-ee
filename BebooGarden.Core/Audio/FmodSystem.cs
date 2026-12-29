using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace BebooGarden.Audio;

/// <summary>
/// OpenAL Soft mixer behind the game's existing audio methods. A system owns its device and
/// context, including the separate Memory minigame. Binding is thread-local, so activity/timer
/// calls cannot target another player's context or change MonoGame's current context.
/// </summary>
public sealed class FmodSystem
{
  internal readonly object Gate = new();
  private readonly List<Channel> voices = new(128);
  private readonly Stack<uint> available = new(128);
  private readonly HashSet<Clip> clips = [];
  private readonly float[] orientation = new float[6];
  private Al.SetThreadContext setContext = null!;
  private Al.GetThreadContext getContext = null!;
  private IntPtr device, context;
  private Thread? worker;
  private int limit, allocated;
  private uint effect, reverb;
  private float volume = 1, rolloff = 1, virtualThreshold;
  private bool paused;
  private Vector3 position, velocity, forward = -Vector3.UnitZ, up = Vector3.UnitY;

  internal FmodSystem() { }

  public void Init(int maxChannels, InitFlags flags)
  {
    lock (Gate)
    {
      if (context != IntPtr.Zero) throw new FmodException("Audio system already initialized.");
      try
      {
        device = Al.alcOpenDevice(IntPtr.Zero);
        if (device == IntPtr.Zero) throw new FmodException("OpenAL could not open a playback device.");
        if (Al.alcIsExtensionPresent(device, "ALC_EXT_thread_local_context") == 0)
          throw new FmodException("OpenAL Soft thread-local contexts are required.");
        setContext = Load<Al.SetThreadContext>("alcSetThreadContext");
        getContext = Load<Al.GetThreadContext>("alcGetThreadContext");
        bool efx = Al.alcIsExtensionPresent(device, "ALC_EXT_EFX") != 0;
        context = Al.alcCreateContext(device, efx ? [Al.MaxAuxSends, 1, 0] : null);
        if (context == IntPtr.Zero) throw new FmodException("OpenAL could not create a playback context.");
        limit = Math.Clamp(maxChannels, 1, 128);
        using (Bind())
        {
          Al.alDistanceModel(Al.None); // gain is calculated with the game's individual curves
          if (efx)
          {
            Al.alGenEffects(1, out effect);
            Al.alGenAuxiliaryEffectSlots(1, out reverb);
            Al.alEffecti(effect, Al.EffectType, Al.Reverb);
          }
          Al.Check("initialize mixer");
        }
        worker = new Thread(Run) { IsBackground = true, Name = "Beboo OpenAL streaming" };
        worker.Start();
      }
      catch
      {
        DestroyContext();
        throw;
      }
    }
  }

  private T Load<T>(string name) where T : Delegate
  {
    IntPtr ptr = Al.alcGetProcAddress(device, name);
    return ptr != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(ptr)
        : throw new FmodException($"OpenAL is missing {name}.");
  }

  internal readonly struct Binding(Al.SetThreadContext set, IntPtr previous, bool changed) : IDisposable
  {
    public void Dispose() { if (changed) set(previous); }
  }

  // Caller holds Gate the whole time a binding is live.
  internal Binding Bind()
  {
    if (context == IntPtr.Zero) throw new FmodException("Audio system is closed.");
    IntPtr previous = getContext();
    if (previous == context) return default;
    if (setContext(context) == 0) throw new FmodException("OpenAL could not bind its context.");
    return new Binding(setContext, previous, true);
  }

  public void SetAdvancedSettings(AdvancedSettings settings)
  {
    lock (Gate) virtualThreshold = Math.Max(0, settings.Vol0VirtualVol);
  }

  public void Set3DSettings(float dopplerScale, float distanceFactor, float rolloffScale)
  {
    lock (Gate)
    {
      using var binding = Bind();
      rolloff = Math.Max(0, rolloffScale);
      Al.alDopplerFactor(Math.Max(0, dopplerScale));
      Al.alSpeedOfSound(343.3f * Math.Max(0.001f, distanceFactor));
      foreach (Channel c in voices) SetGain(c);
      Al.Check("set 3D settings");
    }
  }

  public void Set3DListenerAttributes(int listener, in Vector3 position, in Vector3 velocity,
      in Vector3 forward, in Vector3 up)
  {
    if (listener != 0) throw new ArgumentOutOfRangeException(nameof(listener));
    lock (Gate)
    {
      using var binding = Bind();
      (this.position, this.velocity, this.forward, this.up) = (position, velocity, forward, up);
      Al.alListener3f(Al.Position, position.X, position.Y, position.Z);
      Al.alListener3f(Al.Velocity, velocity.X, velocity.Y, velocity.Z);
      orientation[0] = forward.X; orientation[1] = forward.Y; orientation[2] = forward.Z;
      orientation[3] = up.X; orientation[4] = up.Y; orientation[5] = up.Z;
      Al.alListenerfv(Al.Orientation, orientation);
      foreach (Channel c in voices) if (c.HasPosition) SetGain(c);
      Al.Check("set listener attributes");
    }
  }

  public void Get3DListenerAttributes(int listener, out Vector3 position, out Vector3 velocity,
      out Vector3 forward, out Vector3 up)
  {
    if (listener != 0) throw new ArgumentOutOfRangeException(nameof(listener));
    lock (Gate) (position, velocity, forward, up) = (this.position, this.velocity, this.forward, this.up);
  }

  public SoundGroup? MasterSoundGroup
  {
    get { lock (Gate) return context == IntPtr.Zero ? null : new SoundGroup(this); }
  }
  internal bool Paused { get { lock (Gate) return paused; } }
  internal float Volume { get { lock (Gate) return volume; } }

  internal void Pause(bool value)
  {
    lock (Gate)
    {
      if (context == IntPtr.Zero || paused == value) return;
      using var binding = Bind();
      paused = value;
      foreach (Channel c in voices) SyncPause(c);
      UpdateListenerGain();
      Al.Check("pause mixer");
      Monitor.PulseAll(Gate);
    }
  }

  internal void SetVolume(float value)
  {
    lock (Gate)
    {
      if (context == IntPtr.Zero) return;
      using var binding = Bind();
      volume = Math.Max(0, value);
      UpdateListenerGain();
      Al.Check("set master volume");
    }
  }
  private void UpdateListenerGain() => Al.alListenerf(Al.Gain, paused ? 0f : volume);

  public Sound CreateSound(string path, Mode mode = Mode.Default) => Open(path, mode);
  public Sound CreateStream(string path, Mode mode = Mode.Default) => Open(path, mode | Mode.CreateStream);

  private Sound Open(string path, Mode mode)
  {
    try
    {
      string file = ContentPath.ResolveFile(path) ?? throw new FileNotFoundException("Audio file not found.", path);
      using var reader = new PcmReader(file, mode.HasFlag(Mode._3D));
      uint buffer = 0;
      short[]? pcm = null;
      long frames = reader.Frames;
      if (!mode.HasFlag(Mode.CreateStream))
      {
        pcm = new short[checked((int)(frames * reader.Channels))];
        int count = 0;
        while (count < frames)
        {
          int chunk = reader.Read(pcm, count, (int)frames - count);
          if (chunk == 0) break;
          count += chunk;
        }
        if (count == 0) throw new InvalidDataException("Empty audio.");
        frames = count;
      }
      lock (Gate)
      {
        using var binding = Bind();
        if (pcm != null)
        {
          Al.alGenBuffers(1, out buffer);
          Al.Check("allocate buffer");
          try
          {
            Al.alBufferData(buffer, reader.Channels == 1 ? Al.Mono16 : Al.Stereo16,
                pcm, checked((int)frames * reader.Channels * sizeof(short)), reader.Rate);
            Al.Check("upload buffer");
          }
          catch { Al.alDeleteBuffers(1, in buffer); throw; }
        }
        Clip clip = new(this, file, mode, reader.Rate, reader.Channels, frames, buffer);
        clips.Add(clip);
        return new Sound(clip);
      }
    }
    catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or OverflowException)
    {
      throw new FmodException($"Could not decode '{path}': {ex.Message}", ex);
    }
  }

  public Channel PlaySound(Sound sound, bool paused = false)
  {
    lock (Gate)
    {
      var clip = sound.Handle;
      if (clip is null || clip.Released || clip.System != this)
        throw new FmodException("Cannot play a released sound or a sound from another mixer.");
      using var binding = Bind();
      if (clip.Mode.HasFlag(Mode.Unique))
      {
        // Unique keeps one instance. Retriggering UI cues should be audible even on key repeat.
        for (int i = voices.Count - 1; i >= 0; i--)
          if (voices[i].Clip == clip) Recycle(i);
      }
      uint source = Rent();
      Channel c = new(clip, source, paused);
      voices.Add(c);
      try
      {
        Al.alSourcei(source, Al.Relative, Al.True);
        Al.alSourcei(source, Al.Looping, Al.False);
        Al.alSource3f(source, Al.Position, 0, 0, 0);
        Al.alSource3f(source, Al.Velocity, 0, 0, 0);
        Al.alSource3f(source, Al.Direction, 0, 0, 0);
        Al.alSourcef(source, Al.InnerCone, 360);
        Al.alSourcef(source, Al.OuterCone, 360);
        Al.alSourcef(source, Al.OuterGain, 0);
        Al.alSourcef(source, Al.Pitch, 1);
        if (reverb != 0)
        {
          Al.alSource3i(source, Al.AuxSendFilter, clip.Spatial ? (int)reverb : 0, 0, 0);
          Al.alSourcei(source, Al.AuxSendGainAuto, Al.False);
        }
        SetGain(c);
        SyncPause(c);
        Al.Check("play sound");
        Monitor.PulseAll(Gate);
        return c;
      }
      catch
      {
        Recycle(voices.Count - 1);
        throw;
      }
    }
  }

  private uint Rent()
  {
    if (available.TryPop(out uint source)) return source;
    if (allocated < limit)
    {
      Al.alGenSources(1, out source);
      int error = Al.alGetError();
      if (error == 0) { allocated++; return source; }
      if (voices.Count == 0) throw new FmodException($"OpenAL could not allocate a source (0x{error:X}).");
      limit = allocated;
    }
    // Prefer stopped and quiet one-shots to continuous music/ambience. All references to a
    // stolen Channel become inactive before the native source is attached to a new one.
    int victim = 0;
    float weakest = float.PositiveInfinity;
    for (int i = 0; i < voices.Count; i++)
    {
      Channel c = voices[i];
      float weight = (c.LocalPause ? 0 : Audibility(c)) + (c.Clip.Loops ? 10 : 0);
      Al.alGetSourcei(c.Source, Al.SourceState, out int state);
      if (!c.Clip.Loops && c.Stream == null && state == Al.Stopped) { victim = i; break; }
      if (weight < weakest) { victim = i; weakest = weight; }
    }
    Recycle(victim);
    return available.Pop();
  }

  internal void SyncPause(Channel c)
  {
    if (c.LocalPause || paused)
    {
      if (c.Started) Al.alSourcePause(c.Source);
      return;
    }
    if (!c.Started) Start(c, 0);
    else
    {
      Al.alGetSourcei(c.Source, Al.SourceState, out int state);
      if (state == Al.Paused) Al.alSourcePlay(c.Source);
    }
  }

  private static void Start(Channel c, long frame, bool play = true)
  {
    if (c.Clip.Buffer == 0 || c.Clip.Loops && c.Loop.HasValue)
    {
      c.Stream = new StreamQueue(c.Clip, c.Loop, frame);
      c.Stream.Prime(c.Source);
    }
    else
    {
      Al.alSourcei(c.Source, Al.Buffer, (int)c.Clip.Buffer);
      Al.alSourcei(c.Source, Al.Looping, c.Clip.Loops ? Al.True : Al.False);
      if (frame > 0) Al.alSourcei(c.Source, Al.SampleOffset, checked((int)frame));
    }
    Al.alSourcePlay(c.Source);
    if (!play) Al.alSourcePause(c.Source);
    c.Started = true;
  }

  internal void SetLoop(Channel c, (long Start, long End) loop)
  {
    if (c.Loop == loop) return;
    c.Loop = loop;
    if (!c.Started || !c.Clip.Loops) return;
    long frame;
    if (c.Stream != null) frame = c.Stream.PlaybackFrame(c.Source);
    else { Al.alGetSourcei(c.Source, Al.SampleOffset, out int offset); frame = offset; }
    Detach(c);
    try
    {
      Start(c, frame, !c.LocalPause && !paused);
    }
    catch { Recycle(voices.IndexOf(c)); throw; }
  }

  private float Audibility(Channel c)
  {
    if (c.Muted) return 0;
    if (!c.HasPosition || rolloff == 0) return c.Gain;
    float distance = Vector3.Distance(c.Position, position);
    if (distance <= c.Min) return c.Gain;
    if (distance >= c.Max) return 0;
    float linear = Math.Clamp(1 - rolloff * (distance - c.Min) / (c.Max - c.Min), 0, 1);
    if (c.Clip.Mode.HasFlag(Mode._3D_LinearSquareRolloff)) return c.Gain * linear * linear;
    float reference = Math.Max(1f, c.Min);
    float inverse = reference / (reference + rolloff * (distance - c.Min));
    return c.Gain * inverse * (c.Clip.Mode.HasFlag(Mode._3D_InverseTaperedRolloff) ? linear : 1);
  }

  internal void SetGain(Channel c) => Al.alSourcef(c.Source, Al.Gain, Audibility(c));

  public void SetReverbProperties(int instance, ReverbProperties p)
  {
    lock (Gate)
    {
      if (reverb == 0) return; // dry playback on a device without EFX
      using var binding = Bind();
      if (p.Gain <= 0) Al.alAuxiliaryEffectSloti(reverb, Al.SlotEffect, 0);
      else
      {
        Al.alEffectf(effect, Al.ReverbDecayTime, Math.Clamp(p.Decay, 0.1f, 20f));
        Al.alEffectf(effect, Al.ReverbDiffusion, Math.Clamp(p.Diffusion, 0f, 1f));
        Al.alEffectf(effect, Al.ReverbGain, Math.Clamp(p.Gain, 0f, 1f));
        Al.alEffectf(effect, Al.ReverbGainHf, Math.Clamp(p.HighFrequencyGain, 0f, 1f));
        Al.alAuxiliaryEffectSloti(reverb, Al.SlotEffect, (int)effect);
      }
      Al.Check("set map reverb");
    }
  }

  public int GetChannelsPlaying() { GetChannelsPlaying(out int count, out _); return count; }
  public void GetChannelsPlaying(out int channels, out int realChannels)
  {
    lock (Gate)
    {
      channels = voices.Count;
      realChannels = 0;
      if (!paused)
        foreach (Channel c in voices)
          if (c.Started && !c.LocalPause && Audibility(c) * volume > virtualThreshold) realChannels++;
    }
  }

  internal void Stop(Channel c)
  {
    lock (Gate)
    {
      if (c.Source == 0) return;
      using var binding = Bind();
      Recycle(voices.IndexOf(c));
      Al.Check("stop sound");
    }
  }

  internal void Free(Clip clip)
  {
    lock (Gate)
    {
      if (!clips.Remove(clip)) return;
      using var binding = Bind();
      clip.Released = true;
      for (int i = voices.Count - 1; i >= 0; i--)
        if (voices[i].Clip == clip) Recycle(i);
      if (clip.Buffer != 0) Al.alDeleteBuffers(1, in clip.Buffer);
      Al.Check("release sound");
    }
  }

  private static void Detach(Channel c)
  {
    Al.alSourceStop(c.Source);
    Al.alSourcei(c.Source, Al.Buffer, 0); // detaches the entire static buffer or stream queue
    c.Stream?.Dispose();
    c.Stream = null;
    Al.alSourceRewind(c.Source);
  }

  private void Recycle(int index)
  {
    Channel c = voices[index];
    Detach(c);
    available.Push(c.Source);
    c.Source = 0;
    voices.RemoveAt(index);
  }

  private void Run()
  {
    lock (Gate)
    {
      while (context != IntPtr.Zero)
      {
        if (voices.Count == 0 || paused) { Monitor.Wait(Gate); continue; }
        using (Bind())
        {
          for (int i = voices.Count - 1; i >= 0; i--)
          {
            Channel c = voices[i];
            if (!c.Started || c.LocalPause) continue;
            try
            {
              if (c.Stream != null)
              {
                if (!c.Stream.Pump(c.Source)) Recycle(i);
              }
              else
              {
                Al.alGetSourcei(c.Source, Al.SourceState, out int state);
                if (state == Al.Stopped) Recycle(i);
              }
              Al.Check("service source");
            }
            catch (Exception ex)
            {
              // Keep other audio alive if an individual mod file fails during streaming.
              Trace.TraceError("Audio stream '{0}': {1}", c.Clip.Path, ex);
              if (c.Source != 0) Recycle(i);
              Al.alGetError();
            }
          }
        }
        Monitor.Wait(Gate, 10);
      }
    }
  }

  // The mixer owns its refill clock, even during a blocking cinematic or a paused game tick.
  public void Update() { }
  public void Release() => Close();
  public void Close()
  {
    Thread? join;
    lock (Gate)
    {
      if (context == IntPtr.Zero) return;
      using (Bind())
      {
        while (voices.Count > 0) Recycle(voices.Count - 1);
        foreach (Clip clip in clips) clip.Released = true;
        clips.Clear();
      }
      // Destroying the context frees the source pool, resident buffers, and EFX objects.
      DestroyContext();
      join = worker;
      worker = null;
      Monitor.PulseAll(Gate);
    }
    join?.Join();
  }

  private void DestroyContext()
  {
    if (context != IntPtr.Zero) Al.alcDestroyContext(context);
    if (device != IntPtr.Zero) Al.alcCloseDevice(device);
    context = device = IntPtr.Zero;
  }
}
