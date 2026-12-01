import Cocoa

// Single-instance guard: launching the app again (e.g. double-clicking WinterIsComing.app
// while it already snows) must not spawn a second overlay
let lockURL = FileManager.default.temporaryDirectory.appendingPathComponent("hearthfall.lock")
let lockFD = lockURL.withUnsafeFileSystemRepresentation { path in
    guard let path else { return -1 }
    return Int(open(path, O_CREAT | O_RDWR | O_NOFOLLOW, 0o600))
}
if lockFD >= 0 && flock(Int32(lockFD), LOCK_EX | LOCK_NB) != 0 {
    print("Hearthfall is already running in the menu bar.")
    exit(0)
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)   // no Dock icon
    app.run()
}
