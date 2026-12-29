using System;
using System.Buffers.Binary;
using System.IO;
using NLayer;
using NVorbis;

namespace BebooGarden.Audio;

/// <summary>Frame-based decoder with a reusable conversion buffer. OpenAL needs mono for 3D.</summary>
internal sealed class PcmReader : IDisposable
{
  internal const int BlockFrames = 4096;
  private readonly MpegFile? mp3;
  private readonly VorbisReader? vorbis;
  private readonly WaveReader? wave;
  private readonly float[] scratch;
  private readonly int inputChannels;
  internal int Rate { get; }
  internal int Channels { get; }
  internal long Frames { get; }
  internal long Position { get; private set; }

  internal PcmReader(string path, bool spatial)
  {
    try
    {
      switch (Path.GetExtension(path).ToLowerInvariant())
      {
        case ".mp3":
          mp3 = new MpegFile(path);
          (Rate, inputChannels) = (mp3.SampleRate, mp3.Channels);
          Frames = mp3.Length / (sizeof(float) * inputChannels);
          break;
        case ".ogg":
          vorbis = new VorbisReader(path);
          (Rate, inputChannels, Frames) = (vorbis.SampleRate, vorbis.Channels, vorbis.TotalSamples);
          break;
        case ".wav":
          wave = new WaveReader(path);
          (Rate, inputChannels, Frames) = (wave.Rate, wave.Channels, wave.Frames);
          break;
        default: throw new InvalidDataException("Expected WAV, MP3 or Ogg Vorbis.");
      }
      if (inputChannels is < 1 or > 8 || Rate is < 1000 or > 384000 || Frames < 1)
        throw new InvalidDataException("Unsupported sample rate, channel count or empty audio.");
      Channels = spatial || inputChannels == 1 ? 1 : 2;
      scratch = new float[BlockFrames * inputChannels];
    }
    catch
    {
      Dispose();
      throw;
    }
  }

  internal void Seek(long frame)
  {
    if (frame == Position) return;
    if (mp3 != null) mp3.Position = checked(frame * inputChannels * sizeof(float));
    else if (vorbis != null) vorbis.SamplePosition = frame;
    else wave!.Seek(frame);
    Position = frame;
  }

  internal int Read(short[] output, int offsetFrames, int frames)
  {
    int count = Math.Min(frames, BlockFrames);
    int samples = count * inputChannels;
    int read = mp3?.ReadSamples(scratch, 0, samples)
        ?? vorbis?.ReadSamples(scratch, 0, samples)
        ?? wave!.Read(scratch, count);
    int readFrames = read / inputChannels;
    int dest = offsetFrames * Channels;
    for (int i = 0; i < readFrames; i++)
    {
      int src = i * inputChannels;
      if (Channels == 1)
      {
        float sum = 0;
        for (int c = 0; c < inputChannels; c++) sum += scratch[src + c];
        output[dest++] = ToPcm(sum / inputChannels);
      }
      else
      {
        // Preserve stereo. Fold rear channels in at half gain for the quad ambience files.
        float left = scratch[src], right = scratch[src + 1], weight = 1;
        for (int c = 2; c < inputChannels; c++)
        {
          if (c % 2 == 0) { left += 0.5f * scratch[src + c]; weight += 0.5f; }
          else right += 0.5f * scratch[src + c];
        }
        output[dest++] = ToPcm(left / weight);
        output[dest++] = ToPcm(right / weight);
      }
    }
    Position += readFrames;
    return readFrames;
  }

  private static short ToPcm(float value) => !float.IsFinite(value) ? (short)0
      : (short)Math.Clamp(MathF.Round(value * 32768f), short.MinValue, short.MaxValue);

  public void Dispose()
  {
    mp3?.Dispose();
    vorbis?.Dispose();
    wave?.Dispose();
  }

  private sealed class WaveReader : IDisposable
  {
    private const uint Riff = 0x46464952, Wave = 0x45564157, Fmt = 0x20746D66, Data = 0x61746164;
    private static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");
    private readonly FileStream file;
    private readonly long dataOffset;
    private readonly int bytesPerSample;
    private readonly bool floating;
    private readonly byte[] bytes;
    private long frame;
    internal int Rate { get; }
    internal int Channels { get; }
    internal long Frames { get; }

    internal WaveReader(string path)
    {
      file = File.OpenRead(path);
      try
      {
        using var reader = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != Riff) throw new InvalidDataException("WAV is not RIFF.");
        reader.ReadUInt32();
        if (reader.ReadUInt32() != Wave) throw new InvalidDataException("RIFF is not WAVE.");
        int format = 0, align = 0, bits = 0;
        long dataLength = 0;
        while (file.Position <= file.Length - 8)
        {
          uint id = reader.ReadUInt32(), length = reader.ReadUInt32();
          long end = file.Position + length;
          if (end > file.Length) throw new InvalidDataException("Truncated WAV chunk.");
          if (id == Fmt && length >= 16 && format == 0)
          {
            format = reader.ReadUInt16();
            Channels = reader.ReadUInt16();
            Rate = reader.ReadInt32();
            reader.ReadUInt32();
            align = reader.ReadUInt16();
            bits = reader.ReadUInt16();
            if (format == 0xfffe && length >= 40 && reader.ReadUInt16() >= 22)
            {
              reader.ReadUInt16(); // valid bits: left aligned in the sample container
              reader.ReadUInt32(); // channel mask
              var subtype = new Guid(reader.ReadBytes(16));
              format = subtype == PcmSubtype ? 1 : subtype == FloatSubtype ? 3 : 0;
            }
          }
          else if (id == Data && dataOffset == 0)
          {
            dataOffset = file.Position;
            dataLength = length;
          }
          if (format != 0 && dataOffset != 0) break;
          file.Position = end + (length & 1);
        }
        if (Channels is < 1 or > 8 || align != bits / 8 * Channels || dataOffset == 0 ||
            !(format == 1 && bits is 8 or 16 or 24 or 32 || format == 3 && bits == 32))
          throw new InvalidDataException("Unsupported WAV format. Use PCM or 32-bit float WAV.");
        floating = format == 3;
        bytesPerSample = bits / 8;
        Frames = dataLength / align;
        bytes = new byte[BlockFrames * align];
        Seek(0);
      }
      catch
      {
        file.Dispose();
        throw;
      }
    }

    internal void Seek(long value)
    {
      file.Position = dataOffset + value * Channels * bytesPerSample;
      frame = value;
    }

    internal int Read(float[] output, int frames)
    {
      int count = (int)Math.Min(frames, Frames - frame);
      int samples = count * Channels;
      file.ReadExactly(bytes.AsSpan(0, samples * bytesPerSample));
      for (int i = 0, offset = 0; i < samples; i++, offset += bytesPerSample)
      {
        var data = bytes.AsSpan(offset, bytesPerSample);
        output[i] = bytesPerSample switch
        {
          1 => (data[0] - 128) / 128f,
          2 => BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f,
          3 => ((data[0] << 8) | (data[1] << 16) | (data[2] << 24)) / 2147483648f,
          _ => floating ? BinaryPrimitives.ReadSingleLittleEndian(data)
                        : BinaryPrimitives.ReadInt32LittleEndian(data) / 2147483648f,
        };
      }
      frame += count;
      return samples;
    }

    public void Dispose() => file.Dispose();
  }
}
