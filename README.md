# Hearthfall

Hearthfall is an offline macOS menu-bar app for desktop snow and Christmas effects. It builds on the MIT-licensed SnowTale v1.0.0 project. The fireplace, synthetic crackle, frost, snow globe, and app icon are original to this fork.

Click the snowflake to open the controls. Turn on Frost and sweep the pointer through it. Toggle Frost off and on to reset it. Crackle starts only when selected while the fireplace is on.

## Privacy

The Apple App Sandbox blocks incoming and outgoing network connections. The app uses no Accessibility, Input Monitoring, or Screen Recording permissions. Its overlay uses pointer position and can read window bounds and limited window metadata to place effects. Turn off **Privacy… → Use window positions for snow and lights** to stop querying other apps' windows. This also disables automatic detection of full-screen windows.

Snowflake, snowman, and plow counts live in memory while the app runs. The privacy preference and access bookmarks for explicitly imported songs stay in the app's local macOS container. Music file access is read-only. Open at Login is opt-in through macOS.

The build checks the source entitlements and the signature of every architecture. It fails if App Sandbox is disabled or a permission outside the current allowlist is added. Run `./scripts/check-privacy.py` by itself for a source check, or pass a signed app bundle to check that build too.

## Build

On macOS with Xcode command-line tools, run `./make-app.sh` from this folder. It produces `build/Hearthfall.app` for Intel and Apple silicon. An optional argument specifies a different output directory. The script leaves existing apps in place.

Upstream code and original third-party music credits are retained in [LICENSE](LICENSE). [SnowTale upstream](https://github.com/zeyu-snowtale/SnowTale)
