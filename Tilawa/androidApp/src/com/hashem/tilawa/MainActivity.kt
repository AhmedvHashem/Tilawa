package com.hashem.tilawa

import android.content.Intent
import android.os.Bundle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import com.hashem.tilawa.app.TilawaApplication
import com.hashem.tilawa.shell.AppRouter
import com.hashem.tilawa.shell.TilawaRoot

class MainShellViewModel : ViewModel() {
    val router = AppRouter()
}

class MainActivity : AppCompatActivity() {

    private lateinit var shellViewModel: MainShellViewModel

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()

        shellViewModel = ViewModelProvider(this)[MainShellViewModel::class.java]
        if (savedInstanceState == null) {
            handleIntent(intent)
        }

        val dependencies = (application as TilawaApplication).dependencies
        setContent {
            TilawaRoot(
                dependencies = dependencies,
                router = shellViewModel.router,
            )
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIntent(intent)
    }

    override fun onResume() {
        super.onResume()
        (application as TilawaApplication).dependencies.downloads.appOpened()
    }

    override fun onStop() {
        super.onStop()
        (application as TilawaApplication).dependencies.nowPlaying.saveSessionAndFlush()
    }

    private fun handleIntent(intent: Intent?) {
        if (intent?.getBooleanExtra(EXTRA_OPEN_NOW_PLAYING, false) == true) {
            intent.removeExtra(EXTRA_OPEN_NOW_PLAYING)
            shellViewModel.router.expandNowPlaying()
        }
    }

    companion object {
        const val EXTRA_OPEN_NOW_PLAYING = "com.hashem.tilawa.extra.OPEN_NOW_PLAYING"
    }
}
