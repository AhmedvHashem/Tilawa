import org.jetbrains.kotlin.gradle.dsl.JvmTarget

plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
}

kotlin {
    compilerOptions {
        jvmTarget = JvmTarget.JVM_11
    }
}

android {
    namespace = "com.hashem.tilawa"
    compileSdk = libs.versions.android.compile.get().toInt()

    defaultConfig {
        applicationId = "com.hashem.tilawa"
        minSdk = libs.versions.android.min.get().toInt()
        targetSdk = libs.versions.android.target.get().toInt()
        versionCode = providers.gradleProperty("tilawaVersionCode")
            .orElse(providers.environmentVariable("TILAWA_VERSION_CODE"))
            .map { it.toInt() }
            .orElse(1)
            .get()
        versionName = providers.gradleProperty("tilawaVersionName")
            .orElse(providers.environmentVariable("TILAWA_VERSION_NAME"))
            .orElse("0.2.0")
            .get()
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"

        val sentryDsn = providers.gradleProperty("sentryDsn")
            .orElse(providers.environmentVariable("SENTRY_DSN_ANDROID"))
            .orElse("")
            .get()
            .replace("\"", "\\\"")
        buildConfigField("String", "SENTRY_DSN", "\"$sentryDsn\"")
    }
    signingConfigs {
        val storeFilePath = providers.gradleProperty("releaseStoreFile")
            .orElse(providers.environmentVariable("RELEASE_STORE_FILE"))
            .orNull
        if (!storeFilePath.isNullOrBlank()) {
            create("release") {
                storeFile = file(storeFilePath)
                storePassword = providers.gradleProperty("releaseStorePassword")
                    .orElse(providers.environmentVariable("RELEASE_STORE_PASSWORD"))
                    .orNull
                keyAlias = providers.gradleProperty("releaseKeyAlias")
                    .orElse(providers.environmentVariable("RELEASE_KEY_ALIAS"))
                    .orNull
                keyPassword = providers.gradleProperty("releaseKeyPassword")
                    .orElse(providers.environmentVariable("RELEASE_KEY_PASSWORD"))
                    .orNull
            }
        }
    }
    buildFeatures {
        buildConfig = true
    }
    testOptions {
        unitTests.isReturnDefaultValues = true
    }
    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            signingConfigs.findByName("release")?.let { signingConfig = it }
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_11
        targetCompatibility = JavaVersion.VERSION_11
    }
}

dependencies {
    implementation(projects.shared)

    implementation(libs.kotlin.serialization)
    implementation(libs.kotlin.datetime)
    implementation(libs.kotlin.coroutines)

    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.lifecycle.runtime.ktx)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(libs.androidx.lifecycle.runtime.compose)

    // Android View
    implementation(libs.androidx.activity)
    implementation(libs.androidx.appcompat)
    implementation(libs.material)

    // Android Compose
    implementation(libs.androidx.activity.compose)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.ui)
    implementation(libs.androidx.ui.graphics)
    implementation(libs.androidx.ui.tooling.preview)
    implementation(libs.androidx.material3)
    implementation(libs.androidx.material3.adaptive.navigation.suite)
    implementation(libs.androidx.material.icons.core)

    // Media3
    implementation(libs.androidx.media3.exoplayer)
    implementation(libs.androidx.media3.session)

    // Opt-in diagnostics (auto-init disabled in AndroidManifest.xml)
    implementation(libs.sentry.android)

    debugImplementation(platform(libs.androidx.compose.bom))
    debugImplementation(libs.androidx.ui.tooling)
    debugImplementation(libs.testing.androidx.compose.manifest)

    testImplementation(libs.testing.junit)
    testImplementation(libs.testing.kotlin)
    testImplementation(libs.testing.kotlin.coroutines)
    testImplementation(libs.mocking.mockito.core)
    testImplementation(libs.mocking.mockito.kotlin)
    testImplementation(libs.asserting.truth)

    androidTestImplementation(libs.testing.androidx.junit)
    androidTestImplementation(libs.testing.androidx.espresso)
    androidTestImplementation(libs.testing.kotlin)
    androidTestImplementation(libs.testing.kotlin.coroutines)
    androidTestImplementation(libs.asserting.truth)
    androidTestImplementation(platform(libs.androidx.compose.bom))
    androidTestImplementation(libs.testing.androidx.compose.junit4)
}

