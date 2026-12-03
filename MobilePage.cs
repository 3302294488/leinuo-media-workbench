using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

public class MobilePage : Panel
{
    private readonly JavaScriptSerializer json = new JavaScriptSerializer();
    private readonly List<Form> popups = new List<Form>();
    private WebView2 view;
    private CoreWebView2Environment environment;
    private string directory, homeUrl, lastUnreadTitle;
    private int generation;
    private bool browserReady;
    private bool gridMode = true;
    private static readonly Lazy<string> GridInput = new Lazy<string>(() => {
        using (var stream = typeof(MobilePage).Assembly.GetManifestResourceStream("GridInput.js"))
        using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
    });
    internal event Action<int> GridWheel;

    internal void SetGridMode(bool value)
    {
        if (gridMode == value) return;
        gridMode = value;
        if (browserReady) SendGridMode(view);
    }

    private void SendGridMode(WebView2 browser)
    {
        if (Current(browser)) browser.CoreWebView2.PostWebMessageAsString(gridMode ? "grid-lock" : "grid-unlock");
    }

    public event Action<string,string> Notice;
    public event Action<string> Status;

    public MobilePage()
    {
        BackColor = Color.FromArgb(250, 250, 248);
    }

    private void Report(string message)
    {
        if (Status != null && !IsDisposed) Status(message);
    }

    private bool Current(WebView2 candidate)
    {
        return !IsDisposed && candidate == view && !candidate.IsDisposed;
    }

    private static bool Https(string url)
    {
        Uri parsed;
        return Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.Scheme == Uri.UriSchemeHttps;
    }

    public async Task OpenAsync(string account, string profileDir, string url)
    {
        if (!Https(url)) throw new ArgumentException("请使用平台 HTTPS 页面。");
        string path = Path.GetFullPath(profileDir);
        if (view != null && browserReady && String.Equals(path, directory, StringComparison.OrdinalIgnoreCase))
        {
            homeUrl = url;
            view.CoreWebView2.Navigate(url);
            return;
        }
        int expected = ++generation;
        CloseViews();
        directory = path;
        homeUrl = url;
        lastUnreadTitle = null;
        Directory.CreateDirectory(path);
        Report("正在启动");
        var browser = new WebView2 {Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor};
        view = browser;
        Controls.Add(browser);
        try
        {
            var options = new CoreWebView2EnvironmentOptions("--disable-background-mode --disable-sync");
            var env = await CoreWebView2Environment.CreateAsync(null, path, options);
            if (!Current(browser)) return;
            await browser.EnsureCoreWebView2Async(env);
            if (!Current(browser)) return;
            environment = env;
            Connect(browser, account);
            var core = browser.CoreWebView2;
            core.Settings.IsWebMessageEnabled = true;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(GridInput.Value);
            if (!Current(browser)) return;
            core.DOMContentLoaded += delegate { SendGridMode(browser); };
            core.WebMessageReceived += delegate(object sender, CoreWebView2WebMessageReceivedEventArgs e) {
                if (!gridMode || !Current(browser) || !browser.Visible || GridWheel == null) return;
                string message = e.WebMessageAsJson;
                if (message == "\"grid-next\"") GridWheel(1);
                else if (message == "\"grid-previous\"") GridWheel(-1);
            };
            browserReady = true;
            if (Current(browser)) browser.CoreWebView2.Navigate(url);
        }
        catch (Exception e)
        {
            if (expected != generation || IsDisposed) return;
            Report("启动失败 · " + e.Message);
            throw;
        }
    }

