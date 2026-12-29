using System;
using System.Runtime.InteropServices;

namespace BebooGarden.Audio;

// OpenAL 1.1, ALC_EXT_thread_local_context and EFX, as shipped by OpenAL Soft.
internal static class Al
{
  private const string Library = "openal";
  internal const int None = 0, False = 0, True = 1;
  internal const int Position = 0x1004, Direction = 0x1005, Velocity = 0x1006, Orientation = 0x100F;
  internal const int Gain = 0x100A, Pitch = 0x1003, Relative = 0x202, Looping = 0x1007, Buffer = 0x1009;
  internal const int SourceState = 0x1010, Playing = 0x1012, Paused = 0x1013, Stopped = 0x1014;
  internal const int Queued = 0x1015, Processed = 0x1016, SampleOffset = 0x1025, MaxGain = 0x100E;
  internal const int InnerCone = 0x1001, OuterCone = 0x1002, OuterGain = 0x1022;
  internal const int Mono16 = 0x1101, Stereo16 = 0x1103;
  internal const int MaxAuxSends = 0x20003, AuxSendFilter = 0x20006, AuxSendGainAuto = 0x2000B;
  internal const int EffectType = 0x8001, Reverb = 1, SlotEffect = 1, SlotGain = 2;
  internal const int ReverbDiffusion = 2, ReverbGain = 3, ReverbGainHf = 4, ReverbDecayTime = 5;

  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  internal delegate byte SetThreadContext(IntPtr context);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  internal delegate IntPtr GetThreadContext();

  internal static void Check(string action)
  {
    int error = alGetError();
    if (error != 0) throw new FmodException($"OpenAL {action} failed (0x{error:X}).");
  }

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern IntPtr alcOpenDevice(IntPtr name);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern byte alcCloseDevice(IntPtr device);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern IntPtr alcCreateContext(IntPtr device, int[]? attributes);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alcDestroyContext(IntPtr context);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern byte alcIsExtensionPresent(IntPtr device, string extension);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern IntPtr alcGetProcAddress(IntPtr device, string name);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern int alGetError();

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alDistanceModel(int model);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alDopplerFactor(float value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSpeedOfSound(float value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alListener3f(int param, float x, float y, float z);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alListenerf(int param, float value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alListenerfv(int param, float[] values);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alGenSources(int count, out uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alDeleteSources(int count, in uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alGenBuffers(int count, out uint buffer);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alDeleteBuffers(int count, in uint buffer);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alBufferData(uint buffer, int format, short[] data, int bytes, int frequency);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourcei(uint source, int param, int value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSource3i(uint source, int param, int x, int y, int z);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourcef(uint source, int param, float value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSource3f(uint source, int param, float x, float y, float z);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alGetSourcei(uint source, int param, out int value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourcePlay(uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourcePause(uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourceStop(uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourceRewind(uint source);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourceQueueBuffers(uint source, int count, in uint buffer);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alSourceUnqueueBuffers(uint source, int count, out uint buffer);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alGenEffects(int count, out uint effect);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alEffecti(uint effect, int param, int value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alEffectf(uint effect, int param, float value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alGenAuxiliaryEffectSlots(int count, out uint slot);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alAuxiliaryEffectSloti(uint slot, int param, int value);

  [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
  internal static extern void alAuxiliaryEffectSlotf(uint slot, int param, float value);
}
