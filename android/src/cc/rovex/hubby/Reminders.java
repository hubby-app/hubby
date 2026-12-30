package cc.rovex.hubby;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Build;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** The page computes what to show and when; this class keeps the list and lets the system alarm clock deliver it. */
final class Reminders {
    private static final String LOUD = "reminders", SILENT = "reminders-silent";
    static final String QUIET = "updates";
    private static final long LATE = 24 * 3600000L; // the phone was off: older ones are only in the app

    private Reminders() { }

    static void channels(Context c) {
        if (Build.VERSION.SDK_INT < 26) return;
        NotificationManager m = c.getSystemService(NotificationManager.class);
        NotificationChannel loud = new NotificationChannel(LOUD, c.getString(R.string.channel), NotificationManager.IMPORTANCE_HIGH);
        loud.enableVibration(true);
        loud.setVibrationPattern(new long[] {0, 200, 100, 200});
        NotificationChannel silent = new NotificationChannel(SILENT, c.getString(R.string.channel_silent), NotificationManager.IMPORTANCE_HIGH);
        silent.setSound(null, null);
        silent.enableVibration(true);
        m.createNotificationChannel(loud);
        m.createNotificationChannel(silent);
        m.createNotificationChannel(new NotificationChannel(QUIET, c.getString(R.string.channel_updates), NotificationManager.IMPORTANCE_LOW));
    }

    private static SharedPreferences store(Context c) { return c.getSharedPreferences("reminders", Context.MODE_PRIVATE); }

    private static JSONArray list(SharedPreferences p, String name) {
        try { return new JSONArray(p.getString(name, "[]")); } catch (JSONException e) { return new JSONArray(); }
    }

    /** data: {events: [{key, at, id, title, body}], done, snooze, sound} */
    static synchronized void replace(Context c, String data) {
        try {
            JSONObject d = new JSONObject(data);
            store(c).edit().putString("events", d.getJSONArray("events").toString()).putString("done", d.optString("done"))
                .putString("snooze", d.optString("snooze")).putBoolean("sound", d.optBoolean("sound", true)).commit();
        } catch (JSONException e) { return; }
        deliver(c);
    }

    /** Shows what is due and sets the alarm for the next one. */
    static synchronized void deliver(Context c) {
        SharedPreferences p = store(c);
        JSONArray events = list(p, "events"), rest = new JSONArray(), shown = list(p, "shown"), kept = new JSONArray();
        long now = System.currentTimeMillis(), next = Long.MAX_VALUE;
        List<String> seen = new ArrayList<>();
        for (int i = 0; i < shown.length(); i++) {
            JSONObject s = shown.optJSONObject(i);
            if (s == null || s.optLong("at") < now - 2 * LATE) continue;
            seen.add(s.optString("key"));
            kept.put(s);
        }
        for (int i = 0; i < events.length(); i++) {
            JSONObject e = events.optJSONObject(i);
            if (e == null || seen.contains(e.optString("key"))) continue;
            long at = e.optLong("at");
            if (at > now + 500) { rest.put(e); next = Math.min(next, at); continue; }
            if (at > now - LATE) show(c, e.optString("title"), e.optString("body"), e.optString("id"));
            try { kept.put(new JSONObject().put("key", e.optString("key")).put("at", at)); } catch (JSONException x) { /* never */ }
        }
        p.edit().putString("events", rest.toString()).putString("shown", kept.toString()).commit();

        AlarmManager alarms = c.getSystemService(AlarmManager.class);
        PendingIntent ring = PendingIntent.getBroadcast(c, 0, new Intent(c, AlarmReceiver.class).setAction("ring"), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        if (next == Long.MAX_VALUE) { alarms.cancel(ring); return; }
        boolean exact = Build.VERSION.SDK_INT < 31 || alarms.canScheduleExactAlarms();
        if (exact) alarms.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, next, ring);
        else alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, next, ring);
    }

    /** A button was pressed: nothing more about this reminder until the page has counted anew. */
    static synchronized void forget(Context c, String id) {
        SharedPreferences p = store(c);
        JSONArray events = list(p, "events"), rest = new JSONArray();
        for (int i = 0; i < events.length(); i++) if (!id.equals(events.optJSONObject(i).optString("id"))) rest.put(events.optJSONObject(i));
        p.edit().putString("events", rest.toString()).commit();
        c.getSystemService(NotificationManager.class).cancel(id, 1);
        deliver(c);
    }

    static void show(Context c, String title, String body, String id) {
        SharedPreferences p = store(c);
        boolean sound = p.getBoolean("sound", true);
        Notification.Builder b;
        if (Build.VERSION.SDK_INT >= 26) b = new Notification.Builder(c, sound ? LOUD : SILENT);
        else b = new Notification.Builder(c).setPriority(Notification.PRIORITY_MAX).setVibrate(new long[] {0, 200, 100, 200})
            .setDefaults(sound ? Notification.DEFAULT_SOUND | Notification.DEFAULT_LIGHTS : Notification.DEFAULT_LIGHTS);
        b.setSmallIcon(R.drawable.bell).setColor(0xffe8447a).setContentTitle(title).setContentText(body)
            .setStyle(new Notification.BigTextStyle().bigText(body)).setAutoCancel(true).setCategory(Notification.CATEGORY_REMINDER)
            .setVisibility(Notification.VISIBILITY_PRIVATE).setContentIntent(open(c, id));
        if (!id.isEmpty()) {
            b.addAction(button(c, "done", id, p.getString("done", "")));
            b.addAction(button(c, "snooze", id, p.getString("snooze", "")));
        }
        c.getSystemService(NotificationManager.class).notify(id.isEmpty() ? "hubby" : id, 1, b.build());
    }

    private static PendingIntent open(Context c, String id) {
        Intent i = new Intent(c, MainActivity.class).setAction("open:" + id).putExtra("id", id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        return PendingIntent.getActivity(c, 0, i, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static Notification.Action button(Context c, String what, String id, String title) {
        Intent i = new Intent(c, AlarmReceiver.class).setAction(what + ":" + id).putExtra("what", what).putExtra("id", id);
        PendingIntent p = PendingIntent.getBroadcast(c, 0, i, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Action.Builder(null, title, p).build();
    }
}
