using System;
using Microsoft.Web.WebView2.WinForms;

// Only compile factories for the providers included in this executable.
static class ProviderBuild {
    // Layouts written before providers existed always refer to Zvuk.
    internal const string LegacyProviderId="zvuk";
    internal static readonly string[] Ids={
#if PROVIDER_ZVUK
        "zvuk",
#endif
#if PROVIDER_YANDEX
        "yandex",
#endif
    };
    internal static string Name(string id){return id=="yandex"?"Яндекс Музыка":"Звук";}
    public static IMusicProvider Create(string id,WebView2 web,Func<int,int> scale,bool test,bool check){
#if PROVIDER_ZVUK
        if(id=="zvuk")return new ZvukAdapter(web,scale,test,check);
#endif
#if PROVIDER_YANDEX
        if(id=="yandex")return new YandexAdapter(web,scale,test);
#endif
        throw new ArgumentException("Unknown provider", "id");
    }
}
