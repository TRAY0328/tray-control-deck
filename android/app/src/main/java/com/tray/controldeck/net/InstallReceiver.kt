package com.tray.controldeck.net

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.Build
import com.tray.controldeck.MainActivity

/**
 * v2.1.1: after the Android installer replaces the package, MY_PACKAGE_REPLACED arrives here and the app opens itself
 * again instead of leaving the user on the home screen.
 *
 * Android 10 and later may drop a background activity start that comes from a broadcast. That is OS policy and the app
 * cannot override it, so a notification is posted as well: if the launch is blocked, the user taps it (or the icon) and
 * lands in the same place. Either way the new version is already installed.
 */
class InstallReceiver : BroadcastReceiver() {
    companion object {
        const val CHANNEL = "tray-deck-update"
    }

    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Intent.ACTION_MY_PACKAGE_REPLACED && intent.action != Intent.ACTION_PACKAGE_REPLACED) return
        val launch = Intent(context, MainActivity::class.java).apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_REORDER_TO_FRONT)
            putExtra("restartedAfterUpdate", true)
        }
        try { context.startActivity(launch) } catch (_: Exception) { }
        notifyRelaunch(context, launch)
    }

    private fun notifyRelaunch(context: Context, launch: Intent) {
        try {
            val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            if (Build.VERSION.SDK_INT >= 26) nm.createNotificationChannel(NotificationChannel(CHANNEL, "TRAY Control Deck", NotificationManager.IMPORTANCE_DEFAULT))
            val flags = PendingIntent.FLAG_UPDATE_CURRENT or (if (Build.VERSION.SDK_INT >= 23) PendingIntent.FLAG_IMMUTABLE else 0)
            val tap = PendingIntent.getActivity(context, 4711, launch, flags)
            val builder = if (Build.VERSION.SDK_INT >= 26) android.app.Notification.Builder(context, CHANNEL) else @Suppress("DEPRECATION") android.app.Notification.Builder(context)
            val n = builder.setSmallIcon(android.R.drawable.stat_sys_download_done)
                .setContentTitle(context.getString(context.applicationInfo.labelRes))
                .setContentText(com.tray.controldeck.protocol.Ui.t("업데이트가 설치되었습니다 — 눌러서 다시 열기"))
                .setContentIntent(tap).setAutoCancel(true).build()
            nm.notify(4711, n)
        } catch (_: Exception) { }
    }
}
