using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace SoundAmp.Core;

public static class Library
{
    public static readonly string[] Extensions = { ".mp3", ".flac", ".wav" };
    public static Track[] Discover(IEnumerable<string> paths, CancellationToken token = default)
    {
        var found = new List<Track>();
        var pending = new Stack<string>(paths.Reverse());
        while (pending.TryPop(out string? path))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                path = Path.GetFullPath(path);
                if (File.Exists(path))
                {
                    if (Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                        found.Add(new Track(path));
                }
                else if (Directory.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                {
                    var items = Directory.GetFileSystemEntries(path);
                    Array.Sort(items, StringComparer.Ordinal);
                    for (int i = items.Length - 1; i >= 0; --i) pending.Push(items[i]);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return found.ToArray();
    }

    public static Lyrics LoadLyrics(string path)
    {
        var info = new FileInfo(Path.ChangeExtension(path, ".lrc"));
        try
        {
            if (info.Exists && info.Length <= 1024 * 1024) return new Lyrics(File.ReadAllText(info.FullName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new Lyrics("");
    }
}

public record PanelState(int X, int Y, double Width, double Height, bool Open);

public sealed class Profile
{
    public string[] Files { get; set; } = [];
    public int[] Levels { get; set; } = new int[11];
    public bool Enabled { get; set; }
    public double Volume { get; set; } = .7;
    public RepeatMode Repeat { get; set; }
    public bool Pin { get; set; }
    public bool Shuffle { get; set; }
    public Dictionary<string,PanelState> Panels { get; set; } = new();

    public static Profile Read(string filename)
    {
        try
        {
            var p = JsonSerializer.Deserialize<Profile>(File.ReadAllText(filename));
            if (p?.Levels is { Length: 11 } && p.Files != null && p.Panels != null) return p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new Profile();
    }

    public void Restore(Playback player)
    {
        player.Eq.Enabled = Enabled;
        player.Eq.SetLevels(Levels);
        player.SetVolume(Volume);
        player.Repeat = Repeat;
        player.Add(Files.Where(p => !string.IsNullOrEmpty(p) && Path.IsPathFullyQualified(p)).Select(p => new Track(p)), true, false);
        if (Shuffle != player.Shuffled) player.Shuffle();
    }

    public void Save(string filename, Playback player)
    {
        Files = player.Original.Select(t => t.Source).ToArray();
        Levels = player.Eq.Levels.ToArray();
        Enabled = player.Eq.Enabled;
        Volume = player.Volume;
        Repeat = player.Repeat;
        Shuffle = player.Shuffled;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filename))!);
        string tmp = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this));
        File.Move(tmp, filename, true);
    }
}
