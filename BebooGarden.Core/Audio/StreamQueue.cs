using System;
using System.Collections.Generic;

namespace BebooGarden.Audio;

/// <summary>Four bounded PCM blocks per playing stream, filled independently of the game tick.</summary>
internal sealed class StreamQueue : IDisposable
{
  private readonly PcmReader reader;
  private readonly uint[] buffers = new uint[4];
  private readonly Queue<(long Frame, int Count)> queuedFrames = new(4);
  private readonly short[] samples;
  private readonly bool looping;
  private readonly long first, end;
  private long endOfAudio;
  private bool exhausted;
  private int Queued => queuedFrames.Count;

  internal StreamQueue(Clip clip, (long Start, long End)? loop, long initialFrame)
  {
    looping = clip.Loops;
    (first, end) = looping && loop.HasValue ? loop.Value : (0, clip.Frames);
    endOfAudio = end;
    reader = new PcmReader(clip.Path, clip.Spatial);
    samples = new short[PcmReader.BlockFrames * reader.Channels];
    try
    {
      reader.Seek(initialFrame >= end && looping ? first : Math.Min(initialFrame, end));
      for (int i = 0; i < buffers.Length; i++)
      {
        Al.alGenBuffers(1, out buffers[i]);
        Al.Check("allocate stream buffer");
      }
    }
    catch
    {
      Dispose();
      throw;
    }
  }

  internal void Prime(uint source)
  {
    foreach (uint buffer in buffers)
      if (!Fill(source, buffer)) break;
  }

  internal long PlaybackFrame(uint source)
  {
    Al.alGetSourcei(source, Al.SampleOffset, out int offset);
    foreach (var block in queuedFrames)
    {
      if (offset < block.Count)
      {
        long frame = block.Frame + offset;
        return looping && frame >= endOfAudio && endOfAudio > first
            ? first + (frame - endOfAudio) % (endOfAudio - first) : frame;
      }
      offset -= block.Count;
    }
    return reader.Position;
  }

  internal bool Pump(uint source)
  {
    Al.alGetSourcei(source, Al.Processed, out int processed);
    while (processed-- > 0)
    {
      Al.alSourceUnqueueBuffers(source, 1, out uint buffer);
      Al.Check("unqueue stream buffer");
      queuedFrames.Dequeue();
      Fill(source, buffer);
    }
    Al.alGetSourcei(source, Al.SourceState, out int state);
    if (Queued == 0) return false;
    if (state == Al.Stopped) Al.alSourcePlay(source); // recover after an underrun
    return true;
  }

  private bool Fill(uint source, uint buffer)
  {
    if (exhausted) return false;
    int count = 0;
    long start = reader.Position;
    int retriesWithoutData = 0;
    while (count < PcmReader.BlockFrames)
    {
      if (reader.Position >= endOfAudio)
      {
        if (!looping || first >= endOfAudio) { exhausted = true; break; }
        reader.Seek(first);
        if (count == 0) start = first;
      }
      int take = (int)Math.Min(PcmReader.BlockFrames - count, endOfAudio - reader.Position);
      int read = reader.Read(samples, count, take);
      if (read == 0)
      {
        // For some MP3 headers the advertised frame count is a little longer than actual PCM.
        endOfAudio = reader.Position;
        if (++retriesWithoutData > 1) { exhausted = true; break; }
      }
      else { retriesWithoutData = 0; count += read; }
    }
    if (count == 0) return false;
    Al.alBufferData(buffer, reader.Channels == 1 ? Al.Mono16 : Al.Stereo16, samples,
        count * reader.Channels * sizeof(short), reader.Rate);
    Al.alSourceQueueBuffers(source, 1, in buffer);
    Al.Check("queue stream buffer");
    queuedFrames.Enqueue((start, count));
    return true;
  }

  public void Dispose()
  {
    reader.Dispose();
    foreach (uint buffer in buffers)
      if (buffer != 0) Al.alDeleteBuffers(1, in buffer);
  }
}
