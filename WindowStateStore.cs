using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class Player {
    // Local presentation, sound preferences and playlist references only.
    sealed class WindowLayout {
        public int version=1;
        public float dpi;
        public bool mini;
        public Box player;
        public int fullW,fullH,miniW,miniH;
        public PaneLayout queue,library,lyrics,equalizer;
        public AudioSettings sound;
        public string providerId=ProviderBuild.LegacyProviderId;
        public string source="",playlist="",title="";
    }
    sealed class Box {
        public int x,y,w,h,screenX,screenY;
        public string screen;
        internal static Box Capture(Rectangle r){
            if(r.IsEmpty)return null;
            var monitor=Screen.FromRectangle(r);
            return new Box{x=r.X,y=r.Y,w=r.Width,h=r.Height,screen=monitor.DeviceName,
                screenX=monitor.WorkingArea.X,screenY=monitor.WorkingArea.Y};
        }
        internal Rectangle OnScreen(double factor,Size min){
            var monitor=Screen.AllScreens.FirstOrDefault(m=>m.DeviceName==screen)??Screen.PrimaryScreen;
            Rectangle a=monitor.WorkingArea;
            var r=new Rectangle(a.X+Scaled(x-screenX,factor),a.Y+Scaled(y-screenY,factor),
                Math.Min(a.Width,Math.Max(min.Width,Scaled(w,factor))),
                Math.Min(a.Height,Math.Max(min.Height,Scaled(h,factor))));
            return Fit(r,a);
        }
    }
    sealed class PaneLayout {
        public Box bounds,normal;
        public bool open,fold,max;
        public int height,first,selection;
        public int[] mini,full,relative;
    }
    static int Scaled(int pixels,double factor){return (int)Math.Round(pixels*factor);}
    sealed partial class ToolPane {
        internal PaneLayout CapturePane(bool open){
            if(!placed)return null;
            var a=Screen.FromControl(this).WorkingArea;
            var list=this==player.listsPane?player.catalogList:this==player.queuePane?player.playlist:null;
            var delta=hiddenOffset??OffsetFromPlayer();
            var saved=new PaneLayout{bounds=Box.Capture(Bounds),open=open,fold=folded,
                relative=new[]{delta.X,delta.Y},
                height=folded?expandedHeight:Height,normal=Box.Capture(restore),
                max=!restore.IsEmpty && Left==a.Left && Top==a.Top && Width==a.Width && (folded?expandedHeight:Height)==a.Height,
                first=list==null?0:list.TopIndex,selection=list==null?-1:list.SelectedIndex};
            Attached slot;
            if(player.miniDock.TryGetValue(this,out slot) && slot.revision==adjustments)saved.mini=new[]{slot.x,slot.y};
            if(player.fullDock.TryGetValue(this,out slot) && slot.revision==adjustments)saved.full=new[]{slot.x,slot.y};
            return saved;
        }
        internal void RestorePane(PaneLayout saved,double factor){
            if(saved==null || saved.bounds==null)return;
            placed=true;adjustments=1;
            if(folded)ToggleShade();
            var size=saved.bounds.OnScreen(factor,normalMinimum);
            Point? delta=null;
            if(saved.relative!=null && saved.relative.Length==2){
                delta=new Point(Scaled(saved.relative[0],factor),Scaled(saved.relative[1],factor));
                size=RelativeBounds(delta.Value,size.Size);
            }
            if(saved.max)size=Screen.FromRectangle(size).WorkingArea;
            else if(saved.fold)size.Height=Math.Max(normalMinimum.Height,Scaled(saved.height,factor));
            restore=saved.normal==null?Rectangle.Empty:saved.normal.OnScreen(factor,normalMinimum);
            Bounds=size;
            if(saved.fold){
                ToggleShade();
                Location=delta.HasValue?RelativeBounds(delta.Value,Size).Location:saved.bounds.OnScreen(factor,MinimumSize).Location;
            }
            if(!saved.open)hiddenOffset=delta??OffsetFromPlayer();
            if(saved.mini!=null && saved.mini.Length==2)player.miniDock[this]=new Attached{
                x=Scaled(saved.mini[0],factor),y=Scaled(saved.mini[1],factor),revision=adjustments};
            if(saved.full!=null && saved.full.Length==2)player.fullDock[this]=new Attached{
                x=Scaled(saved.full[0],factor),y=Scaled(saved.full[1],factor),revision=adjustments};
        }
        internal void Reveal(){
            TopMost=player.TopMost;
            if(!Visible)Show(player);
        }
    }
    string LayoutFile {get{return Path.Combine(folder,"windows-v1.json");}}
    WindowLayout restored;
    bool awaitingContent;
    void SaveLayout(){
        var r=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
        if(r.Width<=0 || r.Height<=0)return;
        var full=compact?large:r.Size;
        var mini=compact?r.Size:miniSize;
        var settings=new WindowLayout{dpi=scale,mini=compact,player=Box.Capture(r),
            fullW=full.Width,fullH=full.Height,miniW=mini.Width,miniH=mini.Height,
            queue=queuePane.CapturePane(listing),library=listsPane.CapturePane(catalogMode),
            lyrics=lyricsPane.CapturePane(showWords),equalizer=eqPane.CapturePane(showEq),sound=audio,
            providerId=provider.Id,source=activePlaylist,
            playlist=catalogMode?listId:"",title=catalogMode?listTitle:""};
        string tmp=LayoutFile+"."+System.Diagnostics.Process.GetCurrentProcess().Id+".tmp";
        Directory.CreateDirectory(folder);
        File.WriteAllText(tmp,json.Serialize(settings));
        if(File.Exists(LayoutFile))File.Replace(tmp,LayoutFile,null);
        else File.Move(tmp,LayoutFile);
    }
    void ReadLayout(){
        try{
            if(!File.Exists(LayoutFile) || new FileInfo(LayoutFile).Length>32768)return;
            var p=json.Deserialize<WindowLayout>(File.ReadAllText(LayoutFile));
            if(p==null || p.version!=1 || p.player==null || !(p.dpi>=.5 && p.dpi<=8) ||
                p.player.w<=0 || p.player.h<=0 || p.miniW<=0 || p.miniH<=0 || p.fullW<=0 || p.fullH<=0)return;
            double k=scale/p.dpi;
            miniSize=new Size(Math.Max(D(348),Scaled(p.miniW,k)),Math.Max(D(140),Scaled(p.miniH,k)));
            large=new Size(Math.Max(D(420),Scaled(p.fullW,k)),Math.Max(D(320),Scaled(p.fullH,k)));
            StartPosition=FormStartPosition.Manual;
            compact=p.mini;
            MinimumSize=compact?new Size(D(348),D(140)):new Size(D(420),D(320));
            Bounds=p.player.OnScreen(k,MinimumSize);
            queuePane.RestorePane(p.queue,k);
            listsPane.RestorePane(p.library,k);
            lyricsPane.RestorePane(p.lyrics,k);
            eqPane.RestorePane(p.equalizer,k);
            showEq=transport!=null && p.equalizer!=null && p.equalizer.open;
            if(p.sound!=null){
                audio.hifi=p.sound.hifi;
                PaintQuality();
                if(p.sound.volume>=0 && p.sound.volume<=1){
                    audio.volume=p.sound.volume;
                    s.volume=audio.volume.Value;
                }
                if(p.sound.levels!=null && p.sound.levels.Length==11 && p.sound.levels.All(v=>v>=-12 && v<=12)){
                    audio.levels=p.sound.levels;
                    audio.enabled=p.sound.enabled;
                }
            }
            ShowEqStatus();
            listing=queueProvider!=null && p.queue!=null && p.queue.open;
            catalogMode=playlists!=null && p.library!=null && p.library.open;
            showWords=lyrics!=null && p.lyrics!=null && p.lyrics.open;
            if(p.providerId==provider.Id){
                if(playlists!=null && provider.IsValidId(p.source))activePlaylist=p.source;
                if(catalogMode && provider.IsValidId(p.playlist)){listId=p.playlist;listTitle=p.title??"ПЛЕЙЛИСТ";}
            }
            restored=p;
            awaitingContent=true;
            LayoutPlayer();
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e.Message);}
    }
    void RevealLayout(){
        if(restored==null)return;
        if(listing){queuePane.Reveal();playlist.Items.Add("Загрузка очереди…");}
        if(catalogMode){listsPane.Reveal();catalogList.Items.Add("Загрузка плейлистов…");}
        if(showWords){lyricsPane.Reveal();words.SetText("","Выберите песню");}
        if(showEq)eqPane.Reveal();
        Activate();
    }
    void RestoreContent(){
        if(!awaitingContent || !ready || IsDisposed)return;
        awaitingContent=false;
        LayoutPlayer();
        if(catalogMode)ShowCatalog(listId,listId==""?"МОИ ПЛЕЙЛИСТЫ":listTitle,0);
        if(listing)ReloadQueue();
        if(showWords)SyncLyrics();
    }
    void RestoreScroll(QueueList list){
        if(restored==null || list.Items.Count==0)return;
        bool queue=list==playlist;
        var p=queue?restored.queue:restored.library;
        if(p==null || !p.open)return;
        p.open=false;
        if(p.selection>=0 && p.selection<list.Items.Count)list.SelectedIndex=p.selection;
        list.TopIndex=Math.Max(0,Math.Min(p.first,list.Items.Count-1));
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        base.OnFormClosing(e);
        if(!e.Cancel && ((!test && !check) || SaveLayoutTest)){
            try{SaveLayout();}
            catch(IOException ex){System.Diagnostics.Debug.WriteLine(ex.Message);}
            catch(UnauthorizedAccessException ex){System.Diagnostics.Debug.WriteLine(ex.Message);}
        }
    }
}
