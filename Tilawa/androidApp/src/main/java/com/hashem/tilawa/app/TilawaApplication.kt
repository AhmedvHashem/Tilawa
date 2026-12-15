package com.hashem.tilawa.app

import android.app.Application

class TilawaApplication : Application() {
    val dependencies: AppDependencies by lazy { AppDependencies(this) }
}
