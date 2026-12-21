using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using Microsoft.Web.WebView2.Core;

partial class Player {
    void TestTray(){
        var windows=OwnedForms.Where(w=>w.Visible).ToDictionary(w=>w,w=>w.Bounds);
        var before=Bounds;
        bool wasCompact=compact;
        var button=bar.Controls.OfType<Button>().Single(b=>b.AccessibleName=="Свернуть в трей");
        button.PerformClick();
        if(!InTray || Visible || OwnedForms.Any(w=>w.Visible) || !tray.Visible || tray.Icon==null ||
            tray.Text.Length>63 || TrayLabel(new string('a',61)+"🎵...").Length!=62)
            throw new Exception("Minimize to tray");
        trayMenu.Items[1].PerformClick();
        if(InTray || !Visible || tray.Visible || Bounds!=before || compact!=wasCompact ||
           windows.Any(w=>!w.Key.Visible || w.Key.Bounds!=w.Value) || OwnedForms.Count(w=>w.Visible)!=windows.Count)
            throw new Exception("Tray layout restore");
        WindowState=FormWindowState.Minimized;
        if(!InTray || Visible)throw new Exception("Windows minimize");
        RestoreFromTray();
        if(WindowState!=FormWindowState.Normal || Bounds!=before || windows.Any(w=>!w.Key.Visible || w.Key.Bounds!=w.Value))
            throw new Exception("Windows minimize restore");
    }
    static int switchStep;
    void TestProviderSwitch(){
        var ids=ProviderBuild.Ids;
        if(ids.Length!=2 || provider.Id!=ids[switchStep%2] || sourceButton==null ||
           ProfileFolder(ids[0])==ProfileFolder(ids[1]) || localAudio!=null)
            throw new Exception("Service selection or profile isolation");
        if(++switchStep<3){ChangeProvider(ids[switchStep%2]);return;}
        File.WriteAllText("switch-test.log","OK switch / "+ids[0]+" -> "+ids[1]+" -> "+ids[0]);
        Close();
    }
    async System.Threading.Tasks.Task CheckSite(){
        var result=await web.ExecuteScriptAsync("({host:location.hostname,state:document.readyState,bridge:typeof (window.soundAmpYandex||window.soundAmp),buttons:document.querySelectorAll('button').length})");
        File.WriteAllText("site.log",note+" "+result);
    }
#if API_BUILD
    internal const string testLog="native-test.log";
    const string previewPrefix="api-";
#else
    internal const string testLog="test.log";
    const string previewPrefix="";
#endif
    static bool SaveLayoutTest {get{return test && Environment.GetCommandLineArgs().Contains("--save-layout");}}
    static bool ReadLayoutTest {get{return test && Environment.GetCommandLineArgs().Contains("--read-layout");}}
    void TestLayoutRestart(){
        var a=Screen.PrimaryScreen.WorkingArea;
        var first=new Rectangle(a.Left+D(23),a.Top+D(22),D(437),D(174));
        var q=new Rectangle(first.Left,first.Bottom,D(437),D(222));
        var lib=new Rectangle(first.Right,first.Top,D(324),D(201));
        var text=new Rectangle(first.Right,lib.Bottom,D(324),D(170));
        if(SaveLayoutTest){
            Size=new Size(D(752),D(488));
            Switch();Bounds=first;
            listing=catalogMode=showWords=true;
            queuePane.ShowPane();listsPane.ShowPane();lyricsPane.ShowPane();
            queuePane.Bounds=q;listsPane.Bounds=lib;lyricsPane.Bounds=text;
            queuePane.shade.PerformClick();
            Left-=D(14);Top-=D(11);
            lyricsPane.Left-=D(14);lyricsPane.Top-=D(11);
            lyricsPane.cross.PerformClick();
            Bounds=first;
            Command(PlayerCommand.Volume,0);
            quality.PerformClick();
            audio.enabled=true;audio.levels[3]=-6;audio.levels[0]=-3;
            ToggleEqualizer();
            eqPane.Bounds=new Rectangle(first.Left,q.Bottom,D(437),D(184));
            activePlaylist=listId="5";listTitle="Плейлист 5";
            TestTray();
            MinimizeToTray();
            File.AppendAllText(testLog,Environment.NewLine+"Layout fixture configured");
        }else{
            if(restored==null || restored.providerId!=provider.Id || !compact || Bounds!=first || !listing || !catalogMode || showWords ||
               !queuePane.Visible || !listsPane.Visible || lyricsPane.Visible || listsPane.Bounds!=lib ||
               queuePane.Height!=D(27) || queuePane.Left!=q.Left || queuePane.Top!=q.Top || activePlaylist!="5" || listId!="5")
                throw new Exception("Startup layout "+Bounds+" PL="+queuePane.Bounds+" playlists="+listsPane.Bounds);
            queuePane.shade.PerformClick();
            if(queuePane.Bounds!=q)throw new Exception("Folded panel height lost");
            if(!showEq || !eqPane.Visible || eqPane.Bounds!=new Rectangle(first.Left,q.Bottom,D(437),D(184)) ||
                audio.hifi || quality.ForeColor!=Color.White || !audio.enabled || audio.levels[3]!=-6 || audio.levels[0]!=-3 || audio.volume!=0 || s.volume!=0)
                throw new Exception("Local EQ/zero volume did not survive restart");
            lyricsButton.PerformClick();
            if(lyricsPane.Bounds!=text || !lyricsPane.Visible)throw new Exception("Hidden lyrics panel bounds lost");
            DragTest(lyricsPane,D(31),D(13),D(37),D(24));
            var moved=lyricsPane.Bounds;
            if(moved==text)throw new Exception("Lyrics drag failed");
            lyricsPane.cross.PerformClick();
            eqPane.cross.PerformClick();
            DragTest(bar,D(36),D(13),D(17),D(18));
            if(Left==first.Left || Top==first.Top)throw new Exception("Main drag failed");
            moved.Offset(Left-first.Left,Top-first.Top);
            lyricsButton.PerformClick();
            eqButton.PerformClick();
            if(lyricsPane.Bounds!=moved || eqPane.Left!=Left || eqPane.Top!=Top+q.Bottom-first.Top)
                throw new Exception("Hidden panels lost relative position "+lyricsPane.Bounds+" expected "+moved);
            Switch();
            if(compact || Size!=new Size(D(752),D(488)))throw new Exception("Full size lost");
            File.AppendAllText(testLog,Environment.NewLine+"OK restart / positions, sizes, mini, full, visible, folded, hidden, relative, playlist id, Hi-Fi, EQ, zero volume");
        }
    }
    void SaveWindows(string name,params DockWindow[] windows){
        Rectangle box=windows.Select(w=>w.Bounds).Aggregate(Rectangle.Union);
        using(var bmp=new Bitmap(box.Width,box.Height)){
            using(var g=Graphics.FromImage(bmp))g.Clear(Color.FromArgb(27,27,30));
            foreach(var w in windows){
                var r=w.Bounds;r.Offset(-box.Left,-box.Top);
                w.DrawToBitmap(bmp,r);
                if(w==this)bar.DrawToBitmap(bmp,new Rectangle(r.Location,bar.Size));
            }
            bmp.Save(name);
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr TestMessage(IntPtr handle,int message,IntPtr button,IntPtr point);
    static void DragTest(Control surface,int x,int y,int dx,int dy){
        // Only send mouse messages to this test form. The system cursor stays put.
        TestMessage(surface.Handle,0x201,new IntPtr(1),new IntPtr((y<<16)|x));
        TestMessage(surface.Handle,0x200,new IntPtr(1),new IntPtr(((y+dy)<<16)|(x+dx)));
        TestMessage(surface.Handle,0x202,IntPtr.Zero,new IntPtr((y<<16)|x));
    }
    void TestListWidth(ToolPane pane,QueueList list){
        int width=pane.Width,top=list.TopIndex,selected=list.SelectedIndex;
        bool repainted=false;
        InvalidateEventHandler observe=(o,e)=>{if(e.InvalidRect.Contains(list.ClientRectangle))repainted=true;};
        list.Invalidated+=observe;
        try{
            foreach(int offset in new[]{18,36,64,43,21,0}){
                repainted=false;
                pane.Width=width+D(offset);
                list.Update();
                if(!repainted || list.TopIndex!=top || list.SelectedIndex!=selected)
                    throw new Exception("Incomplete list redraw on resize "+pane.Text+" offset="+offset);
            }
        }finally{list.Invalidated-=observe;pane.Width=width;}
    }
    void PickPreset(int index){
        eqPane.eqPreset.PerformClick();
        if(!presets.Visible || presets.Items.Count!=6)throw new Exception("Preset menu not shown");
        var bounds=presets.Items[index].Bounds;
        DragTest(presets,bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2,0,0);
        if(presets.IsDisposed || presets.Visible || !audio.enabled ||
            !audio.levels.SequenceEqual((int[])presets.Items[index].Tag))throw new Exception("Preset click "+index);
    }
    void TestWindows(){
        if(!panes.Where(p=>p!=eqPane).All(p=>p.Visible && p.TopMost && p.Owner==this))throw new Exception("Owned windows and PIN");
        var saved=Bounds;
        var left=queuePane.Bounds;var right=lyricsPane.Bounds;var lists=listsPane.Bounds;
        if(left.Top!=Bottom || right.Left!=Right || right.Top!=Top || lists.Left!=right.Left || lists.Top!=right.Bottom)
            throw new Exception("Initial placement "+Bounds+" / "+left+" / "+right+" / "+lists);
        DragTest(bar,D(36),D(13),D(25),D(19));
        if(Left!=saved.Left+D(25) || queuePane.Left!=Left || lyricsPane.Top!=Top)throw new Exception("Main title drag");
        DragTest(bar,D(64),D(20),-D(25),-D(19));
        DragTest(queuePane,D(55),D(14),D(21),D(27));
        if(queuePane.Top!=left.Top+D(27) || Bounds!=saved)throw new Exception("Panel title drag");
        queuePane.Bounds=left;
        DragTest(listsPane,listsPane.Width-3,listsPane.Height-3,D(40),D(25));
        if(listsPane.Width!=lists.Width+D(40) || listsPane.Height!=lists.Height+D(25))throw new Exception("Panel grip drag");
        listsPane.Bounds=lists;
        var origin=new Point(Left+D(70),Top+D(15));
        BeginDrag(origin,0);
        MoveDrag(new Point(origin.X+28,origin.Y+19),true);
        if(queuePane.Top!=Bottom || lyricsPane.Left!=Right || Left!=saved.Left+28)throw new Exception("Group movement");
        MoveDrag(origin,true);
        foreach(var p in panes.Where(p=>p.Visible).Concat(new DockWindow[]{this})){
            var old=p.Bounds;
            p.BeginDrag(origin,10);
            p.MoveDrag(new Point(origin.X+43,origin.Y+31),true);
            if(p.Width!=old.Width+43 || p.Height!=old.Height+31)throw new Exception("Resize "+p.Text);
            p.MoveDrag(origin,true);
            if(p.Bounds!=old)throw new Exception("Restore "+p.Text);
        }
        queuePane.Bounds=left;lyricsPane.Bounds=right;listsPane.Bounds=lists;
        BeginDrag(origin,10);
        MoveDrag(new Point(origin.X-D(120),origin.Y-D(52)),true);
        if(Width!=D(348) || Height!=D(140) || library.Right>Width || listsButton.Left<0)
            throw new Exception("Mini minimum size");
        SaveWindows(previewPrefix+"small-preview.png",this);
        MoveDrag(origin,true);
        if(Bounds!=saved)throw new Exception("Mini resize");
        queuePane.BeginDrag(origin,0);
        queuePane.MoveDrag(new Point(origin.X+43,origin.Y+33),false);
        if(queuePane.Top==Bottom || Bounds!=saved)throw new Exception("Detach queue");
        queuePane.MoveDrag(new Point(origin.X+4,origin.Y+6),false);
        if(queuePane.Top!=Bottom || queuePane.Left!=Left)throw new Exception("Edge snap");
        queuePane.MoveDrag(new Point(origin.X+4,origin.Y+6),true);
        if(queuePane.Top!=Bottom+6)throw new Exception("Shift override");
        queuePane.Bounds=left;
        foreach(ToolPane p in panes.Where(w=>w.Visible)){
            var old=p.Bounds;
            p.shade.PerformClick();
            if(p.content.Visible || p.Height!=D(27))throw new Exception("Shade "+p.Text);
            p.shade.PerformClick();
            if(!p.content.Visible || p.Height!=old.Height)throw new Exception("Unshade "+p.Text);
            p.Bounds=old;
        }
        listsPane.expand.PerformClick();listsPane.expand.PerformClick();
        if(listsPane.Bounds!=lists)throw new Exception("Panel maximize");
        Switch();
        if(compact || !panes.Where(p=>p!=eqPane).All(p=>p.Visible && Screen.FromControl(p).WorkingArea.Contains(p.Bounds)))
            throw new Exception("Panel outside work area in full mode");
        Switch();
        if(!compact || Bounds!=saved || queuePane.Bounds!=left || lyricsPane.Bounds!=right || listsPane.Bounds!=lists)
            throw new Exception("Docking after full and mini");
        listsPane.cross.PerformClick();
        if(catalogMode || !listing || !showWords || !queuePane.Visible || !lyricsPane.Visible)throw new Exception("Close catalog only");
        listsButton.PerformClick();
        if(!listing || !catalogMode || !showWords)throw new Exception("Reopen catalog");
    }
    int HighlightedPixels(double seconds){
        words.SetClock(seconds,10,false);
        using(var fill=new Bitmap(words.Width,words.Height)){
            words.DrawToBitmap(fill,words.ClientRectangle);
            int total=0;
            for(int y=D(30);y<fill.Height;y++)for(int x=0;x<fill.Width;x++){
                var c=fill.GetPixel(x,y);
                if(c.G>200 && c.R<110 && c.B<110)total++;
            }
            return total;
        }
    }
    // A one-kilohertz signal used only inside the muted, isolated test WebView.
    static Stream TestTone(){
        var data=new MemoryStream();
        using(var writer=new BinaryWriter(data,System.Text.Encoding.ASCII,true)){
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(80036);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);writer.Write((short)1);writer.Write((short)1);
            writer.Write(8000);writer.Write(8000);writer.Write((short)1);writer.Write((short)8);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(80000);
            for(int i=0;i<80000;i++)writer.Write((byte)(128+60*Math.Sin(Math.PI*i/4)));
        }
        data.Position=0;return data;
    }
    async System.Threading.Tasks.Task TestLocalAudio(){
        string path=Path.Combine(folder,"eq-tone.wav");
        using(var tone=TestTone())using(var file=File.Create(path))tone.CopyTo(file);
        using(var engine=await LocalAudio.Open(new Uri(path),true)){
            if(engine.Duration!=10)throw new Exception("Native test source");
            string encoding=engine.SourceFormat();
            if(!encoding.Contains("8 кГц") || !encoding.Contains("PCM"))throw new Exception("Source encoding: "+encoding);
            Func<int,int,double> measure=(band,gain)=>{
                var levels=new int[11];levels[band]=gain;
                engine.SetLevels(levels);
                engine.Seek(0);
                engine.Play(true);
                var timer=System.Diagnostics.Stopwatch.StartNew();
                while(engine.Position<1.5 && timer.ElapsedMilliseconds<2500)System.Threading.Thread.Sleep(1);
                engine.Play(false);
                return engine.TestRms();
            };
            var dry=measure(0,0);
            var cut=measure(6,-12);
            var boost=measure(6,6);
            var pre=measure(0,-6);
            var flat=measure(0,0);
            if(!(dry>.01 && Math.Abs(cut/dry-.251)<.06 && Math.Abs(boost/dry-1.995)<.11 &&
                Math.Abs(pre/dry-.501)<.05 && Math.Abs(flat/dry-1)<.06))
                throw new Exception("Native EQ levels "+dry+" "+cut+" "+boost+" "+pre+" "+flat);
        }
    }
    async System.Threading.Tasks.Task TestBrowserEq(){
        if(!web.CoreWebView2.IsMuted)throw new Exception("Browser EQ test requires a muted WebView");
        var oldLevels=audio.levels;
        audio.levels=new int[11];audio.enabled=true;ChangeEq();
        await web.ExecuteScriptAsync(@"detached.pause();
            const tone=new Audio();tone.crossOrigin='anonymous';
            tone.src='https://audio.example.test/eq.wav';tone.play();");
        for(int i=0;i<50 && (browserEqStatus!="on" || await web.ExecuteScriptAsync("window.eqRms?.()>.01")!="true");i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(browserEqStatus!="on" || await web.ExecuteScriptAsync("window.eqRms?.()>.01")!="true")
            throw new Exception("Browser EQ signal "+browserEqStatus+" "+await web.ExecuteScriptAsync("[tone.error?.message,tone.readyState,tone.currentTime,window.eqRms?.()]"));
        await web.ExecuteScriptAsync("window.dry=eqRms();window.startEq=tone.currentTime");
        await web.ExecuteScriptAsync("window.reloads=0;tone.addEventListener('loadstart',()=>++reloads)");
        audio.levels[6]=-12;ChangeEq();
        await System.Threading.Tasks.Task.Delay(350);
        await web.ExecuteScriptAsync("window.cut=eqRms()/dry");
        audio.enabled=false;ChangeEq();
        await System.Threading.Tasks.Task.Delay(350);
        await web.ExecuteScriptAsync("window.bypassEq=eqRms()/dry");
        audio.levels[6]=0;audio.levels[0]=-6;audio.enabled=true;ChangeEq();
        await System.Threading.Tasks.Task.Delay(350);
        if(localAudio!=null || opening!=null || await web.ExecuteScriptAsync(@"Math.abs(cut-.251)<.06 &&
            Math.abs(bypassEq-1)<.06 && Math.abs(eqRms()/dry-.501)<.06 && !reloads && !resolutions &&
            !nativePaused.call(tone) && tone.currentTime>startEq+.6 && tone.volume===.37")!="true")
            throw new Exception("Browser EQ levels or playback "+await web.ExecuteScriptAsync("[dry,cut,bypassEq,eqRms()/dry,reloads,resolutions,tone.currentTime,tone.volume]"));
        // The website reuses the element on natural advance. A second EQ
        // connection would either fail or double the applied preamp gain.
        await web.ExecuteScriptAsync(@"window.eqEnds=0;
            tone.addEventListener('ended',()=>{
                window.eqEnds++;tone.playbackRate=1;
                tone.src='https://audio.example.test/eq-next.wav';tone.play();
            },{once:true});
            tone.playbackRate=4");
        for(int i=0;i<60 && await web.ExecuteScriptAsync("eqEnds===1 && tone.currentTime>.3")!="true";i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(browserEqStatus!="on" || localAudio!=null ||
            await web.ExecuteScriptAsync("eqEnds===1 && reloads===1 && !tone.paused && Math.abs(eqRms()/dry-.501)<.06")!="true")
            throw new Exception("Browser EQ automatic advance "+await web.ExecuteScriptAsync("[eqEnds,reloads,tone.currentTime,eqRms()/dry]"));
        audio.levels=oldLevels;ChangeEq();
    }
    async System.Threading.Tasks.Task TestProvider(){
        if(provider.Id!="zvuk" || lyrics==null || playlists==null || recommendations==null ||
            transport==null || ratings==null)throw new Exception("Missing Zvuk capabilities");
        if(!provider.IsValidId("12") || provider.IsValidId("track/12") || provider.IsValidId(null))
            throw new Exception("Zvuk identifier validation");
        var old=json.Deserialize<WindowLayout>("{\"version\":1,\"playlist\":\"5\"}");
        if(old.providerId!=provider.Id)throw new Exception("Legacy layout provider");
        Func<bool> stale=()=>false;
        if(await playlists.Songs("12",stale)!=null ||
           await playlists.PlaySong("1","12",0,false,1,stale)!=StartResult.Cancelled ||
           await recommendations.StartFlow(1,stale,()=>{throw new Exception("Cancelled flow started");})!=StartResult.Cancelled ||
           await queueProvider.PlayRow(new Track{id="1"},false,1,stale)!=StartResult.Cancelled)
            throw new Exception("Cancelled adapter request");
    }
    async System.Threading.Tasks.Task Test(CoreWebView2Environment env){
        await TestProvider();
        // A silent, real-time source is substituted only for this fixture host.
        // Fail if Chromium even tries to download the fixture audio itself.
        var playback=Path.Combine(folder,"playback-test.wav");
        using(var tone=TestTone())using(var file=File.Create(playback)){
            var wave=new byte[tone.Length];tone.Read(wave,0,wave.Length);
            for(int i=44;i<wave.Length;i++)wave[i]=128;
            file.Write(wave,0,wave.Length);
        }
        int browserAudioRequests=0,siteAudioRequests=0;
        // The entire catalog navigation is served in memory, even without DNS.
        web.CoreWebView2.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.CoreWebView2.WebResourceRequested+=(sender,args)=>{
            if(args.Request.Uri.StartsWith("https://audio.example.test/")){
                if(browserFlow && args.Response==null){
                    siteAudioRequests++;
                    bool measure=web.CoreWebView2.IsMuted && (args.Request.Uri=="https://audio.example.test/eq.wav" ||
                        args.Request.Uri=="https://audio.example.test/eq-next.wav");
                    args.Response=env.CreateWebResourceResponse(measure?TestTone():new MemoryStream(File.ReadAllBytes(playback)),
                        200,"OK","Content-Type: audio/wav\r\nCache-Control: no-store\r\nContent-Length: 80044"+
                        (measure?"\r\nAccess-Control-Allow-Origin: *":""));
                    return;
                }
                browserAudioRequests++;
            }
            if(!args.Request.Uri.StartsWith("https://") && !args.Request.Uri.StartsWith("http://"))return;
            bool list=args.Request.Uri=="https://zvuk.com/playlist/5";
            string html=list?@"<main><div class=ContentItem_wrapper__demo>
                <a href=/track/2>Test</a><button class=Cover_playButton__example onclick='window.catalogClicked=2'>Play</button>
                </div><div class=ContentItem_wrapper__demo>
                <a href=/track/222>Last</a><button class=Cover_playButton__example onclick='window.catalogClicked=222'>Play</button>
                </div></main>":"";
            args.Response=env.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html)),
                list?200:404,list?"OK":"Not Found","Content-Type: text/html; charset=UTF-8");
        };
        web.NavigateToString(@"<form>Войти в Звук <input type=tel>
        <div id=custom onclick='this.dataset.hit=Number(this.dataset.hit||0)+1'><span style='background:white'><svg width=18 height=18><path d='M3 9L7 13L15 5'/></svg></span><span>Соглашаюсь получать <b>рекламные материалы</b></span></div>
        <div><input id=empty type=checkbox>Соглашаюсь получать рекламные материалы</div>
        <div><span><span><span><span><input id=deep type=checkbox checked></span></span></span></span>Соглашаюсь получать рекламные материалы</div>
        <div><button type=button id=off data-state=unchecked onclick='this.dataset.hit=1'></button>Соглашаюсь получать рекламные материалы</div>
        <label><input id=ad type=checkbox checked>Согласен получать рекламу</label>
        <label><input id=terms type=checkbox checked>Принимаю условия использования</label>
        <label><input id=requiredAd type=checkbox checked required>Реклама</label>
        <button type=button role=checkbox aria-checked=true onclick='this.setAttribute(&quot;aria-checked&quot;,&quot;false&quot;)'>Получать рекламные рассылки</button>
        </form>
        <style>
          footer svg {width:18px;height:18px;fill:currentColor}
          footer button {color:white}
          footer button.active {color:rgb(105,220,82)}
          footer button[data-mode=one] {color:rgb(105,220,82)}
        </style>
        <button aria-label=like onclick='window.wrong=true'>Другая песня</button>
        <footer class=Player>
        <a id=now href=/track/1>Demo</a>
        <div>
        <button id=bad onclick='rate(this)'><svg viewBox='0 0 24 24'><path d='M4 3H20V15H15L11 21V15H4Z'/></svg></button>
        <button><svg></svg></button><button><svg></svg></button><button><svg></svg></button>
        <button id=good class=active onclick='rate(this)'><svg viewBox='0 0 24 24'><path d='M12 22L2 10Q1 0 12 6Q23 0 22 10Z'/></svg></button>
        </div>
        <button>mute</button><input type=range>
        <button id=mix onclick='mixQueue()'><svg viewBox='0 0 24 24'><path d='M2 5H8L18 17H22M2 17H8L18 5H22' stroke='currentColor' stroke-width='3' fill='none'/></svg></button>
        <button id=loop onclick='repeatQueue()'><svg viewBox='0 0 24 24'><path d='M2 6H22V18H2ZM5 9V15H19V9Z' fill-rule='evenodd'/></svg></button>
        <button onclick='showQueue()'><svg></svg></button>
        <button id=audioLevel onclick='choices.hidden=!choices.hidden'><svg viewBox='0 0 32 16'><path d='M1 0H5V6H12V0H16V16H12V10H5V16H1Z'/></svg></button>
        </footer>
        <div hidden role=menu id=choices>
          <button role=menuitemradio aria-checked=true>Обычное</button>
          <div class=Quality_option onclick='window.picked=true;choices.hidden=true;audioLevel.textContent=&quot;HQ&quot;'><span>Высокое</span><span>320 кбит/с</span></div>
          <button disabled>HiFi</button>
        </div>
        <aside hidden id=queue></aside>
        <main>
          <section><button onclick='window.wrong=true'>Воспроизвести другой плейлист</button></section>
          <section><div><h4>Мой поток</h4><p>Ваш персональный поток музыки</p></div>
            <button aria-label='Настроить' onclick='window.wrong=true'>Настроить</button>
            <button aria-label='Включить' onclick='window.waveStarts=(window.waveStarts||0)+1;choose(1)'>▶</button>
          </section>
        </main>
        <audio></audio><script>
        const fixture=[
          '[00:00.00]Город засыпает',
          '[00:01.00]На пристани тихо',
          '[00:02.00]Ночь опускается на мосты',
          '[00:03.00]И над тёмной водой',
          '[00:04.00]Маяк зажёгся у воды',
          '[00:05.00]Жёлтый свет скользит по волнам',
          '[00:06.00]Слышен гудок парохода',
          '[00:07.00]Скоро рассвет',
          '[00:08.00]И снова вдаль'
        ].join('\n');
        window.fetch=async (path,options)=>{
          const ok=value=>({ok:true,json:async()=>value});
          if(path==='/api/tiny/profile')return ok({result:{token:'fixture'}});
          if(path.startsWith('/api/tiny/track/stream?')){
            window.resolutions=(window.resolutions||0)+1;
            const query=new URL(path,'https://zvuk.com').searchParams;
            window.resolvedId=query.get('id');
            const quality=query.get('quality');
            (window.formats??=[]).push(quality);
            if(window.noFlac && quality==='flac')return ok({result:{}});
            if(window.slowLookup)await new Promise(resolve=>setTimeout(resolve,6000));
            if(window.resolvedId==='61'){
              await new Promise(resolve=>setTimeout(resolve,800));
              window.oldReply=true;
            }
            return ok({result:{stream:'https://audio.example.test/resolved.wav'}});
          }
          if(options.headers['X-Auth-Token']!=='fixture')throw Error('session');
          if(path==='/api/tiny/lyrics?track_id=2')return ok({result:{lyrics:fixture}});
          if(path==='/api/tiny/lyrics?track_id=1'){
            await new Promise(resolve=>setTimeout(resolve,300));
            return ok({result:{lyrics:'Пример без меток\nЕщё одна строка'}});
          }
          if(path!=='/api/v1/graphql')throw Error('request');
          const {operationName,variables}=JSON.parse(options.body);
          const ids=Array.from({length:51},(_,i)=>({id:String(i+5)}));
          const t={id:'2',artists:[{title:'SoundAmp'}],title:'Test',duration:10};
          if(operationName==='userCollection'){
            window.ratingReads=(window.ratingReads||0)+1;
            return ok({data:{collection:{tracks:[{id:'1'},{id:'102'}]}}});
          }
          if(operationName==='getHiddenTracks')return ok({data:{hidden_collection:{tracks:[{id:'2'}]}}});
          if(operationName==='getFullTrack')return ok({data:{getTracks:[{lyrics:'Запасной вариант'}]}});
          if(operationName==='userPlaylists')return ok({data:{collection:{playlists:ids}}});
          if(operationName==='getPlaylists')return ok({data:{getPlaylists:variables.ids.map(id=>({id,title:'Плейлист '+id}))}});
          if(operationName==='getPlaylistTracks' && variables.id==='5'){
            const songs=Array.from({length:123},(_,i)=>i===0||i===78?t:{...t,id:String(100+i),title:'Трек '+(i+1)});
            return ok({data:{playlistTracks:songs.slice(variables.offset,variables.offset+variables.limit)}});
          }
          if(operationName==='getTracks')return ok({data:{getTracks:[t]}});
          throw Error('query');
        };
        let rendition=0;
        const a=document.querySelector('audio'), wav=()=>'https://audio.example.test/'+(++rendition)+'.wav';
        a.src=wav();
        const nativeSrc=Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype,'src').get;
        const nativePaused=Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype,'paused').get;
        const launch=document.createElement('button');
        launch.onclick=()=>a.play();
        launch.textContent='Play song';document.body.append(launch);
        const queue=document.querySelector('aside');
        function rate(button){
          const was=button.classList.contains('active');
          good.className=bad.className='';
          if(!was)button.className='active';
        }
        function mixQueue(){
          const mixed=mix.classList.toggle('active');
          if(!queue.hidden)render(mixed?[2,1]:[1,2]);
        }
        function repeatQueue(){
          const next=({all:'one',one:'off'})[loop.dataset.mode]||'all';
          loop.dataset.mode=next;
          loop.classList.toggle('active',next==='all');
        }
        let openedCount=0,plays=0;
        function render(ids){
          queue.innerHTML=ids.map(id=>`<div class=ContentItem_wrapper__demo>
          <div class=Cover_cover__example><button class=Cover_playButton__example onclick=choose(${id})>▶</button></div>
          <div class=Info_info__test><p><a href=/track/${id}>${id===1?'Demo':'Test'}</a></p>
          <p><a href=/artist/2>SoundAmp</a></p></div><span>0:10</span></div>`).join('');
        }
        function showQueue(){
          if(!queue.hidden){queue.hidden=true;queue.innerHTML='';return;}
          openedCount++;
          queue.hidden=false;
          setTimeout(()=>requestAnimationFrame(()=>render([1,2])),400);
        }
        function choose(id){
          plays++;
          good.className='';
          bad.className='active';
          document.getElementById('now').href='/track/'+id;
          navigator.mediaSession.metadata=new MediaMetadata({title:id===1?'Demo':'Test',artist:'SoundAmp'});
          a.src=wav();a.play();
          if(window.reloadSelection)queueMicrotask(()=>a.load());
        }
        navigator.mediaSession.metadata=new MediaMetadata({title:'Demo'});
        navigator.mediaSession.setActionHandler('nexttrack',()=>window.next=true);
        </script>");
        await System.Threading.Tasks.Task.Delay(1300);
        var consentResult=await web.ExecuteScriptAsync("custom.dataset.hit==='1' && !empty.checked && !deep.checked && !off.dataset.hit && !ad.checked && terms.checked && requiredAd.checked && document.querySelector('button[role=checkbox]').getAttribute('aria-checked')==='false'");
        await web.ExecuteScriptAsync("deep.click();ad.click();document.body.append('update')");
        Command(PlayerCommand.Volume,0.37);
        await web.ExecuteScriptAsync("soundAmp('nexttrack');launch.click()");
        for(int i=0;i<60 && (localAudio==null || localAudio.Position<.1);i++)await System.Threading.Tasks.Task.Delay(50);
        if(compact || localAudio==null || localAudio.Position<=0 || audio.enabled || browserAudioRequests!=0 ||
            await web.ExecuteScriptAsync("nativePaused.call(a) && !nativeSrc.call(a) && !a.paused && window.resolutions===1 && formats[0]==='flac'")!="true")
            throw new Exception("Full site did not start native engine alone "+browserAudioRequests);
        var firstEngine=localAudio;
        await web.ExecuteScriptAsync("soundAmp('seekto',0.3)");
        await System.Threading.Tasks.Task.Delay(200);
        if(firstEngine!=localAudio || localAudio.Position<3 || localAudio.Position>4)throw new Exception("Native seek");
        await web.ExecuteScriptAsync("a.pause()");
        await System.Threading.Tasks.Task.Delay(100);
        double stopped=localAudio.Position;
        await System.Threading.Tasks.Task.Delay(180);
        if(localAudio.Position!=stopped || wantPlayback)throw new Exception("Site pause did not stop graph");
        await web.ExecuteScriptAsync("soundAmp('toggle')");
        await System.Threading.Tasks.Task.Delay(200);
        if(firstEngine!=localAudio || localAudio.Position<=stopped)throw new Exception("Mini resume reopened the stream");
        await web.ExecuteScriptAsync(@"window.endedCount=0;
          a.addEventListener('ended',()=>{
            window.endedCount++;
            a.src=wav();a.play();
            setTimeout(()=>document.getElementById('now').href='/track/7',60);
          },{once:true});
          a.currentTime=9.55;");
        for(int i=0;i<60 && (localAudio==null || localAudio==firstEngine || localAudio.Position<.1);i++)
            await System.Threading.Tasks.Task.Delay(50);
        if(localAudio==null || firstEngine==localAudio || !wantPlayback ||
           await web.ExecuteScriptAsync("window.endedCount===1 && resolvedId==='7' && !a.paused && nativePaused.call(a)")!="true")
            throw new Exception("Native end did not advance web queue "+await web.ExecuteScriptAsync("[endedCount,a.paused,a.currentTime]"));
        await web.ExecuteScriptAsync(@"document.getElementById('now').href='/track/8';
          a.setAttribute('src',wav());a.play().catch(()=>{});
          a.src=wav();a.play().catch(()=>{});
          a.src=wav();a.play();a.currentTime=4;");
        for(int i=0;i<50 && (localAudio==null || localAudio.Position<4);i++)await System.Threading.Tasks.Task.Delay(50);
        if(localAudio==null || localAudio.Position<4 || localAudio.Position>6 ||
           await web.ExecuteScriptAsync("!a.paused && nativePaused.call(a) && window.resolutions===3")!="true")
            throw new Exception("Stale media selection won the race");
        var beforeLateSource=localAudio;
        await web.ExecuteScriptAsync(@"a.pause();a.removeAttribute('src');
          a.play().then(()=>window.startedLate=true).catch(()=>window.startedLate=false);
          setTimeout(()=>{document.getElementById('now').href='/track/1';a.src=wav();a.load()},100)");
        for(int i=0;i<50 && (localAudio==beforeLateSource || localAudio==null || localAudio.Position<.15);i++)
            await System.Threading.Tasks.Task.Delay(50);
        if(localAudio==null || localAudio==beforeLateSource || !wantPlayback ||
           await web.ExecuteScriptAsync("window.startedLate && !a.paused && window.resolutions===4")!="true")
            throw new Exception("Lost play before late src "+await web.ExecuteScriptAsync("[a.paused,a.currentTime,window.startedLate,window.resolutions]"));
        if(await web.ExecuteScriptAsync("a.volume===.37 && soundAmp('state').savedVolume===.37")!="true")
            throw new Exception("Volume before playback");
        Command(PlayerCommand.Volume,0);
        await web.ExecuteScriptAsync("window.second=new Audio(wav());a.pause();second.play()");
        await System.Threading.Tasks.Task.Delay(160);
        if(await web.ExecuteScriptAsync("second.volume===0 && soundAmp('state').volume===0")!="true")
            throw new Exception("Zero volume on replacement audio");
        Command(PlayerCommand.Volume,.37);
        await web.ExecuteScriptAsync("second.pause();a.play().then(()=>window.resumedA=true)");
        for(int i=0;i<60 && await web.ExecuteScriptAsync("window.resumedA")!="true";i++)
            await System.Threading.Tasks.Task.Delay(50);
        if(localAudio==null || !wantPlayback || await web.ExecuteScriptAsync("window.resumedA")!="true")
            throw new Exception("Resume failed "+await web.ExecuteScriptAsync("[a.paused,a.currentTime,a.error]"));
        if(await web.ExecuteScriptAsync("a.volume===.37")!="true")throw new Exception("Volume on previous element");
        var duringEq=localAudio;
        eqButton.PerformClick();
        if(!showEq || !eqPane.Visible)throw new Exception("EQ panel");
        eqPane.shade.PerformClick();
        if(eq.Visible || eqPane.Height!=D(27))throw new Exception("EQ folded");
        eqPane.shade.PerformClick();
        if(!eq.Visible || eqPane.Height!=D(192))throw new Exception("EQ expanded");
        DragTest(eq,eq.Width/2,D(14),0,0);
        if(!audio.enabled || audio.levels.Max()<10)throw new Exception("EQ drag");
        eqPane.eqReset.PerformClick();
        if(audio.levels.Any(v=>v!=0))throw new Exception("EQ reset");
        PickPreset(3);
        var rock=audio.levels.ToArray();
        DragTest(eq,eq.Width/2,D(14),0,0);
        if(audio.levels.SequenceEqual(rock))throw new Exception("Manual preset adjustment");
        PickPreset(1);PickPreset(3);
        if(!audio.levels.SequenceEqual(rock))throw new Exception("Edited preset changed defaults");
        eqPane.eqPreset.PerformClick();
        if(!((ToolStripMenuItem)presets.Items[3]).Checked)throw new Exception("Wrong active preset");
        presets.Close();
        PickPreset(0);
        await TestLocalAudio();
        eqPane.eqPower.PerformClick();
        if(localAudio==null || duringEq!=localAudio || await web.ExecuteScriptAsync("!a.paused && a.volume===.37")!="true")throw new Exception("EQ disturbed playback");
        eqPane.cross.PerformClick();
        if(showEq || eqPane.Visible || audio.enabled)throw new Exception("EQ close");
        var initial=Location;
        Pin();Switch();
        var fixedPosition=Location==initial && TopMost;
        var area=Screen.FromControl(this).WorkingArea;
        Location=new Point(area.Left+D(18),area.Top+D(20));
        var miniBounds=Bounds;
        if(!audio.hifi || quality.ForeColor!=lime || localAudio==null)throw new Exception("Hi-Fi default");
        if(!tips.GetToolTip(quality).Contains("8 кГц") || !tips.GetToolTip(quality).Contains("PCM"))
            throw new Exception("Hi-Fi tooltip did not reflect source "+tips.GetToolTip(quality));
        double lastPosition=localAudio.Position;
        quality.PerformClick();
        for(int i=0;i<60 && localAudio==null;i++)await System.Threading.Tasks.Task.Delay(50);
        if(!compact || Bounds!=miniBounds || audio.hifi || quality.ForeColor!=Color.White ||
            !wantPlayback || localAudio==null || localAudio.Position<lastPosition-.1 ||
            await web.ExecuteScriptAsync("choices.hidden && formats.at(-1)==='mid'")!="true")
            throw new Exception("Mini standard quality or retained position");
        await web.ExecuteScriptAsync("a.pause();window.noFlac=true");
        await System.Threading.Tasks.Task.Delay(120);
        lastPosition=localAudio.Position;
        quality.PerformClick();
        for(int i=0;i<60 && localAudio==null;i++)await System.Threading.Tasks.Task.Delay(50);
        if(!compact || Bounds!=miniBounds || !audio.hifi || quality.ForeColor!=lime ||
            wantPlayback || localAudio==null || Math.Abs(localAudio.Position-lastPosition)>.15 ||
            await web.ExecuteScriptAsync("a.paused && choices.hidden && formats.slice(-2).join()==='flac,high'")!="true")
            throw new Exception("Mini Hi-Fi fallback or paused position");
        await web.ExecuteScriptAsync("window.noFlac=false;a.play()");
        var features=await web.ExecuteScriptAsync(@"(()=>{
            const state=()=>soundAmp('state');
            const initial=state();
            if(!initial.like || initial.dislike || !initial.likeIcon || !initial.dislikeIcon) return 'initial rating';
            good.click();
            good.className='';good.dataset.liked='true';
            if(state().like!==1)return 'unchanged icon with like';
            good.dataset.liked='false';
            if(state().like!==0)return 'unchanged icon without like';
            delete good.dataset.liked;good.className='active';
            const click=name=>soundAmp(name);
            if(!click('dislike') || state().like!==0 || state().dislike!==1 || state().dislikeIcon===initial.dislikeIcon)return 'dislike';
            if(!click('like') || !state().like || state().dislike || window.wrong)return 'like';
            if(!click('shuffle') || state().shuffle!==1 || !click('shuffle') || state().shuffle!==0)return 'shuffle';
            for(const step of [1,2,0])if(!click('repeat') || state().repeat!==step)return 'repeat '+step;
            return true;
        })()");
        if(features!="true")throw new Exception("Mini controls failed: "+features);
        s=await provider.ReadState();Modes();
        if(like.Text!="♥" || like.ForeColor==Color.Gainsboro)throw new Exception("Selected like not visible");
        pl.PerformClick();
        for(int i=0;i<80 && tracks.Length!=2;i++)await System.Threading.Tasks.Task.Delay(100);
        if(!listing || !compact || tracks.Length!=2 || tracks[1].name!="SoundAmp — Test" || tracks[1].time!="0:10")
            throw new Exception("Initial mini queue failed: "+listing+"/"+compact+" "+json.Serialize(tracks)+" "+await web.ExecuteScriptAsync("[queue.hidden,openedCount,soundAmp('list')]"));
        shuffle.PerformClick();
        for(int i=0;i<30 && tracks[0].title!="Test";i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks[0].title!="Test")throw new Exception("Shuffle order was not refreshed");
        await web.ExecuteScriptAsync("a.pause();render([1,2]);window.reloadSelection=true");
        playlist.SelectedIndex=0;
        playlist.TestDoubleClick(0);
        for(int i=0;i<40 && (s.title!="Test" || !s.playing || s.pos<=0);i++)await System.Threading.Tasks.Task.Delay(100);
        await web.ExecuteScriptAsync("window.reloadSelection=false");
        var selected=await web.ExecuteScriptAsync("plays===1 && !a.paused && a.currentTime>0 && navigator.mediaSession.metadata.title==='Test' && openedCount===1");
        if(selected!="true" || !s.playing || s.title!="Test")throw new Exception("Double click did not play selected audio: "+json.Serialize(await provider.ReadState()));
        if(s.like!=0 || s.dislike!=1 || s.shuffle!=1 || s.dislikeIcon==null)throw new Exception("Wrong state after track change");
        if(localAudio==null || browserAudioRequests!=0 ||
            await web.ExecuteScriptAsync("nativePaused.call(a) && !nativeSrc.call(a) && a.currentTime>0 && resolvedId==='2' && formats.at(-1)==='flac'")!="true")
            throw new Exception("Parallel audio after track change");
        if(like.Text!="♡" || like.ForeColor!=Color.Gainsboro)throw new Exception("Like did not clear on track change");
        await System.Threading.Tasks.Task.Delay(160);
        var fromService=await web.ExecuteScriptAsync(@"(()=>{
            const title=document.getElementById('now');
            good.className=bad.className='';
            title.href='/track/1';
            const liked=soundAmp('state');
            title.href='/track/2';
            const hidden=soundAmp('state');
            bad.className='active';
            return window.ratingReads>0 && liked.like===1 && liked.dislike===0 && hidden.like===0 && hidden.dislike===1;
        })()");
        if(fromService!="true")throw new Exception("Collection status without visible rating on website");
        pl.PerformClick();pl.PerformClick();
        for(int i=0;i<80 && tracks.Length!=2;i++)await System.Threading.Tasks.Task.Delay(100);
        if(!compact || !listing || tracks.Length!=2 || await web.ExecuteScriptAsync("openedCount===2")!="true")
            throw new Exception("Reopening PL from mini failed");
        s=await provider.ReadState();
        var paused=await web.ExecuteScriptAsync("soundAmp('toggle');!soundAmp('state').playing");
        var manual=await web.ExecuteScriptAsync("ad.checked && deep.checked && custom.dataset.hit==='1'");
        Modes();toggle.Text="▶";
        if(s.trackId!="2")throw new Exception("Playing ID missing");
        var parsed=new Lyrics("[offset:100]\n[00:01.10][00:03.10]Свет\n[00:04.100]<00:04.10>Раз <00:05.10>два<00:09.10>\n[00:10.10]");
        if(!parsed.timed || parsed.Index(.5)!=-1 || parsed.Index(3.1)!=1 || parsed.lines.Count!=3 ||
            Math.Abs(parsed.lines[2].Fraction(5)-4.0/7)>.01 || parsed.lines[2].SeekTime(5)!=5 ||
            parsed.lines[1].SeekTime(2)!=3)throw new Exception("Karaoke timing");
        s.playing=false;s.pos=4.5;
        lyricsButton.PerformClick();
        for(int i=0;i<50 && !words.song.timed;i++)await System.Threading.Tasks.Task.Delay(100);
        if(!words.song.timed || words.song.lines.Count!=9 || !lyricsPane.Visible || (area.Right-Right>=lyricsPane.Width && lyricsPane.Left!=Right) || words.Now!=4.5)
            throw new Exception("Lyrics did not load at right, visible="+words.Visible+" id="+lyricId);
        if((await lyrics.Lyrics("3"))!="Запасной вариант")throw new Exception("GraphQL lyrics");
        s.trackId="1";SyncLyrics();
        s.trackId="2";SyncLyrics();
        await System.Threading.Tasks.Task.Delay(600);
        if(!words.song.timed)throw new Exception("Stale response overwrote track");
        string listInfo=tracks.Length+" "+selected;
        listsButton.PerformClick();
        for(int i=0;i<50 && catalogRows.Length!=50;i++)await System.Threading.Tasks.Task.Delay(100);
        if(!catalogMode || !listing || tracks.Length!=2 || catalogRows.Length!=50 || playlist.FindForm()==catalogList.FindForm())
            throw new Exception("Independent list windows");
        var rail=((ListSurface)listsPane.content).Slider;
        DragTest(rail,4,8,0,D(50));
        if(catalogList.TopIndex==0 || playlist.TopIndex!=0)throw new Exception("Independent list scroll "+catalogList.TopIndex+"/"+playlist.TopIndex+" rail="+rail.Bounds+" visible="+rail.Visible);
        catalogList.TopIndex=0;
        TestWindows();
        await web.ExecuteScriptAsync("window.catalogOpenCount=openedCount");
        for(int i=0;i<50 && catalogRows.Length!=50;i++)await System.Threading.Tasks.Task.Delay(100);
        RefreshCaptions();
        eqButton.PerformClick();
        audio.levels=new[]{-4,4,3,1,-1,-2,0,2,3,4,3};
        audio.enabled=true;ChangeEq();
        if(!eqPane.Visible || !eqPane.TopMost || eqPane.Owner!=this)throw new Exception("EQ ownership");
        TestTray();
        eqPane.Bounds=new Rectangle(Left,Bottom,Width,D(192));
        queuePane.Top=eqPane.Bottom;
        await System.Threading.Tasks.Task.Delay(160);
        RefreshCaptions();
        SaveWindows(previewPrefix+"preview.png",this,queuePane,lyricsPane,listsPane,eqPane);
        eqPane.cross.PerformClick();
        if(!audio.enabled)throw new Exception("Closing EQ turned off processing");
        queuePane.Top=Bottom;
        SaveWindows(previewPrefix+"mini-preview.png",this,lyricsPane);
        int before=HighlightedPixels(4),middle=HighlightedPixels(4.5),end=HighlightedPixels(4.99);
        if(middle<=before || middle>=end)throw new Exception("Highlight did not grow: "+before+"/"+middle+"/"+end);
        words.SetText("[00:01.00]<00:01.00>Один <00:05.00>два\n[00:09.00]","");
        HighlightedPixels(1);
        DragTest(words,words.Width/2+D(24),D(16),0,0);
        await System.Threading.Tasks.Task.Delay(200);
        if(await web.ExecuteScriptAsync("Math.abs(a.currentTime-5)<.1 && a.paused")!="true")
            throw new Exception("Click did not seek to second word "+await web.ExecuteScriptAsync("a.currentTime"));
        words.SetText("[00:01.00]<00:01.00>"+new string('Ш',16)+" <00:06.00>"+new string('Ш',15)+"\n[00:09.00]","");
        HighlightedPixels(1);
        if(words.WrappedRows!=2)throw new Exception("Wrapped lyric test fixture "+words.WrappedRows);
        DragTest(words,words.Width/2,D(44),0,0);
        await System.Threading.Tasks.Task.Delay(160);
        if(await web.ExecuteScriptAsync("Math.abs(a.currentTime-6)<.1 && a.paused")!="true")
            throw new Exception("Wrapped word did not use correct timestamp");
        words.SetText((await lyrics.Lyrics("2")),"");
        s.pos=1.5;SyncLyrics();
        if(words.song.Index(words.Now)!=1)throw new Exception("Lyrics seek");
        s.trackId="1";SyncLyrics();
        for(int i=0;i<30 && words.song.lines.Count==0;i++)await System.Threading.Tasks.Task.Delay(100);
        if(words.song.timed || words.song.lines.Count!=2)throw new Exception("Plain text failed");
        words.SetText(new string('Ш',140),"");
        if(HighlightedPixels(1)!=0 || words.WrappedRows<4)throw new Exception("Plain text wrap "+words.WrappedRows);
        lyricsPane.cross.PerformClick();
        if(showWords || !listing || !catalogMode)throw new Exception("Lyrics close");
        for(int i=0;i<50 && catalogRows.Length!=50;i++)await System.Threading.Tasks.Task.Delay(100);
        if(!catalogMode || catalogRows.Length!=50 || catalogRows[0].id!="5" || nextPage!=50)throw new Exception("Catalog");
        SelectCatalog(50);
        for(int i=0;i<50 && catalogRows.Length!=51;i++)await System.Threading.Tasks.Task.Delay(100);
        if(catalogRows.Length!=51 || catalogRows[50].id!="55" || nextPage!=-1)throw new Exception("Catalog pagination");
        SelectCatalog(0);
        for(int i=0;i<50 && catalogRows.Length!=123;i++)await System.Threading.Tasks.Task.Delay(100);
        if(catalogRows.Length!=123 || catalogRows[0].name!="SoundAmp — Test" || catalogRows[0].time!="0:10" || listTitle!="Плейлист 5")
            throw new Exception("Catalog contents");
        if(await web.ExecuteScriptAsync("plays===1 && openedCount===catalogOpenCount")!="true")throw new Exception("Browsing affected playback");
        if(!listing || tracks.Length!=2 || playlist.Items.Count!=2)throw new Exception("PL replaced by catalog");
        queuePane.cross.PerformClick();
        if(listing || !catalogMode || !listsPane.Visible)throw new Exception("PL close");
        catalogComplete=false;
        UsePlaylist("5");
        for(int i=0;i<40 && activeSongs.Length!=123;i++)await System.Threading.Tasks.Task.Delay(100);
        if(listing || activeSongs.Length!=123 || await web.ExecuteScriptAsync("openedCount===catalogOpenCount")!="true")
            throw new Exception("Hidden saved playlist was not cached independently of PL");
        catalogComplete=true;
        SelectCatalog(0);
        await System.Threading.Tasks.Task.Delay(300);
        if(await web.ExecuteScriptAsync("!a.paused && a.currentTime<2 && plays===1")!="true")
            throw new Exception("Restart from catalog");
        s.shuffle=0;
        Playlist();
        for(int i=0;i<50 && tracks.Length!=123;i++)await System.Threading.Tasks.Task.Delay(100);
        await System.Threading.Tasks.Task.Delay(160);
        if(RowMark(tracks[0],false)!='!' || RowMark(tracks[78],false)!='!' || RowMark(tracks[1],false)!='-' ||
            RowMark(tracks[2],false)!='+')throw new Exception("Per-track ratings including duplicates");
        SaveWindows(previewPrefix+"ratings-preview.png",queuePane);
        TestListWidth(queuePane,playlist);
        TestListWidth(listsPane,catalogList);
        if(!fromPlaylist || tracks.Length!=123 || tracks[122].id!="222" || tracks.Count(t=>t.id=="2")!=2)
            throw new Exception("Full playlist in PL, got "+tracks.Length);
        var partialOrder=CombineOrder(tracks,new[]{tracks[77],tracks[0]},true);
        if(partialOrder.Length!=123 || partialOrder[0].id!="177" || partialOrder.Count(t=>t.id=="2")!=2)
            throw new Exception("Partial shuffle");
        // The website only exposes its current item, while PL owns all rows.
        await web.ExecuteScriptAsync(@"window.savedSkips=0;
          navigator.mediaSession.setActionHandler('nexttrack',()=>window.savedSkips++);
          navigator.mediaSession.setActionHandler('previoustrack',null)");
        // Let the website-selected track play to completion in the native decoder.
        var beforeEnd=localAudio;
        for(int i=0;i<145 && (localAudio==null || localAudio==beforeEnd || currentSource.id!="101" || localAudio.Position<=0);i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || localAudio==beforeEnd || currentSource.id!="101" || !wantPlayback || localAudio.Position<=0)
            throw new Exception("Saved playlist did not advance after natural end: "+json.Serialize(await provider.ReadState()));
        foreach(var step in new[]{new {cmd=PlayerCommand.Next,id="102"},new {cmd=PlayerCommand.Next,id="103"},
            new {cmd=PlayerCommand.Previous,id="102"},new {cmd=PlayerCommand.Previous,id="101"},new {cmd=PlayerCommand.Previous,id="2"}}){
            string expected=step.id;
            Command(step.cmd,0);
            for(int i=0;i<45 && (localAudio==null || currentSource.id!=expected || localAudio.Position<=0);i++)
                await System.Threading.Tasks.Task.Delay(100);
            if(localAudio==null || currentSource.id!=expected || !wantPlayback ||
                await web.ExecuteScriptAsync("savedSkips===0 && nativePaused.call(a)")!="true")
                throw new Exception("Saved playlist step expected "+expected+" got "+(currentSource==null?"none":currentSource.id));
        }
        var original=tracks.ToArray();
        var running=localAudio;
        shuffle.PerformClick();
        var mixed=tracks.ToArray();
        if(s.shuffle!=1 || mixed[0].id!="2" || mixed.SequenceEqual(original) || mixed.Length!=123 ||
            mixed.Distinct().Count()!=123 || mixed.Except(original).Any() || localAudio!=running)
            throw new Exception("Shuffle lost rows, duplicated items or restarted the track");
        ClosePlaylist();
        await web.ExecuteScriptAsync("soundAmp('seekto',.94)");
        for(int i=0;i<55 && (localAudio==null || localAudio==running || currentSource.id!=mixed[1].id || localAudio.Position<=0);i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || localAudio==running || currentSource.id!=mixed[1].id || !wantPlayback || localAudio.Position<=0)
            throw new Exception("Shuffle auto-advance while PL closed");
        Playlist();
        if(!tracks.SequenceEqual(mixed))throw new Exception("Reopening PL changed the shuffled order");
        Command(PlayerCommand.Next,0);
        for(int i=0;i<45 && (localAudio==null || currentSource.id!=mixed[2].id || localAudio.Position<=0);i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || currentSource.id!=mixed[2].id || !wantPlayback || localAudio.Position<=0)
            throw new Exception("Shuffle manual advance");
        running=localAudio;
        shuffle.PerformClick();
        if(!tracks.SequenceEqual(original) || s.shuffle!=0 || localAudio!=running)
            throw new Exception("Shuffle did not restore original order");
        await web.ExecuteScriptAsync("navigator.mediaSession.setActionHandler('nexttrack',()=>window.next=true)");
        await web.ExecuteScriptAsync(@"const oldSource=document.createElement('a');
          oldSource.href='/playlist/5';document.querySelector('footer').append(oldSource);
          const errorBox=document.createElement('div');
          errorBox.innerHTML='<h3>Не удалось запустить поток</h3><span>Что-то пошло не так, попробуйте ещё раз</span><button>Открыть еще раз</button>';
          const waveLaunch=document.querySelector('main section:last-child button:last-child');
          const startOriginal=waveLaunch.onclick;
          waveLaunch.onclick=()=>document.body.append(errorBox);
          window.waveRetries=0;
          errorBox.querySelector('button').onclick=()=>window.waveRetries++;");
        listsPane.wave.PerformClick();
        for(int i=0;i<60 && startingWave;i++)await System.Threading.Tasks.Task.Delay(100);
        if(startingWave || activePlaylist!="" || tracks.Length!=0 || !flowMode || fromPlaylist ||
            !flowNotice.Contains("не запустил") || await web.ExecuteScriptAsync("waveRetries===1 && !window.waveStarts")!="true")
            throw new Exception("Repeated flow error retried or retained stale PL");
        // The website owns real Chromium playback, including detached Audio,
        // queue clicks and natural advancement. No graph, lookup or second skip.
        await web.ExecuteScriptAsync(@"errorBox.remove();oldSource.remove();
          window.resolutions=0;window.flowSteps=0;window.flowEnds=0;
          waveLaunch.onclick=()=>{
            document.getElementById('now').removeAttribute('href');
            a.src=wav();a.play();
          };
          navigator.mediaSession.setActionHandler('nexttrack',()=>{window.flowSteps++;choose(2)});
          navigator.mediaSession.setActionHandler('previoustrack',()=>{window.flowSteps++;choose(1)});
          a.addEventListener('ended',()=>{window.flowEnds++;choose(1)},{once:true});");
        ClosePlaylist();
        listsPane.wave.PerformClick();
        for(int i=0;i<60 && startingWave;i++)await System.Threading.Tasks.Task.Delay(100);
        if(startingWave || !browserFlow || localAudio!=null || opening!=null || siteAudioRequests==0 ||
           browserEqStatus!="bypass" || !eqPane.eqPower.Enabled || !eq.Enabled || !tips.GetToolTip(quality).Contains("Звук") ||
           await web.ExecuteScriptAsync("!nativePaused.call(a) && !!nativeSrc.call(a) && !window.resolutions && !soundAmp('state').trackId")!="true")
            throw new Exception("URL-only site flow failed "+siteAudioRequests+" "+await web.ExecuteScriptAsync("[a.error?.message,a.readyState,a.paused]"));
        Command(PlayerCommand.Next,0);
        for(int i=0;i<40 && await web.ExecuteScriptAsync("a.currentTime>.1 && soundAmp('state').trackId==='2'")!="true";i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(listing || !compact || localAudio!=null ||
           await web.ExecuteScriptAsync("queue.hidden && flowSteps===1 && !nativePaused.call(a) && a.currentTime>.1 && !resolutions")!="true")
            throw new Exception("Website Next without track ID or PL");
        // An in-memory 200 response has no byte ranges. Play it to the end.
        await web.ExecuteScriptAsync("a.playbackRate=4");
        for(int i=0;i<125 && await web.ExecuteScriptAsync("flowEnds===1 && a.currentTime>.1")!="true";i++)
            await System.Threading.Tasks.Task.Delay(100);
        await web.ExecuteScriptAsync("a.playbackRate=1");
        if(localAudio!=null || await web.ExecuteScriptAsync("flowEnds===1 && flowSteps===1 && soundAmp('state').trackId==='1'")!="true")
            throw new Exception("Website automatic flow advance "+await web.ExecuteScriptAsync("[flowEnds,flowSteps,a.currentTime,a.paused,a.error?.message,soundAmp('state').trackId]"));
        await web.ExecuteScriptAsync(@"const flowOptions=document.createElement('section');
          flowOptions.innerHTML='<button>Перезапустить поток</button>';
          document.body.append(flowOptions);
          const restartButton=flowOptions.querySelector('button');
          restartButton.onclick=()=>choose(1);restartButton.click()");
        for(int i=0;i<35 && await web.ExecuteScriptAsync("a.currentTime>.1")!="true";i++)await System.Threading.Tasks.Task.Delay(100);
        if(await web.ExecuteScriptAsync("soundAmp('state').sourceChange")!="\"wave-playing\"")
            throw new Exception("Full site flow restart was not detected");
        await web.ExecuteScriptAsync("flowOptions.remove(); navigator.mediaSession.setActionHandler('nexttrack',()=>window.next=true)");
        Playlist();
        for(int i=0;i<60 && tracks.Length!=2;i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=2 || fromPlaylist)throw new Exception("Reopen flow after hidden steps");
        playlist.TestDoubleClick(1);
        for(int i=0;i<50 && await web.ExecuteScriptAsync("soundAmp('state').trackId==='2' && a.currentTime>.1")!="true";i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(!browserFlow || localAudio!=null || await web.ExecuteScriptAsync("soundAmp('state').trackId==='2' && !nativePaused.call(a) && !resolutions && flowSteps===1")!="true")
            throw new Exception("Flow row did not use site playback");
        playlist.SelectedIndex=1;
        await web.ExecuteScriptAsync("window.wasOpened=openedCount;choose(2);setTimeout(()=>render([1,2,3]),400)");
        timer.Start();
        for(int i=0;i<50 && tracks.Length<3;i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=3 || tracks[2].id!="3" || playlist.SelectedIndex!=1)throw new Exception("Live flow, delayed next row");
        await web.ExecuteScriptAsync("choose(3);render([3,4])");
        for(int i=0;i<50 && tracks.Length<4;i++)await System.Threading.Tasks.Task.Delay(100);
        if(String.Join(",",tracks.Select(t=>t.id))!="1,2,3,4")
            throw new Exception("Live flow, sliding rows "+String.Join(",",tracks.Select(t=>t.id))+" active="+s.trackId);
        await web.ExecuteScriptAsync("choose(5)");
        await System.Threading.Tasks.Task.Delay(1400);
        if(tracks.Length!=5 || tracks[4].id!="5" || !tracks[4].provisional || playlist.SelectedIndex!=1 ||
            await web.ExecuteScriptAsync("openedCount===wasOpened && !a.paused && a.volume===.37")!="true")
            throw new Exception("Live flow, stale DOM / volume, rows="+tracks.Length);
        await web.ExecuteScriptAsync("render([3,4,5,6])");
        for(int i=0;i<50 && tracks.Length<6;i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=6 || tracks[4].provisional || tracks[4].id!="5")throw new Exception("Live flow reconciliation");
        await web.ExecuteScriptAsync("render(Array.from({length:24},(_,i)=>i+1))");
        for(int i=0;i<50 && tracks.Length<24;i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=24)throw new Exception("Background flow append");
        playlist.SelectedIndex=15;playlist.TopIndex=12;
        int firstVisible=playlist.TopIndex;
        await web.ExecuteScriptAsync("choose(25)");
        for(int i=0;i<25 && tracks.Length<25;i++)await System.Threading.Tasks.Task.Delay(100);
        if(firstVisible<1 || playlist.TopIndex!=firstVisible || playlist.SelectedIndex!=15 || tracks.Length!=25)
            throw new Exception("Queue lost selection or scroll");
        Switch();
        await web.ExecuteScriptAsync("choose(26)");
        for(int i=0;i<25 && tracks.Length<26;i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=26 || await web.ExecuteScriptAsync("queue.hidden && openedCount===wasOpened")!="true")
            throw new Exception("Visible site queue during background update "+tracks.Length+" "+await web.ExecuteScriptAsync("[queue.hidden,openedCount,wasOpened]"));
        await web.ExecuteScriptAsync(@"a.pause();
            const detached=new Audio(wav());detached.play();");
        for(int i=0;i<40 && await web.ExecuteScriptAsync("detached.currentTime>.1")!="true";i++)await System.Threading.Tasks.Task.Delay(100);
        if(localAudio!=null || await web.ExecuteScriptAsync("soundAmp('state').pos>.05 && !nativePaused.call(detached) && resolutions===0")!="true")
            throw new Exception("Detached browser flow");
        int beforeEqRequests=siteAudioRequests;
        await TestBrowserEq();
        if(siteAudioRequests!=beforeEqRequests+2)throw new Exception("Browser EQ performed an unexpected media request");
        await web.ExecuteScriptAsync(@"soundAmp('playFromPage',{playlistId:'5',id:'60',request:990});
          window.slowLookup=true;choose(60)");
        UsePlaylist("");
        if(browserFlow || !eqPane.eqPower.Enabled || !eq.Enabled || !audio.enabled ||
            await web.ExecuteScriptAsync("nativePaused.call(detached) && !nativeSrc.call(detached)")!="true")
            throw new Exception("Browser stream survived return to native playlist");
        var trace=File.ReadAllText(Path.Combine(folder,"flow.log"));
        int siteStart=trace.LastIndexOf("flow:browser",StringComparison.Ordinal);
        if(siteStart<0 || !trace.Substring(siteStart).Contains("flow:media-playing") ||
           !trace.Substring(siteStart).Contains("flow:media-ended") || !trace.Substring(siteStart).Contains("flow:local") ||
           trace.Contains("https:") || trace.Contains("fixture") || trace.Contains("SoundAmp —"))
            throw new Exception("Flow diagnostics incomplete or contain private data");
        for(int i=0;i<65 && (localAudio==null || currentSource.id!="60" || localAudio.Position<=0);i++)
            await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || !wantPlayback || currentSource.id!="60" || localAudio.Position<=0)
            throw new Exception("Slow API prevented use of site URL");
        await web.ExecuteScriptAsync("window.slowLookup=false;window.resolutions=0;choose(61)");
        for(int i=0;i<30 && await web.ExecuteScriptAsync("window.resolvedId==='61'")!="true";i++)
            await System.Threading.Tasks.Task.Delay(50);
        await web.ExecuteScriptAsync("choose(62)");
        for(int i=0;i<50 && (localAudio==null || currentSource.id!="62" || localAudio.Position<=0);i++)
            await System.Threading.Tasks.Task.Delay(50);
        var winningEngine=localAudio;
        await System.Threading.Tasks.Task.Delay(1050);
        if(localAudio==null || localAudio!=winningEngine || currentSource.id!="62" || !wantPlayback ||
           await web.ExecuteScriptAsync("window.oldReply && window.resolutions===2 && resolvedId==='62'")!="true")
            throw new Exception("Stale API reply displaced selected track");
        var oldEngine=localAudio;
        await web.ExecuteScriptAsync("window.resolutions=0;a.src='blob:null/test-source';a.play()");
        for(int i=0;i<60 && (localAudio==oldEngine || localAudio==null || localAudio.Position<=0);i++)await System.Threading.Tasks.Task.Delay(50);
        if(localAudio==null || localAudio==oldEngine || browserAudioRequests!=0 ||
            await web.ExecuteScriptAsync("window.resolutions===1 && !a.paused && nativePaused.call(a)")!="true")
            throw new Exception("Opaque track did not use a single catalog resolution");
        // The site accepts the click but never sets src or calls play().
        // There is no usable toolbar ID and the incoming row must win.
        await web.ExecuteScriptAsync(@"a.pause();a.removeAttribute('src');
          document.getElementById('now').removeAttribute('href');
          const silentRow=document.createElement('li');
          silentRow.innerHTML='<a href=/track/51>Full selection</a><button data-testid=play>Play</button>';
          document.querySelector('main').append(silentRow);silentRow.querySelector('button').click()");
        for(int i=0;i<60 && (s.trackId!="51" || s.pos<=0);i++)await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || s.trackId!="51" || s.title!="Full selection" || !s.playing ||
            await web.ExecuteScriptAsync("window.resolutions===2 && resolvedId==='51' && nativePaused.call(a)")!="true")
            throw new Exception("Full page row without site playback "+await web.ExecuteScriptAsync("[window.resolutions,window.resolvedId,soundAmp('state').trackId]"));
        await web.ExecuteScriptAsync(@"queue.hidden=false;render([1,2]);
          for(const b of queue.querySelectorAll('button'))b.onclick=null;");
        int silentIndex=Array.FindIndex(tracks,t=>t.id=="2");
        if(silentIndex<0)throw new Exception("Missing fixture row");
        playlist.TopIndex=0;
        playlist.SelectedIndex=silentIndex;
        playlist.TestDoubleClick(silentIndex);
        for(int i=0;i<60 && (s.trackId!="2" || s.pos<=0);i++)await System.Threading.Tasks.Task.Delay(100);
        if(localAudio==null || s.trackId!="2" || s.title!="Test" || !s.playing ||
            await web.ExecuteScriptAsync("window.resolutions===3 && resolvedId==='2' && nativePaused.call(a)")!="true")
            throw new Exception("PL without site playback "+await web.ExecuteScriptAsync("[window.resolutions,window.resolvedId,soundAmp('state').trackId]"));
        var fallback=localAudio;
        await web.ExecuteScriptAsync("soundAmp('toggle')");
        await System.Threading.Tasks.Task.Delay(150);
        if(wantPlayback)throw new Exception("Cannot pause direct selection");
        await web.ExecuteScriptAsync("soundAmp('toggle')");
        await System.Threading.Tasks.Task.Delay(200);
        if(localAudio!=fallback || !wantPlayback)throw new Exception("Cannot resume direct selection");
        await web.ExecuteScriptAsync("soundAmp('previoustrack')");
        for(int i=0;i<40 && (s.trackId!="1" || s.pos<=0);i++)await System.Threading.Tasks.Task.Delay(100);
        if(s.trackId!="1" || !s.playing || await web.ExecuteScriptAsync("window.resolutions===4 && resolvedId==='1'")!="true")
            throw new Exception("Previous track in direct queue");
        await web.ExecuteScriptAsync("queue.hidden=true;choose(26)");
        Switch();
        timer.Stop();
        await System.Threading.Tasks.Task.Delay(100);
        s.shuffle=0;
        SelectCatalog(0);
        for(int i=0;i<60 && (pagePlayPending || tracks.Length!=123);i++)await System.Threading.Tasks.Task.Delay(100);
        if(tracks.Length!=123)throw new Exception("Playlist after wave");
        playlist.TopIndex=122;
        playlist.TestDoubleClick(122);
        bool clicked=false;
        for(int i=0;i<42 && !clicked;i++){
            await System.Threading.Tasks.Task.Delay(100);
            clicked=await web.ExecuteScriptAsync("window.catalogClicked===222")=="true";
        }
        if(!clicked)throw new Exception("Playlist track was not started on the selected page");
        if(browserAudioRequests!=0)throw new Exception("Web player requested media "+browserAudioRequests);
        ClosePlaylist();
        listsPane.back.PerformClick();
        if(listId!="")throw new Exception("Catalog back");
        listsPane.cross.PerformClick();
        if(catalogMode || listsPane.Visible)throw new Exception("Catalog close");
        var mini=ClientSize;
        Location=initial;
        Switch();
        if(compact || !web.Visible || bar.Width!=Width || !fixedPosition || Location!=initial || !TopMost)throw new Exception("Full view and PIN");
        var full=Size;
        Size=new Size(Width-D(60),Height-D(45));
        if(web.Width!=Width-2*D(5) || web.Height!=Height-bar.Height-D(5))throw new Exception("Full resize");
        Size=full;
        File.WriteAllText(testLog,"OK windows=PL+lists+lyrics+EQ,drag,resize,shade,restore,snap,detach,close,full-mini audio=native-playlists,site-flow,site-play,pause,resume,seek,end,rapid-skip,late-src,reload,site+PL-fallback,api-url,hifi-toggle,flac-high-mid,volume,new-element,preset-click,AudioGraph-RMS,preamp,flat webAudioRequests="+browserAudioRequests+" ratings=collection,buttons,track-change lyrics=timed,plain,word-seek,wrapped-seek,stale,graphql fill="+before+"/"+middle+"/"+end+" lists=paging,123-tracks,duplicates,last-row,flow-2-to-26,scroll-preserved,hidden-site features="+features+" queue="+listInfo+" pin/location="+(fixedPosition && TopMost && Location==initial)+" consent="+consentResult+" manual="+manual+" final-rating="+s.like+"/"+s.dislike+" shuffle="+s.shuffle+" repeat="+s.repeat+" paused="+paused+" compact="+mini);
    }
}
