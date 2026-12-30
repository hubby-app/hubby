package cc.rovex.hubby;

import android.app.Notification;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageInstaller;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.os.Build;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.HashSet;
import java.util.Set;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * New versions from hubby.rovex.cc. Only a file with a higher number and the same signature is accepted; Android checks
 * the signature once more. Hidden and allowed, the app updates itself; otherwise the page offers a button.
 */
final class Updater {
    private static final String INFO = "https://" + App.HOST + "/android.json";
    private static final long PAUSE = 3 * 3600000L;

    private Updater() { }

    private static File file(Context c) { return new File(c.getCacheDir(), "update.apk"); }

    private static boolean test(Context c) { return (c.getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0 && new File(c.getFilesDir(), "android.json").exists(); }

    /** The version that is downloaded and ready, or "" when there is nothing newer. Not on the main thread. */
    static synchronized String fetch(Context c) throws IOException {
        c.getSharedPreferences("app", 0).edit().putLong("checked", System.currentTimeMillis()).apply();
        try {
            JSONObject info = new JSONObject(new String(read(c, INFO, "android.json", 20000), StandardCharsets.UTF_8));
            if (info.getLong("code") <= code(c.getPackageManager().getPackageInfo(c.getPackageName(), 0))) { file(c).delete(); return ""; }
            String version = info.getString("version"), sha = info.getString("sha256");
            if (!file(c).exists() || !sha.equals(sha(file(c)))) {
                URL url = new URL(info.getString("url"));
                if (!"https".equals(url.getProtocol()) || !App.HOST.equals(url.getHost())) throw new IOException("address");
                byte[] apk = read(c, url.toString(), "update.apk", 60000000);
                try (OutputStream out = new FileOutputStream(file(c))) { out.write(apk); }
                if (!sha.equals(sha(file(c)))) { file(c).delete(); throw new IOException("content"); }
            }
            if (!genuine(c)) { file(c).delete(); throw new IOException("signature"); }
            return version;
        } catch (JSONException | GeneralSecurityException | PackageManager.NameNotFoundException e) { throw new IOException(e); }
    }

    private static byte[] read(Context c, String address, String testFile, int max) throws IOException {
        InputStream in;
        HttpURLConnection h = null;
        if (test(c)) in = new FileInputStream(new File(c.getFilesDir(), testFile));
        else {
            h = (HttpURLConnection) new URL(address).openConnection();
            h.setConnectTimeout(15000);
            h.setReadTimeout(30000);
            h.setUseCaches(false);
            h.setInstanceFollowRedirects(false);
            if (h.getResponseCode() != 200) throw new IOException("answer " + h.getResponseCode());
            in = h.getInputStream();
        }
        try (InputStream s = in) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] b = new byte[32768];
            for (int n; (n = s.read(b)) > 0;) { out.write(b, 0, n); if (out.size() > max) throw new IOException("size"); }
            return out.toByteArray();
        } finally { if (h != null) h.disconnect(); }
    }

    private static String sha(File f) throws IOException, GeneralSecurityException {
        MessageDigest d = MessageDigest.getInstance("SHA-256");
        try (InputStream in = new FileInputStream(f)) { byte[] b = new byte[32768]; for (int n; (n = in.read(b)) > 0;) d.update(b, 0, n); }
        StringBuilder s = new StringBuilder();
        for (byte x : d.digest()) s.append(String.format("%02x", x));
        return s.toString();
    }

    @SuppressWarnings("deprecation")
    private static long code(PackageInfo p) { return Build.VERSION.SDK_INT >= 28 ? p.getLongVersionCode() : p.versionCode; }

    @SuppressWarnings("deprecation")
    private static Set<Signature> signers(PackageInfo p) {
        Signature[] s = Build.VERSION.SDK_INT >= 28 ? (p.signingInfo == null ? null : p.signingInfo.getApkContentsSigners()) : p.signatures;
        return s == null ? new HashSet<>() : new HashSet<>(Arrays.asList(s));
    }

    @SuppressWarnings("deprecation")
    private static boolean genuine(Context c) throws PackageManager.NameNotFoundException {
        PackageManager m = c.getPackageManager();
        int flag = Build.VERSION.SDK_INT >= 28 ? PackageManager.GET_SIGNING_CERTIFICATES : PackageManager.GET_SIGNATURES;
        PackageInfo mine = m.getPackageInfo(c.getPackageName(), flag), other = m.getPackageArchiveInfo(file(c).getPath(), flag);
        return other != null && mine.packageName.equals(other.packageName) && code(other) > code(mine) && !signers(mine).isEmpty() && signers(mine).equals(signers(other));
    }

    /** On Android 8 and later the owner of the phone allows it once for this app. */
    static boolean allowed(Context c) { return Build.VERSION.SDK_INT < 26 || c.getPackageManager().canRequestPackageInstalls(); }

    /** The answer comes to Result: the phone may want to ask first. */
    static synchronized void install(Context c) throws IOException {
        PackageInstaller installer = c.getPackageManager().getPackageInstaller();
        for (PackageInstaller.SessionInfo old : installer.getMySessions()) try { installer.abandonSession(old.getSessionId()); } catch (RuntimeException e) { /* finished */ }
        PackageInstaller.SessionParams p = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
        p.setAppPackageName(c.getPackageName());
        if (Build.VERSION.SDK_INT >= 31) p.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED);
        int id = installer.createSession(p);
        try (PackageInstaller.Session s = installer.openSession(id)) {
            try (OutputStream out = s.openWrite("hubby", 0, file(c).length()); InputStream in = new FileInputStream(file(c))) {
                byte[] b = new byte[32768];
                for (int n; (n = in.read(b)) > 0;) out.write(b, 0, n);
                s.fsync(out);
            }
            int flags = PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0); // the system adds its answer
            s.commit(PendingIntent.getBroadcast(c, id, new Intent(c, Result.class), flags).getIntentSender());
        }
    }

    /** From the half-hourly job, when nobody looks at the app. */
    static void background(Context c) {
        long last = c.getSharedPreferences("app", 0).getLong("checked", 0), now = System.currentTimeMillis();
        if (!test(c) && now > last && now - last < PAUSE) return;
        try {
            String version = fetch(c);
            // before Android 12 the phone always asks: the page offers the button at the next start
            if (!version.isEmpty() && Build.VERSION.SDK_INT >= 31 && allowed(c) && !MainActivity.visible) install(c);
        } catch (IOException | RuntimeException e) { android.util.Log.w("Hubby", "update: " + e); }
    }

    @SuppressWarnings("deprecation")
    private static void note(Context c, int words, Intent tap) {
        PendingIntent open = PendingIntent.getActivity(c, 1, tap, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        Notification.Builder b = Build.VERSION.SDK_INT >= 26 ? new Notification.Builder(c, Reminders.QUIET) : new Notification.Builder(c);
        c.getSystemService(NotificationManager.class).notify("update", 2, b.setSmallIcon(R.drawable.bell).setColor(0xffe8447a)
            .setContentTitle(c.getString(words)).setContentIntent(open).setAutoCancel(true).build());
    }

    /** The app closes while it is being replaced: whoever pressed the button is told that it is done. */
    static void replaced(Context c) {
        file(c).delete();
        android.content.SharedPreferences p = c.getSharedPreferences("app", 0);
        c.getSystemService(NotificationManager.class).cancel("update", 2);
        if (!p.getBoolean("byHand", false)) return;
        p.edit().remove("byHand").commit();
        note(c, R.string.updated, new Intent(c, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
    }

    public static final class Result extends BroadcastReceiver {
        @SuppressWarnings("deprecation")
        @Override public void onReceive(Context c, Intent i) {
            int status = i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
            android.util.Log.i("Hubby", "update status " + status + " " + i.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE));
            if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
                Intent ask = i.getParcelableExtra(Intent.EXTRA_INTENT);
                if (ask == null) return;
                ask.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                if (MainActivity.visible) { c.startActivity(ask); return; }
                note(c, R.string.update_ready, ask);
            } else if (status != PackageInstaller.STATUS_SUCCESS && status != PackageInstaller.STATUS_FAILURE_ABORTED) MainActivity.tell("failed", "");
        }
    }
}
