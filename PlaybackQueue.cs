using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class Player {
    string activePlaylist="";
    Track[] activeSongs=new Track[0];
    readonly Random randomOrder=new Random();
    bool? savedShuffle;
    Track[] mixedSongs;
    Track[] LocalOrder(){
        if(savedShuffle!=true || activeSongs.Length<2)return activeSongs;
        if(mixedSongs!=null)return mixedSongs;
        var rows=(Track[])activeSongs.Clone();
        string id=currentSource!=null && NumericId(currentSource.id)?currentSource.id:s.trackId;
        int at=Array.FindIndex(rows,t=>t.id==id);
        // Keep the playing item first. Fisher-Yates shuffles occurrences,
        // so duplicate entries stay in the list and Back reverses Next.
        if(at>0){rows[at]=rows[0];rows[0]=activeSongs[at];}
        int first=at<0?0:1;
        for(int i=rows.Length-1;i>first;i--){
            int j=randomOrder.Next(first,i+1);
            var other=rows[j];rows[j]=rows[i];rows[i]=other;
        }
        return mixedSongs=rows;
    }
    void ToggleSavedShuffle(){
        savedShuffle=s.shuffle<=0;
        s.shuffle=savedShuffle.Value?1:0;
        mixedSongs=null;
        var order=LocalOrder();
        if(listing && fromPlaylist){
            FillList(order);
            int at=Array.FindIndex(order,t=>t.id==(currentSource==null?s.trackId:currentSource.id));
            if(at>=0)playlist.SelectedIndex=at;
        }
        Modes();
        FlowLog("saved shuffle="+s.shuffle+" rows="+order.Length);
    }
    bool catalogComplete,startingWave,fromPlaylist,flowMode;
    string flowNotice="";
    int liveVersion=-1,lastPlaying=-1;
    bool readingLive;
    DateTime nextLiveRead;
    string liveSnapshot="";
    int pageRequest;
    bool pagePlayPending {get{return pageRequest!=0 && pageRequest==playRequest;}}
    readonly Dictionary<string,Task<Reply>> songRequests=new Dictionary<string,Task<Reply>>();
    Track[] SavedRows(){
        if(browserFlow || flowMode || startingWave || pagePlayPending || !NumericId(activePlaylist))return null;
        var rows=savedShuffle.HasValue?LocalOrder():fromPlaylist && tracks.Length>0?tracks:activeSongs;
        return rows.Length>0?rows:null;
    }
    object SavedOrder(Track[] rows,int direction,bool automatic){
        return new {direction=direction,automatic=automatic,playlistId=activePlaylist,
            rows=rows.Select(t=>new {id=t.id,title=t.title,name=t.name}).ToArray()};
    }
    async Task<bool> StepSavedPlaylist(Track[] rows,int direction){
        int request=++playRequest;
        try{
            // Use the PL order, including repeated tracks and the shuffled
            // prefix. The site may have mounted only a handful of these rows.
            var args=json.Serialize(SavedOrder(rows,direction,false));
            string result=await web.ExecuteScriptAsync("window.soundAmp && soundAmp('savedStep',"+args+")");
            if(IsDisposed || request!=playRequest)return true;
            if(result=="\"started\""){
                FlowLog("saved step direct");
                until=DateTime.MinValue;
                return true;
            }
            if(result=="\"boundary\""){
                Hint(direction>0?"Конец плейлиста":"Начало плейлиста");
                return true;
            }
            FlowLog("saved step no match");
            return false;
        }catch(InvalidOperationException){return false;}
    }
    static bool NumericId(string id){
        return !String.IsNullOrEmpty(id) && id.Length<=24 && id.All(c=>c>='0' && c<='9');
    }
    // Read every page for a finite playlist, even if the player paints only a short
    // "up next" section. Keep repeated IDs in their original positions.
    async Task<Track[]> AllSongs(string id,Func<bool> current){
        var all=new List<Track>();
        const int pageSize=50;
        for(int offset=0;current();offset+=pageSize){
            // Both restored windows may request the same page simultaneously.
            string key=id+"/"+offset;
            Task<Reply> fetch;
            if(!songRequests.TryGetValue(key,out fetch))songRequests[key]=fetch=Data("songs",id,offset);
            var page=await fetch;
            Task<Reply> pendingPage;
            if(songRequests.TryGetValue(key,out pendingPage) && pendingPage==fetch)songRequests.Remove(key);
            if(!current() || page==null || page.rows==null)return null;
            all.AddRange(page.rows);
            if(!page.more)return all.ToArray();
        }
        return null;
    }
    // The full website can start a playlist before PL has ever been opened.
    // Cache its pages without opening either queue window.
    async void CacheSavedRows(string id){
        Func<bool> current=()=>!IsDisposed && activePlaylist==id && !listing && activeSongs.Length==0;
        var songs=await AllSongs(id,current);
        if(songs!=null && current())activeSongs=songs;
    }
    void UsePlaylist(string id,bool flow=false){
        flowMode=flow;
        flowNotice="";
        if(activePlaylist!=id){
            activePlaylist=id;
            fromPlaylist=false;
            savedShuffle=null;
            mixedSongs=null;
            activeSongs=new Track[0];
        }
        if(id!="" && activeSongs.Length==0 && catalogComplete && listId==id)activeSongs=catalogRows;
        if(!listing && NumericId(id) && activeSongs.Length==0)CacheSavedRows(id);
    }
    void SetFlow(string notice){
        UsePlaylist("",true);
        flowNotice=notice;
        fromPlaylist=false;
        // Invalidate any outstanding playlist page and live reads before
        // the first track arrives, even if it is also in the old playlist.
        ++queueVersion;
        liveVersion=-1;
        tracks=new Track[0];
        if(!listing)return;
        if(notice==""){ReloadQueue();return;}
        playlist.Items.Clear();playlist.Items.Add(notice);
        queuePane.Info("МОЙ ПОТОК",false);
    }
    void ObserveQueue(State next){
        if(startingWave || pagePlayPending)return;
        if(next.sourceChange=="wave"){SetFlow("Запускаю «Мой поток»…");return;}
        if(next.sourceChange=="wave-playing"){SetFlow("");return;}
        if(next.sourceChange=="wave-error"){
            SetFlow("Звук не запустил «Мой поток»");
            Hint(flowNotice);return;
        }
        if(!String.IsNullOrEmpty(next.sourceChange)){
            UsePlaylist(NumericId(next.sourceChange)?next.sourceChange:"");
            if(listing)ReloadQueue();
        }else if(next.playing && next.trackId!=s.trackId && NumericId(next.trackId) &&
            activeSongs.Length>0 && !activeSongs.Any(t=>t.id==next.trackId)){
            UsePlaylist("");
            if(listing)ReloadQueue();
        }
    }
    static bool Matches(Track t,State state){
        if(!String.IsNullOrEmpty(t.id) && !String.IsNullOrEmpty(state.trackId))return t.id==state.trackId;
        return !String.IsNullOrEmpty(state.title) && String.Equals(t.title,state.title,StringComparison.CurrentCultureIgnoreCase);
    }
    void StartLiveQueue(int version){
        liveVersion=version;
        lastPlaying=-1;
        liveSnapshot="";
        nextLiveRead=DateTime.UtcNow.AddMilliseconds(700);
        FillList(tracks);
        UpdateLiveQueue();
    }
    // PL can outlive the two rows initially rendered by the personal stream.
    // Use playback metadata immediately, even when the web queue is hidden.
    async void UpdateLiveQueue(){
        if(!listing || liveVersion!=queueVersion || fromPlaylist || startingWave || pagePlayPending || IsDisposed)return;
        if(s.playing && !String.IsNullOrWhiteSpace(s.title)){
            var current=Array.FindIndex(tracks,t=>Matches(t,s));
            string name=String.IsNullOrWhiteSpace(s.artist)?s.title:s.artist+" — "+s.title;
            if(current<0){
                string key=(String.IsNullOrEmpty(s.trackId)?name:s.trackId)+":0";
                var row=new Track{id=s.trackId,title=s.title,name=name,key=key,provisional=true,
                    time=s.duration>0?Clock(s.duration):""};
                var rows=tracks.Concat(new[]{row}).ToArray();
                FillList(rows,true);
                current=rows.Length-1;
            }else if(tracks[current].provisional){
                var row=tracks[current];
                if(!String.IsNullOrEmpty(s.trackId)){row.id=s.trackId;row.key=s.trackId+":0";}
                if(s.duration>0)row.time=Clock(s.duration);
                if(row.name!=name){row.name=name;row.title=s.title;playlist.Items[current]=name;}
            }
            if(current!=lastPlaying){
                // Follow playback only while the user is looking at the playing row.
                int first=playlist.TopIndex,count=Math.Max(1,playlist.ClientSize.Height/playlist.ItemHeight);
                if(lastPlaying>=first && lastPlaying<first+count && (current<first || current>=first+count)){
                    playlist.TopIndex=Math.Max(0,current-count/2);
                    playlist.scrollChanged();
                }
                lastPlaying=current;
                nextLiveRead=DateTime.UtcNow.AddMilliseconds(350);
            }
        }
        if(readingLive || DateTime.UtcNow<nextLiveRead)return;
        readingLive=true;
        int version=queueVersion;
        nextLiveRead=DateTime.UtcNow.AddSeconds(2);
        try{
            // Read only. Never toggle the visible site's queue to refresh PL.
            string raw=await Call("list");
            if(!listing || version!=queueVersion || IsDisposed || fromPlaylist || pagePlayPending || startingWave)return;
            if(raw==liveSnapshot)return;
            var visible=json.Deserialize<Track[]>(raw);
            if(visible==null || visible.Length==0)return;
            if(!String.IsNullOrEmpty(s.title) && !visible.Any(t=>Matches(t,s)))return;
            liveSnapshot=raw;
            // Keep the preceding rows when the site advances a sliding window.
            int offset=Array.FindIndex(tracks,t=>t.key==visible[0].key);
            if(offset>0 && !tracks.Take(offset).Select(t=>t.key).Intersect(visible.Select(t=>t.key)).Any())
                visible=tracks.Take(offset).Concat(visible).ToArray();
            if(visible.Length==tracks.Length && !tracks.Where((t,i)=>t.provisional || t.key!=visible[i].key ||
                t.title!=visible[i].title || (visible[i].time!="" && t.time!=visible[i].time)).Any())return;
            var known=tracks.Where(t=>!t.provisional && t.time!="").ToLookup(t=>t.key);
            for(int i=0;i<visible.Length;i++){
                if(visible[i].time!="")continue;
                var previous=known[visible[i].key].FirstOrDefault();
                if(previous!=null)visible[i]=previous;
            }
            FillList(visible,true);
        }catch(InvalidOperationException){}
        finally{readingLive=false;}
    }
    static Track[] CombineOrder(Track[] full,Track[] displayed,bool shuffled){
        if(!shuffled || displayed==null || displayed.Length==0)return full;
        // The shuffled prefix can contain duplicates. Match each occurrence once,
        // then retain all rows the web player has not revealed yet.
        var left=full.GroupBy(t=>t.id).ToDictionary(g=>g.Key,g=>g.Count());
        var output=new List<Track>();
        foreach(var row in displayed){
            int count;
            if(row.id==null || !left.TryGetValue(row.id,out count) || count==0)continue;
            output.Add(row);left[row.id]--;
        }
        var rest=new List<Track>();
        for(int i=full.Length-1;i>=0;i--){
            string id=full[i].id;
            if(left[id]>0){rest.Add(full[i]);left[id]--;}
        }
        rest.Reverse();output.AddRange(rest);
        return output.ToArray();
    }
    async Task<bool> LoadActiveQueue(int version,Track[] visible,bool refresh){
        string id=activePlaylist;
        if(!NumericId(id))return false;
        Func<bool> current=()=>!IsDisposed && listing && queueVersion==version && activePlaylist==id;
        var songs=activeSongs;
        if(songs.Length==0 || refresh){
            var loaded=await AllSongs(id,current);
            if(!current())return true;
            if(loaded!=null){activeSongs=songs=loaded;mixedSongs=null;}
            else if(songs.Length>0)Hint("Показываю предыдущую загрузку");
        }
        if(songs.Length==0){
            if(!String.IsNullOrEmpty(id))Hint("Плейлист пуст или недоступен");
            return false;
        }
        if(!savedShuffle.HasValue && s.shuffle>0 && visible==null){
            await Call("queue");
            for(int i=0;i<8 && current();i++){
                await Task.Delay(150);
                if(!current())return true;
                visible=json.Deserialize<Track[]>(await Call("list"));
                if(visible!=null && visible.Length>0)break;
            }
            if(!compact && current())Command("hideQueue",0);
        }
        if(!current())return true;
        fromPlaylist=true;
        FillList(savedShuffle.HasValue?LocalOrder():CombineOrder(songs,visible,s.shuffle>0));
        return true;
    }
    async void StartWave(){
        if(!ready || startingWave)return;
        int n=++playRequest;
        startingWave=true;
        listsPane.wave.Enabled=false;
        LayoutPlayer();
        bool navigated=false;
        Hint("Запускаю «Мой поток»…");
        try{
            for(int i=0;i<50 && n==playRequest && !IsDisposed;i++){
                string result=await web.ExecuteScriptAsync("window.soundAmp && soundAmp('wave',"+n+")");
                if(n!=playRequest || IsDisposed)return;
                if(result=="\"home\"" && !navigated){
                    navigated=true;
                    web.CoreWebView2.Navigate("https://zvuk.com/");
                }
                if(result=="\"starting\"")SetFlow("Запускаю «Мой поток»…");
                if(result=="\"failed\""){
                    SetFlow("Звук не запустил «Мой поток»");
                    Hint(flowNotice);return;
                }
                if(result=="\"playing\""){
                    until=DateTime.MinValue;
                    SetFlow("");
                    Poll(this,EventArgs.Empty);
                    return;
                }
                await Task.Delay(250);
            }
            if(!IsDisposed && n==playRequest){
                if(flowNotice!="")SetFlow("Звук не запустил «Мой поток»");
                Hint("Выберите «Мой поток» на главной");
            }
        }catch(InvalidOperationException){if(!IsDisposed)Hint("Не удалось запустить волну");}
        finally{
            startingWave=false;
            if(!IsDisposed){listsPane.wave.Enabled=true;LayoutPlayer();}
        }
    }
}
