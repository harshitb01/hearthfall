# Hearthfall

Hearthfall brings offline desktop snow and Christmas effects to macOS and Windows. It builds on the MIT-licensed SnowTale v1.0.0 project. The frost, app icon, and desktop weather artwork are original to this fork. The cabin backdrop is drawn in code. The five built-in songs are Kevin MacLeod's original recordings, stored as local MP3 audio.

Click the snowflake to open the controls and choose a weather mode. Turn on Frost and sweep the pointer through it. Toggle Frost off and on to reset it.

Move a window gently to carry its snow with it, or shake it to send clumps tumbling onto the ledges below. Sweep the pointer sideways through settled snow to roll a snowball. Roll it toward a cartoon buddy or drop it from above to see how they play. Drag and stack three snowballs to build a snowman. Double-click snowballs or snowmen to turn them to powder, or double-click a buddy or tree to send it hopping aside.

## Windows

Download the Windows ZIP for your architecture (x64 or Arm64) from [GitHub Releases](https://github.com/harshitb01/hearthfall/releases) and install the matching [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Extract the complete Windows package and open `Hearthfall.exe`. The controls open by themselves the first time. After that, click the snowflake in the notification area. If Windows has tucked the snowflake away, open `Hearthfall.exe` again to show the controls.

The Windows version has the same scene, buddies, control panel, cabin screensaver, and sounds as the macOS version. It runs on the primary display. The taskbar takes the place of the Dock, and the buddies and trees that belong on the Dock use the middle of the taskbar. A taskbar spans the whole screen, so the buddies never need their ladders. The string lights hang in front of the desktop icons. Text is drawn with the Inter typeface because Apple's system font is only licensed for Apple devices.

Turn off **Privacy… → Use window positions for snow** to stop reading other apps' windows. This also disables automatic detection of full-screen apps. Hearthfall still follows the taskbar. The code opens no network connections, but unlike on macOS no sandbox enforces this. Settings are stored under `%LOCALAPPDATA%\Hearthfall`. Open at Login is opt-in and appears among the startup apps in Windows Settings.

Build from the repository root with the .NET 10 SDK. The project supports cross-compilation on macOS.

```sh
dotnet publish Windows/Hearthfall.Windows.csproj -c Release -r win-x64 --self-contained false -o build/hearthfall-win-x64-framework-dependent
dotnet publish Windows/Hearthfall.Windows.csproj -c Release -r win-arm64 --self-contained false -o build/hearthfall-win-arm64-framework-dependent
dotnet run --project Windows/tests/Hearthfall.Checks.csproj -c Release
```

The last command runs the checks, which also work on macOS. They cover everything except the thin layer that talks to Windows. Add `-- 7` or another number to try them with other snow.

When distributing a Windows build, include `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT` from the `Microsoft.NETCore.App.Host.win-x64` or `Microsoft.NETCore.App.Host.win-arm64` pack used to build its launcher. Keep these alongside the Hearthfall notices under a separate folder such as `dotnet-notices/`.

## macOS privacy

The Apple App Sandbox blocks incoming and outgoing network connections. The app uses no Accessibility, Input Monitoring, or Screen Recording permissions. Its overlay uses pointer position and can read window bounds and limited window metadata to place effects. Turn off **Privacy… → Use window positions for snow** to stop querying other apps' windows. This also disables automatic detection of full-screen windows.

Snowflake, snowman, and plow counts live in memory while the app runs. The privacy preference and access bookmarks for explicitly imported songs stay in the app's local macOS container. Music file access is read-only. Open at Login is opt-in through macOS.

The bundled recordings contain only the original MP3 audio frames. The build checks the five files against their reviewed SHA-256 hashes before signing the app. Playback reads the files from the signed bundle.

The build verifies the bundle signature and checks that App Sandbox and Hardened Runtime are enabled for both architectures. It fails if a permission outside the current allowlist is added. Run `./scripts/check-privacy.py` by itself for a source entitlement check, or pass a signed app bundle to verify the build too.

## macOS build

On macOS with the free Xcode command-line tools, run `./make-app.sh` from this folder. It produces `build/Hearthfall.app` for Intel and Apple silicon. An optional argument specifies a different output directory. The script leaves existing apps in place.

The build uses the macOS SDK and standard Python library. Building and using the app locally requires no paid account, subscription, or dependency download. The build is signed ad hoc for local use. Apple's Developer ID signing and notarization are separate distribution steps. [Apple Developer account overview](https://developer.apple.com/help/account/basics/about-your-developer-account)

## Use and modification

Hearthfall's code is available under the [MIT License](LICENSE), including the portions from [SnowTale v1.0.0](https://github.com/zeyu-snowtale/SnowTale/blob/v1.0.0/LICENSE). Keep the copyright and license notices with any distributed copies.

The bundled recordings use a separate attribution license. See [Third-party notices](THIRD-PARTY-NOTICES.md) for the music credits and license.
