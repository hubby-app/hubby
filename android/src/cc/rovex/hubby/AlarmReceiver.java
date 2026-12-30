package cc.rovex.hubby;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** The alarm clock rang, or a button of a notification was pressed. */
public class AlarmReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        String what = i.getStringExtra("what"), id = i.getStringExtra("id");
        if (what == null || id == null) { Reminders.deliver(c); return; }
        Reminders.forget(c, id);
        SyncJob.now(c, what, id);
    }
}
