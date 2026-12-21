using System;
using System.IO;
using System.Linq;
using SoundAmp.Core;

public static class Checks
{
    private sealed class Stub : IAudioOutput
    {
        public int Opens, Active;
        public bool Ended {get;set;}
        public bool Failed {get;set;}
        public double Duration => 100;
        public double Position {get;private set;}
        public void Close() { Active = 0; Ended = Failed = false; Position = 0; }
        public bool Open(string path) { Opens++; return path != "bad"; }
        public bool Play() { Check(++Active == 1, "overlap"); return true; }
        public void Pause() => Active = 0;
        public bool Seek(double seconds) { Position = seconds; return true; }
        public void Configure(double v, Equalizer eq) { }
        public void Dispose() => Close();
    }
    static void Check(bool ok, string step)
    {
        if (!ok) throw new Exception(step);
    }

    public static void Main()
    {
        var stub = new Stub();
        using var p = new Playback(stub);
        p.Add(new[] { new Track("a"), new Track("b"), new Track("a") });
        var first = p.Current;
        p.Toggle(); p.Seek(56); Check(!p.Playing && p.Position == 56, "seek on pause");
        p.Toggle(); stub.Ended = true; p.Tick();
        Check(p.Current == p.Queue[1] && p.Playing, "advance");
        p.Step(1); Check(p.Current != first && p.Current == p.Queue[2], "duplicates");
        p.Shuffle(); Check(p.Current == p.Queue[0], "shuffle"); p.Shuffle();
        p.Repeat = RepeatMode.One;
        stub.Ended = true; p.Tick(); Check(p.Current == p.Queue[2], "repeat one");
        p.Repeat = RepeatMode.All;
        stub.Ended = true; p.Tick(); Check(p.Current == first, "repeat all");
        p.Move(0, 1); Check(p.Current == p.Queue[1], "reorder");
        p.Remove(1); Check(p.Current == p.Queue[1] && p.Current != first, "remove");
        int n = stub.Opens;
        p.Add(new[] { new Track("bad"), new Track("bad") }, true);
        Check(!p.Playing && stub.Opens == n + 2, "bounded skip");
        p.Add(new[] { new Track("bad"), new Track("b") }, true);
        Check(p.Playing && p.Current?.Source == "b", "skip");
        var temp = Directory.CreateTempSubdirectory("soundamp-tests-");
        try
        {
            string path = Path.Combine(temp.CreateSubdirectory("Альбом").FullName, "Песня #1.MP3");
            File.WriteAllBytes(path, []);
            File.WriteAllText(Path.ChangeExtension(path, ".lrc"), "[00:01.00]Первая <00:02.00>строка\n[00:04.00]Другая строка");
            var song = Library.LoadLyrics(path);
            Check(song.Index(0) == -1 && song.Index(2) == 0 && song.lines[0].SeekTime(8) == 2 &&
                  song.lines[0].Fraction(2.2) > .5 && song.lines[1].SeekTime(8) == 4, "LRC");
            var items = Library.Discover(new[] { temp.FullName });
            Check(items.Single().Source == path, "folder");
            p.Add(items, true);
            p.SetVolume(0);
            p.Eq.SetLevels(Equalizer.Presets[3].Levels);
            Check(!p.Eq.Enabled && p.Eq.Name == "Рок", "preset while off");
            p.Eq.Levels[3] = -9;
            Check(Equalizer.Presets[3].Levels[3] != -9, "immutable preset");
            string state = Path.Combine(temp.FullName, "local.json");
            new Profile().Save(state, p);
            using var restored = new Playback(new Stub());
            Profile.Read(state).Restore(restored);
            Check(!restored.Playing && restored.Queue.Single().Source == path && restored.Volume == 0 &&
                  !restored.Eq.Enabled && restored.Eq.Levels[3] == -9, "restore");
        }
        finally { temp.Delete(true); }
        Console.WriteLine("OK queue, one stream, seek, shuffle, repeat, broken files, LRC, EQ, profile");
    }
}
