# 📹 VideoServer
A lightweight C# application for retrieving, processing, and displaying video streams from IP cameras.

## Overview
VideoServer provides a modular framework for connecting to IP cameras, capturing real‑time video streams, performing motion detection, and running object detection using YOLO. Camera types are plugins: each one is a separate DLL that the application picks up from its folder at startup.

## Features
- Connects to IP cameras via HTTP (JPEG / MJPEG), RTSP and HLS (M3U8)
- **ONVIF**: finds cameras in the local network and gets their stream addresses — most modern cameras of any brand
- **Hikvision cameras and recorders**: RTSP, ISAPI MJPEG, snapshots
- **Dahua cameras and recorders**: RTSP, HTTP MJPEG, snapshots (NetSDK in Debug builds)
- **Cameras from a web link**: any page with video, opened like in a browser and captured frame by frame
- Real‑time video stream acquisition, recording to disk
- WinForms interface for monitoring and control
- Closing the window hides the program in the notification area, cameras and recording go on; *Exit* is in the menu of the icon there
- **Camera map** (OpenStreetMap scheme, Esri satellite or hybrid): *Map* in the main menu, a click on a camera opens its video
- **Ukrainian and English interface**, chosen in *Settings* (applied after a restart)
- Modular architecture with clear interface boundaries
- DirectShow support for local video devices
- **Motion detection module for identifying activity in the frame**
- **YOLO-based object detection for recognizing objects in real time** (YOLOv8 runs inside the application via ONNX Runtime, no Python needed)

## Supported cameras
| Plugin | Camera type in the UI | How it connects |
|--------|----------------------|-----------------|
| **Onvif** | ONVIF camera | WS-Discovery search, media profiles, RTSP (LibVLC) or snapshots |
| **IPCamera** | IP camera | Any URL: JPEG, MJPEG, M3U8 / RTSP (LibVLC) |
| **Hikvision** | Hikvision camera | RTSP `/Streaming/Channels/101`, ISAPI MJPEG `httpPreview`, ISAPI snapshot `/picture`; channel and main / sub / third stream |
| **Dahua** | Dahua camera | RTSP `/cam/realmonitor`, HTTP MJPEG `/cgi-bin/mjpg/video.cgi`, snapshot `/cgi-bin/snapshot.cgi`; channel and main / sub stream |
| **WebCamera** | Web camera (link) | Web page in a hidden WebView2, captured 1–25 times a second; optional CSS selector to crop the player |
| **Axis** | Axis web camera | MJPEG |
| **DLink** | D-Link DCS-2102 web camera | JPEG, MJPEG, RTSP (LibVLC) |
| **Panasonic** | Panasonic web camera | JPEG, MJPEG |
| **LocalCapture** | Local Capture Device | DirectShow (USB / built-in cameras) |

Recording, motion detection and YOLO work the same way for every camera type.

