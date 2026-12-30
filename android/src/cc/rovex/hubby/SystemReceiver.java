package cc.rovex.hubby;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** Alarms do not survive a restart of the phone or an update of the app; another time zone moves them. */
public class SystemReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        Reminders.deliver(c);
        if (Intent.ACTION_MY_PACKAGE_REPLACED.equals(i.getAction())) Updater.replaced(c);
        SyncJob.now(c, "", "");
    }
}
