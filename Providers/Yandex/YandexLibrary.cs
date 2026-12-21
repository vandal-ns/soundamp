using System;
using System.Threading.Tasks;

sealed partial class YandexAdapter {
    // Navigation and playback stay in the site's player. Poll only while a pane
    // needs data, and stop before sending a click for a superseded selection.
    async Task<T> ReadLibrary<T>(object command) where T:class {
        try{
            var raw=await Call("library",command);
            if(String.IsNullOrEmpty(raw) || raw=="null")return null;
            return json.Deserialize<T>(raw);
        }catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }
    async Task<Track[]> Browse(string id,Func<bool> current){
        for(int i=0;i<36 && current() && CanRestore;i++){
            var rows=await ReadLibrary<Track[]>(new {op="browse",id,attempt=i});
            if(rows!=null)return rows;
            await Task.Delay(180);
        }
        return null;
    }
    public async Task<PlaylistPage> Playlists(int offset,Func<bool> current=null){
        return new PlaylistPage{rows=await Browse("",current??(()=>!disposed))};
    }
    public Task<Track[]> Songs(string id,Func<bool> current){return Browse(id,current);}
    public async Task<string> Lyrics(string id,Func<bool> current=null){
        for(int i=0;i<30 && (current==null || current()) && CanRestore;i++){
            var text=await ReadLibrary<string>(new {op="lyrics",id,attempt=i});
            if(text!=null)return text;
            await Task.Delay(170);
        }
        return "";
    }
    public async Task<QueueSnapshot> ReadQueue(){
        return await ReadLibrary<QueueSnapshot>(new {op="queue"})??new QueueSnapshot();
    }
    public Task<string> QueueSource(){return Task.FromResult("");}
    public async Task<string> CurrentId(){var s=await ReadState();return s==null?"":s.trackId;}
    public Task<Track[]> Details(string[] ids){return Task.FromResult(new Track[0]);}
    public Task<StartResult> Step(string playlistId,Track[] rows,int direction){return Task.FromResult(StartResult.Missing);}
    public Task<StartResult> PlayRow(Track track,bool flow,int request,Func<bool> current){
        int occurrence=0;
        var key=track.key??"";
        Int32.TryParse(key.Substring(key.LastIndexOf(':')+1),out occurrence);
        return PlaySong(track.id,"",occurrence,false,request,current);
    }
    public async Task<StartResult> PlaySong(string id,string playlistId,int occurrence,bool samePlaylist,int request,Func<bool> current){
        bool clicked=false;
        for(int i=0;i<42 && current() && CanRestore;i++){
            if(!clicked){
                var result=await ReadLibrary<string>(new {op="play",id,playlistId,occurrence,attempt=i});
                if(result=="disabled")return StartResult.Disabled;
                if(result=="missing")return StartResult.Missing;
                clicked=result=="clicked";
            }
            if(clicked && current()){
                var state=await ReadState();
                if(state!=null && state.trackId==id && state.playing)return StartResult.Started;
            }
            await Task.Delay(150);
        }
        return current()?StartResult.Timeout:StartResult.Cancelled;
    }
}
