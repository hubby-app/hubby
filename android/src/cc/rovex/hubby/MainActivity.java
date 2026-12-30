package cc.rovex.hubby;

import android.Manifest;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.webkit.CookieManager;
import android.webkit.PermissionRequest;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.window.OnBackInvokedDispatcher;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import org.json.JSONObject;

public class MainActivity extends Activity {
    private static final int NOTIFICATIONS = 1, MICROPHONE = 2, PICK = 3, SAVE = 4;
    static volatile boolean visible;
    static MainActivity current; // only while its page exists

    WebView web;
    private FrameLayout root;
    private View offline;
    private boolean ready;
    private String launch = "", saving = "";
    private PermissionRequest microphone;
    private ValueCallback<Uri[]> picking;
    private boolean allowing; // the page of the phone where installing is allowed is open

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        root = new FrameLayout(this);
        if (Page.browserVersion(this) < Page.OLDEST) {
            setContentView(message(R.string.old_browser, R.string.update, v -> openStore()));
            return;
        }
        web = Page.create(this, new Bridge(this, this, null), () -> { ready = true; offline.setVisibility(View.GONE); web.setVisibility(View.VISIBLE); passLaunch(); },
            () -> { ready = false; web.setVisibility(View.INVISIBLE); offline.setVisibility(View.VISIBLE); });
        current = this;
        web.setBackgroundColor(Color.TRANSPARENT);
        web.setWebChromeClient(new WebChromeClient() {
            @Override public void onPermissionRequest(PermissionRequest r) { runOnUiThread(() -> askMicrophone(r)); }
            @Override public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (picking != null) picking.onReceiveValue(null);
                picking = callback;
                try { startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*"), PICK); }
                catch (ActivityNotFoundException e) { picking = null; return false; }
                return true;
            }
        });
        offline = message(R.string.offline, R.string.again, v -> web.loadUrl(App.HOME));
        offline.setVisibility(View.GONE);
        root.addView(web, new FrameLayout.LayoutParams(-1, -1));
        root.addView(offline, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
        fit();
        dark((getResources().getConfiguration().uiMode & 0x30) != 0x10);
        if (Build.VERSION.SDK_INT >= 33) getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::back);
        remember(getIntent());
        web.loadUrl(App.HOME);
    }

    /** The page lies between the system bars and above the keyboard. */
    private void fit() {
        if (Build.VERSION.SDK_INT < 30) { root.setFitsSystemWindows(true); return; }
        getWindow().setDecorFitsSystemWindows(false);
        root.setOnApplyWindowInsetsListener((v, w) -> {
            Insets i = w.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
            v.setPadding(i.left, i.top, i.right, i.bottom);
            return WindowInsets.CONSUMED;
        });
    }

    void dark(boolean on) {
        int color = on ? 0xff110e1a : 0xfff6f3fb;
        root.setBackgroundColor(color);
        if (Build.VERSION.SDK_INT >= 30) {
            int light = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
            getWindow().getInsetsController().setSystemBarsAppearance(on ? 0 : light, light);
        } else {
            getWindow().getDecorView().setSystemUiVisibility(on ? 0 : View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | (Build.VERSION.SDK_INT >= 26 ? View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR : 0));
        }
        if (Build.VERSION.SDK_INT < 35) { getWindow().setStatusBarColor(color); getWindow().setNavigationBarColor(on || Build.VERSION.SDK_INT >= 26 ? color : Color.BLACK); }
    }

    private View message(int words, int button, View.OnClickListener click) {
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setGravity(Gravity.CENTER);
        box.setBackgroundColor(0xff110e1a);
        int gap = (int) (24 * getResources().getDisplayMetrics().density);
        box.setPadding(gap, gap, gap, gap);
        TextView text = new TextView(this);
        text.setText(words);
        text.setTextColor(Color.WHITE);
        text.setTextSize(17);
        text.setGravity(Gravity.CENTER);
        Button again = new Button(this);
        again.setText(button);
        again.setOnClickListener(click);
        box.addView(text);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-2, -2);
        p.topMargin = gap;
        box.addView(again, p);
        return box;
    }

    private void openStore() {
        String browser = Page.browserPackage(this);
        for (String link : new String[] {"market://details?id=" + browser, "appmarket://details?id=" + browser, App.HOME}) {
            try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(link))); return; } catch (RuntimeException e) { /* the next one */ }
        }
    }

    // ---------- opened from a notification or a shortcut ----------

    @Override protected void onNewIntent(Intent i) {
        super.onNewIntent(i);
        remember(i);
        if (web != null && ready) passLaunch();
    }

    private synchronized void remember(Intent i) {
        String id = i.getStringExtra("id"), act = i.getStringExtra("act");
        if (id != null && !id.isEmpty()) launch = "open:" + id;
        else if ("new".equals(act) || "voice".equals(act)) launch = act;
        i.removeExtra("id");
        i.removeExtra("act");
    }

    synchronized String takeLaunch() {
        String s = launch;
        launch = "";
        return s;
    }

    private void passLaunch() { web.evaluateJavascript("window.hubbyLaunch && hubbyLaunch()", null); }

    // ---------- back: closes windows of the page first ----------

    @Override public void onBackPressed() { back(); }

    private void back() {
        if (web == null || !ready) { moveTaskToBack(true); return; }
        web.evaluateJavascript("Boolean(window.hubbyBack && hubbyBack())", x -> { if (!"true".equals(x)) moveTaskToBack(true); });
    }

    // ---------- permissions ----------

    void askNotifications() {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[] {Manifest.permission.POST_NOTIFICATIONS}, NOTIFICATIONS);
        else answerNotifications();
    }

    private void answerNotifications() { web.evaluateJavascript("window.hubbyPermission && hubbyPermission()", null); }

    void openSettings() {
        startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName()));
    }

    /** Xiaomi, Huawei and others stop programs in the background until this is allowed on their own page. */
    void openBackground() {
        String[][] pages = {
            {"com.miui.securitycenter", "com.miui.permcenter.autostart.AutoStartManagementActivity"},
            {"com.huawei.systemmanager", "com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity"},
            {"com.huawei.systemmanager", "com.huawei.systemmanager.appcontrol.activity.StartupAppControlActivity"},
            {"com.hihonor.systemmanager", "com.hihonor.systemmanager.startupmgr.ui.StartupNormalAppListActivity"},
            {"com.huawei.systemmanager", "com.huawei.systemmanager.optimize.process.ProtectActivity"},
            {"com.coloros.safecenter", "com.coloros.safecenter.permission.startup.StartupAppListActivity"},
            {"com.coloros.safecenter", "com.coloros.safecenter.startupapp.StartupAppListActivity"},
            {"com.oplus.safecenter", "com.oplus.safecenter.permission.startup.StartupAppListActivity"},
            {"com.vivo.permissionmanager", "com.vivo.permissionmanager.activity.BgStartUpManagerActivity"},
            {"com.iqoo.secure", "com.iqoo.secure.ui.phoneoptimize.BgStartUpManager"},
            {"com.asus.mobilemanager", "com.asus.mobilemanager.autostart.AutoStartActivity"},
            {"com.transsion.phonemaster", "com.cyin.himgr.autostart.AutoStartActivity"},
        };
        for (String[] p : pages) {
            try { startActivity(new Intent().setClassName(p[0], p[1])); return; } catch (RuntimeException e) { /* another phone or version */ }
        }
        try { startActivity(new Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)); }
        catch (RuntimeException e) { startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))); }
    }

    private void askMicrophone(PermissionRequest r) {
        boolean sound = r.getResources().length == 1 && PermissionRequest.RESOURCE_AUDIO_CAPTURE.equals(r.getResources()[0]);
        if (!sound || !App.HOST.equals(r.getOrigin().getHost())) { r.deny(); return; }
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) { r.grant(r.getResources()); return; }
        if (microphone != null) microphone.deny();
        microphone = r;
        requestPermissions(new String[] {Manifest.permission.RECORD_AUDIO}, MICROPHONE);
    }

    @Override public void onRequestPermissionsResult(int code, String[] names, int[] results) {
        boolean ok = results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED;
        if (code == NOTIFICATIONS) {
            getSharedPreferences("app", 0).edit().putBoolean("asked", true).apply();
            answerNotifications();
        } else if (code == MICROPHONE && microphone != null) {
            if (ok) microphone.grant(microphone.getResources()); else microphone.deny();
            microphone = null;
        }
    }

    // ---------- new versions ----------

    /** state: latest, found, failed */
    static void tell(String state, String version) {
        MainActivity a = current;
        if (a != null) a.runOnUiThread(() -> { if (a.web != null && current == a) a.web.evaluateJavascript("window.hubbyUpdate && hubbyUpdate(" + JSONObject.quote(state) + "," + JSONObject.quote(version) + ")", null); });
    }

    void checkUpdate(boolean byHand) {
        new Thread(() -> {
            try {
                String version = Updater.fetch(getApplicationContext());
                if (!version.isEmpty()) tell("found", version); else if (byHand) tell("latest", "");
            } catch (IOException | RuntimeException e) { if (byHand) tell("failed", ""); }
        }).start();
    }

    void update() {
        if (!Updater.allowed(this)) {
            allowing = true;
            try { startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getPackageName()))); }
            catch (ActivityNotFoundException e) { allowing = false; startActivity(new Intent(Settings.ACTION_SECURITY_SETTINGS)); }
            return;
        }
        new Thread(() -> {
            try { if (Updater.fetch(getApplicationContext()).isEmpty()) tell("latest", ""); else { getSharedPreferences("app", 0).edit().putBoolean("byHand", true).commit(); Updater.install(getApplicationContext()); } }
            catch (IOException | RuntimeException e) { tell("failed", ""); }
        }).start();
    }

    // ---------- files ----------

    void save(String name, String type, String text) {
        saving = text;
        try { startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(type).putExtra(Intent.EXTRA_TITLE, name), SAVE); }
        catch (ActivityNotFoundException e) { saving = ""; }
    }

    @Override protected void onActivityResult(int code, int result, Intent data) {
        Uri uri = result == RESULT_OK && data != null ? data.getData() : null;
        if (code == PICK && picking != null) {
            picking.onReceiveValue(uri == null ? null : new Uri[] {uri});
            picking = null;
        } else if (code == SAVE) {
            if (uri != null) {
                boolean ok = true;
                try (OutputStream out = getContentResolver().openOutputStream(uri)) { out.write(saving.getBytes(StandardCharsets.UTF_8)); }
                catch (IOException | RuntimeException e) { ok = false; }
                web.evaluateJavascript("window.hubbySaved && hubbySaved(" + ok + ")", null);
            }
            saving = "";
        }
    }

    // ---------- life ----------

    @Override protected void onResume() {
        super.onResume();
        visible = true;
        if (allowing) { allowing = false; if (Updater.allowed(this)) update(); }
        if (web == null) { if (Page.browserVersion(this) >= Page.OLDEST) recreate(); return; }
        web.onResume();
        if (ready) answerNotifications(); // it may have been changed in the settings of the phone
        else if (offline.getVisibility() == View.VISIBLE) web.loadUrl(App.HOME);
    }

    @Override protected void onPause() {
        super.onPause();
        visible = false;
        if (web == null) return;
        web.onPause();
        CookieManager.getInstance().flush();
    }

    @Override protected void onDestroy() {
        if (current == this) current = null;
        root.removeAllViews();
        if (web != null) web.destroy();
        super.onDestroy();
    }
}
