using System;
using System.IO;
using System.Threading.Tasks;

partial class Player {
    async Task TestYandex(){
        if(pages==null || queueProvider!=null || lyrics!=null || transport!=null || playlists!=null ||
           quality.Enabled || eqButton.Enabled || folder==Program.Folder)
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
        await web.ExecuteScriptAsync("m.setActionHandler('nexttrack',null);document.body.appendChild(document.createElement('audio'));");
        if(!await provider.Send(PlayerCommand.Next,0) || !await provider.Send(PlayerCommand.Volume,0) ||
           await web.ExecuteScriptAsync("fallback===1 && document.querySelector('audio').volume===0")!="true")
            throw new Exception("Yandex fallback or zero volume");
        Switch();
        File.WriteAllText("yandex-test.log","OK Yandex / profile, metadata, clock, play, pause, next, back, seek, like, queue, wave, volume, fallback");
    }
}
