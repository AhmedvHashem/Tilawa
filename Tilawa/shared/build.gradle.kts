import io.github.xxfast.kotlin.native.nuget.NugetExtension
import org.jetbrains.kotlin.gradle.dsl.JvmTarget
import org.jetbrains.kotlin.gradle.swiftexport.ExperimentalSwiftExportDsl

plugins {
    alias(libs.plugins.android.multiplatform.library)
    alias(libs.plugins.kotlin.multiplatform)
    alias(libs.plugins.kotlin.serialization)
}

// Durable library state is a serialized document on kotlinx-io, not SQL.
// SQLDelight's native driver links -lsqlite3 through SQLiter, so the mingwX64
// target only links on a Windows host. kotlinx-io publishes every target we
// build and needs no system library. Decision and evidence: .ai/TECH.md, T2.

kotlin {
    android {
        namespace = "com.hashem.tilawa.shared"
        compileSdk = libs.versions.android.compile.get().toInt()
        minSdk = libs.versions.android.min.get().toInt()

        compilerOptions {
            jvmTarget = JvmTarget.JVM_11
        }

        androidResources {
            enable = true
        }
    }

    iosArm64()
    iosSimulatorArm64()
    macosArm64()

    export {
        @OptIn(ExperimentalSwiftExportDsl::class)
        swift {
            moduleName = "Shared"
            rootPackage = "com.hashem.tilawa"
            xcodeIntegration()
            swiftPackageIntegration {
                outputDirectory = layout.buildDirectory.dir("SwiftPackage")
            }
        }
    }

    linuxX64 {
        binaries.sharedLib {
            // Drop unused native dependencies, including the legacy libcrypt.so.1 absent from GNOME 49.
            // Keep the bundled Curl/OpenSSL symbols private when the host loads its own TLS stack.
            linkerOpts("--as-needed", "--exclude-libs=ALL")
        }
    }

    mingwX64().binaries.sharedLib()

    applyDefaultHierarchyTemplate()

    sourceSets {
        commonMain.dependencies {
            implementation(libs.kotlin.coroutines.core)
            implementation(libs.kotlin.serialization)
            implementation(libs.kotlin.datetime)
            implementation(libs.ktor.client.core)
            implementation(libs.ktor.client.content.negotiation)
            implementation(libs.ktor.serialization.kotlinx.json)
            implementation(libs.kotlin.io.core)
        }
        commonTest.dependencies {
            implementation(libs.testing.kotlin)
            implementation(libs.testing.kotlin.coroutines)
            implementation(libs.ktor.client.mock)
            implementation(libs.ktor.client.content.negotiation)
            implementation(libs.ktor.serialization.kotlinx.json)
        }
        androidMain.dependencies {
            implementation(libs.ktor.client.okhttp)
            implementation(libs.androidx.startup.runtime)
        }
        appleMain.dependencies {
            implementation(libs.ktor.client.darwin)
        }
        mingwX64Main.dependencies {
            implementation(libs.ktor.client.winhttp)
        }
        linuxX64Main.dependencies {
            implementation(libs.ktor.client.curl)
        }
    }
}

// NuGet registers C# bridge sources on every native target. Swift Export
// would expose those entry points and emit duplicate Swift declarations.
if (System.getProperty("os.name") != "Mac OS X") {
    pluginManager.apply(libs.plugins.kotlin.native.nuget.get().pluginId)
    extensions.configure<NugetExtension> {
        publish {
            packageId = "Tilawa.Core"
            version = "0.2.0"
            authors = "Tilawa"
            description = "Tilawa shared Quran catalog and playback-domain core"
            rootPackage = "com.hashem.tilawa"
            include("com.hashem.tilawa.api")
            include("com.hashem.tilawa.domain.model")
        }
    }
}
