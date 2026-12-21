using System;
using System.IO;
using System.Windows.Forms;

partial class Player {
    Button sourceButton;
    string nextProvider;
    static string ProfileFolder(string id){
        return id==ProviderBuild.LegacyProviderId?Program.Folder:Path.Combine(Program.Folder,"profiles",id);
    }

    // Recreate the session only after the previous form has closed. No second
    // browser sits in the background and no requests can target the new form.
    sealed class PlayerContext:ApplicationContext {
        static string Preference {get{return Path.Combine(Program.Folder,"provider.txt");}}
        internal PlayerContext(string[] args){
            var ids=ProviderBuild.Ids;
            string id=ids[0];
            if(ids.Length>1 && !test && !check){
                try{
                    if(File.Exists(Preference)){
                        var saved=File.ReadAllText(Preference).Trim();
                        if(Array.IndexOf(ids,saved)>=0)id=saved;
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            int i=Array.IndexOf(args,"--provider");
            if(i>=0 && i+1<args.Length && Array.IndexOf(ids,args[i+1])>=0)id=args[i+1];
            MainForm=new Player(id);
        }
        protected override void OnMainFormClosed(object sender,EventArgs e){
            var old=(Player)MainForm;
            string id=old.nextProvider;
            if(id==null){base.OnMainFormClosed(sender,e);return;}
            old.web.Dispose();
            if(!test && !check){
                try{File.WriteAllText(Preference,id);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            MainForm=new Player(id);
            MainForm.Show();
        }
    }
    void SetupSourceMenu(){
        if(ProviderBuild.Ids.Length<2)return;
        var menu=new ContextMenuStrip();
        sourceButton=Btn(7,4,50,20,provider.Id=="yandex"?"ЯМ ▾":"ЗВ ▾",
            ()=>menu.Show(sourceButton,0,sourceButton.Height));
        sourceButton.Enabled=false;
        sourceButton.AccessibleName="Выбрать сервис • "+provider.Name;
        tips.SetToolTip(sourceButton,"Сменить сервис • "+provider.Name);
        foreach(string id in ProviderBuild.Ids){
            var item=new ToolStripMenuItem(ProviderBuild.Name(id)){Checked=id==provider.Id};
            item.Click+=delegate{ChangeProvider(id);};
            menu.Items.Add(item);
        }
        FormClosed+=delegate{menu.Dispose();};
    }
    void ChangeProvider(string id){
        if(id==provider.Id || !ready || nextProvider!=null || Array.IndexOf(ProviderBuild.Ids,id)<0)return;
        nextProvider=id;
        BeginInvoke(new Action(Close));
    }
    async void OpenPage(PlayerPage page){
        if(pages==null || !ready)return;
        if(compact)Switch();
        try{
            if(!await pages.OpenPage(page) && !IsDisposed)Hint("Откройте раздел на сайте");
        }catch(InvalidOperationException){if(!IsDisposed)Hint("Сайт ещё загружается");}
    }
}
