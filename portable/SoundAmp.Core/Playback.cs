using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoundAmp.Core;

public enum RepeatMode { Off, All, One }

public sealed record Preset(string Name, int[] Levels);

public sealed class Equalizer
{
    public static readonly Preset[] Presets = {
        new("Ровно",new int[11]),
        new("Больше баса",new[]{-5,5,5,3,1,0,0,0,0,0,0}),
        new("Вокал",new[]{-4,-3,-2,-1,0,2,3,4,2,0,-1}),
        new("Рок",new[]{-4,4,3,1,-1,-2,0,2,3,4,3}),
        new("Электроника",new[]{-5,5,4,2,0,-1,1,0,2,3,4}),
        new("Мягкое звучание",new[]{-2,1,2,1,1,0,0,-1,-2,-3,-4}),
    };
    public bool Enabled { get; set; }
    public int[] Levels { get; } = new int[11];

    public void SetLevels(int[] values)
    {
        if (values.Length != Levels.Length) throw new ArgumentException(nameof(values));
        for (int i = 0; i < Levels.Length; i++) Levels[i] = Math.Clamp(values[i], -12, 12);
    }

    public string Name => Presets.FirstOrDefault(p => Levels.SequenceEqual(p.Levels))?.Name ?? "Своя настройка";
}

// A track is one occurrence in a queue. Repeated paths have distinct identities.
public sealed class Track(string source)
{
    public string Source { get; } = source;
    public string Title { get; set; } = Path.GetFileNameWithoutExtension(source);
    public string Artist { get; set; } = "";
    public double Duration { get; set; }
    public string Name => Artist.Length == 0 ? Title : Artist + " — " + Title;
}

public interface IAudioOutput : IDisposable
{
    bool Open(string source);
    void Close();
    bool Play();
    void Pause();
    bool Seek(double seconds);
    void Configure(double volume, Equalizer eq);
    double Duration { get; }
    double Position { get; }
    bool Ended { get; }
    bool Failed { get; }
    bool DeviceUnavailable => false;
}

public sealed class Playback(IAudioOutput output) : IDisposable
{
    readonly List<Track> original = new(), order = new();
    public IReadOnlyList<Track> Queue => order;
    public IReadOnlyList<Track> Original => original;
    public Track? Current { get; private set; }
    public bool Playing { get; private set; }
    public bool Shuffled { get; private set; }
    public RepeatMode Repeat { get; set; }
    public double Position => Current == null ? 0 : output.Position;
    public Equalizer Eq { get; } = new();
    public double Volume { get; private set; } = .7;
    public event Action<string>? Notice;
    public event Action? Changed;
    int failed;
    bool finished;

    public void SetVolume(double value)
    {
        Volume = Math.Clamp(value, 0, 1);
        Apply();
    }
    public void Apply() => output.Configure(Volume, Eq);

    public void Add(IEnumerable<Track> tracks, bool replace = false, bool autoplay = true)
    {
        var items = tracks.ToArray();
        if (items.Length == 0) return;
        if (replace) Clear();
        bool empty = order.Count == 0;
        original.AddRange(items);
        if (Shuffled) Random.Shared.Shuffle(items);
        order.AddRange(items);
        if (empty && autoplay) Start(0);
        else Changed?.Invoke();
    }

    public void Shuffle()
    {
        Shuffled = !Shuffled;
        order.Clear();
        order.AddRange(original);
        if (Shuffled)
        {
            if (Current != null) { order.Remove(Current); order.Insert(0, Current); }
            int first = Current == null ? 0 : 1;
            for (int i = order.Count - 1; i > first; --i)
            {
                int j = Random.Shared.Next(first, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
        }
        Changed?.Invoke();
    }

    public void Move(int i, int delta)
    {
        int j = i + delta;
        if (Shuffled || i < 0 || i >= order.Count || j < 0 || j >= order.Count) return;
        var item = order[i];
        order.RemoveAt(i); order.Insert(j, item);
        original.RemoveAt(i); original.Insert(j, item);
        Changed?.Invoke();
    }

    public void Remove(int i)
    {
        if (i < 0 || i >= order.Count) return;
        var item = order[i];
        order.RemoveAt(i);
        original.Remove(item);
        if (item == Current)
        {
            bool resume = Playing;
            Stop();
            if (resume && i < order.Count) { Start(i); return; }
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        Stop();
        original.Clear(); order.Clear();
        Changed?.Invoke();
    }

    public void Stop()
    {
        output.Close();
        Current = null;
        failed = 0;
        Playing = finished = false;
    }

    public void Start(int index) => Load(index, 1, 0);

    void Load(int index, int direction, int errors)
    {
        if (index < 0 || index >= order.Count) return;
        Stop();
        // Damaged or missing files must not loop forever even in repeat mode.
        while (errors < order.Count)
        {
            var next = order[index];
            if (output.Open(next.Source))
            {
                Apply();
                if (output.Play())
                {
                    Current = next;
                    next.Duration = output.Duration;
                    Playing = true;
                    failed = errors;
                    break;
                }
                output.Close();
            }
            if (output.DeviceUnavailable)
            {
                Notice?.Invoke("Проверьте устройство вывода звука");
                break;
            }
            Notice?.Invoke("Не удалось открыть " + next.Name);
            errors++;
            index += direction;
            if (index < 0 || index >= order.Count)
            {
                if (Repeat != RepeatMode.All) break;
                index = direction > 0 ? 0 : order.Count - 1;
            }
        }
        Changed?.Invoke();
    }

    public void Toggle()
    {
        if (Current == null || finished) { Start(0); return; }
        if (Playing) { output.Pause(); Playing = false; }
        else if (!(Playing = output.Play())) Notice?.Invoke("Проверьте устройство вывода звука");
    }

    public void Seek(double seconds)
    {
        if (Current == null) return;
        if (output.Seek(Math.Clamp(seconds, 0, Current.Duration))) finished = false;
        else { Playing = false; Notice?.Invoke("Не удалось перемотать трек"); }
    }

    public void Step(int direction) => Advance(direction, false, 0);

    void Advance(int direction, bool automatic, int errors)
    {
        if (order.Count == 0) return;
        int i = Current == null ? (direction > 0 ? 0 : order.Count - 1) : order.IndexOf(Current);
        if (Current != null && (!automatic || Repeat != RepeatMode.One || errors > 0)) i += direction;
        if (i < 0 || i >= order.Count)
        {
            if (Repeat != RepeatMode.All) return;
            i = direction > 0 ? 0 : order.Count - 1;
        }
        Load(i, direction, errors);
    }

    public void Tick()
    {
        if (!Playing) return;
        bool error = output.Failed;
        if (!error && !output.Ended) return;
        output.Pause();
        Playing = false;
        finished = true;
        if (error) Notice?.Invoke("Ошибка чтения аудио");
        Advance(1, true, error ? failed + 1 : 0);
    }

    public void Dispose() => output.Dispose();
}
