using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Player {
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip trayMenu=new ContextMenuStrip();
    ToolStripMenuItem trayToggle,trayTitle,trayPrevious,trayNext;
    Form[] trayWindows;
    bool InTray {get{return trayWindows!=null;}}

    // Load both system sizes directly from the EXE, including the small
    // pixel-optimised version. No icon files need to be installed alongside it.
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern uint ExtractIconEx(string file,int index,out IntPtr largeIcon,out IntPtr smallIcon,uint count);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
    static Icon CopyIcon(IntPtr h){
        return h==IntPtr.Zero?null:(Icon)System.Drawing.Icon.FromHandle(h).Clone();
    }
    void SetupTray(){
        IntPtr big,small;
        ExtractIconEx(Application.ExecutablePath,0,out big,out small,1);
        try{
            Icon=CopyIcon(big)??(Icon)SystemIcons.Application.Clone();
            tray.Icon=CopyIcon(small)??(Icon)Icon.Clone();
        }finally{
            if(big!=IntPtr.Zero)DestroyIcon(big);
            if(small!=IntPtr.Zero)DestroyIcon(small);
        }
        tray.ContextMenuStrip=trayMenu;
        tray.MouseClick+=(sender,e)=>{if(e.Button==MouseButtons.Left)RestoreFromTray();};
        trayTitle=new ToolStripMenuItem{Enabled=false};
        trayMenu.Items.Add(trayTitle);
        trayMenu.Items.Add("Открыть SoundAmp",null,delegate{RestoreFromTray();});
        trayMenu.Items.Add(new ToolStripSeparator());
        trayPrevious=TrayAction("Предыдущий трек",PlayerCommand.Previous);
        trayToggle=TrayAction("Воспроизвести",PlayerCommand.Toggle);
        trayNext=TrayAction("Следующий трек",PlayerCommand.Next);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Выход",null,delegate{Close();});
        trayMenu.Opening+=delegate{UpdateTray();};
        Resize+=delegate{
            if(WindowState==FormWindowState.Minimized && Visible && !InTray)
                MinimizeToTray();
        };
        FormClosed+=delegate{
            trayWindows=null;
            tray.Visible=false;
            var smallIcon=tray.Icon;
            tray.Dispose();
            trayMenu.Dispose();
            smallIcon.Dispose();
            Icon.Dispose();
        };
    }
    ToolStripMenuItem TrayAction(string caption,PlayerCommand action){
        var item=new ToolStripMenuItem(caption,null,delegate{if(ready)Command(action,0);});
        trayMenu.Items.Add(item);
        return item;
    }
    static string TrayLabel(string text){
        // NotifyIcon.Text is limited to 63 UTF-16 code units on .NET Framework.
        text=text.Replace('\r',' ').Replace('\n',' ').Replace('\0',' ');
        if(text.Length<=63)return text;
        return text.Substring(0,Char.IsHighSurrogate(text[61])?61:62)+"…";
    }
    void UpdateTray(){
        if(!InTray)return;
        var title=String.IsNullOrWhiteSpace(s.title)?provider.Name:
            String.IsNullOrWhiteSpace(s.artist)?s.title:s.artist+" — "+s.title;
        tray.Text=TrayLabel("SoundAmp • "+title);
        trayTitle.Text=TrayLabel(title).Replace("&","&&");
        trayToggle.Text=s.playing?"Пауза":"Воспроизвести";
        trayPrevious.Enabled=trayToggle.Enabled=trayNext.Enabled=ready;
    }
    void MinimizeToTray(){
        if(InTray || IsDisposed || Disposing)return;
        // Hide directly. Closing panes would clear the queue and lyrics, or
        // change saved offsets, folded state and playback state.
        trayWindows=OwnedForms.Where(form=>form.Visible && !form.IsDisposed).ToArray();
        UpdateTray();
        tray.Visible=true;
        foreach(var form in trayWindows)form.Hide();
        Hide();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
    }
    void RestoreFromTray(){
        if(!InTray || IsDisposed || Disposing)return;
        Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        foreach(var form in trayWindows){
            if(!form.IsDisposed && !form.Visible)form.Show(this);
        }
        trayWindows=null;
        tray.Visible=false;
        Activate();
    }
}
