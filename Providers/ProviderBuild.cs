using System;
using Microsoft.Web.WebView2.WinForms;

// Windows composition root. The all-services build currently has one source.
// Add factories here as adapters become available, without changing Player.
static class ProviderBuild {
    // Layouts written before providers existed always refer to Zvuk.
    internal const string LegacyProviderId="zvuk";
    public static IMusicProvider Create(WebView2 web,Func<int,int> scale,bool test,bool check){
#if PROVIDER_ZVUK
        return new ZvukAdapter(web,scale,test,check);
#else
#error No music provider configured
#endif
    }
}
