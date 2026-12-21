using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SoundAmp.Core;

namespace SoundAmp.Desktop;

internal sealed partial class PlayerWindow
{
    void SetupEq()
    {
        var settings = player.Eq;
        var name = Text("",11);
        var toggler = KeyButton(settings.Enabled ? "ВКЛ" : "ВЫКЛ",()=> {
            settings.Enabled = !settings.Enabled;
            player.Apply();
        });
        void Update()
        {
            name.Text = settings.Name.ToUpperInvariant();
            Lit(toggler,settings.Enabled);
            toggler.Content = settings.Enabled ? "ВКЛ" : "ВЫКЛ";
        }
        toggler.Click += (_,_)=>Update();
        var controls = new List<Slider>();
        var levels = new List<Control>();
        string[] labels = { "PRE","31","62","125","250","500","1K","2K","4K","8K","16K" };
        bool adjusting = false;
        for (int i=0;i<labels.Length;i++)
        {
            int band=i;
            var slider = new Slider { Orientation=Orientation.Vertical, Minimum=-12, Maximum=12,
                Value=settings.Levels[i], TickFrequency=1, IsSnapToTickEnabled=true,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Stretch };
            var value = Text(settings.Levels[i].ToString("+0;-0;0"),11,Gold);
            var label = Text(labels[i],11);
            value.HorizontalAlignment = label.HorizontalAlignment = HorizontalAlignment.Center;
            slider.ValueChanged += (_,_) =>
            {
                value.Text = slider.Value.ToString("+0;-0;0");
                if (adjusting) return;
                settings.Levels[band]=(int)Math.Round(slider.Value);
                if (settings.Enabled) player.Apply();
                Update();
            };
            slider.DoubleTapped += (_,_) => slider.Value=0;
            levels.Add(Stack("19,*,21",value,slider,label));
            controls.Add(slider);
        }
        void Select(Preset p)
        {
            adjusting=true;
            settings.SetLevels(p.Levels);
            for (int i=0;i<controls.Count;i++) controls[i].Value=settings.Levels[i];
            adjusting=false;
            if (settings.Enabled) player.Apply();
            Update();
        }
        var preset = KeyButton("ПРЕСЕТЫ ▾",()=>{});
        var menu = new ContextMenu();
        foreach (var p in Equalizer.Presets)
        {
            var item = new MenuItem { Header=p.Name };
            item.Click += (_,_)=>Select(p);
            menu.Items.Add(item);
        }
        preset.ContextMenu=menu;
        preset.Click += (_,_)=>menu.Open(preset);
        Update();
        equalizer.SetBody(Stack("*,31",
            Well(Row(string.Join(",",Enumerable.Repeat("*",levels.Count)),levels.ToArray())),
            Row("65,100,*,75",toggler,preset,name,KeyButton("СБРОС",()=>Select(Equalizer.Presets[0])))));
    }

    readonly StackPanel sheet = new() { Spacing=10, Margin=new Thickness(10) };
    readonly ScrollViewer scroll = new();
    Lyrics songText = new("");
    readonly List<List<(TextBlock word,int start,int len)>> tokens = new();
    int currentLine=-1;
    long resumeScroll;
    int lyricVersion;

    void SetupLyrics()
    {
        scroll.Content=sheet;
        scroll.PointerWheelChanged += (_,_)=>resumeScroll=Environment.TickCount64+4000;
        lyrics.SetBody(Stack("*,30",Well(scroll),Row("*,*",KeyButton("К СТРОКЕ",()=>{
            resumeScroll=0;
            if (currentLine>=0) sheet.Children[currentLine].BringIntoView();
        }),KeyButton("▶ / Ⅱ",player.Toggle))));
        sheet.Children.Add(Text("Добавьте файл .lrc с тем же именем, что и трек.",12,Dim));
    }

    async void LoadLyrics(Track? track)
    {
        int version=++lyricVersion;
        sheet.Children.Clear();
        tokens.Clear();
        currentLine=-1;
        resumeScroll=0;
        scroll.Offset=default;
        songText=new Lyrics("");
        if (track==null) return;
        var loaded=await Task.Run(()=>Library.LoadLyrics(track.Source));
        if (closing || version!=lyricVersion) return;
        songText=loaded;
        if (songText.lines.Count==0)
            sheet.Children.Add(new TextBlock { Text="Положите рядом с треком текст в формате LRC под тем же именем.",TextWrapping=TextWrapping.Wrap,Foreground=Dim });
        foreach (var line in loaded.lines)
        {
            var row=new WrapPanel();
            sheet.Children.Add(row);
            var words=new List<(TextBlock,int,int)>();
            tokens.Add(words);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line.text,@"\S+"))
            {
                var cell=Text(m.Value,16,loaded.timed?Dim:Brushes.White);
                cell.Margin=new Thickness(0,0,5,0);
                if (loaded.timed)
                {
                    cell.Cursor=new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                    cell.PointerPressed += (_,_)=>{
                        if (player.Current==track) { resumeScroll=0; player.Seek(line.SeekTime(m.Index)); }
                    };
                }
                words.Add((cell,m.Index,m.Length));
                row.Children.Add(cell);
            }
        }
        PaintLyrics(player.Position);
    }

    void PaintLyrics(double seconds)
    {
        if (!songText.timed || !lyrics.IsVisible) return;
        int line=songText.Index(seconds);
        if (line!=currentLine)
        {
            if (currentLine>=0)
                foreach (var part in tokens[currentLine]) part.word.Foreground=Dim;
            currentLine=line;
            if (line>=0 && Environment.TickCount64>=resumeScroll) sheet.Children[line].BringIntoView();
        }
        if (line<0) return;
        var cue=songText.lines[line];
        double fill=cue.Fraction(seconds)*cue.text.Length;
        foreach (var (word,start,len) in tokens[line])
        {
            double ratio=(fill-start)/len;
            if (ratio<=0) word.Foreground=Brushes.White;
            else if (ratio>=1) word.Foreground=Green;
            else word.Foreground=new LinearGradientBrush {
                StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),
                EndPoint=new RelativePoint(1,0,RelativeUnit.Relative),
                GradientStops={ new GradientStop(Color.Parse("#5aff52"),ratio), new GradientStop(Colors.White,ratio) }
            };
        }
    }
}
