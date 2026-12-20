using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    internal static bool Test;
    internal static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SoundAmp");
    [STAThread] static void Main(string[] args){
        Test=Array.IndexOf(args,"--test")>=0;
#if !API_BUILD
        if(Test)Folder=Path.GetFullPath("test-profile");
#else
        if(Test)Folder=Path.GetFullPath("test-profile-native");
#endif
        SetProcessDPIAware();
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.SystemDefault;
        System.Net.ServicePointManager.Expect100Continue=false;
        Application.EnableVisualStyles();
        AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
        try{
            Directory.CreateDirectory(Folder);
            Player.Run(args);
        }catch(Exception e){
            if(Test){File.WriteAllText(Player.testLog,e.ToString());Environment.ExitCode=1;}
            else MessageBox.Show("Не удалось запустить плеер. Проверьте мультимедийные компоненты Windows. "+e.GetType().Name,"SoundAmp");
        }
    }
    static Assembly Resolve(object sender,ResolveEventArgs args){
        string name=new AssemblyName(args.Name).Name;
        if(name!="Microsoft.Web.WebView2.Core" && name!="Microsoft.Web.WebView2.WinForms")return null;
        return Assembly.Load(Resource(name+".dll"));
    }
    internal static byte[] Resource(string name){
        using(var stream=typeof(Program).Assembly.GetManifestResourceStream(name))
        using(var ms=new MemoryStream()){stream.CopyTo(ms);return ms.ToArray();}
    }
    internal static string LoaderPath(){
        var dll=Resource("WebView2Loader.dll");
        string hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(dll)).Replace("-","");
        string dir=Path.Combine(Folder,"Runtime",hash.Substring(0,20));
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"WebView2Loader.dll");
        if(!File.Exists(file)){
            string tmp=file+"."+Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp,dll);
            try{File.Move(tmp,file);}catch(IOException){if(!File.Exists(file))throw;File.Delete(tmp);}
        }
        using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-","")!=hash)
            throw new InvalidDataException("WebView2Loader");
        return dir;
    }
#if !WEB
    static string SessionFile {get{return Path.Combine(Folder,"native-session.dat");}}
    public static void SaveSession(string value){
        if(String.IsNullOrEmpty(value)){File.Delete(SessionFile);return;}
        var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser);
        File.WriteAllBytes(SessionFile,bytes);
    }
    public static string LoadSession(){
        if(!File.Exists(SessionFile))return null;
        try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(SessionFile),null,DataProtectionScope.CurrentUser));}
        catch(CryptographicException){return null;}
        catch(IOException){return null;}
    }
#endif
}
