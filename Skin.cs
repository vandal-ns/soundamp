using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

partial class Player {
    class Track { public string name="",time="",key="",title="",id=""; public bool provisional; }
    Track[] tracks=new Track[0];
    class QueueList:ListBox {
        internal Action scrollChanged;
        int lastTop=-1,lastCount=-1;
        // The duration is right-aligned, so even the part Windows would
        // normally preserve on a width change needs to be repainted.
        protected override void OnClientSizeChanged(EventArgs e){
            base.OnClientSizeChanged(e);
            if(IsHandleCreated && !IsDisposed)Invalidate(ClientRectangle);
        }
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if((m.Msg==15 || m.Msg==277 || m.Msg==522 || m.Msg==256) && scrollChanged!=null && IsHandleCreated && !IsDisposed){
                if(TopIndex!=lastTop || Items.Count!=lastCount){
                    lastTop=TopIndex;lastCount=Items.Count;
                    scrollChanged();
                }
            }
        }
        internal void TestDoubleClick(int index){
            var r=GetItemRectangle(index);
            OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left,2,r.Left+5,r.Top+r.Height/2,0));
        }
    }
    QueueList playlist=new QueueList();
    Panel browser=new Panel();
    ToolTip tips=new ToolTip();
    Button shuffle,repeat,quality,like,dislike,pl;
    bool listing;
    int queueVersion,playRequest;
    string pinFile=Path.Combine(folder,"always-on-top");
    class Surface:Panel { public Surface(){DoubleBuffered=true;} }
    class Key:Button {
        Bitmap icon;
        string previous;
        public void SetIcon(string data){
            if(data==previous)return;
            previous=data;
            if(icon!=null){icon.Dispose();icon=null;}
            if(data!=null && data.Length==5464){
                try{
                    var pixels=Convert.FromBase64String(data);
                    if(pixels.Length==32*32*4){
                        icon=new Bitmap(32,32,PixelFormat.Format32bppArgb);
                        var bits=icon.LockBits(new Rectangle(0,0,32,32),ImageLockMode.WriteOnly,icon.PixelFormat);
                        try{Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}
                        finally{icon.UnlockBits(bits);}
                    }
                }catch(FormatException){}
            }
            Invalidate();
        }
        protected override void Dispose(bool disposing){
            if(disposing && icon!=null){icon.Dispose();icon=null;}
            base.Dispose(disposing);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            bool down=Capture && ClientRectangle.Contains(PointToClient(MousePosition));
            bool light=Tag is Rectangle && ((Rectangle)Tag).Y==106 && ((Rectangle)Tag).X<140;
            var top=light?Color.FromArgb(230,232,240):Color.FromArgb(96,99,124);
            var bottom=light?Color.FromArgb(143,149,175):Color.FromArgb(44,46,65);
            using(var b=new LinearGradientBrush(ClientRectangle,down?bottom:top,down?top:bottom,90f))g.FillRectangle(b,ClientRectangle);
            ControlPaint.DrawBorder3D(g,ClientRectangle,down?Border3DStyle.SunkenOuter:Border3DStyle.RaisedOuter);
            var label=ClientRectangle;
            if(icon!=null){
                int size=Math.Min(Height*3/4,Width-4);
                bool standalone=Text=="КАЧ." || (Tag is Rectangle && ((Rectangle)Tag).Width<=37);
                if(Text=="КАЧ.")size=Math.Min(Width-4,Height*4/3);
                int left=standalone?(Width-size)/2:Height/4;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(icon,new Rectangle(left,(Height-size)/2,size,size));
                if(standalone)return;
                label.X=left+size;
                label.Width-=label.X;
            }
            TextRenderer.DrawText(g,Text,Font,label,light?Color.FromArgb(28,30,43):ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
    }
    Button Add(int x,int y,int w,string caption,string tip,Action action){
        var b=Btn(x,y,w,24,caption,action);tips.SetToolTip(b,tip);b.AccessibleName=tip;return b;
    }
    void Digits(Graphics g,Brush green){
        string time=Clock(s.pos);
        int x=18;
        int[] masks={63,6,91,79,102,109,125,7,127,111};
        Rectangle[] pieces={new Rectangle(2,0,11,3),new Rectangle(12,2,3,10),new Rectangle(12,14,3,10),new Rectangle(2,23,11,3),new Rectangle(0,14,3,10),new Rectangle(0,2,3,10),new Rectangle(2,11,11,3)};
        using(var dim=new SolidBrush(Color.FromArgb(9,32,14))){
            foreach(char c in time){
                if(c==':'){g.FillRectangle(green,x,43,3,3);g.FillRectangle(green,x,53,3,3);x+=9;continue;}
                for(int i=0;i<7;i++){
                    var r=pieces[i];r.Offset(x,36);
                    g.FillRectangle((masks[c-'0']&(1<<i))!=0?green:dim,r);
                }
                x+=19;
            }
        }
        g.DrawLine(Pens.DarkSlateGray,116,34,116,81);
    }
    void Setup(){
        web.Size=new Size(large.Width,large.Height-bar.Height);
        web.DefaultBackgroundColor=BackColor;
        browser.Controls.Add(web);
        Controls.Add(browser);
        Controls.Add(bar);
        bar.Location=Point.Empty;bar.BringToFront();
        pin=Btn(310,4,48,20,"PIN",Pin);
        tips.SetToolTip(pin,"Поверх всех окон");
        TopMost=!test && File.Exists(pinFile);PaintPin();
        Btn(361,4,23,20,"–",delegate{WindowState=FormWindowState.Minimized;});
        Btn(387,4,24,20,"×",Close);
        Add(9,106,39,"|◀","Предыдущий",()=>Command("previoustrack",0));
        toggle=Add(48,106,48,"▶","Играть / пауза",()=>Command("toggle",0));
        Add(96,106,39,"▶|","Следующий",()=>Command("nexttrack",0));
        like=Add(140,106,36,"♡","Нравится",()=>Command("like",0));
        like.Font=new Font("Segoe UI Symbol",12);
        dislike=Add(178,106,36,"−","Не нравится",()=>Command("dislike",0));
        dislike.Text="👎︎";
        dislike.Font=new Font("Segoe UI Symbol",10);
        quality=Add(218,106,51,"Hi-Fi","Лучшее доступное качество",Quality);
        PaintQuality();
        eqButton=Add(273,106,35,"EQ","Локальный эквалайзер",ToggleEqualizer);
        pl=Add(310,106,35,"PL","Очередь воспроизведения",Playlist);
        Add(349,106,62,"↻ HOME","Главная Звука",delegate{if(ready)web.CoreWebView2.Navigate("https://zvuk.com/");});
        shuffle=Add(9,135,91,"SHUFFLE","Перемешать",()=>Command("shuffle",0));
        repeat=Add(103,135,93,"REPEAT","Повтор выключен / все / один",()=>Command("repeat",0));
        library=Add(299,135,112,"МИНИ","Сменить размер окна",Switch);
        SetupExtras();
        LayoutPlayer();
    }
    void PaintPin(){pin.Text=TopMost?"◆ PIN":"◇ PIN";pin.ForeColor=TopMost?lime:Color.White;}
    void Pin(){
        SetPinned(!TopMost);PaintPin();
        if(test)return;
        try{if(TopMost){Directory.CreateDirectory(folder);File.WriteAllText(pinFile,"1");}else if(File.Exists(pinFile))File.Delete(pinFile);}
        catch(IOException){Hint("PIN действует до закрытия");}
    }
    void Switch(){
        if(WindowState!=FormWindowState.Normal)return;
        var cluster=Cluster();
        SaveDocked(cluster);
        if(compact)miniSize=Size;else large=Size;
        compact=!compact;
        if(compact)MinimumSize=new Size(D(348),D(140));
        var a=Screen.FromControl(this).WorkingArea;
        var target=compact?miniSize:large;
        target.Width=Math.Min(a.Width,target.Width);target.Height=Math.Min(a.Height,target.Height);
        ResizeGroup(cluster,Fit(new Rectangle(Location,target),a));
        if(!compact)MinimumSize=new Size(D(420),D(320));
        RestoreDocked(cluster);
        LayoutPlayer();
        if(!compact && listing)Command("hideQueue",0);
        if(compact && listing && liveVersion==queueVersion && !fromPlaylist){
            Command("queue",0);
            nextLiveRead=DateTime.UtcNow.AddMilliseconds(700);
        }
    }
    void Hint(string text){note=text;until=DateTime.Now.AddSeconds(3);bar.Invalidate();}
    void Modes(){
        // The site's SVG can be solid white in both states. Draw the rating
        // explicitly when known, retaining the site glyph for unknown states.
        ((Key)like).SetIcon(s.like<0?s.likeIcon:null);
        ((Key)dislike).SetIcon(s.dislike>0?null:s.dislikeIcon);
        ((Key)shuffle).SetIcon(s.shuffleIcon);
        ((Key)repeat).SetIcon(s.repeatIcon);
        shuffle.ForeColor=s.shuffle>0?lime:Color.White;
        repeat.ForeColor=s.repeat>0?lime:Color.White;
        repeat.Text=s.repeat==2?"REPEAT 1":"REPEAT";
        like.Text=s.like>0?"♥":s.like==0?"♡":"?";
        like.ForeColor=s.like>0?Color.FromArgb(255,104,144):Color.Gainsboro;
        string likeLabel=s.like>0?"В коллекции • убрать лайк":s.like==0?"Поставить лайк":"Звук не сообщил статус лайка";
        if(like.AccessibleName!=likeLabel){like.AccessibleName=likeLabel;tips.SetToolTip(like,likeLabel);}
        dislike.ForeColor=s.dislike>0?lime:Color.Silver;
        if(s.open&&!listing)Playlist();
    }
    async Task<string> Call(string cmd){
        return await web.ExecuteScriptAsync("window.soundAmp && soundAmp('"+cmd+"')");
    }
    void PaintQuality(){
        quality.ForeColor=browserFlow?Color.Silver:audio.hifi?lime:Color.White;
        if(browserFlow){
            quality.AccessibleName="Мой поток • качество выбирает Звук";
            tips.SetToolTip(quality,quality.AccessibleName);
            return;
        }
        quality.AccessibleName=audio.hifi?"Hi-Fi включён • лучшее доступное качество":"Hi-Fi выключен • обычное качество";
        string info=localAudio!=null?localAudio.SourceFormat():"";
        string status=info!=""?"Текущий трек • "+info:
            localAudio!=null?"Формат источника неизвестен":opening!=null?"Загрузка трека…":"";
        tips.SetToolTip(quality,status==""?quality.AccessibleName:status+Environment.NewLine+quality.AccessibleName);
    }
    void Quality(){
        if(browserFlow){Hint("Качество потока выбирает Звук");return;}
        audio.hifi=!audio.hifi;
        PaintQuality();
        ChangeStreamQuality();
    }
    void ClosePlaylist(){
        queueVersion++;
        listing=false;
        queuePane.HidePane();
        Command("hideQueue",0);
        LayoutPlayer();
    }
    async void RefreshOrder(){
        var version=queueVersion;
        try{
            await Task.Delay(350);
            if(!listing || IsDisposed || version!=queueVersion)return;
            var updated=json.Deserialize<Track[]>(await Call("list"));
            if(!listing || IsDisposed || version!=queueVersion)return;
            if(await LoadActiveQueue(version,updated,false))return;
            if(updated==null || updated.Length==0){ReloadQueue();return;}
            liveSnapshot="";
            FillList(updated,true);
        }catch(InvalidOperationException){}
    }
    void FillList(Track[] rows,bool preserve=false){
        int top=playlist.TopIndex,selected=playlist.SelectedIndex;
        var saved=preserve && selected>=0 && selected<tracks.Length?tracks[selected]:null;
        playlist.BeginUpdate();
        try{
            tracks=rows;
            playlist.Items.Clear();
            if(tracks.Length==0)playlist.Items.Add("Очередь пуста или недоступна");
            else foreach(var t in tracks)playlist.Items.Add(t.name);
            if(preserve && tracks.Length>0){
                if(saved!=null)playlist.SelectedIndex=Array.FindIndex(tracks,t=>t.key==saved.key);
                playlist.TopIndex=Math.Max(0,Math.Min(top,tracks.Length-1));
            }
        }finally{playlist.EndUpdate();playlist.scrollChanged();}
        RestoreScroll(playlist);
        FillMissingLabels(rows);
        RefreshRowRatings();
        RefreshCaptions();
    }
    void Playlist(){
        if(listing){ClosePlaylist();return;}
        if(!ready)return;
        listing=true;
        LayoutPlayer();
        queuePane.ShowPane();
        ReloadQueue();
    }
    async void ReloadQueue(bool refresh=false){
        if(!listing || IsDisposed)return;
        if(flowNotice!=""){
            if(refresh){StartWave();return;}
            playlist.Items.Clear();playlist.Items.Add(flowNotice);return;
        }
        int version=++queueVersion;
        try{
            playlist.Items.Clear();playlist.Items.Add("Загрузка очереди…");tracks=new Track[0];
            queuePane.Info("ЗАГРУЗКА…",s.playing);
            fromPlaylist=false;
            if(await LoadActiveQueue(version,null,refresh))return;
            for(int i=0;i<32;i++){
                if(i%4==0)await Call("queue");
                await Task.Delay(180);
                if(version!=queueVersion || IsDisposed)return;
                var result=json.Deserialize<Track[]>(await Call("list"));
                if(version!=queueVersion || IsDisposed)return;
                if(result!=null && result.Length>0){
                    string source=flowMode?"":json.Deserialize<string>(await Call("queueSource"));
                    if(version!=queueVersion || IsDisposed)return;
                    if(flowMode){
                        string current=json.Deserialize<string>(await Call("playingId"));
                        if(version!=queueVersion || IsDisposed)return;
                        if(NumericId(current) && !result.Any(t=>t.id==current))continue;
                    }
                    if(NumericId(source) && source!=activePlaylist){
                        UsePlaylist(source);
                        if(await LoadActiveQueue(version,result,false)){
                            if(!compact && !IsDisposed && version==queueVersion)Command("hideQueue",0);
                            return;
                        }
                    }
                    tracks=result;break;
                }
            }
            StartLiveQueue(version);
            if(!compact)Command("hideQueue",0);
        }catch(InvalidOperationException){
            if(!IsDisposed && version==queueVersion){StartLiveQueue(version);Hint("Не удалось открыть очередь");}
        }
    }
    async void PlayRow(int index){
        if(!listing || index<0 || index>=tracks.Length)return;
        var target=tracks[index];
        FlowLog("PL flow="+flowMode+" saved="+fromPlaylist+" id="+NumericId(target.id));
        if(target.provisional && Matches(target,s) && s.duration>0){
            Command("seekto",0);
            if(!s.playing)Command("play",0);
            return;
        }
        if(fromPlaylist && NumericId(activePlaylist) && String.IsNullOrEmpty(target.key)){
            PlayCatalog(target.id,activePlaylist,Occurrence(tracks,index));return;
        }
        int request=++playRequest;
        var data=json.Serialize(new {key=target.key,request=request,id=target.id,title=target.title,name=target.name,flow=flowMode});
        try {
            for(int i=0;i<32 && request==playRequest && !IsDisposed;i++){
                var result=await web.ExecuteScriptAsync("window.soundAmp && soundAmp('track',"+data+")");
                if(request!=playRequest || IsDisposed)return;
                if(result=="\"playing\""){until=DateTime.MinValue;Poll(this,EventArgs.Empty);return;}
                if(result=="\"failed\""){Hint("Не удалось воспроизвести трек");return;}
                if(result=="\"disabled\""){Hint("Трек недоступен");return;}
                if(result=="\"missing\"" && i>=12){Hint("Трека уже нет в очереди Звука");return;}
                await Task.Delay(200);
            }
            if(request==playRequest && !IsDisposed)
                Hint(opening!=null?"Загрузка трека…":"Запуск трека не подтверждён");
        }catch(InvalidOperationException){if(!IsDisposed)Hint("Не удалось запустить трек");}
        finally{if(!IsDisposed && !compact && request==playRequest)Command("hideQueue",0);}
    }
    Dictionary<string,char> rowMarks=new Dictionary<string,char>();
    int markRequest;
    async void RefreshRowRatings(){
        if(!ready || IsDisposed)return;
        int request=++markRequest;
        var ids=(listing?tracks:new Track[0]).Concat(catalogMode && listId!=""?catalogRows:new Track[0])
            .Select(t=>t.id).Where(NumericId).Distinct().ToArray();
        if(ids.Length==0)return;
        var marks=new Dictionary<string,char>();
        try{
            for(int i=0;i<ids.Length;i+=500){
                var part=ids.Skip(i).Take(500).ToArray();
                var raw=await web.ExecuteScriptAsync("window.soundAmp && soundAmp('rowRatings',"+json.Serialize(part)+")");
                if(IsDisposed || request!=markRequest)return;
                var result=json.Deserialize<string>(raw);
                if(result==null || result.Length!=part.Length)return;
                for(int j=0;j<part.Length;j++)marks[part[j]]=result[j];
            }
            rowMarks=marks;
            playlist.Invalidate();catalogList.Invalidate();
        }catch(InvalidOperationException){}
    }
    char RowMark(Track track,bool current){
        if(current && s.like==1)return '+';
        if(current && s.dislike==1)return '!';
        char status;
        if(!NumericId(track.id))return '?';
        return rowMarks.TryGetValue(track.id,out status)?status:'.';
    }
    void DrawRow(object sender,DrawItemEventArgs e){
        var source=(QueueList)sender;
        if(e.Index<0 || e.Index>=source.Items.Count)return;
        var rows=source==playlist?tracks:catalogRows;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var r=e.Bounds;
        e.Graphics.FillRectangle(selected?Brushes.MidnightBlue:Brushes.Black,r);
        string name=source.Items[e.Index].ToString();
        bool track=e.Index<rows.Length;
        bool current=track && (source==playlist || listId!="") &&
            (!String.IsNullOrEmpty(s.trackId) && !String.IsNullOrEmpty(rows[e.Index].id)
              ? s.trackId==rows[e.Index].id
              : s.title.Length>0 && String.Equals(rows[e.Index].title,s.title,StringComparison.CurrentCultureIgnoreCase));
        var color=current?Color.White:lime;
        if(track) {
            TextRenderer.DrawText(e.Graphics,rows[e.Index].time,e.Font,r,color,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            name=(e.Index+1)+". "+name;r.Width-=D(55);
            if(source==playlist || listId!=""){
                char flag=RowMark(rows[e.Index],current);
                var mark=new Rectangle(r.Left,r.Top,D(19),r.Height);
                string symbol=flag=='+'?"♥":flag=='!'?"👎︎":flag=='-'?"–":flag=='.'?"…":"?";
                var ink=flag=='+'?Color.FromArgb(255,104,144):flag=='!'?Color.Orange:Color.Silver;
                TextRenderer.DrawText(e.Graphics,symbol,flag=='+'?like.Font:flag=='!'?dislike.Font:e.Font,mark,ink,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
                r.X+=mark.Width;r.Width-=mark.Width;
            }
        }
        TextRenderer.DrawText(e.Graphics,name,e.Font,r,color,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
    }
}

