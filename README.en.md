# Asómate

[Español](README.md) · **English**

![Asómate: your security camera, live, the moment it detects a person](imagenes/portada-en.png)

*Asómate* is Spanish for "take a peek".

Shows your security camera live when it detects a person. There is a version for Android and one for Windows.
It is, for example, a good use for an old phone.

- Listens to the camera's alerts inside the local network (ONVIF) and opens the video (RTSP).
- The video closes by itself when the time is over. To close it sooner, tap it once on the phone or click it on the PC.
- On the PC, hold the click and drag to move the video; drag its edges to resize it. Its place is remembered.
- The Android and Windows apps store the camera password encrypted.
- No accounts, ads or servers: see [Privacy](PRIVACIDAD.md#english).
- In Spanish, English, Portuguese, French, Italian and German. The guides and the Linux version are not in all of them.
- Several cameras at once: the picture splits into tiles, one per camera. The phone shows up to 4. Windows shows up to 8 in two windows of 4, and a button makes them full screen.
- Camera search on the network and a warning if one loses its connection.
- On Android, also an alert history and a [Work mode](#work-mode-on-the-phone), so the video does not interrupt what you are doing.
- Also on Android, a [Watch mode](#watch-mode-on-the-phone): the small video stays in view until you close it.

## Which one do I need?

| | App | What it is for | Where it goes |
| --- | --- | --- | --- |
| <img src="iconos/asomate.png" width="56" alt="Orange character peeking out"> | **Asómate** | Watch my cameras | Phone with Android 8.1 or later, or Windows PC |
| <img src="iconos/asomate-webcam.png" width="56" alt="Blue webcam peeking out"> | **Asómate Webcam** | Turn a PC and its webcam into a camera | Windows PC |
| <img src="iconos/asomate-webcam-linux.png" width="56" alt="Blue webcam on a green board with code"> | **Asómate Webcam for Linux** | The same, without a window: it is run with commands | Linux PC or 64-bit Raspberry Pi |

The orange one watches and the blue ones are the camera. If you already have a security camera, you only need the orange one.
The Linux one was tested with a recorded video, not yet on a real Raspberry Pi.

## Downloads

| Download | Purpose |
| --- | --- |
| [Asomate-Android.apk](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Android.apk) | See your cameras on a phone with Android 8.1 or later |
| [Asomate-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Windows.zip) | See your cameras on a Windows PC; needs 64-bit VLC |
| [Asomate-Webcam-Windows.zip](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Windows.zip) | Turn a Windows PC and its webcam into a camera |
| [Asomate-Webcam-Linux.tar.gz](https://github.com/Johnpunkpreem/asomate/releases/latest/download/Asomate-Webcam-Linux.tar.gz) | The same on 64-bit Linux or Raspberry Pi; install with `sudo sh instalar.sh` |

Windows and Android may warn about an unknown source: the apps are not in their stores and the Windows programs are not signed.
[All versions and checksums](https://github.com/Johnpunkpreem/asomate/releases/latest). You can also [build them](#building).

## Adding a camera

The webcam is added with a QR code, with nothing to type. A Tapo or any other camera needs its username and password:
[how to get them](GUIA-CAMARAS.md#english).

## Tested cameras

Tested with a Tapo C217 camera. Generic ONVIF cameras are also supported (experimental): the app finds the port and asks the
camera for its video address. If the camera cannot tell people apart, turn on "Alert on any movement". It has not been tested
with a real generic camera yet.

> **Independent project.** Asómate is not made, sponsored or endorsed by TP-Link or any other camera maker. Tapo is a trademark
> of TP-Link and is named here only to show which cameras the app works with. All other trademarks belong to their owners.

## On an Android phone

The app alerts you and shows the video on the phone. It has two modes, depending on how you use it.

<img src="imagenes/app-android-en.png" width="360" alt="Asómate home screen on Android with two cameras, Front door and Backyard">

*The Android app, with sample cameras.*

### Work mode on the phone

For people who use Asómate on their everyday phone. When it is on and you are using the phone, the alert
appears in a corner, on top of the other app, and you can keep typing or watching a video.

<img src="imagenes/modo-trabajo-en.png" width="360" alt="Work mode settings: icon only or small video, corner and video size">

- Choose just an icon or a small video, which corner it uses and its size.
- Drag it with your finger to move it: it stays where you drop it, also for the next alerts. To go back to a corner, choose it in the settings.
- Tap the icon to grow it into a video; tap the video to shrink it to an icon. The X closes it, and that camera stays out of the corner for the video seconds you chose.
- With several cameras, you choose the main one, which appears as a video. The others appear as an icon.
- With the screen off or locked, the video opens full screen, as always.
- It needs the permission to appear on top of other apps. Android may hide the small window on some system screens.

### Watch mode on the phone

To watch a camera all the time while you use other apps, without waiting for an alert. In Asómate's permanent notification,
tap **Watch mode** (you may have to expand it). The small video of the main camera stays in the corner, with no time limit.

- To close it, tap the video, the X or **Stop watching** in the notification.
- If another camera has an alert, it appears as an icon next to it.
- You can drag it to move it too. It uses the place, size and main camera of Work mode, even if that mode is off.
- The screen does not turn off by itself while you watch, which uses more battery: for many hours, keep the charger plugged in. If you turn it off with the button, the video comes back when you unlock.
- It needs the permission to appear on top of other apps and at least one camera with its switch on.

**Android 13 or later:** when you install Asómate, allow its notifications. Without that permission you will not see the notification with this button
or the warning that a camera lost its connection. You can change it in the phone settings: Apps → Asómate → Notifications.

### Which phone to use

The best choice is **an old phone you no longer use**, plugged in and left somewhere visible: every alert turns the screen on
and shows the video, which is annoying on your everyday phone. Do not use one with a swollen battery.

Asómate is tested on a modest phone, a 2015 Samsung Galaxy J7:

| | |
| --- | --- |
| Model | Galaxy J7 2015 (SM-J700M) |
| System | Android 11 (crDroid 7.39, installed separately; not the factory one) |
| RAM | 1.5 GB |
| Processor | 1.5 GHz |
| Screen | 1280x720 |

- The video usually appears between half a second and two seconds after the alert.
- With two cameras at once it runs smoothly, at about 14 frames per second each, and the app uses about 40 MB of memory.

A more powerful phone should do as well or better, although no other real phones have been tested yet. It needs Android 8.1 or
later: a 2015 J7 with its factory system will not work. Also turn off battery saving for Asómate; otherwise some phones close it.

## On a Windows PC

Asómate stays next to the clock. When a camera sends an alert, the video appears on top of whatever you are doing, in the corner
you choose. With several cameras, each one gets a tile.

<img src="imagenes/pc-video-en.png" width="640" alt="Four cameras at once on the PC: Entrance, Yard, Garage and Shop">

<img src="imagenes/pc-ajustes-en.png" width="640" alt="Asómate settings on Windows: camera, seconds of video, where it appears and monitor">

*Asómate on Windows, with sample cameras and drawn scenes.*

### Improve the picture with Nítido

Is the camera video blurry or noisy? [Nítido](https://github.com/Johnpunkpreem/nitido/blob/main/README.en.md) is another open-source program by the same author that
improves it live: better upscaling, more sharpness and optional noise reduction. It is optional, Windows only, and recognizes
Asómate with nothing to set up.

1. Download [Nitido-Windows.zip](https://github.com/Johnpunkpreem/nitido/releases/latest/download/Nitido-Windows.zip) and open `Nitido.exe`.
2. When Asómate shows a video, Nítido improves it automatically. At night, try raising **Reduce noise**.

It works with up to 4 cameras at once; if Asómate opens a second window, that one looks normal. It does not add detail the camera
did not capture.

### Several cameras: what PC you need

The more cameras are shown at once, the harder the PC and the network work. On a powerful PC, eight simulated cameras (1280x720,
15 frames per second) used about 22% of one processor core, some 520 MB of memory and part of the graphics card.

**On a modest PC, or with higher-resolution cameras, it can use quite a lot more**, and that has not been measured yet.
Before using it in a business, try it on that PC with every camera open. If it is slow, turn off "High quality" on each camera.

## No security camera? Asómate Webcam

The cheapest option: a Windows PC and a webcam act as the camera, and an old phone shows the video when someone arrives.
Step by step: [Asómate Webcam guide](webcam/GUIA.md#english).

<img src="imagenes/webcam-en.png" width="640" alt="Asómate Webcam window: the webcam picture with the person detected tag and the button to connect a phone">

*Asómate Webcam, with a drawn scene.*

## Folders

Each part uses a different language: the apps are Java (Android) and C# (Windows), and the webcam part is Rust.

| Folder | Contents |
| --- | --- |
| `android/` | App for Android 8.1 or later (Java, Media3) |
| `pc/` | Program for Windows (C#, .NET Framework 4); needs 64-bit VLC to show the video |
| `webcam/` | Turns a webcam into a network camera with person detection (Rust) |
| `webcam/ventana/` | Asómate Webcam for Windows: the window and the QR code (C#); it carries the Rust program inside |

## Building

- **Android:** needs the Android SDK, the Java bundled with Android Studio and Gradle 9.4.1:
  `gradle -p android :app:assembleRelease`
- **Windows:** `powershell -ExecutionPolicy Bypass -File pc\build.ps1`
- **Webcam:** needs Rust and a C++ compiler. With a window, for Windows:
  `powershell -ExecutionPolicy Bypass -File webcam\compilar-ventana.ps1`. Command line only:
  `cargo build --release --manifest-path webcam/Cargo.toml`

The command-line webcam version stores its own password unencrypted in `ajustes.txt`: do not share that file.
The version with a window stores it encrypted.

The webcam version uses Megvii's YOLOX-nano model (Apache 2.0 license, in `webcam/modelo/`).

## Support the project

Asómate is free and has no ads. If you find it useful, you can [buy me a coffee on Ko-fi](https://ko-fi.com/johnpunkpreem) to help me create more apps.
Giving [this project](https://github.com/Johnpunkpreem/asomate) a star also helps, and costs nothing.

## License

[MIT](LICENSE). Third-party components: [LICENCIAS.md](LICENCIAS.md) (in Spanish).
