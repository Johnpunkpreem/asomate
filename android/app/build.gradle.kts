import java.util.Properties

plugins {
    id("com.android.application") version "9.2.1"
}

// Con -PfirmaPublica se firma con la clave definitiva (privado/firma, no se sube a GitHub).
val firmaPublica = providers.gradleProperty("firmaPublica").isPresent

android {
    namespace = "local.camaraj7"
    compileSdk {
        version = release(36) { minorApiLevel = 1 }
    }

    defaultConfig {
        // El publicado lleva nombre propio; el de siempre conserva los datos de los telefonos que ya lo usan.
        applicationId = if (firmaPublica) "io.github.johnpunkpreem.asomate" else "local.camaraj7"
        minSdk = 27
        targetSdk = 30
        versionCode = 31
        versionName = "1.24"
    }

    signingConfigs {
        if (firmaPublica) {
            create("publica") {
                val carpeta = rootDir.resolve("../privado/firma")
                val datos = Properties().apply {
                    carpeta.resolve("firma.properties").inputStream().use { load(it) }
                }
                storeFile = carpeta.resolve(datos.getProperty("archivo"))
                storePassword = datos.getProperty("clave")
                keyAlias = datos.getProperty("alias")
                keyPassword = datos.getProperty("clave")
            }
        }
    }

    buildTypes {
        release {
            // Uso personal: se firma con la clave de depuracion de esta PC,
            // pero sin ser "debuggable" para que adb no pueda leer la clave guardada.
            signingConfig = signingConfigs.getByName(if (firmaPublica) "publica" else "debug")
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
    implementation("androidx.media3:media3-exoplayer:1.11.2")
    implementation("androidx.media3:media3-exoplayer-rtsp:1.11.2")
    // Solo para leer el QR de Asomate Webcam; trabaja dentro del telefono, sin Internet.
    implementation("com.google.zxing:core:3.5.3")
    constraints {
        // Media3 pide la 33.3.1, que tiene el fallo GHSA-xxph-c9ww-hj94.
        implementation("com.google.guava:guava:33.7.2-android")
    }
}
