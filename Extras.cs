using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class Player {
    readonly Karaoke words=new Karaoke();
    Button lyricsButton,listsButton;
    bool showWords,catalogMode;
    string lyricId,listId="",listTitle="";
    int lyricVersion,nextPage=-1;
    long lyricRevision;
    void SetupExtras(){
        listsButton=Btn(134,4,92,20,"ПЛЕЙЛИСТЫ",delegate{
            if(pages!=null && ModifierKeys==Keys.Control)OpenPage(PlayerPage.Collection);
            else ToggleCatalog();
        });
        lyricsButton=Btn(230,4,74,20,"СЛОВА",ToggleWords);
        listsButton.Enabled=playlists!=null;
        lyricsButton.Enabled=lyrics!=null;
        tips.SetToolTip(listsButton,"Мои плейлисты • "+provider.Name+(pages==null?"":" • Ctrl + клик открывает коллекцию на сайте"));
        tips.SetToolTip(lyricsButton,"Щёлкните по слову в синхронном тексте, чтобы перемотать песню");
        words.Seek+=seconds=>{
            if(s.duration>0 && s.trackId==lyricId)Command(PlayerCommand.Seek,Math.Max(0,Math.Min(1,seconds/s.duration)));
        };
        SetupPanes();
    }
    void ToggleWords(){
        if(lyrics==null)return;
        showWords=!showWords;
        LayoutPlayer();
        if(showWords){lyricsPane.ShowPane();SyncLyrics();RefreshCaptions();}
        else {lyricsPane.HidePane();lyricId=null;lyricVersion++;words.SetText("","");}
    }
    async void SyncLyrics(){
        if(lyrics==null || !showWords || IsDisposed)return;
        words.SetClock(s.pos,s.duration,s.playing);
        string id=s.trackId??"";
        if(id==lyricId && lyricRevision==s.lyricRevision)return;
        lyricRevision=s.lyricRevision;
        lyricId=id;
        int version=++lyricVersion;
        if(!provider.IsValidId(id)){
            words.SetText("",String.IsNullOrEmpty(s.title)?"Выберите песню":"Не удалось определить трек");
            return;
        }
        words.SetText("","Загружаю текст…");
        var text=await lyrics.Lyrics(id,()=>version==lyricVersion && !IsDisposed);
        if(version!=lyricVersion || IsDisposed)return;
        words.SetText(text??"",text==null?"Не удалось загрузить текст. Откройте «Слова» снова.":
            pages!=null?"Текст недоступен. Проверьте «Текстомузыку» в полном окне.":"У этой песни нет текста");
    }

    void ToggleCatalog(){
        if(catalogMode){CloseCatalog();return;}
        if(!ready || playlists==null)return;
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
        PlaylistPage page;
        if(id=="")page=await playlists.Playlists(start,()=>version==catalogVersion && !IsDisposed);
        else{
            var songs=await playlists.Songs(id,()=>version==catalogVersion && !IsDisposed);
            page=songs==null?null:new PlaylistPage{rows=songs};
        }
        if(version!=catalogVersion || IsDisposed)return;
        catalogList.Items.RemoveAt(catalogRows.Length);
        if(page==null || page.rows==null){
            nextPage=start;
            catalogList.Items.Add("Ошибка загрузки  •  Enter, чтобы повторить");
            listsPane.Info("ОШИБКА",false);
            if(start==0)Hint("Проверьте вход • "+provider.Name);
            return;
        }
        int first=catalogRows.Length;
        catalogList.BeginUpdate();
        try{
            catalogRows=catalogRows.Concat(page.rows).ToArray();
            catalogComplete=id!="";
            if(catalogComplete)RefreshRowRatings();
            foreach(var t in page.rows)catalogList.Items.Add(t.name);
            if(page.next>=0){nextPage=page.next;catalogList.Items.Add("Загрузить ещё…");}
            else if(catalogRows.Length==0)catalogList.Items.Add(id==""?"В коллекции нет плейлистов":"Плейлист пуст");
            if(catalogList.Items.Count>0)catalogList.SelectedIndex=Math.Min(first,catalogList.Items.Count-1);
            if(start>0 && catalogRows.Length>first)catalogList.TopIndex=first;
            if(restored!=null && restored.library!=null && restored.library.open && page.next>=0 &&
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
        if(playlists==null || !provider.IsValidId(playlistId) || !provider.IsValidId(id))return;
        int request=++playRequest;
        pageRequest=request;
        LayoutPlayer();
        bool samePlaylist=activePlaylist==playlistId;
        Func<bool> current=()=>!IsDisposed && request==playRequest;
        try{
            var result=await playlists.PlaySong(id,playlistId,occurrence,samePlaylist,request,current);
            if(!current())return;
            if(result==StartResult.Started){
                until=DateTime.MinValue;
                UsePlaylist(playlistId);
                if(listing && (!samePlaylist || !fromPlaylist || s.shuffle>0)){
                    await Task.Delay(500);
                    if(current() && listing)ReloadQueue();
                }
            }else if(result==StartResult.Disabled)Hint("Трек недоступен");
            else Hint("Откройте трек в полном окне");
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
        var details=await queueProvider.Details(ids);
        if(IsDisposed || version!=queueVersion || tracks!=rows || details==null)return;
        var info=details.ToLookup(t=>t.id);
        for(int i=0;i<rows.Length;i++){
            var item=info[rows[i].id].FirstOrDefault();
            if(item==null || rows[i].time!="")continue;
            rows[i].time=item.time;
            rows[i].name=item.name;
            playlist.Items[i]=item.name;
        }
    }
}
