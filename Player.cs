using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class Player : DockWindow {
    static bool test {get{return Program.Test;}}
    static bool check;
    readonly string folder;
    internal static void Run(string[] args) {
        check = Array.IndexOf(args,"--check")>=0;
        if(check && !test)Program.Folder=Path.GetFullPath("test-profile/guest");
        CoreWebView2Environment.SetLoaderDllFolderPath(Program.LoaderPath());
        Application.Run(new PlayerContext(args));
    }
    PlaybackState s=new PlaybackState();
    readonly WebView2 web;
    readonly IMusicProvider provider;
    readonly IQueueProvider queueProvider;
    readonly ILocalPlaybackBridge transport;
    readonly IBrowserEqualizer browserEq;
    readonly IPlaylistProvider playlists;
    readonly ILyricsProvider lyrics;
    readonly IRecommendationProvider recommendations;
    readonly IRatingsProvider ratings;
    readonly IWebPlayerPages pages;
    string FlowName {get{return recommendations!=null?recommendations.FlowName:pages!=null?"Моя волна":"Поток";}}
    Panel bar=new Surface();
    Timer timer=new Timer { Interval=500 };
    JavaScriptSerializer json=new JavaScriptSerializer();
    Size large;

    bool busy,compact,ready;
    string note;
    DateTime until;
    Button toggle,library,pin;
    Color lime=Color.FromArgb(69,255,62);
    Size miniSize;
    float BarX {get{return Math.Min(scale,bar.Width/420f);}}
    float BarY {get{return bar.Height/166f;}}
    float Span {get{return bar.Width/BarX-420;}}
    Player(string id){
        folder=ProfileFolder(id);
        Directory.CreateDirectory(folder);
        web=new WebView2();
        provider=ProviderBuild.Create(id,web,x=>D(x),test,check);
        pages=provider as IWebPlayerPages;
        queueProvider=provider as IQueueProvider;
        transport=provider as ILocalPlaybackBridge;
        browserEq=provider as IBrowserEqualizer;
        browserFlow=browserEq!=null && transport==null;
        playlists=provider as IPlaylistProvider;
        lyrics=provider as ILyricsProvider;
        recommendations=provider as IRecommendationProvider;
        ratings=provider as IRatingsProvider;
        note="Загрузка • "+provider.Name+"…";
        Text="SoundAmp • "+provider.Name;
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(35,38,47);
        var area=Screen.PrimaryScreen.WorkingArea;
        large=new Size(Math.Min(D(1160),area.Width-24),Math.Min(D(850),area.Height-50));
        ClientSize=large;
        FormBorderStyle=FormBorderStyle.None;
        bar.Size=new Size(D(420),D(166));
        miniSize=bar.Size;
        MinimumSize=new Size(D(420),D(320));
        bar.Paint+=Draw;
        BindFrame(bar);
        bar.MouseDown+=MouseBar;
        bar.MouseMove+=(o,e)=>{if(e.Button==MouseButtons.Left && dragging.HasValue) Slide(e.X);};
        bar.MouseUp+=(o,e)=>dragging=null;
        SetupTray();
        Setup();
        SetupOffline();
        if((!test && !check) || ReadLayoutTest)ReadLayout();
        Resize+=delegate{if(WindowState==FormWindowState.Normal)LayoutPlayer();};
        FormClosed+=delegate{
            ready=false;
            ++playRequest;++catalogVersion;++queueVersion;++lyricVersion;++markRequest;
            ReleaseLocalAudio();
            audioClock.Dispose();
            provider.Dispose();
            foreach(var p in panes.ToArray())if(!p.IsDisposed)p.Dispose();
        };
        timer.Tick+=Poll;
        Shown+=Init;
        FormClosed+=delegate{ready=false;timer.Dispose();tips.Dispose();};
    }

    Button Btn(int x,int y,int w,int h,string text,Action action){
        var b=new Key{Tag=new Rectangle(x,y,w,h),Bounds=new Rectangle(D(x),D(y),D(w),D(h)),Text=text,
            Font=new Font("Segoe UI",8,FontStyle.Bold),FlatStyle=FlatStyle.Flat,
            BackColor=Color.FromArgb(61,66,79),ForeColor=Color.White,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=Color.FromArgb(92,99,115);
        b.Click+=delegate{action();};bar.Controls.Add(b);return b;
    }
    protected override void TitleDoubleClick(){Switch();}
    protected override bool SliderHit(Control surface,Point p){
        if(surface!=bar || p.X<D(5) || p.X>=Width-D(5))return false;
        float y=p.Y/BarY,x=p.X/BarX;
        return (y>=86 && y<105) || (y>=133 && y<158 && x>=198 && x<298+Span);
    }
    PlayerCommand? dragging;
    void MouseBar(object o,MouseEventArgs e){
        if(e.Button!=MouseButtons.Left || !SliderHit(bar,e.Location))return;
        dragging=e.Y/BarY<105?PlayerCommand.Seek:PlayerCommand.Volume;
        Slide(e.X);
    }
    void Slide(int x){
        bool vol=dragging==PlayerCommand.Volume;
        Command(dragging.Value,Math.Min(1,Math.Max(0,(x/BarX-(vol?225:10))/((vol?66:400)+Span))));
    }
    string Clock(double t){return ((int)t/60).ToString("00")+":"+((int)t%60).ToString("00");}
    void Draw(object sender,PaintEventArgs e){
        var g=e.Graphics;g.ScaleTransform(BarX,BarY);
        int extra=(int)Math.Round(Span);
        using(var bg=new LinearGradientBrush(new Rectangle(0,0,420+extra,166),Color.FromArgb(69,70,95),BackColor,90f))g.FillRectangle(bg,0,0,420+extra,166);
        Bevel(g,0,0,420+extra,166,Border3DStyle.Raised);
        Bevel(g,7,27,406+extra,61,Border3DStyle.Sunken);
        Bevel(g,8,90,404+extra,11,Border3DStyle.Sunken);
        g.FillRectangle(Brushes.Black,9,29,402+extra,57);
        using(var f=new Font("Consolas",10,FontStyle.Bold))

        using(var small=new Font("Segoe UI",8,FontStyle.Bold))
        using(var green=new SolidBrush(lime))
        using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
            if(sourceButton==null)g.DrawString("S O U N D A M P",f,Brushes.White,9,6);
            else g.DrawString("SoundAmp",f,Brushes.White,62,6);
            for(int y=9;y<=18;y+=3)g.DrawLine(Pens.SlateGray,135,y,308+extra,y);
            Digits(g,green);
            g.DrawString(s.playing?"PLAY":"IDLE",small,green,19,66);
            g.DrawString(Clock(s.duration),small,Brushes.DarkSeaGreen,65,66);
            bool hint=DateTime.Now<until || String.IsNullOrEmpty(s.title);
            g.DrawString(s.regionBlocked?"Яндекс • регион недоступен":hint?note:s.title,f,green,new RectangleF(125,40,278+extra,21),fmt);
            g.DrawString(s.regionBlocked?"Проверьте VPN и Плюс • затем HOME":hint?provider.Label:s.artist,small,Brushes.DarkSeaGreen,new RectangleF(126,62,275+extra,19),fmt);
            g.FillRectangle(Brushes.Black,10,93,400+extra,5);
            int pos=s.duration>0?(int)((400+extra)*Math.Min(1,s.pos/s.duration)):0;
            g.FillRectangle(green,10,93,pos,5);
            g.FillRectangle(Brushes.Goldenrod,10+pos*(383+extra)/(400+extra),90,17,11);
            Bevel(g,10+pos*(383+extra)/(400+extra),90,17,11,Border3DStyle.Raised);
            for(int i=0;i<3;i++)g.DrawLine(Pens.SaddleBrown,15+pos*(383+extra)/(400+extra)+i*3,93,15+pos*(383+extra)/(400+extra)+i*3,97);
            g.DrawString("VOL",small,Brushes.White,198,139);
            g.FillRectangle(Brushes.Black,225,144,66+extra,5);
            g.FillRectangle(Brushes.Orange,225,144,(float)((66+extra)*s.volume),5);
            g.FillRectangle(Brushes.LightGray,222+(int)((66+extra)*s.volume),141,7,11);
            if(compact)for(int i=4;i<=10;i+=3)g.DrawLine(Pens.SlateGray,418+extra-i,163,418+extra,163-i);
        }
    }
    async void Init(object sender,EventArgs e){
        try {
            RevealLayout();
            if(SaveLayoutTest || ReadLayoutTest){
                TestLayoutRestart();
                Close();
                return;
            }
            var env=await CoreWebView2Environment.CreateAsync(null,folder);
            if(IsDisposed)return;
            await web.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var core=web.CoreWebView2;
            web.ZoomFactor=Math.Min(1.0,large.Width/(1100.0*scale));
            core.Settings.IsStatusBarEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            SetupPlayback();
            await provider.InitializeAsync(audio.volume);
            if(IsDisposed)return;
            ready=true;
            if(sourceButton!=null)sourceButton.Enabled=true;
            core.NavigationCompleted+=delegate(object o,CoreWebView2NavigationCompletedEventArgs a){
                if(browserFlow && transport==null && a.IsSuccess && provider.CanRestore){
                    browserEqStatus="";SendBrowserEq();ShowEqStatus();
                }
                if(a.IsSuccess && audio.volume.HasValue)Command(PlayerCommand.RestoreVolume,audio.volume.Value);
                if(a.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)
                    ConnectionStatus(a.IsSuccess?null:a.WebErrorStatus.ToString());
                note=a.IsSuccess?"Выберите трек на сайте":a.WebErrorStatus.ToString()+" • ↻";
                if(a.IsSuccess && provider.CanRestore)RestoreContent();
                bar.Invalidate();
            };
            if(test){
                core.IsMuted=true;
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--switch-test")>=0){
                    TestProviderSwitch();
                    return;
                }
#if PROVIDER_YANDEX
                if(provider.Id=="yandex"){await TestYandex();Close();return;}
#endif
                await Test(env);

                Close();return;
            }
            if(check)core.IsMuted=true;
            provider.Home();
            timer.Start();
            if(check){
                await System.Threading.Tasks.Task.Delay(7000);
                await CheckSite();
                Close();
            }
        } catch(Exception ex){
            if(IsDisposed)return;
            if(test||check){File.WriteAllText(testLog,ex.ToString());Environment.ExitCode=1;}
            else MessageBox.Show(ex.Message,"SoundAmp");
            Close();
        }
    }
    async void Command(PlayerCommand name,double value){
        if(name==PlayerCommand.Volume){
            volumeRevision++;
            audio.volume=s.volume=value;
            bar.Invalidate();
        }
        if(!ready)return;
        if(name==PlayerCommand.Shuffle && SavedRows()!=null && activeSongs.Length>0){
            ToggleSavedShuffle();
            return;
        }
        if(name==PlayerCommand.Next || name==PlayerCommand.Previous){
            FlowLog((name==PlayerCommand.Next?"nexttrack":"previoustrack")+" flow="+flowMode+" rows="+tracks.Length);
            var rows=SavedRows();
            if(rows!=null && await StepSavedPlaylist(rows,name==PlayerCommand.Next?1:-1))return;
        }
        if(name==PlayerCommand.Toggle && listing && !s.playing && s.duration<=0 && localAudio==null &&
            opening==null && playlist.SelectedIndex>=0 && playlist.SelectedIndex<tracks.Length){
            PlayRow(playlist.SelectedIndex);
            return;
        }
        try{
            if(!await provider.Send(name,value)){
                if(name!=PlayerCommand.HideQueue && name!=PlayerCommand.ShowQueue)Hint("Команда недоступна на сайте");
            }else if(name==PlayerCommand.Like || name==PlayerCommand.Dislike || name==PlayerCommand.Shuffle || name==PlayerCommand.Repeat){
                Poll(this,EventArgs.Empty);
                if(name==PlayerCommand.Shuffle && listing)RefreshOrder();
            }
        }catch(InvalidOperationException){}
    }
    async void Poll(object o,EventArgs e){
        if(busy)return;

        busy=true;
        try{
            int revision=volumeRevision;
            var next=await provider.ReadState();
            if(IsDisposed || next==null)return;
            if(revision!=volumeRevision)next.volume=s.volume;
            else if(next.savedVolume>=0 && next.savedVolume<=1)audio.volume=next.savedVolume;
            if(s.title!=next.title || s.trackId!=next.trackId || s.like!=next.like){playlist.Invalidate();catalogList.Invalidate();}
            ObserveQueue(next);
            if(savedShuffle.HasValue)next.shuffle=savedShuffle.Value?1:0;
            bool ratingsChanged=s.ratingStamp!=next.ratingStamp;
            s=next;
            UpdateTray();
            if(ratingsChanged)RefreshRowRatings();
            UpdateLiveQueue();
            SyncLyrics();
            RefreshCaptions();
            Modes();
            toggle.Text=s.playing?"Ⅱ":"▶";
            bar.Invalidate();
        } catch(InvalidOperationException){}
        finally{busy=false;}
    }
}