### ONVIF camera
ONVIF is the open standard most IP cameras and recorders support (Dahua, Hikvision, Uniview, Reolink, Axis, ...).
**Знайти камери** sends a WS-Discovery probe to the local network and lists the cameras that answer;
**Підключитися** logs in (WS-Security digest with the camera's clock, or HTTP Digest), reads the device model and
the media profiles with their RTSP and snapshot addresses. Pick a profile and RTSP or snapshots; the addresses are
saved with the camera, so starting does not depend on ONVIF calls.
If the camera reports stream addresses with another IP (behind NAT / port forwarding), turn on
*Підставляти IP з адреси*. ONVIF is often disabled by default or needs a separate user in the camera's network settings.

![Add camera: ONVIF (test emulator)](docs/images/add-camera-onvif.png)

### Web camera (link)
Give the address of a page as you would open it in a browser. The page is rendered off screen by
Microsoft Edge WebView2 (the WebView2 Runtime must be installed) and captured at the chosen frame rate.
Options: HTTP login, page size, a CSS selector (e.g. `video` or `#player`) so only that element is in the frame,
and a periodic reload for players that stall.

![Add camera: web camera with live preview](docs/images/add-camera-web.png)

### Dahua
Release builds connect over RTSP, HTTP MJPEG or snapshots. For MJPEG the chosen stream must use MJPEG encoding in the camera settings.
The settings page shows the URL that will be used.

![Add camera: Dahua](docs/images/add-camera-dahua.png)

The **NetSDK** mode (Dahua private protocol, port 37777, the one the Dahua web plugin uses) is compiled into
**Debug builds only**. Dahua's SDK is proprietary and is not part of this repository or the installer:
put the x64 NetSDK DLLs (`dhnetsdk.dll`, `dhplay.dll` and their dependencies) next to `VideoServer.exe`,
into a `DahuaSDK` subfolder, or into the folder named by the `DAHUA_NETSDK_DIR` environment variable.

## Interface language
The interface is Ukrainian or English: *Settings → Interface language*, applied at the next start (on first start the Windows language decides). The Ukrainian text in the code is the key; translations live in `Interfaces/Lang/en.txt` as lines `Ukrainian text = translation`. Forms are translated with `L.Apply(form)` after `InitializeComponent()`, texts set in code go through `L.T("...")`. A text missing from the file stays Ukrainian.

![Add camera in English](docs/images/add-camera-en.png)

## Project Structure
| Directory | Description |
|-----------|-------------|
| **UI_Form** | WinForms application (`VideoServer.exe`): main window, camera grid, settings, map |
| **Interfaces** | Plugin interfaces, stream readers (JPEG, MJPEG, LibVLC, DirectShow), recording, motion detection, YOLO |
| **Cameras/** | Camera plugins, one project / DLL each: IPCamera, Onvif, Hikvision, Dahua, WebCamera, Axis, DLink, Panasonic, LocalCapture |
| **Setup** | MSI installer project (`Setup.vdproj`) |
| **VideoServer** | Solution file (`VideoServer.sln`) |
| **.github/workflows** | CI: builds the installer and publishes releases |

### Writing a camera plugin
A plugin is a class library in `Cameras/` that outputs to `bin\Debug` / `bin\Release` and contains a class implementing
`Interfaces.ISourceAdaptee`:
- `SourceType` selects the reader: `JPEG`, `MJPEG`, `M3U8`, `RTSP`, `LOCAL`, or `EXTERNAL`;
- `UpdateSource()` returns the stream URL;
- `ISetupPage` is its settings page; deriving from `CameraSetupPageBase` gives the common settings
  (name, recording, motion, YOLO, geolocation) for free;
- wrap user-visible Ukrainian texts in `L.T(...)` and add them to `Interfaces/Lang/en.txt`.

For sources that are not a URL (a vendor SDK, a rendered page) use `SourceType = EXTERNAL` and also implement
`IFrameSourceFactory`: it returns an `IFrameSource` that raises a `NewFrame` event with bitmaps. One plugin instance is
shared by all cameras of its type, so build the source from the `CameraAdapter` passed in (`Configuration`, `Login`, `Password`).

New plugin DLLs must be added to `Setup/Setup.vdproj` and to the installer check in `.github/workflows/build-setup.yml`.

## Technologies
- C# / .NET Framework 4.8
- WinForms
- DirectShow
- HTTP / RTSP / HLS streaming (LibVLC)
- Microsoft Edge WebView2
- **YOLO object detection** (ONNX Runtime)
- **Motion detection algorithms**

## Getting Started
1. Clone the repository:
   ```bash
   git clone https://github.com/SpyInstruments/VideoServer.git
   ```
2. Open `VideoServer/VideoServer.sln` in Visual Studio (with the *Installer Projects* extension for the setup project),
   restore NuGet packages and build `Debug|x64`.

Releases are built only by CI: pushing a `v*` tag builds `Setup.msi` / `setup.exe`, checks the installer contents,
attests build provenance and attaches the files with `SHA256SUMS.txt` to the GitHub release.

## License
VCS source code is licensed under the **GNU Lesser General Public License v3.0** (LGPL-3.0) —
see [COPYING.LESSER](COPYING.LESSER) and [COPYING](COPYING) (GPL-3.0, which LGPL-3.0 supplements).

Object detection uses the Ultralytics YOLOv8 model, which is licensed under the
**GNU Affero General Public License v3.0** ([licenses/AGPL-3.0.txt](licenses/AGPL-3.0.txt)).
Builds and installers that include the YOLOv8 model are therefore distributed under the terms of AGPL-3.0;
the corresponding source code is this repository at the release tag.

Third-party components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
Dahua NetSDK is not distributed with VideoServer.
