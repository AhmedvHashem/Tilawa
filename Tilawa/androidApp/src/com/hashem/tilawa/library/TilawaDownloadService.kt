package com.hashem.tilawa.library

import android.app.Notification
import android.app.PendingIntent
import android.content.Intent
import androidx.annotation.OptIn
import androidx.core.app.NotificationCompat
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.offline.Download
import androidx.media3.exoplayer.offline.DownloadManager
import androidx.media3.exoplayer.offline.DownloadService
import androidx.media3.exoplayer.scheduler.Requirements
import androidx.media3.exoplayer.scheduler.Scheduler
import com.hashem.tilawa.MainActivity
import com.hashem.tilawa.R
import com.hashem.tilawa.app.TilawaApplication

/** Keeps Tilawa alive while surahs transfer, with one ongoing notification for the batch. */
@OptIn(UnstableApi::class)
class TilawaDownloadService : DownloadService(
    NOTIFICATION_ID,
    DEFAULT_FOREGROUND_NOTIFICATION_UPDATE_INTERVAL,
    CHANNEL_ID,
    R.string.downloads_title,
    0,
) {
    private val downloads: Downloads
        get() = (application as TilawaApplication).dependencies.downloads

    override fun getDownloadManager(): DownloadManager = downloads.manager

    // ponytail: no scheduler, so a transfer waiting for Wi-Fi carries on only while the app's
    // process lives, or when it is next opened. WorkManagerScheduler if overnight waits matter.
    override fun getScheduler(): Scheduler? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_PAUSE -> downloads.pause(downloads.transferKeys())
            ACTION_CANCEL -> downloads.cancel(downloadManager.currentDownloads.moving().mapNotNull { DownloadPaths.key(it.request.id) })
        }
        return super.onStartCommand(intent, flags, startId)
    }

    override fun getForegroundNotification(downloads: MutableList<Download>, notMetRequirements: Int): Notification {
        val running = downloads.filter { it.state == Download.STATE_DOWNLOADING }
        val sized = running.filter { it.contentLength > 0 }
        val percent = if (sized.isEmpty()) 0 else (sized.sumOf { it.bytesDownloaded } * 100 / sized.sumOf { it.contentLength }).toInt()
        val moving = downloads.moving().size
        val title = when {
            // Without any network, not only without Wi-Fi.
            notMetRequirements and Requirements.NETWORK != 0 -> getString(R.string.download_state_waiting_connection)
            notMetRequirements != 0 -> getString(R.string.download_waiting_wifi)
            else -> resources.getQuantityString(R.plurals.download_notification_title, moving, moving)
        }
        val open = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java).apply { flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentTitle(title)
            .setContentIntent(open)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setProgress(100, percent, sized.isEmpty())
            .addAction(0, getString(R.string.download_pause), command(ACTION_PAUSE, 1))
            .addAction(0, getString(R.string.action_cancel), command(ACTION_CANCEL, 2))
            .build()
    }

    /** What the title counts and Cancel discards. Paused and blocked transfers are listed too, but nothing is happening to them. */
    private fun List<Download>.moving(): List<Download> =
        filter { it.state != Download.STATE_STOPPED && it.state != Download.STATE_REMOVING }

    private fun command(action: String, code: Int): PendingIntent = PendingIntent.getService(
        this,
        code,
        Intent(this, TilawaDownloadService::class.java).setAction(action),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
    )

    private companion object {
        const val NOTIFICATION_ID = 0x7D1
        const val CHANNEL_ID = "downloads"
        const val ACTION_PAUSE = "com.hashem.tilawa.downloads.PAUSE"
        const val ACTION_CANCEL = "com.hashem.tilawa.downloads.CANCEL"
    }
}
