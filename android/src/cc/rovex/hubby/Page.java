package cc.rovex.hubby;

import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.net.Uri;
import android.webkit.CookieManager;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;

/** The web app of hubby.rovex.cc and nothing else. */
final class Page {
    static final int OLDEST = 85; // the page uses newer language than that browser knows

    private Page() { }

    /** The browser inside Android is updated on its own; on an old phone it can be new and the other way round. */
    private static android.content.pm.PackageInfo browser(Context c) {
        try {
            if (android.os.Build.VERSION.SDK_INT >= 26) return WebView.getCurrentWebViewPackage();
            Class<?> f = Class.forName("android.webkit.WebViewFactory");
            f.getMethod("getProvider"); // fails early on unusual firmwares
            return (android.content.pm.PackageInfo) f.getMethod("getLoadedPackageInfo").invoke(null);
        } catch (ReflectiveOperationException | RuntimeException e) { return null; }
    }

    static String browserPackage(Context c) {
        android.content.pm.PackageInfo p = browser(c);
        return p == null ? "com.google.android.webview" : p.packageName;
    }

    static int browserVersion(Context c) {
        // the user agent is right for every manufacturer, the package version is not
        try {
            java.util.regex.Matcher m = java.util.regex.Pattern.compile("Chrome/(\\d+)").matcher(WebSettings.getDefaultUserAgent(c));
            return m.find() ? Integer.parseInt(m.group(1)) : 0;
        } catch (RuntimeException e) { return 0; } // the browser is being updated right now, or switched off
    }

    // what browsers before version 93 lack
    private static final String OLD = "if(!Object.hasOwn)Object.hasOwn=(o,k)=>Object.prototype.hasOwnProperty.call(o,k);" +
        "if(!crypto.randomUUID)crypto.randomUUID=()=>'10000000-1000-4000-8000-100000000000'.replace(/[018]/g,c=>(c^crypto.getRandomValues(new Uint8Array(1))[0]&15>>c/4).toString(16));";

    static boolean ours(Uri u) {
        return u != null && "https".equals(u.getScheme()) && App.HOST.equals(u.getHost()) && u.getPath() != null && u.getPath().startsWith("/app/");
    }

    static WebView create(Context c, Bridge bridge, Runnable ready, Runnable failed) {
        WebView w = new WebView(c);
        WebSettings s = w.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setMediaPlaybackRequiresUserGesture(false); // the sound of a reminder, dictation from the shortcut
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        s.setTextZoom(100);
        CookieManager.getInstance().setAcceptThirdPartyCookies(w, false);
        w.addJavascriptInterface(bridge, "HubbyAndroid"); // safe: only our own page is ever opened here
        w.setWebViewClient(new WebViewClient() {
            private boolean broken;

            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                Uri u = r.getUrl();
                if (ours(u)) return false;
                String scheme = u.getScheme();
                if (r.isForMainFrame() && ("https".equals(scheme) || "http".equals(scheme) || "mailto".equals(scheme))) {
                    try { c.startActivity(new Intent(Intent.ACTION_VIEW, u).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
                    catch (RuntimeException e) { /* no browser */ }
                }
                return true;
            }

            @Override public void onPageStarted(WebView v, String url, Bitmap icon) { broken = false; v.evaluateJavascript(OLD, null); }

            @Override public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e) {
                if (!r.isForMainFrame()) return;
                broken = true;
                if (failed != null) failed.run();
            }

            @Override public void onPageFinished(WebView v, String url) {
                CookieManager.getInstance().flush();
                if (!broken) ready.run();
            }
        });
        return w;
    }
}
