package cc.rovex.hubby;

import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.PersistableBundle;
import android.webkit.WebView;
import org.json.JSONObject;

/** Opens the page without a window: fetches what was added on other devices, or carries out a notification button. */
public class SyncJob extends JobService {
    private final Handler main = new Handler(Looper.getMainLooper());
    private WebView web;

    static void everyHalfHour(Context c) {
        JobScheduler s = c.getSystemService(JobScheduler.class);
        if (s.getPendingJob(1) != null) return;
        s.schedule(new JobInfo.Builder(1, new ComponentName(c, SyncJob.class)).setPeriodic(30 * 60000L)
            .setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY).setPersisted(true).build());
    }

    static void now(Context c, String what, String id) {
        PersistableBundle b = new PersistableBundle();
        b.putString("what", what);
        b.putString("id", id);
        JobInfo.Builder job = new JobInfo.Builder(1000 + (what + id).hashCode() % 1000000 + 1000000, new ComponentName(c, SyncJob.class)).setExtras(b);
        if (Build.VERSION.SDK_INT >= 31) job.setExpedited(true); else job.setOverrideDeadline(0);
        c.getSystemService(JobScheduler.class).schedule(job.build());
    }

    @Override public boolean onStartJob(JobParameters p) {
        String what = p.getExtras().getString("what", ""), id = p.getExtras().getString("id", "");
        String call = "window.hubbyBackground && hubbyBackground(" + JSONObject.quote(what) + "," + JSONObject.quote(id) + ")";
        // after the news from other devices the turn of a new version of the app
        Runnable last = () -> new Thread(() -> {
            if (p.getJobId() == 1) Updater.background(getApplicationContext());
            main.post(() -> jobFinished(p, false));
        }).start();
        Runnable done = () -> main.post(() -> { if (web == null) return; close(); last.run(); });
        if (Page.browserVersion(this) < Page.OLDEST) return false; // the page would not work
        MainActivity open = MainActivity.current;
        if (open != null) { // the page is there already
            open.web.evaluateJavascript(call, x -> last.run());
            return true;
        }
        web = Page.create(this, new Bridge(this, null, done), () -> { if (web != null) web.evaluateJavascript(call, null); }, null);
        web.loadUrl(App.HOME);
        main.postDelayed(done, 45000);
        return true;
    }

    private void close() {
        main.removeCallbacksAndMessages(null);
        if (web != null) web.destroy();
        web = null;
    }

    @Override public boolean onStopJob(JobParameters p) {
        close();
        return p.getJobId() != 1; // a pressed button must not be lost
    }
}
