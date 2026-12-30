package cc.rovex.hubby;

import android.app.Application;

public class App extends Application {
    static final String HOST = "hubby.rovex.cc";
    static final String HOME = "https://" + HOST + "/app/";

    @Override public void onCreate() {
        super.onCreate();
        // only in test builds; a release is not debuggable
        if ((getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0) android.webkit.WebView.setWebContentsDebuggingEnabled(true);
        Reminders.channels(this);
        SyncJob.everyHalfHour(this);
    }
}
