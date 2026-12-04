<div align="center">
  <img src="src/ParsecHdrCompanion/Assets/companion.svg" width="88" alt="Parsec HDR Companion app icon">
  <h1>Parsec HDR Companion</h1>
  <p>Automatically adjust SDR content brightness for Parsec sessions on HDR-enabled Windows hosts.</p>
  <p><a href="https://github.com/tsukimoriaki/parsec-hdr-companion/releases/latest"><strong>Download for Windows x64</strong></a> · <a href="README.md">简体中文</a></p>
</div>

On an HDR-enabled host, a high SDR white level can make a Parsec stream look overexposed. Parsec HDR Companion applies your connection preset when a guest joins. After the last guest leaves, it restores the previous level or applies your disconnect preset. Windows HDR stays enabled throughout.

<p align="center">
  <img src="docs/images/settings-en.jpg" width="623" alt="English settings window with an HDR display selected and connect and disconnect presets">
  <br><sub>Settings window with example data</sub>
</p>

## Quick start

1. Download the Windows x64 ZIP from [Releases](https://github.com/tsukimoriaki/parsec-hdr-companion/releases/latest), extract it to a writable folder, and run `ParsecHdrCompanion.exe`. Keep the DLLs next to the executable.
2. Select a display with HDR enabled and enter a connection preset. Use **Preview for 5 s** to check the result.
3. Select **Enable switching**. You can close the settings window while the tray app continues monitoring Parsec. Select the red **Pause switching** button to stop automatic adjustments and restore brightness for the current session.

## Features

- **Two brightness presets.** Enter a whole percentage from 0 to 100 and see the theoretical SDR white level in nits. Presets and the target display can be edited during a session.
- **Session-aware recovery.** The app waits for the last guest to disconnect. It records the original level before a write so that it can recover after a restart.
- **Separate settings and tray processes.** Settings use software rendering and the settings process exits when you close its window. Choose English or Simplified Chinese and a light, dark, or system theme.
- **Portable settings.** Settings and recovery records stay in the `data` folder beside the executable. Optional sign-in startup registers the executable in the current user's Windows `Run` key.

## Logs and compatibility

The app reads the host log locally. It looks for `%ProgramData%\Parsec\log.txt` and `%APPDATA%\Parsec\log.txt` when selecting an initial path. You can pause switching and choose a custom log in Settings. The app uses guest connection events and the Windows display configuration interface to change the SDR white level.

Tested on Windows 11 x64. HDR compatibility on Windows 10 22H2 still needs hardware validation. The host display must have HDR enabled and Parsec must write a host log.

## Build from source

Install the .NET 10 SDK, the Visual Studio **Desktop development with C++** components, and a Windows SDK. The Native AOT release can be run directly from its extracted folder.

```powershell
dotnet publish .\src\ParsecHdrCompanion\ParsecHdrCompanion.csproj -c Release -r win-x64 -p:PublishAot=true -o .\artifacts\win-x64
```

`tools/Test-Brightness.ps1` verifies brightness recovery in a separate test folder using synthetic Parsec log entries and a real HDR display.

Parsec HDR Companion is an independent third-party tool. [Third-party components and licenses](docs/THIRD-PARTY-NOTICES.md)
