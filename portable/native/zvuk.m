// macOS only. WebKit owns the online session, cookies and the sole audio stream.
// Work is dispatched by Avalonia on the main AppKit thread.
#import <AppKit/AppKit.h>
#import <WebKit/WebKit.h>
#define API __attribute__((visibility("default")))

@interface SAWeb : NSObject <NSWindowDelegate, WKUIDelegate, WKNavigationDelegate>
@property(nonatomic,strong) NSWindow *window;
@property(nonatomic,strong) WKWebView *view;
@property(nonatomic,strong) NSMutableArray<NSWindow *> *popups;
@property(nonatomic,copy) NSString *state;
@property(nonatomic) BOOL pending;
@property(nonatomic) BOOL fixture;
@end

@implementation SAWeb
- (NSWindow *)windowWithView:(WKWebView *)web popup:(BOOL)popup {
    NSRect rect=NSMakeRect(0,0,popup?520:1080,popup?650:740);
    NSWindow *win=[[NSWindow alloc] initWithContentRect:rect
        styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable|NSWindowStyleMaskResizable|NSWindowStyleMaskMiniaturizable
        backing:NSBackingStoreBuffered defer:NO];
    win.releasedWhenClosed=NO;
    win.delegate=self;
    win.title=popup ? @"Звук · Вход" : @"SoundAmp · Звук";
    win.contentView=web;
    web.UIDelegate=self;
    web.navigationDelegate=self;
    web.allowsBackForwardNavigationGestures=YES;
    [win center];
    [win setFrame:[win constrainFrameRect:win.frame toScreen:NSScreen.mainScreen] display:NO];
    return win;
}
- (BOOL)windowShouldClose:(NSWindow *)sender {
    if (sender==self.window) { [sender orderOut:nil]; return NO; }
    [self.popups removeObject:sender];
    return YES;
}
- (WKWebView *)webView:(WKWebView *)web createWebViewWithConfiguration:(WKWebViewConfiguration *)cfg
    forNavigationAction:(WKNavigationAction *)action windowFeatures:(WKWindowFeatures *)features {
    if (self.fixture || self.popups.count>=3) return nil;
    WKWebView *popup=[[WKWebView alloc] initWithFrame:CGRectZero configuration:cfg];
    NSWindow *win=[self windowWithView:popup popup:YES];
    [self.popups addObject:win];
    [win makeKeyAndOrderFront:nil];
    return popup;
}
- (void)webViewDidClose:(WKWebView *)web {
    if (web!=self.view) [web.window performClose:nil];
}
- (void)webView:(WKWebView *)web decidePolicyForNavigationAction:(WKNavigationAction *)action
    decisionHandler:(void (^)(WKNavigationActionPolicy))handler {
    NSURL *url=action.request.URL;
    BOOL allow=[url.scheme isEqualToString:@"https"] || [url.absoluteString isEqualToString:@"about:blank"];
    if (self.fixture) allow=[url.absoluteString isEqualToString:@"about:blank"];
    handler(allow?WKNavigationActionPolicyAllow:WKNavigationActionPolicyCancel);
}
- (void)webView:(WKWebView *)web didCommitNavigation:(WKNavigation *)navigation {
    NSString *host=web.URL.host;
    if (host.length) web.window.title=[@"SoundAmp · " stringByAppendingString:host];
    if (web==self.view) self.state=@"{}";
}
- (void)webView:(WKWebView *)web didFailProvisionalNavigation:(WKNavigation *)navigation withError:(NSError *)error {
    if (web==self.view && error.code!=NSURLErrorCancelled) self.state=@"{\"error\":true}";
}
- (void)webViewWebContentProcessDidTerminate:(WKWebView *)web { [web reload]; }
@end

static SAWeb *session;
static BOOL playerPage(void) {
    if (!session) return NO;
    NSURL *url=session.view.URL;
    return session.fixture || ([url.scheme isEqualToString:@"https"] &&
        ([url.host isEqualToString:@"zvuk.com"] || [url.host isEqualToString:@"www.zvuk.com"]));
}
API void sa_web_show(void) {
    if (session.window.miniaturized) [session.window deminiaturize:nil];
    [session.window makeKeyAndOrderFront:nil];
    if ([session.state containsString:@"\"error\":true"])
        [session.view loadRequest:[NSURLRequest requestWithURL:[NSURL URLWithString:@"https://zvuk.com/"]]];
}
API void sa_web_open(const char *script, const char *fixture) {
    if (session) { sa_web_show(); return; }
    session=[SAWeb new];
    session.state=@"{}";
    session.popups=[NSMutableArray array];
    session.fixture=fixture!=NULL;
    WKWebViewConfiguration *config=[WKWebViewConfiguration new];
    if (fixture) config.websiteDataStore=WKWebsiteDataStore.nonPersistentDataStore;
    config.mediaTypesRequiringUserActionForPlayback=WKAudiovisualMediaTypeNone;
    WKUserScript *bridge=[[WKUserScript alloc] initWithSource:[NSString stringWithUTF8String:script]
        injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:YES];
    [config.userContentController addUserScript:bridge];
    session.view=[[WKWebView alloc] initWithFrame:CGRectZero configuration:config];
    session.window=[session windowWithView:session.view popup:NO];
    sa_web_show();
    if (fixture) [session.view loadHTMLString:[NSString stringWithUTF8String:fixture] baseURL:nil];
    else [session.view loadRequest:[NSURLRequest requestWithURL:[NSURL URLWithString:@"https://zvuk.com/"]]];
}
API void sa_web_close(void) {
    if (!session) return;
    for (NSWindow *win in session.popups) { win.delegate=nil; [win close]; }
    session.window.delegate=nil;
    [session.view stopLoading];
    [session.view pauseAllMediaPlaybackWithCompletionHandler:nil];
    [session.window close];
    session.window.contentView=nil;
    session=nil;
}
API void sa_web_command(const char *js) {
    if (!playerPage()) return;
    [session.view evaluateJavaScript:[NSString stringWithUTF8String:js] completionHandler:nil];
}
API const char *sa_web_state(void) {
    if (playerPage() && !session.pending && !session.view.loading) {
        session.pending=YES;
        __weak SAWeb *weak=session;
        [session.view evaluateJavaScript:@"window.__soundAmp?.('state')" completionHandler:^(id result, NSError *error){
            SAWeb *web=weak;
            web.pending=NO;
            if ([result isKindOfClass:NSString.class] && [result length]<8192) web.state=result;
        }];
    }
    return session.state.UTF8String;
}