    private void Connect(WebView2 browser, string account)
    {
        CoreWebView2 core = browser.CoreWebView2;
        core.IsMuted=Accounts.Get(account).Muted;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        browser.ZoomFactor = 1.0;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!Https(e.Uri) && e.Uri != "about:blank")
            {
                e.Cancel = true;
                if (Current(browser)) Report("此链接需要外部应用");
                return;
            }
            if (Current(browser)) Report("加载中");
        };
        core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!Current(browser) || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            Report(e.IsSuccess ? "网页已就绪" : "网络错误 · " + e.WebErrorStatus);
        };
        core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            HandlePopupAsync(account, e, generation);
        };
        core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs e)
        {
            if (e.PermissionKind != CoreWebView2PermissionKind.Notifications) return;
            if(!Accounts.Get(account).Notify){e.SavesInProfile=false;e.State=CoreWebView2PermissionState.Deny;return;}
            Uri origin;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out origin) || origin.Scheme != "https" ||
                !(Regex.IsMatch(origin.IdnHost, @"(^|\.)(douyin\.com|xiaohongshu\.com|x\.com|twitter\.com|bilibili\.com)$") || (Accounts.Platform(account)=="自定义" && origin.Host==new Uri(Accounts.Url(account,"Home")).Host)) ||
                !e.IsUserInitiated)
            {
                e.SavesInProfile = false;
                e.State = CoreWebView2PermissionState.Deny;
                return;
            }
            AskNotificationPermission(account, origin.IdnHost, e);
        };
        core.NotificationReceived += delegate(object sender, CoreWebView2NotificationReceivedEventArgs e)
        {
            if (Notice == null) return;
            e.Handled = true;
            var notification = e.Notification;
            Notice(notification.Title, notification.Body);
            notification.ReportShown();
        };
        core.DocumentTitleChanged += delegate
        {
            if (!Current(browser)) return;
            string title = core.DocumentTitle ?? "";
            if (!Regex.IsMatch(title, @"^\s*[（(\[]\s*[1-9]\d*\+?\s*[)）\]]")) { lastUnreadTitle = null; return; }
            if (title == lastUnreadTitle) return;
            lastUnreadTitle = title;
            if (Notice != null) Notice("页面未读提醒", title);
        };
        core.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (Current(browser)) Report("网页进程异常 · " + e.ProcessFailedKind);
        };
    }

    private async void AskNotificationPermission(string account, string host, CoreWebView2PermissionRequestedEventArgs e)
    {
        int expected = generation;
        try
        {
            using (e.GetDeferral())
            {
                await Task.Yield(); // Show UI after the WebView2 callback has returned.
                if (expected != generation || IsDisposed) { e.SavesInProfile = false; e.State = CoreWebView2PermissionState.Deny; return; }
                var choice = MessageBox.Show(FindForm(), host + " 请求向「" + account + "」的本地通知栏显示消息。允许吗？",
                    "网站通知", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                e.State = choice == DialogResult.Yes ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            }
        }
        catch (Exception ex) { if (expected == generation && !IsDisposed) Report("通知授权已结束 · " + ex.Message); }
    }

    private async void HandlePopupAsync(string account, CoreWebView2NewWindowRequestedEventArgs e, int expected)
    {
        e.Handled = true;
        if (e.Uri != "about:blank" && !String.IsNullOrEmpty(e.Uri) && !Https(e.Uri)) return;
        try
        {
            using (e.GetDeferral())
            {
                await Task.Yield();
                if (expected != generation || environment == null || IsDisposed) return;
                var env = environment;
                var owner = FindForm();
                var popup = new Form { Text = account, ClientSize = new Size(Math.Min(860, Screen.FromControl(this).WorkingArea.Width * 4 / 5), Math.Min(760, Screen.FromControl(this).WorkingArea.Height * 4 / 5)), StartPosition = FormStartPosition.CenterParent };
                var content = new WebView2 { Dock = DockStyle.Fill };
                popup.Controls.Add(content);
                popups.Add(popup);
                popup.FormClosed += delegate { popups.Remove(popup); };
                try
                {
                    // Initialize a hidden controller so blank bootstrap windows do not cover the workbench.
                    var popupHandle = popup.Handle;
                    var browserHandle = content.Handle;
                    await content.EnsureCoreWebView2Async(env);
                    if (expected != generation || content.IsDisposed) return;
                    Connect(content, account);
                    var child = content.CoreWebView2;
                    Action show = delegate {
                        if (expected == generation && !popup.IsDisposed && !popup.Visible &&
                            owner != null && !owner.IsDisposed) popup.Show(owner);
                    };
                    child.DOMContentLoaded += async delegate {
                        try {
                            if (popup.IsDisposed || expected != generation) return;
                            if (Https(child.Source)) { popup.BeginInvoke(show); return; }
                            var filled = await child.ExecuteScriptAsync("!!(document.body && (document.body.innerText.trim() || document.body.querySelector('iframe,img,canvas,form,svg,video')))");
                            if (filled == "true" && !popup.IsDisposed) popup.BeginInvoke(show);
                        } catch (Exception ex) { if (!popup.IsDisposed && expected == generation) Report("子窗口载入失败 · " + ex.Message); }
                    };
                    child.WindowCloseRequested += delegate {
                        if (!popup.IsDisposed && popup.IsHandleCreated) popup.BeginInvoke((Action)(()=>{if(!popup.IsDisposed)popup.Close();}));
                    };
                    child.DocumentTitleChanged += delegate {
                        if (!popup.IsDisposed) popup.Text = String.IsNullOrWhiteSpace(child.DocumentTitle) ? account : account+" · "+child.DocumentTitle;
                    };
                    e.NewWindow = child;
                }
                catch
                {
                    if (!popup.IsDisposed) popup.Dispose();
                    popups.Remove(popup);
                    throw;
                }
            }
        }
        catch (Exception ex)
        {
            if (expected == generation && !IsDisposed) Report("子窗口打开失败 · " + ex.Message);
        }
    }

    public void SetMuted(bool value){if(view!=null && view.CoreWebView2!=null)view.CoreWebView2.IsMuted=value;}

    public void ReloadPage()
    {
        if (view != null && browserReady) view.CoreWebView2.Reload();
    }

    public void BackPage()
    {
        if (!browserReady || view == null) return;
        var core = view.CoreWebView2;
        if (core.CanGoBack) core.GoBack();
        else core.Navigate(homeUrl);
    }

    public async Task InsertTextAsync(string text)
    {
        if (String.IsNullOrEmpty(text)) return;
        var browser = view;
        if (!browserReady || browser == null) throw new InvalidOperationException("请先打开网页。");
        browser.Focus();
        string editable = await browser.CoreWebView2.ExecuteScriptAsync(
            "(function(){let a=document.activeElement;while(a){if(a.shadowRoot&&a.shadowRoot.activeElement){a=a.shadowRoot.activeElement;continue;}if(a.tagName==='IFRAME'){try{a=a.contentDocument&&a.contentDocument.activeElement;}catch(e){return false;}continue;}break;}return !!(a && (a.isContentEditable||a.matches('textarea:not([readonly]):not([disabled]),input:not([readonly]):not([disabled]):is([type=text],:not([type]))')));})()");
        if (!Current(browser) || editable != "true") throw new InvalidOperationException("请先点一下当前账号的回复输入框。");
        await browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.insertText", json.Serialize(new { text = text }));
    }

    public Task<string> ProbeAsync()
    {
        if (view == null || !browserReady) return Task.FromResult("{}");
        return view.CoreWebView2.ExecuteScriptAsync(
            "({host:location.hostname,readyState:document.readyState,screenWidth:screen.width,screenHeight:screen.height," +
            "innerWidth:innerWidth,innerHeight:innerHeight,viewportWidth:visualViewport.width,viewportHeight:visualViewport.height," +
            "viewportMeta:document.querySelector('meta[name=viewport]')?.content||'',touch:navigator.maxTouchPoints," +
            "coarse:matchMedia('(pointer:coarse)').matches,ua:navigator.userAgent,mobile:navigator.userAgentData?.mobile," +
            "contentWidth:document.documentElement.scrollWidth})");
    }

    private void CloseViews()
    {
        foreach (Form popup in popups.ToArray()) popup.Close();
        browserReady = false;
        environment = null;
        if (view == null) return;
        WebView2 old = view;
        view = null;
        Controls.Remove(old);
        old.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ++generation; CloseViews(); }
        base.Dispose(disposing);
    }
}
