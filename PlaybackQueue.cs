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
        string id=currentSource!=null && provider.IsValidId(currentSource.id)?currentSource.id:s.trackId;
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
    Track[] SavedRows(){
        if(playlists==null || browserFlow || flowMode || startingWave || pagePlayPending || !provider.IsValidId(activePlaylist))return null;
        var rows=savedShuffle.HasValue?LocalOrder():fromPlaylist && tracks.Length>0?tracks:activeSongs;
        return rows.Length>0?rows:null;
    }
    async Task<bool> StepSavedPlaylist(Track[] rows,int direction){
        int request=++playRequest;
        try{
            // Use the PL order, including repeated tracks and the shuffled
            // prefix. The site may have mounted only a handful of these rows.
            var result=await playlists.Step(activePlaylist,rows,direction);
            if(IsDisposed || request!=playRequest)return true;
            if(result==StartResult.Started){
                FlowLog("saved step direct");
                until=DateTime.MinValue;
                return true;
            }
            if(result==StartResult.Boundary){
                Hint(direction>0?"Конец плейлиста":"Начало плейлиста");
                return true;
            }
            FlowLog("saved step no match");
            return false;
        }catch(InvalidOperationException){return false;}
    }
    // The full website can start a playlist before PL has ever been opened.
    // Cache its pages without opening either queue window.
    async void CacheSavedRows(string id){
        Func<bool> current=()=>!IsDisposed && activePlaylist==id && !listing && activeSongs.Length==0;
        var songs=await playlists.Songs(id,current);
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
        if(playlists!=null && !listing && provider.IsValidId(id) && activeSongs.Length==0)CacheSavedRows(id);
    }
    string FlowFailure {get{return provider.Name+" не запустил «"+FlowName+"»";}}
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
        queuePane.Info(FlowName.ToUpperInvariant(),false);
    }
    void ObserveQueue(PlaybackState next){
        if(startingWave || pagePlayPending)return;
        if(next.change==QueueChange.FlowStarting){SetFlow("Запускаю «"+FlowName+"»…");return;}
        if(next.change==QueueChange.FlowPlaying){SetFlow("");return;}
        if(next.change==QueueChange.FlowFailed){
            SetFlow(FlowFailure);
            Hint(flowNotice);return;
        }
        if(next.change==QueueChange.Playlist){
            UsePlaylist(next.playlistId);
            if(listing)ReloadQueue();
        }else if(next.playing && next.trackId!=s.trackId && provider.IsValidId(next.trackId) &&
            activeSongs.Length>0 && !activeSongs.Any(t=>t.id==next.trackId)){
            UsePlaylist("");
            if(listing)ReloadQueue();
        }
    }
    static bool Matches(Track t,PlaybackState state){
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
            var snapshot=await queueProvider.ReadQueue();
            if(!listing || version!=queueVersion || IsDisposed || fromPlaylist || pagePlayPending || startingWave)return;
            if(snapshot.revision==liveSnapshot)return;
            var visible=snapshot.rows;
            if(visible==null || visible.Length==0)return;
            if(!String.IsNullOrEmpty(s.title) && !visible.Any(t=>Matches(t,s)))return;
            liveSnapshot=snapshot.revision;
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
        if(playlists==null || !provider.IsValidId(id))return false;
        Func<bool> current=()=>!IsDisposed && listing && queueVersion==version && activePlaylist==id;
        var songs=activeSongs;
        if(songs.Length==0 || refresh){
            var loaded=await playlists.Songs(id,current);
            if(!current())return true;
            if(loaded!=null){activeSongs=songs=loaded;mixedSongs=null;}
            else if(songs.Length>0)Hint("Показываю предыдущую загрузку");
        }
        if(songs.Length==0){
            if(!String.IsNullOrEmpty(id))Hint("Плейлист пуст или недоступен");
            return false;
        }
        if(pages==null && !savedShuffle.HasValue && s.shuffle>0 && visible==null){
            await provider.Send(PlayerCommand.ShowQueue,0);
            for(int i=0;i<8 && current();i++){
                await Task.Delay(150);
                if(!current())return true;
                visible=(await queueProvider.ReadQueue()).rows;
                if(visible!=null && visible.Length>0)break;
            }
            if(!compact && current())Command(PlayerCommand.HideQueue,0);
        }
        if(!current())return true;
        fromPlaylist=true;
        FillList(savedShuffle.HasValue?LocalOrder():CombineOrder(songs,visible,s.shuffle>0));
        return true;
    }
    async void StartWave(){
        if(pages!=null){OpenPage(PlayerPage.Wave);return;}
        if(recommendations==null || !ready || startingWave)return;
        int n=++playRequest;
        startingWave=true;
        listsPane.wave.Enabled=false;
        LayoutPlayer();
        Func<bool> current=()=>n==playRequest && !IsDisposed;
        string starting="Запускаю «"+FlowName+"»…";
        Hint(starting);
        try{
            var result=await recommendations.StartFlow(n,current,()=>SetFlow(starting));
            if(!current())return;
            if(result==StartResult.Started){
                until=DateTime.MinValue;
                SetFlow("");
                Poll(this,EventArgs.Empty);
            }else if(result==StartResult.Failed){
                SetFlow(FlowFailure);
                Hint(flowNotice);
            }else{
                if(flowNotice!="")SetFlow(FlowFailure);
                Hint("Выберите «"+FlowName+"» на главной");
            }
        }catch(InvalidOperationException){if(!IsDisposed)Hint("Не удалось запустить волну");}
        finally{
            startingWave=false;
            if(!IsDisposed){listsPane.wave.Enabled=true;LayoutPlayer();}
        }
    }
}
