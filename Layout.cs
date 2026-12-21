using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

partial class Player {
    ToolPane queuePane,listsPane,lyricsPane;
    Panel offline;
    Label connectionStatus;
    readonly QueueList catalogList=new QueueList();
    Track[] catalogRows=new Track[0];
    int catalogVersion;
    // ControlPaint uses a device context and does not apply the GDI+ scale transform.
    void Bevel(Graphics g,int x,int y,int width,int height,Border3DStyle style){
        var saved=g.Save();
        g.ResetTransform();
        ControlPaint.DrawBorder3D(g,(int)Math.Round(x*BarX),(int)Math.Round(y*BarY),
            (int)Math.Round(width*BarX),(int)Math.Round(height*BarY),style);
        g.Restore(saved);
    }
    sealed class Attached {
        public int x,y,revision;
    }
    readonly Dictionary<DockWindow,Attached> miniDock=new Dictionary<DockWindow,Attached>();
    readonly Dictionary<DockWindow,Attached> fullDock=new Dictionary<DockWindow,Attached>();
    void SaveDocked(Dictionary<DockWindow,Rectangle> group){
        var saved=compact?miniDock:fullDock;
        saved.Clear();
        foreach(var p in panes)if(group.ContainsKey(p))
            saved[p]=new Attached{x=p.Left-Left,y=p.Top-Top,revision=p.adjustments};
    }
    void RestoreDocked(Dictionary<DockWindow,Rectangle> group){
        var saved=compact?miniDock:fullDock;
        foreach(var p in panes){
            if(!p.Visible)continue;
            Attached slot;
            if(saved.TryGetValue(p,out slot) && slot.revision==p.adjustments){
                p.Location=new Point(Left+slot.x,Top+slot.y);
            }else if(!group.ContainsKey(p))continue;
            if(!Screen.FromControl(p).WorkingArea.Contains(p.Bounds) || Bounds.IntersectsWith(p.Bounds))
                p.Place(p==lyricsPane);
        }
    }
    void SetupOffline(){
        offline=new Panel{Visible=false,Dock=DockStyle.Fill,BackColor=BackColor};
        connectionStatus=new Label{ForeColor=Color.White,TextAlign=ContentAlignment.MiddleCenter};
        var retry=Btn(0,0,150,28,"ПОВТОРИТЬ",delegate{
            offline.Visible=false;
            provider.Home();
        });
        offline.Controls.Add(connectionStatus);
        offline.Controls.Add(retry);
        offline.Resize+=delegate{
            int y=offline.Height/2;
            connectionStatus.SetBounds(0,y-D(70),offline.Width,D(60));
            retry.Location=new Point((offline.Width-retry.Width)/2,y);
        };
        browser.Controls.Add(offline);
        offline.BringToFront();
    }
    void ConnectionStatus(string error){
        if(error!=null)connectionStatus.Text="Не удалось открыть "+provider.Label.ToLowerInvariant()+"\r\nПроверьте подключение и повторите попытку.  •  "+error;
        offline.Visible=error!=null;
    }
    void LayoutPlayer(){
        if(IsDisposed || WindowState==FormWindowState.Minimized)return;
        var a=Screen.FromControl(this).WorkingArea;
        bar.SuspendLayout();
        bar.Size=new Size(Width,compact?Height:D(166));
        foreach(Control b in bar.Controls){
            if(!(b.Tag is Rectangle))continue;
            var r=(Rectangle)b.Tag;
            int x=(int)Math.Round(r.X*BarX),w=(int)Math.Round(r.Width*BarX);
            if(r.Y<26 || r.X>=299 && r.Y==135)x+=Width-(int)Math.Round(420*BarX);
            if(r.Y==106){
                double k=(Width-D(18))/(double)D(402);
                x=D(9)+(int)Math.Round(D(r.X-9)*k);
                w=D(9)+(int)Math.Round(D(r.Right-9)*k)-x;
            }
            b.SetBounds(x,(int)Math.Round(r.Y*BarY),w,(int)Math.Round(r.Height*BarY));
        }
        bar.ResumeLayout();
        // Keep a desktop viewport behind the opaque bar for the web queue in mini mode.
        web.TabStop=!compact;
        int pad=D(5);
        browser.Bounds=compact?bar.Bounds:new Rectangle(pad,bar.Height,Width-2*pad,Math.Max(1,Height-bar.Height-pad));
        var viewport=compact?new Size(Math.Min(large.Width,a.Width)-2*pad,Math.Min(large.Height,a.Height)-D(166)-pad):browser.ClientSize;
        if(web.Size!=viewport)web.Size=viewport;
        if(ready){
            double zoom=Math.Max(.4,Math.Min(1.0,web.Width/(1100.0*scale)));
            if(Math.Abs(web.ZoomFactor-zoom)>.005)web.ZoomFactor=zoom;
        }
        browser.Visible=!compact || listing || startingWave || awaitingContent || pagePlayPending || (pages!=null && (catalogMode || showWords));
        library.Text=compact?(provider.Id=="yandex"?"Я.МУЗЫКА":provider.Name.ToUpperInvariant())+" ↗":"МИНИ";
        pl.ForeColor=listing?lime:Color.White;
        listsButton.ForeColor=catalogMode?lime:Color.White;
        lyricsButton.ForeColor=showWords?lime:Color.White;
        bar.Invalidate();Invalidate();
    }
    void ConfigureList(QueueList source,Action<int> choose){
        source.BackColor=Color.Black;source.ForeColor=lime;
        source.BorderStyle=BorderStyle.None;source.IntegralHeight=false;
        source.Font=new Font("Consolas",10);source.ItemHeight=D(21);
        source.DrawMode=DrawMode.OwnerDrawFixed;source.DrawItem+=DrawRow;
        source.MouseDoubleClick+=(o,e)=>{
            if(e.Button==MouseButtons.Left)choose(source.IndexFromPoint(e.Location));
        };
        source.KeyDown+=(o,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;choose(source.SelectedIndex);}
            if(source==catalogList && e.KeyCode==Keys.Back && listId!=""){
                e.SuppressKeyPress=true;ShowCatalog("","МОИ ПЛЕЙЛИСТЫ",0);
            }
        };
    }
    void SetupPanes(){
        ConfigureList(playlist,PlayRow);
        ConfigureList(catalogList,SelectCatalog);
        queuePane=new ToolPane(this,"P L A Y L I S T",playlist,420,272,false,ClosePlaylist);
        queuePane.Transport(()=>ReloadQueue(true));
        listsPane=new ToolPane(this,"П Л Е Й Л И С Т Ы",catalogList,390,272,false,CloseCatalog);
        listsPane.Library(()=>ShowCatalog("","МОИ ПЛЕЙЛИСТЫ",0),()=>SelectCatalog(catalogList.SelectedIndex),()=>ShowCatalog(listId,listTitle,0));
        lyricsPane=new ToolPane(this,"С Л О В А",words,390,166,true,ToggleWords);
        lyricsPane.Transport(null);
        Register(queuePane);Register(listsPane);Register(lyricsPane);
        SetupEqualizer();
    }
    // Reserve the right column for lyrics, regardless of the order the buttons were pressed.
    // After any manual move or resize, the user's positions take precedence.
    void ArrangeDefaults(){
        if(!compact || !queuePane.CanArrange || !listsPane.CanArrange || !lyricsPane.CanArrange || !eqPane.CanArrange)return;
        var area=Screen.FromControl(this).WorkingArea;
        var equalizer=new Rectangle(Left,Bottom,Width,eqPane.Height);
        var queue=new Rectangle(Left,showEq?equalizer.Bottom:Bottom,Width,queuePane.Height);
        var lyrics=new Rectangle(Right,Top,lyricsPane.Width,Height);
        var lists=new Rectangle(listing || showEq?Right:Left,Bottom,listsPane.Width,listsPane.Height);
        if(showEq && !area.Contains(equalizer) || listing && !area.Contains(queue) || showWords && !area.Contains(lyrics) ||
            catalogMode && !area.Contains(lists))return;
        if(showEq)eqPane.Bounds=equalizer;
        if(listing)queuePane.Bounds=queue;
        if(showWords)lyricsPane.Bounds=lyrics;
        if(catalogMode)listsPane.Bounds=lists;
    }
    void RefreshCaptions(){
        ShowEqStatus();
        if(listing)queuePane.Info(tracks.Length+"  /  "+Clock(s.pos)+"  •  "+Clock(s.duration),s.playing);
        if(catalogMode)listsPane.Info(catalogRows.Length.ToString(),s.playing);
        if(showWords)lyricsPane.Info((words.song.timed?"SYNC   ":"")+Clock(s.pos)+"  /  "+Clock(s.duration),s.playing);
    }
}
