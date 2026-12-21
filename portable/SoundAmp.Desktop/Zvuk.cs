using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;

namespace SoundAmp.Desktop;

internal sealed partial class PlayerWindow
{
    static class Web
    {
        const string Lib = "soundamp_web";
        [DllImport(Lib)] internal static extern void sa_web_open(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string js, [MarshalAs(UnmanagedType.LPUTF8Str)] string? fixture);
        [DllImport(Lib)] internal static extern void sa_web_close();
        [DllImport(Lib)] internal static extern void sa_web_show();
        [DllImport(Lib)] internal static extern void sa_web_command([MarshalAs(UnmanagedType.LPUTF8Str)] string js);
        [DllImport(Lib)] static extern IntPtr sa_web_state();

        internal sealed record Snapshot(string title="",string artist="",bool playing=false,double duration=0,
            double position=0,bool shuffle=false,bool repeat=false,bool notice=false,bool error=false);
        internal static Snapshot State()
        {
            var json = Marshal.PtrToStringUTF8(sa_web_state());
            try { return json == null ? new() : JsonSerializer.Deserialize<Snapshot>(json) ?? new(); }
            catch (JsonException) { return new(error:true); }
        }
        internal static void Send(string key, double value = 0)
        {
            // Only fixed transport commands and finite numeric arguments cross the bridge.
            if (double.IsFinite(value)) sa_web_command($"window.__soundAmp?.('{key}',{JsonSerializer.Serialize(value)})");
        }
    }

    bool online, volumeSent;
    long nextRead;
    Deck[] visibleFiles = [];
    readonly Button openZvuk, useFiles;
    readonly Slider volume;
    Web.Snapshot webState = new();

    static string Embedded(string name)
    {
        using var stream = typeof(PlayerWindow).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    void ShowZvuk()
    {
        if (!OperatingSystem.IsMacOS()) return;
        if (online) { Web.sa_web_show(); return; }
        if (player.Playing) player.Toggle();
        visibleFiles = panels.Keys.Where(p=>p.IsVisible).ToArray();
        foreach (var pane in visibleFiles) pane.Hide();
        string script = Embedded("zvuk.js");
        if (testing) script=script.Replace("/*FIXTURE*/false","true");
        Web.sa_web_open(script, testing ? """
            <!doctype html><meta charset="utf-8"><footer>
            <button title="Следующий" onclick="document.querySelector('audio').currentTime=4">next</button>
            <button title="Shuffle" aria-pressed="false" onclick="this.setAttribute('aria-pressed','true')">shuffle</button>
            </footer><audio id="test"></audio><script>
            const a=document.querySelector('audio');
            const buffer=new ArrayBuffer(160044), view=new DataView(buffer);
            for(const [i,t] of [[0,'RIFF'],[8,'WAVEfmt '],[36,'data']])
              for(let j=0;j<t.length;j++) view.setUint8(i+j,t.charCodeAt(j));
            for(const [i,n] of [[4,160036],[16,16],[24,8000],[28,16000],[40,160000]]) view.setUint32(i,n,true);
            for(const [i,n] of [[20,1],[22,1],[32,2],[34,16]]) view.setUint16(i,n,true);
            a.src=URL.createObjectURL(new Blob([buffer],{type:'audio/wav'}));
            a.muted=true; a.play();
            </script>
            """ : null);
        online=true; volumeSent=false; nextRead=0;
        webState=new();
        foreach (var key in panels.Values) key.IsEnabled=false;
        Lit(openZvuk,true); Lit(useFiles,false);
        noticeUntil=0;
        Refresh();
    }

    void UseFiles()
    {
        if (!online) return;
        Web.sa_web_close();
        online=false;
        foreach (var key in panels.Values) key.IsEnabled=true;
        foreach (var pane in visibleFiles) pane.Show(this);
        Lit(openZvuk,false); Lit(useFiles,true);
        noticeUntil=0;
        Refresh();
    }

    void Dispatch(string key, Action local)
    {
        if (online) Web.Send(key); else local();
    }
    void TogglePlay() => Dispatch("toggle",player.Toggle);

    void PaintWeb()
    {
        if (Environment.TickCount64 < nextRead) return;
        nextRead = Environment.TickCount64 + 320;
        webState=Web.State();
        if (!volumeSent && (webState.duration>0 || webState.playing))
        {
            Web.Send("volume",volume.Value);
            volumeSent=true;
        }
        if (webState.notice) Hint("Откройте «Звук» для этой команды");
        status.Text=webState.playing?"PLAY":"ЗВУК";
        play.Content=webState.playing?"Ⅱ":"▶";
        if (Environment.TickCount64>=noticeUntil)
            song.Text=webState.error?"Нет связи. Нажмите «Звук» ещё раз":
                string.IsNullOrEmpty(webState.title)?"Звук · выберите трек на сайте":webState.title;
        artist.Text=string.IsNullOrEmpty(webState.artist)?"ZVUK.COM":webState.artist;
        time.Text=Time(webState.position);
        duration.Text=Time(webState.duration);
        syncing=true;
        seek.Value=webState.duration>0 ? Math.Clamp(webState.position/webState.duration,0,1) : 0;
        syncing=false;
        Lit(shuffle,webState.shuffle); Lit(repeat,webState.repeat);
        repeat.Content="REPEAT";
    }

    async Task TestWeb()
    {
        ShowZvuk();
        async Task WaitFor(Func<Web.Snapshot,bool> check,string step)
        {
            for (int i=0;i<100;i++)
            {
                if (check(Web.State())) return;
                await Task.Delay(100);
            }
            throw new Exception("WKWebView " + step);
        }
        await WaitFor(s=>s.playing && s.duration>9 && s.position>0, "play");
        TogglePlay();
        await WaitFor(s=>!s.playing,"pause");
        Web.Send("seek",.2);
        await WaitFor(s=>Math.Abs(s.position-2)<.2,"seek");
        Web.Send("nexttrack");
        Web.Send("shuffle");
        await WaitFor(s=>s.position>=3.9 && s.shuffle,"next/shuffle");
        TogglePlay();
        await WaitFor(s=>s.playing && s.position>4,"resume");
        UseFiles();
        if (online || !queue.IsVisible || player.Playing) throw new Exception("Restore local mode");
        Console.WriteLine("OK WKWebView fixture playback, pause, seek, next, shuffle, resume, return to files");
    }
}
