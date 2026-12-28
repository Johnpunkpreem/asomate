plugins {
    id("com.android.application") version "9.2.1"
}

android {
    namespace = "local.camaraj7"
    compileSdk {
        version = release(36) { minorApiLevel = 1 }
    }

    defaultConfig {
        applicationId = "local.camaraj7"
        minSdk = 27
        targetSdk = 30
        versionCode = 9
        versionName = "1.6.1"
    }

    buildTypes {
        release {
            // Uso personal: se firma con la clave de depuracion de esta PC,
            // pero sin ser "debuggable" para que adb no pueda leer la clave guardada.
            signingConfig = signingConfigs.getByName("debug")
            // Quita el codigo y los recursos que no se usan.
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    lint {
        checkReleaseBuilds = false
    }
}

dependencies {
    implementation("androidx.media3:media3-exoplayer:1.8.1")
    implementation("androidx.media3:media3-exoplayer-rtsp:1.8.1")
}
