using BebooGarden.GameCore;
using Newtonsoft.Json;
using System;
using System.IO;

namespace BebooGarden.Save;

public class SaveManager
{

  private static readonly JsonSerializerSettings Settings = new()
  {
    ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
    NullValueHandling = NullValueHandling.Ignore,
    DefaultValueHandling = DefaultValueHandling.Populate,
    TypeNameHandling = TypeNameHandling.All,
    // Every object in a save carries the assembly it came from. The game logic moved to
    // BebooGarden.Core, which changed that for every type, and without this a save written before
    // the move names types that no longer exist anywhere - so it fails to load and the player is
    // handed a new garden while their real one sits on disk intact. See SaveTypeBinder.
    SerializationBinder = SaveTypeBinder.Instance
  };

  public static SaveParameters LoadSave()
  {
    GameHost.Current.SoundSystem.LoadMenuSounds();
    SaveParameters parameters = LoadJson() ?? new SaveParameters();
    // Saves written before TipsShown existed have no value for it. Anyone already past the
    // opening sequence has long since been told how to play, so do not tell them again.
    if (!parameters.Flags.NewGame) parameters.Flags.TipsShown = true;
    return parameters;
  }

  private static SaveParameters? LoadJson()
  {
    GamePaths.MigrateLegacyFiles();
    string saveFile = GamePaths.SaveFile;
    if (!File.Exists(saveFile)) return null;

    string json = File.ReadAllText(saveFile);
    try
    {
      var parameters = JsonConvert.DeserializeObject<SaveParameters>(json, Settings);
      if (parameters?.Flags is null || parameters.MapInfos is null
          || !parameters.MapInfos.TryGetValue(GameCore.World.MapPreset.garden, out var garden) || garden is null)
        throw new JsonSerializationException("The save is empty or is missing its garden data.");
      return parameters;
    }
    catch (JsonException error)
    {
      // Never start a new garden over the only copy of an unreadable save. A failed copy
      // must stop the load; the original stays in place if there is no room for a backup.
      string kept = Path.Combine(GamePaths.DataFolder,
          $"save-unreadable-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.dat");
      File.Copy(saveFile, kept, overwrite: false);
      File.AppendAllText(GamePaths.CrashLog,
          $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  save could not be read, kept a copy at {kept}"
          + $"{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
      return null;
    }
  }

  public static void WriteSave(SaveParameters parameters)
  {
    string json = JsonConvert.SerializeObject(parameters, Settings);
    string saveFile = GamePaths.SaveFile;
    // The autosave tick and Android's pause handler can overlap. Each write owns its temp file.
    string temp = $"{saveFile}.{Guid.NewGuid():N}.tmp";
    try
    {
      using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
      {
        using (var writer = new StreamWriter(stream, leaveOpen: true)) writer.Write(json);
        stream.Flush(flushToDisk: true);
      }

      if (File.Exists(saveFile)) File.Replace(temp, saveFile, null);
      else File.Move(temp, saveFile);
    }
    finally
    {
      File.Delete(temp);
    }
  }
}