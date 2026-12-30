package cc.rovex.hubby;

import android.Manifest;
import android.app.NotificationManager;
import android.content.Context;
import android.content.pm.PackageManager;
import android.os.Build;
import android.webkit.JavascriptInterface;

/** What the page may ask the phone for. Called on a background thread. */
final class Bridge {
    private final Context context;
    private final MainActivity activity; // null when the page has no window
    private final Runnable finished;

    Bridge(Context context, MainActivity activity, Runnable finished) {
        this.context = context.getApplicationContext();
        this.activity = activity;
        this.finished = finished;
    }

    @JavascriptInterface public String version() { return BuildInfo.VERSION; }
    @JavascriptInterface public boolean background() { return activity == null; }

    @JavascriptInterface public String permission() {
        if (Build.VERSION.SDK_INT >= 33 && context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            return context.getSharedPreferences("app", 0).getBoolean("asked", false) ? "denied" : "default";
        return context.getSystemService(NotificationManager.class).areNotificationsEnabled() ? "granted" : "denied";
    }

    @JavascriptInterface public void askPermission() { if (activity != null) activity.runOnUiThread(activity::askNotifications); }
    @JavascriptInterface public void schedule(String data) { Reminders.replace(context, data); }
    @JavascriptInterface public void show(String title, String body, String id) { Reminders.show(context, title, body, id == null ? "" : id); }
    @JavascriptInterface public void dark(boolean on) { if (activity != null) activity.runOnUiThread(() -> activity.dark(on)); }
    @JavascriptInterface public void save(String name, String type, String text) { if (activity != null) activity.runOnUiThread(() -> activity.save(name, type, text)); }
    @JavascriptInterface public String launch() { return activity == null ? "" : activity.takeLaunch(); }
    /** The manufacturer, if it is known for stopping programs in the background. */
    @JavascriptInterface public String strict() {
        String maker = (Build.MANUFACTURER + " " + Build.BRAND).toLowerCase(java.util.Locale.ROOT);
        for (String m : new String[] {"xiaomi", "redmi", "poco", "huawei", "honor", "oppo", "realme", "oneplus", "vivo", "samsung", "meizu", "asus", "tecno", "infinix", "itel"})
            if (maker.contains(m)) return Build.MANUFACTURER;
        return "";
    }
    @JavascriptInterface public void openBackground() { if (activity != null) activity.runOnUiThread(activity::openBackground); }
    @JavascriptInterface public void checkUpdate(boolean byHand) { if (activity != null) activity.checkUpdate(byHand); }
    @JavascriptInterface public void update() { if (activity != null) activity.runOnUiThread(activity::update); }
    @JavascriptInterface public void openSettings() { if (activity != null) activity.runOnUiThread(activity::openSettings); }
    @JavascriptInterface public void finished() { if (finished != null) finished.run(); }
}
