using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace WallpaperEngine.Services.WallpaperSources;

public sealed class SourcePreferences
{
    private readonly string _path;
    private readonly Dictionary<string, bool> _values;
    public string? LoadError { get; }
    public SourcePreferences(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WallpaperThing", "online-sources.json");
        _values = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(_path));
                if (loaded != null)
                    foreach (var item in loaded) _values[item.Key] = item.Value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { LoadError = "A forrásbeállítások nem olvashatók; az alapértékek érvényesek."; }
    }
    public bool IsEnabled(IWallpaperSource source) =>
        _values.TryGetValue(source.Id, out var enabled) ? enabled : source.EnabledByDefault;

    // Updating only this separate file leaves slideshow settings intact.
    public void SetEnabled(IWallpaperSource source, bool enabled)
    {
        _values[source.Id] = enabled;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(_values));
            File.Move(temp, _path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
