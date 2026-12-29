# Keep SnapCam serialization models and networking packets intact if R8 is enabled later.
-keepattributes *Annotation*, InnerClasses
-dontnote kotlinx.serialization.AnnotationsKt
-keepclassmembers class kotlinx.serialization.json.** {
    *** Companion;
}
-keep,includedescriptorclasses class com.snapcam.app.data.model.** { *; }
-keepclasseswithmembers class com.snapcam.app.data.model.** {
    kotlinx.serialization.KSerializer serializer(...);
}
-keep class com.google.zxing.** { *; }
