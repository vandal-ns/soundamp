using System;
using System.IO;
using System.Threading.Tasks;

partial class Player {
    async Task TestYandex(){
        if(pages==null || queueProvider==null || lyrics==null || transport!=null || playlists==null ||
           quality.Enabled || !eqButton.Enabled || !browserFlow || folder==Program.Folder)
            throw new Exception("Yandex capability or profile mismatch");
        var loaded=new TaskCompletionSource<bool>();
        web.CoreWebView2.NavigationCompleted+=(o,e)=>loaded.TrySetResult(e.IsSuccess);
        web.NavigateToString(@"<!doctype html><meta charset=utf-8>
            <main><button aria-label='Нравится' onclick='wrong++'>Other track</button>
              <button onclick='wave++'>Моя волна</button>
              <a href='https://music.yandex.ru/collection' onclick='library++;return false'>Коллекция</a>
            </main>
            <section aria-label='Плеер'>
              <a href='/album/1/track/27'>Тест</a>
              <button aria-pressed='false' aria-label='Нравится' onclick='this.setAttribute(""aria-pressed"",""true"")'>♡</button>
              <button aria-label='Очередь воспроизведения' onclick='queue++'>PL</button>
              <button aria-label='Следующий трек' onclick='fallback++'>Next</button>
              <button aria-label='Перемешать' aria-pressed='true'>Shuffle</button>
            </section>
            <script>
              let wrong=0,wave=0,queue=0,library=0,fallback=0,next=0,back=0,seek=-1;
              const m=navigator.mediaSession;
              m.metadata=new MediaMetadata({title:'Тест',artist:'Группа'});
              m.playbackState='playing';
              m.setPositionState({duration:150,playbackRate:1,position:30});
              m.setActionHandler('pause',()=>m.playbackState='paused');
              m.setActionHandler('play',()=>m.playbackState='playing');
              m.setActionHandler('nexttrack',()=>next++);
              m.setActionHandler('previoustrack',()=>back++);
              m.setActionHandler('seekto',e=>seek=e.seekTime);
            </script>");
        if(await Task.WhenAny(loaded.Task,Task.Delay(10000))!=loaded.Task || !await loaded.Task)
            throw new Exception("Yandex test navigation");
        var state=await provider.ReadState();
        if(state==null || !state.playing || state.title!="Тест" || state.artist!="Группа" ||
            state.duration!=150 || state.trackId!="27" || state.pos<30 || state.shuffle!=1)
            throw new Exception("Yandex metadata or timeline");
        Switch();
        if(!await provider.Send(PlayerCommand.Toggle,0) || (await provider.ReadState()).playing ||
           !await provider.Send(PlayerCommand.Toggle,0) || !(await provider.ReadState()).playing ||
           !await provider.Send(PlayerCommand.Seek,.4) || !await provider.Send(PlayerCommand.Next,0) ||
           !await provider.Send(PlayerCommand.Previous,0) || !await provider.Send(PlayerCommand.Like,0) ||
           (await provider.ReadState()).like!=1 || !await pages.OpenPage(PlayerPage.Queue) ||
           !await pages.OpenPage(PlayerPage.Wave) || !await pages.OpenPage(PlayerPage.Collection))
            throw new Exception("Yandex transport or player controls");
        if(await web.ExecuteScriptAsync("next===1 && back===1 && fallback===0 && wrong===0 && queue===1 && wave===1 && library===1 && seek===60")!="true")
            throw new Exception("Yandex duplicate or misdirected action");
        s=await provider.ReadState();TestTray();
        MinimizeToTray();
        trayNext.PerformClick();
        for(int i=0;i<20 && await web.ExecuteScriptAsync("next===2")!="true";i++)await Task.Delay(50);
        if(await web.ExecuteScriptAsync("next===2 && m.playbackState==='playing'")!="true" || !InTray)
            throw new Exception("Yandex tray controls");
        RestoreFromTray();
        await web.ExecuteScriptAsync("m.setActionHandler('nexttrack',null);document.body.appendChild(document.createElement('audio'));");
        if(!await provider.Send(PlayerCommand.Next,0) || !await provider.Send(PlayerCommand.Volume,0) ||
           await web.ExecuteScriptAsync("fallback===1 && document.querySelector('audio').volume===0")!="true")
            throw new Exception("Yandex fallback or zero volume");
        await TestYandexPanes();
        await TestYandexAudio();
        Switch();
        File.WriteAllText("yandex-test.log","OK Yandex / profile, metadata, clock, play, pause, next, back, seek, like, queue, wave, volume, fallback, collection, playlist, double click, karaoke, EQ gain + bypass, region");
    }
    async Task TestYandexPanes(){
        await web.ExecuteScriptAsync(@"
          const bar=document.querySelector('section'), main=document.querySelector('main');
          bar.hidden=true; main.innerHTML='<h1>Yandex Music is currently not available in your region</h1>';");
        if(!(await provider.ReadState()).regionBlocked)throw new Exception("Yandex region notice");
        await web.ExecuteScriptAsync(@"
          bar.hidden=false; main.innerHTML='';
          function nav(href,title,open){
            const a=document.createElement('a');a.href=href;a.textContent=title;
            a.onclick=()=>{document.body.dataset.path=href;open();return false;};main.appendChild(a);
          }
          let selected=0;
          function songs(){
            main.innerHTML='';
            for(let i of [27,28,29]){
              const row=document.createElement('li');
              row.innerHTML='<button aria-label=""Воспроизвести"">▶</button><a href=""/album/9/track/'+i+'"">Трек '+i+'</a> <a href=""/artist/10"">Автор</a> 3:10';
              row.firstChild.onclick=()=>{
                selected++;bar.querySelector('a').href='/track/'+i;
                m.metadata=new MediaMetadata({title:'Трек '+i,artist:'Автор'});m.playbackState='playing';
              };
              main.appendChild(row);
            }
          }
          nav('/collection','Коллекция',()=>nav('/playlists/abc-123','Рок',songs));
          const textButton=document.createElement('button');textButton.textContent='Текст песни';bar.appendChild(textButton);
          textButton.onclick=()=>{
            const panel=document.createElement('div');panel.dataset.trackId='28';panel.dataset.testId='LYRICS_TEXT';
            panel.innerHTML='<p data-start-ms=1000>Первая строка</p><p data-start-ms=5000>Вторая строка</p>';
            document.body.appendChild(panel);
          };");
        s=await provider.ReadState();
        if(s.regionBlocked)throw new Exception("Yandex region notice stuck");
        listsButton.PerformClick();
        for(int i=0;i<80 && catalogRows.Length==0;i++)await Task.Delay(100);
        if(catalogRows.Length!=1 || catalogRows[0].title!="Рок")throw new Exception("Yandex collection");
        catalogList.TestDoubleClick(0);
        for(int i=0;i<80 && catalogRows.Length!=3;i++)await Task.Delay(100);
        if(catalogRows.Length!=3 || catalogRows[1].id!="28" || catalogRows[1].time!="3:10")
            throw new Exception("Yandex playlist tracks");
        catalogList.TestDoubleClick(1);
        for(int i=0;i<70 && activeSongs.Length!=3;i++)await Task.Delay(100);
        s=await provider.ReadState();
        pl.PerformClick();
        if(tracks.Length!=3 || s.trackId!="28" || !fromPlaylist || !compact || !listsPane.Visible ||
           await web.ExecuteScriptAsync("selected===1 && queue===1")!="true")throw new Exception("Yandex PL or selection");
        lyricsButton.PerformClick();
        for(int i=0;i<60 && !words.song.timed;i++)await Task.Delay(100);
        if(!words.song.timed || words.song.lines.Count!=2 || words.song.lines[0].Fraction(3)!=.5 ||
           words.song.lines[1].SeekTime(4)!=5)throw new Exception("Yandex timed lyrics");
        playlist.TestDoubleClick(2);
        for(int i=0;i<30 && (await provider.ReadState()).trackId!="29";i++)await Task.Delay(100);
        s=await provider.ReadState();
        if(s.trackId!="29")throw new Exception("Yandex PL play");
        await web.ExecuteScriptAsync(@"const panel=document.querySelector('[data-test-id=LYRICS_TEXT]');
          panel.dataset.trackId='29';panel.textContent='Обычный текст';");
        SyncLyrics();
        for(int i=0;i<60 && words.song.lines.Count!=1;i++)await Task.Delay(100);
        if(words.song.timed || words.song.lines.Count!=1 || words.song.lines[0].text!="Обычный текст")
            throw new Exception("Yandex untimed lyrics");
        await TestYandexMetadata();
        listsPane.back.PerformClick();
        for(int i=0;i<25 && catalogRows.Length!=1;i++)await Task.Delay(100);
        if(catalogRows.Length!=1 || catalogRows[0].title!="Рок")throw new Exception("Yandex back");
        lyricsButton.PerformClick();pl.PerformClick();listsButton.PerformClick();
    }
    async Task TestYandexMetadata(){
        // The isolated page receives synthetic metadata only, even without DNS.
        var core=web.CoreWebView2;
        int requests=0;
        core.AddWebResourceRequestedFilter("*",Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.All);
        core.WebResourceRequested+=(sender,args)=>{
            var url=args.Request.Uri;
            if(!url.StartsWith("https://"))return;
            requests++;
            var body=url.EndsWith("/29/lyrics")?@"{""result"":{""downloadUrl"":""https://lyrics.music.yandex.net/test.lrc""}}":
                url.EndsWith("/test.lrc")?"[00:04.00]<00:04.00>Раз <00:05.00>два\n[00:08.00]Три":
                @"{""result"":{""playlistUuid"":""abc-123"",""tracks"":[{""track"":{""id"":29,""title"":""Трек 29"",""durationMs"":153000}}]}}";
            args.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body)),
                200,"OK","Content-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *");
        };
        var before=(await provider.ReadState()).lyricRevision;
        await web.ExecuteScriptAsync(@"(async()=>{
          const api='https://api.music.yandex.net/';
          const data=await (await fetch(api+'tracks/29/lyrics')).json();
          await (await fetch(data.result.downloadUrl)).text();
          await (await fetch(api+'playlist/abc-123')).json();
        })()");
        for(int i=0;i<35 && (await provider.ReadState()).lyricRevision==before;i++)await Task.Delay(100);
        s=await provider.ReadState();SyncLyrics();
        for(int i=0;i<30 && !words.song.timed;i++)await Task.Delay(100);
        if(!words.song.timed || words.song.lines[0].SeekTime(5)!=5 || requests!=3)
            throw new Exception("Yandex late lyrics or duplicate request "+requests);
        var rows=await playlists.Songs("/playlists/abc-123",()=>true);
        if(rows==null || rows.Length!=1 || rows[0].time!="2:33")throw new Exception("Yandex playlist metadata");
    }
    async Task TestYandexAudio(){
        if(!web.CoreWebView2.IsMuted)throw new Exception("Expected muted WebView");
        eqButton.PerformClick();
        await provider.Send(PlayerCommand.Volume,.5);
        audio.enabled=true;ChangeEq();
        using(var tone=(MemoryStream)TestTone()){
            await web.ExecuteScriptAsync("const sound=new Audio();sound.crossOrigin='anonymous';sound.src='data:audio/wav;base64,"+
                Convert.ToBase64String(tone.ToArray())+"';sound.play();");
        }
        for(int i=0;i<50 && (browserEqStatus!="on" || await web.ExecuteScriptAsync("window.eqRms?.()>.01")!="true");i++)await Task.Delay(100);
        if(browserEqStatus!="on" || !eqPane.Visible)throw new Exception("Yandex EQ unavailable "+browserEqStatus);
        await web.ExecuteScriptAsync("const dry=eqRms();let loads=0;sound.onloadeddata=()=>loads++;");
        audio.levels[6]=-12;ChangeEq();
        await Task.Delay(400);
        if(await web.ExecuteScriptAsync("Math.abs(eqRms()/dry-.251)<.06 && !sound.paused && !loads")!="true" || localAudio!=null)
            throw new Exception("Yandex EQ signal");
        await web.ExecuteScriptAsync("sound.pause();const plain=new Audio(sound.src);plain.play();");
        for(int i=0;i<30 && browserEqStatus!="bypass";i++)await Task.Delay(100);
        if(browserEqStatus!="bypass" || await web.ExecuteScriptAsync("!plain.paused")!="true")
            throw new Exception("Yandex EQ bypass");
        await web.ExecuteScriptAsync("window.trayStart=plain.currentTime");
        MinimizeToTray();
        await Task.Delay(400);
        if(await web.ExecuteScriptAsync("!plain.paused && plain.currentTime>trayStart+.15")!="true")
            throw new Exception("Playback stopped in tray");
        RestoreFromTray();
        await web.ExecuteScriptAsync("plain.pause()");
        audio.enabled=false;ChangeEq();eqButton.PerformClick();
    }
}
