using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SoundAmp.Core;

namespace SoundAmp.Desktop;

internal sealed partial class PlayerWindow : Deck
{
    readonly Playback player = new(new Output());
    readonly Deck queue = new("queue", "PLAYLIST", 462, 290, 355, 127);
    readonly Deck equalizer = new("eq", "EQUALIZER", 462, 228, 403, 191);
    readonly Deck lyrics = new("lyrics", "СЛОВА", 380, 330, 260, 145);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim importGate = new(1,1);
    readonly TextBlock time = Text("00:00", 27), duration = Text("00:00", 11, Dim);
    readonly TextBlock song = Text("Перетащите музыку сюда", 14), artist = Text("MP3   FLAC   WAV", 11, Dim);
    readonly TextBlock status = Text("STOP", 10), count = Text("", 11);
    readonly Slider seek = new() { Minimum = 0, Maximum = 1, Height = 23 };
    readonly ListBox list = new() { Background = Brushes.Black, BorderThickness = new Thickness(0) };
    readonly Button play, pin, shuffle, repeat, pl, eq, words;
    readonly string profileFile = Path.Combine(OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
        : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,Environment.SpecialFolderOption.Create),
        "SoundAmp-Portable", "local-v1.json");
    readonly Profile profile;
    readonly bool testing;
    readonly Dictionary<Deck,Button> panels;
    bool syncing, closing, moving;
    long noticeUntil;
    Track? shown;
    PixelPoint last;

    public PlayerWindow(string[] args) : base("player", "SOUNDAMP", 462, 198, 415, 198)
    {
        testing = args is ["--ui-check"];
        profile = testing ? new Profile() : Profile.Read(profileFile);
        profile.Restore(player);
        pin = KeyButton("◆ PIN", () => SetPin(!Topmost), "Поверх окон");
        play = KeyButton("▶", TogglePlay, "Играть / пауза", true);
        repeat = KeyButton("REPEAT", () => Dispatch("repeat",()=> { player.Repeat = (RepeatMode)(((int)player.Repeat+1)%3); Refresh(); }));
        shuffle = KeyButton("SHUFFLE", () => Dispatch("shuffle",player.Shuffle));
        pl = KeyButton("PL", () => Toggle(queue));
        words = KeyButton("СЛОВА", () => Toggle(lyrics));
        eq = KeyButton("EQ", () => Toggle(equalizer));
        panels = new() { [queue]=pl, [equalizer]=eq, [lyrics]=words };
        SetPin(profile.Pin);
        volume = new Slider { Minimum=0, Maximum=1, Value=player.Volume, Height=27 };
        volume.ValueChanged += (_,_) => {
            player.SetVolume(volume.Value);
            if (online) Web.Send("volume",volume.Value);
        };
        seek.ValueChanged += (_,_) =>
        {
            if (syncing) return;
            if (online) Web.Send("seek",seek.Value);
            else if (player.Current is { } t) player.Seek(t.Duration*seek.Value);
        };
        var display = Row("101,*",
            Stack("*,18", time, Row("*,*", status, duration)), Stack("*,23", song, artist));
        var transport = Row("*,*,*,*,*,*,1.4*", KeyButton("|◀", () => Dispatch("previoustrack",()=>player.Step(-1)), "Назад", true),
            play, KeyButton("▶|", () => Dispatch("nexttrack",()=>player.Step(1)), "Далее", true), pl, eq, words, pin);
        useFiles=KeyButton("ФАЙЛЫ",UseFiles,"Вернуться к локальной очереди");
        openZvuk=KeyButton("ЗВУК ↗",ShowZvuk,"Открыть Звук и войти на сайте");
        Lit(useFiles,true);
        var files=Row("*,*,*", KeyButton("ОТКРЫТЬ", () => Pick(false,true), "Заменить очередь"),
            KeyButton("+ ФАЙЛЫ", () => Pick(false,false)), KeyButton("+ ПАПКА", () => Pick(true,false)));
        SetBody(Stack("*,24,30,30,30", Well(display), seek, transport,
            Row("*,*,38,1.9*", shuffle, repeat, Text(" VOL", 11, Dim), volume),
            OperatingSystem.IsMacOS() ? Row("70,78,*",useFiles,openZvuk,files) : files));
        SetupQueue();
        SetupEq();
        SetupLyrics();
        foreach (var panel in panels.Keys)
        {
            panel.Dismissed += Refresh;
            panel.Closing += (_, e) =>
            {
                // Avalonia asks owned panels first when the player exits.
                if (closing || e.CloseReason != WindowCloseReason.WindowClosing) return;
                e.Cancel = true;
                panel.Dismiss();
            };
            panel.KeyDown += (_, e) => { if (e.Key == Key.Escape) panel.Dismiss(); };
        }
        foreach (Deck window in panels.Keys.Append(this))
        {
            window.AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
            DragDrop.SetAllowDrop(window,true);
            window.AddHandler(DragDrop.DragOverEvent, (_,e) =>
            {
                e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            });
            window.AddHandler(DragDrop.DropEvent, async (_,e) =>
            {
                var files = e.DataTransfer.TryGetFiles();
                if (files != null) await Import(Paths(files), false);
            });
        }
        player.Notice += Hint;
        player.Changed += Refresh;
        Opened += async (_,_) =>
        {
            RestoreWindows();
            Refresh();
            if (testing)
            {
                Toggle(equalizer); Toggle(lyrics);
                player.Add(new[] { new Track("Test track.wav") }, false, false);
                DispatcherTimer.RunOnce(async () =>
                {
                    if (!queue.IsVisible || !equalizer.IsVisible || !lyrics.IsVisible || list.ItemCount != 1)
                        throw new Exception("Panels or queue unavailable");
                    Console.WriteLine("OK Avalonia main, PL, EQ, lyrics");
                    if (OperatingSystem.IsMacOS()) await TestWeb();
                    player.Clear();
                    if (list.ItemCount != 0) throw new Exception("Stale queue after clear");
                    player.Add(new[] { new Track("Restore.wav") }, false, false);
                    if (list.ItemCount != 1) throw new Exception("Queue not restored");
                    Close();
                    if (!closing) throw new Exception("Panel cancelled player exit");
                    Console.WriteLine("OK queue restored and main window closed with panels open");
                },TimeSpan.FromMilliseconds(750));
                return;
            }
            timer.Start();
            if (args.Length != 0) await Import(args, true);
            else await ReadTags(player.Original.ToArray());
        };
        timer.Tick += (_,_) => { player.Tick(); PaintClock(); };
        Closing += (_,_) =>
        {
            closing = true;
            timer.Stop();
            lifetime.Cancel();
            if (!testing) Save();
            if (online) Web.sa_web_close();
            player.Dispose();
        };
    }

    void SetPin(bool value)
    {
        Topmost = value;
        foreach (var p in panels.Keys) p.Topmost = value;
        Lit(pin, value);
    }
    void Toggle(Deck p)
    {
        if (p.IsVisible) p.Dismiss();
        else { p.Show(this); p.Activate(); }
        Refresh();
    }
    void Place(Deck window, PixelPoint pos)
    {
        var area = Screens.ScreenFromPoint(pos)?.WorkingArea ?? Screens.Primary?.WorkingArea;
        if (area is { } r)
        {
            int xmax = Math.Max(r.X, r.Right - (int)(window.Width*RenderScaling));
            int ymax = Math.Max(r.Y, r.Bottom - (int)(window.FullHeight*RenderScaling));
            pos = new PixelPoint(Math.Clamp(pos.X,r.X,xmax), Math.Clamp(pos.Y,r.Y,ymax));
        }
        window.Position = pos;
    }
    void RestoreWindows()
    {
        profile.Panels.TryGetValue(Id,out var saved);
        void SizeFrom(Deck w, PanelState? state)
        {
            if (state == null) return;
            w.Width = Math.Clamp(state.Width,w.MinWidth,2400);
            w.Height = Math.Clamp(state.Height,w.MinHeight,1600);
        }
        SizeFrom(this,saved);
        Place(this, saved != null ? new PixelPoint(saved.X,saved.Y) :
            new PixelPoint((Screens.Primary?.WorkingArea.X ?? 0)+65,(Screens.Primary?.WorkingArea.Y ?? 0)+80));
        int w = (int)Math.Round(Width*RenderScaling), h = (int)Math.Round(Height*RenderScaling);
        foreach (var panel in panels.Keys)
        {
            profile.Panels.TryGetValue(panel.Id,out var state);
            SizeFrom(panel,state);
            int x = state?.X ?? (panel == queue ? 0 : w);
            int y = state?.Y ?? (panel == queue ? h : panel == lyrics ? (int)(equalizer.Height*RenderScaling) : 0);
            Place(panel,new PixelPoint(Position.X+x,Position.Y+y));
            if (state?.Open ?? panel == queue) panel.Show(this);
        }
        last = Position;
        PositionChanged += (_,_) =>
        {
            if (moving || closing || WindowState != WindowState.Normal) return;
            moving = true;
            int dx = Position.X - last.X, dy = Position.Y - last.Y;
            last = Position;
            foreach (var p in panels.Keys) Place(p,new PixelPoint(p.Position.X+dx,p.Position.Y+dy));
            moving = false;
        };
    }
    void Save()
    {
        profile.Pin = Topmost;
        foreach (var w in panels.Keys.Append(this))
        {
            int x = w.Position.X, y = w.Position.Y;
            if (w != this) { x-=Position.X; y-=Position.Y; }
            profile.Panels[w.Id] = new PanelState(x,y,w.Width,w.FullHeight,w.IsVisible || (online && visibleFiles.Contains(w)));
        }
        try { profile.Save(profileFile,player); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); }
    }

    static string[] Paths(IEnumerable<IStorageItem> items) => items.Select(i=>i.TryGetLocalPath()).OfType<string>().ToArray();
    async void Pick(bool folder, bool replace)
    {
        try
        {
            string[] paths = folder
                ? Paths(await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = true }))
                : Paths(await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    AllowMultiple = true,
                    FileTypeFilter = new[] { new FilePickerFileType("MP3, FLAC, WAV") {
                        Patterns = Library.Extensions.Select(e => "*" + e).ToArray(),
                        AppleUniformTypeIdentifiers = new[] { "public.audio" } } }
                }));
            if (paths.Length > 0) await Import(paths,replace);
        }
        catch (Exception e) { Hint("Не удалось открыть диалог. Перетащите файлы."); Console.Error.WriteLine(e.Message); }
    }

    async Task Import(string[] paths,bool replace)
    {
        await importGate.WaitAsync();
        Track[] added;
        try
        {
            if (closing) return;
            Hint("Поиск аудиофайлов…");
            added = await Task.Run(()=>Library.Discover(paths,lifetime.Token));
            if (closing) return;
            if (added.Length == 0) { Hint("Нет файлов MP3, WAV или FLAC"); return; }
            UseFiles();
            noticeUntil = 0;
            player.Add(added,replace);
            if (!queue.IsVisible) Toggle(queue);
        }
        catch (OperationCanceledException) { return; }
        finally { importGate.Release(); }
        await ReadTags(added);
    }

    async Task ReadTags(Track[] tracks)
    {
        foreach (var batch in tracks.Chunk(64))
        {
            if (closing) return;
            var info = await Task.Run(() => batch.Select(t =>
            {
                if (!lifetime.IsCancellationRequested)
                {
                    try
                    {
                        using var tag = TagLib.File.Create(t.Source);
                        return (track:t, title:tag.Tag.Title, artist:tag.Tag.JoinedPerformers, length:tag.Properties.Duration.TotalSeconds);
                    }
                    catch (Exception) { /* A missing tag must not remove a playable file. */ }
                }
                return (track:t, title:"", artist:"", length:0d);
            }).ToArray());
            if (closing) return;
            foreach (var row in info)
            {
                if (!string.IsNullOrWhiteSpace(row.title)) row.track.Title = row.title;
                row.track.Artist = row.artist ?? "";
                if (row.track.Duration == 0) row.track.Duration = row.length;
            }
            Refresh();
        }
    }

    void SetupQueue()
    {
        list.ItemTemplate = new FuncDataTemplate<Track>((t,_) =>
        {
            // Avalonia can clear a recycled row's data before detaching its presenter.
            if (t is null) return new Border();
            var active = t == player.Current;
            var label = Text((active ? "▶  " : "") + t.Name, 13, active ? Brushes.White : Green);
            var length = Text(t.Duration > 0 ? Time(t.Duration) : "", 11, Dim);
            length.HorizontalAlignment = HorizontalAlignment.Right;
            return Row("*,53", label, length);
        });
        list.DoubleTapped += (_,_) => PlaySelected();
        list.KeyDown += (_,e) =>
        {
            if (e.Key == Key.Enter) PlaySelected();
            else if (e.Key == Key.Delete || e.Key == Key.Back) player.Remove(list.SelectedIndex);
            else return;
            e.Handled=true;
        };
        queue.SetBody(Stack("*,31", Well(list), Row("*,39,39,92,95", count,
            KeyButton("↑",()=>MoveRow(-1)), KeyButton("↓",()=>MoveRow(1)),
            KeyButton("УБРАТЬ",()=>player.Remove(list.SelectedIndex)), KeyButton("ОЧИСТИТЬ",player.Clear))));
    }
    void PlaySelected() { if (list.SelectedIndex >= 0) player.Start(list.SelectedIndex); }
    void MoveRow(int direction)
    {
        if (player.Shuffled) { Hint("Сначала отключите SHUFFLE"); return; }
        player.Move(list.SelectedIndex,direction);
    }
    void Shortcut(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) TogglePlay();
        else if ((e.KeyModifiers & (KeyModifiers.Meta|KeyModifiers.Control)) != 0)
        {
            if (e.Key == Key.O) Pick(false,true);
            else if (e.Key == Key.L) Pick(true,false);
            else return;
        }
        else return;
        e.Handled=true;
    }
    void Hint(string text)
    {
        song.Text = text;
        noticeUntil = Environment.TickCount64 + 3000;
    }
    void Refresh()
    {
        if (closing) return;
        bool changed = shown != player.Current;
        shown = player.Current;
        var selected = changed ? shown : list.SelectedItem;
        list.ItemsSource = player.Queue.ToArray();
        list.SelectedItem = selected;
        if (changed)
        {
            LoadLyrics(shown);
            if (shown != null) list.ScrollIntoView(shown);
        }
        foreach (var item in panels) Lit(item.Value,item.Key.IsVisible);
        count.Text = "  " + player.Queue.Count + "  /  " + Time(player.Queue.Sum(t=>t.Duration));
        Lit(repeat,player.Repeat != RepeatMode.Off);
        Lit(shuffle,player.Shuffled);
        repeat.Content = player.Repeat == RepeatMode.One ? "REPEAT 1" : "REPEAT";
        PaintClock();
    }
    void PaintClock()
    {
        if (online) { PaintWeb(); return; }
        var t = player.Current;
        double pos = player.Position;
        time.Text = Time(pos);
        duration.Text = Time(t?.Duration ?? 0);
        status.Text = player.Playing ? "PLAY" : t == null ? "STOP" : "PAUSE";
        play.Content = player.Playing ? "Ⅱ" : "▶";
        if (Environment.TickCount64 >= noticeUntil)
            song.Text = t?.Title ?? (player.Queue.Count == 0 ? "Перетащите музыку сюда" : "Выберите трек или нажмите ▶");
        artist.Text = t == null ? "MP3   FLAC   WAV" :
            string.Join("  •  ",new[] { Path.GetExtension(t.Source).TrimStart('.').ToUpperInvariant(), t.Artist }.Where(x=>x.Length>0));
        syncing=true;
        seek.Value = t is { Duration: > 0 } ? Math.Clamp(pos/t.Duration,0,1) : 0;
        syncing=false;
        PaintLyrics(pos);
    }
}
