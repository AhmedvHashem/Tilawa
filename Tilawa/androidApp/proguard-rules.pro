# Keep source file and line numbers for readable Sentry stack traces with mapping upload.
-keepattributes SourceFile,LineNumberTable
-renamesourcefileattribute SourceFile

# AndroidX Startup initializer instantiated reflectively from manifest metadata.
-keep class com.hashem.tilawa.data.local.TilawaStorageInitializer { *; }

# Keep kotlinx.serialization companions and generated serializers in shared/androidApp models.
-keepattributes *Annotation*, InnerClasses
-dontnote kotlinx.serialization.AnnotationsKt
-keepclassmembers class kotlinx.serialization.json.** {
    *** Companion;
}
-keepclasseswithmembers class kotlinx.serialization.json.** {
    kotlinx.serialization.KSerializer serializer(...);
}
-keep,includedescriptorclasses class com.hashem.tilawa.**$$serializer { *; }
-keepclassmembers class com.hashem.tilawa.** {
    *** Companion;
}
-keepclasseswithmembers class com.hashem.tilawa.** {
    kotlinx.serialization.KSerializer serializer(...);
}
