using System.Runtime.InteropServices;
using SoundAmp.Core;

namespace SoundAmp.Desktop;

internal sealed class Output : IAudioOutput
{
    const string Lib = "soundamp_audio";
    [DllImport(Lib)] static extern IntPtr sa_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int offline, out int deviceError);
    [DllImport(Lib)] static extern void sa_close(IntPtr p);
    [DllImport(Lib)] static extern int sa_play(IntPtr p);
    [DllImport(Lib)] static extern void sa_pause(IntPtr p);
    [DllImport(Lib)] static extern int sa_seek(IntPtr p, double seconds);
    [DllImport(Lib)] static extern int sa_state(IntPtr p);
    [DllImport(Lib)] static extern double sa_duration(IntPtr p);
    [DllImport(Lib)] static extern double sa_position(IntPtr p);
    [DllImport(Lib)] static extern void sa_mix(IntPtr p, double volume, int[] levels);
    [DllImport(Lib)] static extern double sa_probe(IntPtr p);

    IntPtr handle;
    static readonly int[] Flat = new int[11];
    public double Duration => handle == IntPtr.Zero ? 0 : sa_duration(handle);
    public double Position => handle == IntPtr.Zero ? 0 : sa_position(handle);
    public bool Ended => handle != IntPtr.Zero && sa_state(handle) == 1;
    public bool Failed => handle != IntPtr.Zero && sa_state(handle) < 0;
    public bool DeviceUnavailable { get; private set; }
    public bool Play()
    {
        DeviceUnavailable = handle == IntPtr.Zero || sa_play(handle) == 0;
        return !DeviceUnavailable;
    }
    public void Pause() { if (handle != IntPtr.Zero) sa_pause(handle); }
    public bool Seek(double seconds) => handle != IntPtr.Zero && sa_seek(handle, seconds) != 0;
    public void Configure(double volume, Equalizer eq)
    {
        if (handle != IntPtr.Zero) sa_mix(handle, volume, eq.Enabled ? eq.Levels : Flat);
    }
    public bool Open(string path)
    {
        Close();
        handle = sa_open(path, 0, out int error);
        DeviceUnavailable = error != 0;
        return handle != IntPtr.Zero;
    }
    public void Close()
    {
        if (handle != IntPtr.Zero) sa_close(handle);
        handle = IntPtr.Zero;
    }
    public void Dispose() => Close();

    internal static void SelfTest(bool checkDevice=false)
    {
        string path = Path.Combine(Path.GetTempPath(), $"Музыка-{Guid.NewGuid():N}.wav");
        try
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write("RIFF"u8); w.Write(96036); w.Write("WAVEfmt "u8); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(48000); w.Write(96000);
                w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(96000);
                for (int i=0; i<48000; ++i) w.Write((short)(8192 * Math.Sin(i * Math.PI / 24)));
            }
            using var o = new Output { handle = sa_open(path, 1, out _) };
            if (o.Duration != 1) throw new Exception("WAV decode");
            var eq = new Equalizer();
            eq.Levels[6] = -12;
            o.Configure(1, eq);
            double dry = sa_probe(o.handle);
            eq.Enabled = true;
            o.Configure(1, eq);
            if (!o.Seek(.25) || o.Position != .25 || dry < .1 || Math.Abs(sa_probe(o.handle)/dry-.251) > .04)
                throw new Exception("EQ or seek");
            sa_probe(o.handle); sa_probe(o.handle); sa_probe(o.handle);
            if (!o.Ended || o.Failed) throw new Exception("end of stream");
            Console.WriteLine("OK native WAV decode, EQ, seek, EOF");
            if (checkDevice)
            {
                if (!o.Open(path) && o.DeviceUnavailable)
                {
                    Console.WriteLine("SKIP physical output unavailable on runner");
                    return;
                }
                o.Configure(0,eq);
                if (!o.Play() || !SpinWait.SpinUntil(()=>o.Position>.08,4000))
                    throw new Exception("CoreAudio callback not advancing");
                o.Pause();
                Console.WriteLine("OK CoreAudio playback callback (muted)");
            }
        }
        finally { File.Delete(path); }
    }
}
