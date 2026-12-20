using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

partial class Player {
    readonly Karaoke words=new Karaoke();
    Button lyricsButton,listsButton;
    bool showWords,catalogMode;
    string lyricId,listId="",listTitle="";
    int lyricVersion,nextPage=-1,serial;
    class Reply {
        public int soundAmpData=0;
        public bool more=false,failed=false;
        public string text="";
        public Track[] rows=null;
    }
    readonly Dictionary<int,TaskCompletionSource<Reply>> pending=new Dictionary<int,TaskCompletionSource<Reply>>();

    void SetupExtras(){
        listsButton=Btn(134,4,92,20,"ПЛЕЙЛИСТЫ",ToggleCatalog);
        lyricsButton=Btn(230,4,74,20,"СЛОВА",ToggleWords);
        tips.SetToolTip(listsButton,"Мои плейлисты Звука");
        tips.SetToolTip(lyricsButton,"Щёлкните по слову в синхронном тексте, чтобы перемотать песню");
        words.Seek+=seconds=>{
            if(s.duration>0 && s.trackId==lyricId)Command("seekto",Math.Max(0,Math.Min(1,seconds/s.duration)));
        };
        SetupPanes();
    }
    void CatalogMessage(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(pending.Count==0 || !(test?e.Source=="about:blank":e.Source.StartsWith("https://zvuk.com/",StringComparison.Ordinal)))return;
        try{
            string msg=e.WebMessageAsJson;
            if(msg.Length>1000000 || !msg.StartsWith("{\"soundAmpData\":",StringComparison.Ordinal))return;
            var reply=json.Deserialize<Reply>(msg);
            TaskCompletionSource<Reply> done;
            if(reply!=null && pending.TryGetValue(reply.soundAmpData,out done))done.TrySetResult(reply);
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
    }
    async Task<Reply> Data(string kind,string id="",int offset=0,string[] ids=null){
        if(!ready || IsDisposed)return null;
        int n=++serial;
        var done=new TaskCompletionSource<Reply>();
        pending.Add(n,done);
        try{
            string args=json.Serialize(new {kind=kind,id=id,offset=offset,ids=ids,serial=n});
            if(await web.ExecuteScriptAsync("window.soundAmp && soundAmp('catalog',"+args+")")!="true")return null;
            if(await Task.WhenAny(done.Task,Task.Delay(20000))!=done.Task)return null;
            return done.Task.Result.failed?null:done.Task.Result;
        }catch(InvalidOperationException){return null;}
        finally{pending.Remove(n);}
    }

    void ToggleWords(){
        showWords=!showWords;
        LayoutPlayer();
        if(showWords){lyricsPane.ShowPane();SyncLyrics();RefreshCaptions();}
        else {lyricsPane.HidePane();lyricId=null;lyricVersion++;words.SetText("","");}
    }
    async void SyncLyrics(){
        if(!showWords || IsDisposed)return;
        words.SetClock(s.pos,s.duration,s.playing);
        string id=s.trackId??"";
        if(id==lyricId)return;
        lyricId=id;
        int version=++lyricVersion;
        if(!Regex.IsMatch(id,@"^[0-9]+$")){
            words.SetText("",String.IsNullOrEmpty(s.title)?"Выберите песню в Звуке":"Не удалось определить трек");
            return;
        }
        words.SetText("","Загружаю текст…");
        var reply=await Data("lyrics",id);
        if(version!=lyricVersion || IsDisposed)return;
        words.SetText(reply==null?"":reply.text,reply==null?"Не удалось загрузить текст. Откройте «Слова» снова.":"У этой песни нет текста");
    }

    void ToggleCatalog(){
        if(catalogMode){CloseCatalog();return;}
        if(!ready)return;
        catalogMode=true;
        LayoutPlayer();
        listsPane.ShowPane();
        ShowCatalog("","МОИ ПЛЕЙЛИСТЫ",0);
    }
    void CloseCatalog(){
        catalogVersion++;catalogMode=false;
        listsPane.HidePane();
        LayoutPlayer();
    }
    async void ShowCatalog(string id,string title,int start){
        int version=++catalogVersion;
        listId=id;listTitle=title;nextPage=-1;
        listsPane.caption=id==""?"П Л Е Й Л И С Т Ы":title;listsPane.Invalidate();
        listsPane.back.Enabled=id!="";
        listsPane.play.Text=id==""?"ОТКРЫТЬ":"ИГРАТЬ";
        listsPane.Info("ЗАГРУЗКА…",s.playing);
        if(start==0){catalogRows=new Track[0];catalogList.Items.Clear();}
        else if(catalogList.Items.Count>catalogRows.Length)catalogList.Items.RemoveAt(catalogRows.Length);
        catalogList.Items.Add("Загрузка…");
        catalogList.Focus();
        catalogComplete=false;
        Reply page;
        if(id=="")page=await Data("lists",id,start);
        else{
            var songs=await AllSongs(id,()=>version==catalogVersion && !IsDisposed);
            page=songs==null?null:new Reply{rows=songs};
        }
        if(version!=catalogVersion || IsDisposed)return;
        catalogList.Items.RemoveAt(catalogRows.Length);
        if(page==null || page.rows==null){
            nextPage=start;
            catalogList.Items.Add("Ошибка загрузки  •  Enter, чтобы повторить");
            listsPane.Info("ОШИБКА",false);
            if(start==0)Hint("Проверьте вход в Звук");
            return;
        }
        int first=catalogRows.Length;
        catalogList.BeginUpdate();
        try{
            catalogRows=catalogRows.Concat(page.rows).ToArray();
            catalogComplete=id!="";
            if(catalogComplete)RefreshRowRatings();
            foreach(var t in page.rows)catalogList.Items.Add(t.name);
            if(page.more){nextPage=start+50;catalogList.Items.Add("Загрузить ещё…");}
            else if(catalogRows.Length==0)catalogList.Items.Add(id==""?"В коллекции нет плейлистов":"Плейлист пуст");
            if(catalogList.Items.Count>0)catalogList.SelectedIndex=Math.Min(first,catalogList.Items.Count-1);
            if(start>0 && catalogRows.Length>first)catalogList.TopIndex=first;
            if(restored!=null && restored.library!=null && restored.library.open && page.more &&
                Math.Max(restored.library.first,restored.library.selection)>=catalogRows.Length){
                BeginInvoke(new Action(delegate{
                    if(version==catalogVersion && catalogMode && nextPage>=0)ShowCatalog(listId,listTitle,nextPage);
                }));
            }else RestoreScroll(catalogList);
            RefreshCaptions();
        }finally{catalogList.EndUpdate();catalogList.scrollChanged();}
    }
    void SelectCatalog(int index){
        if(index<0)return;
        if(index==catalogRows.Length && nextPage>=0){ShowCatalog(listId,listTitle,nextPage);return;}
        if(index>=catalogRows.Length)return;
        var t=catalogRows[index];
        if(listId=="")ShowCatalog(t.id,t.title,0);
        else PlayCatalog(t.id,listId,Occurrence(catalogRows,index));
    }
    static int Occurrence(Track[] rows,int index){return rows.Take(index).Count(t=>t.id==rows[index].id);}
    async void PlayCatalog(string id,string playlistId,int occurrence){
        if(!Regex.IsMatch(playlistId??"",@"^[0-9]+$") || !Regex.IsMatch(id??"",@"^[0-9]+$"))return;
        int request=++playRequest;
        pageRequest=request;
        LayoutPlayer();
        bool navigated=false;
        bool samePlaylist=activePlaylist==playlistId;
        var args=json.Serialize(new {id=id,playlistId=playlistId,request=request,occurrence=occurrence,samePlaylist=samePlaylist});
        try{
            for(int i=0;i<80 && !IsDisposed && request==playRequest;i++){
                string result=await web.ExecuteScriptAsync("window.soundAmp && soundAmp('playFromPage',"+args+")");
                if(IsDisposed || request!=playRequest)return;
                if(result=="\"clicked\""){
                    until=DateTime.MinValue;
                    UsePlaylist(playlistId);
                    if(listing && (!samePlaylist || !fromPlaylist || s.shuffle>0)){
                        await Task.Delay(500);
                        if(request==playRequest && !IsDisposed && listing)ReloadQueue();
                    }
                    return;
                }
                if(result=="\"disabled\""){Hint("Трек недоступен");return;}
                if(result=="\"navigate\"" && !navigated){
                    navigated=true;
                    web.CoreWebView2.Navigate("https://zvuk.com/playlist/"+playlistId);
                }
                await Task.Delay(250);
            }
            if(!IsDisposed && request==playRequest)Hint("Откройте трек в окне Звука");
        }catch(InvalidOperationException){if(!IsDisposed)Hint("Не удалось запустить трек");}
        finally{
            if(request==pageRequest)pageRequest=0;
            if(!IsDisposed)LayoutPlayer();
        }
    }

    // Only fill missing labels. The page owns queue order and playback keys, including duplicates.
    async void FillMissingLabels(Track[] rows){
        var ids=rows.Where(t=>t.time=="" && !String.IsNullOrEmpty(t.id)).Select(t=>t.id).Distinct().Take(100).ToArray();
        if(ids.Length==0)return;
        int version=queueVersion;
        var page=await Data("details","",0,ids);
        if(IsDisposed || version!=queueVersion || tracks!=rows || page==null || page.rows==null)return;
        var info=page.rows.ToLookup(t=>t.id);
        for(int i=0;i<rows.Length;i++){
            var item=info[rows[i].id].FirstOrDefault();
            if(item==null || rows[i].time!="")continue;
            rows[i].time=item.time;
            rows[i].name=item.name;
            playlist.Items[i]=item.name;
        }
    }
}
