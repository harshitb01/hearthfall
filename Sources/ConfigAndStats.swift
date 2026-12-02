import Cocoa

// MARK: - 参数设置（随便改）

enum Cfg {
    static var targetFlakes = 310            // 同时飘落的雪花数量（40...950）
    static var flakeSizeScale: CGFloat = 1.0 // 雪花大小倍率（0.55...1.65）
    static var windBias: CGFloat = 0         // 风力风向偏移（-1.0 左风 ... +1.0 右风）
    static var driftDepth: CGFloat = 24      // 底部最大积雪厚度（pt，10...48）
    static var windowPileMax: CGFloat { max(8, driftDepth * 0.68) }
    static var dockPileMax: CGFloat { max(10, driftDepth * 0.85) }
    static var groundPileMax: CGFloat { driftDepth }

    static let colW: CGFloat = 3             // 积雪高度图每一列的宽度（像素）
    static let gravity: CGFloat = 900        // 雪滑落时的重力
    static var pollInterval: Double { saveBattery ? 1.0 / 15.0 : 1.0 / 30.0 }
    static let maxClumps = 900               // 同时存在的下落雪团上限
    static let dockTopOffset: CGFloat = -1   // 雪浮在程序坞上方就调小，陷进程序坞里就调大
    static var intensityFraction: CGFloat {  // 0.0 (微雪 40) ... 1.0 (暴雪 950)
        max(0, min(1, CGFloat(targetFlakes - 40) / 910.0))
    }
    static var fallSpeed: CGFloat {          // 下落速度随雪势联动（微雪 1.15x ... 暴雪 3.10x）
        1.15 + intensityFraction * 1.95
    }
    static var gustScale: CGFloat {          // 阵风起伏随雪势联动（微雪 0.75x ... 暴雪 1.85x）
        0.75 + intensityFraction * 1.10
    }
    static let inFrontFraction: CGFloat = 0.45 // 最小那一层里落在最前面的比例（0...1）
    static let ballStartRadius: CGFloat = 3  // 新雪球的起始半径
    static let ballMaxRadius: CGFloat = 28   // 雪球长到这个尺寸就不再变大
    static let maxBalls = 20                 // 停放着的雪球超过这个数量时，被移除最旧的那些
    static let dockGain: CGFloat = 3.0       // 落到程序坞上的雪按这个倍数计算，好让它堆得起来

    static var useWindowPositions: Bool {
        get { UserDefaults.standard.object(forKey: "useWindowPositions") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "useWindowPositions") }
    }

    static var snowOnWindows = true          // 窗口顶部积雪
    static var snowOnDock = true             // 程序坞积雪
    static var dockHoverDropSnow = false     // Dock 图标放大时是否震落 Dock 积雪与雪球（默认关闭，平滑跟随）
    static var autoClear = true              // 地面堆满时是否让铲雪车自动出动
    static var snowballsEnabled = true       // 雪球与雪人交互开关
    static var dockBuddyEnabled = true       // 圣诞伙伴团总开关
    static var buddyCounts: [Int] = [1, 1, 1, 1, 1, 1] // 每位伙伴数量：0小狗 / 1企鹅 / 2麋鹿 / 3姜饼人 / 4北极熊 / 5小精灵（各自 0...3）
    static var plowStyle = 1                 // 0 经典黄 / 1 圣诞红 / 2 姜饼糖 / 3 冰晶雪
    static var plowSpeedScale: CGFloat = 1.0 // 铲雪小推车速度倍率（0.5...2.2）
    static var plowLivePreview = true        // 调配模式：点击涂装配色时实时预览推车效果
    static let cleanupThreshold: CGFloat = 0.8  // 触发铲雪车的地面堆积程度（0...1）
    static let sweepDuration: CGFloat = 7.0  // 铲雪车走完整个屏幕需要的基准秒数
    static var sweepInterval: CGFloat = 180  // 距上次清扫这么多秒后铲雪车也会自己出来

    static var garlandsEnabled = true        // 顶部彩灯串开关
    static var garlandPreset = 0             // 0 经典 / 1 暖光 / 2 冰晶 / 3 糖果
    static var garlandTwinkle: CGFloat = 0.45 // 闪烁速度（0 慢呼吸 ... 1 派对快闪）

    static var christmasTreesEnabled = true  // Dock / 屏幕底部圣诞树装饰开关
    static var christmasTreePlacement = 0    // 0 仅 Dock 两侧 / 1 仅屏幕底部 / 2 Dock + 底部

    static var showOverFullscreen = true     // 在全屏应用上方下雪
    static var saveBattery = false           // 省电模式（降帧并减少雪花数）
    static var screensaverIdleSeconds = 0    // 圣诞屏保空闲自动触发秒数（0=仅手动，30/60/180/300/600）

    static var reindeerInterval: CGFloat = 300  // 驯鹿多久飞过一次
    static var jingle = false                // 驯鹿飞过时是否响铃儿响叮当
    static var santaWithReindeer = true      // 圣诞老人驾驭驯鹿雪橇开关
    static let reindeerFlightDuration: CGFloat = 9.0  // 驯鹿一次飞过的秒数

    static var effectiveTargetFlakes: Int {
        saveBattery ? min(targetFlakes, 140) : targetFlakes
    }
}

@MainActor final class Stats {
    static let shared = Stats()
    private(set) var flakesLanded = 0
    private(set) var snowmenBuilt = 0
    private(set) var plowTrips = 0

    private init() {}

    func addFlakeLanded() { flakesLanded += 1 }
    func addSnowman() { snowmenBuilt += 1 }
    func addPlowTrip() { plowTrips += 1 }
}

// MARK: - Read the Dock's on-screen frame

private typealias CoreDockGetRectFn = @convention(c) (UnsafeMutablePointer<CGRect>) -> Void
private typealias CoreDockGetOrientationFn = @convention(c) (UnsafeMutablePointer<Int32>, UnsafeMutablePointer<Int32>) -> Void

private let dynamicCoreDockGetRect: CoreDockGetRectFn? = {
    let rtldDefault = UnsafeMutableRawPointer(bitPattern: -2)
    guard let sym = dlsym(rtldDefault, "CoreDockGetRect") else { return nil }
    return unsafeBitCast(sym, to: CoreDockGetRectFn.self)
}()

private let dynamicCoreDockGetOrientation: CoreDockGetOrientationFn? = {
    let rtldDefault = UnsafeMutableRawPointer(bitPattern: -2)
    guard let sym = dlsym(rtldDefault, "CoreDockGetOrientationAndPinning") else { return nil }
    return unsafeBitCast(sym, to: CoreDockGetOrientationFn.self)
}()

@MainActor final class DockTracker {
    private var fetching = false
    private let queue = DispatchQueue(label: "winter.dock-tracker", qos: .utility)

    static func isVisible(on display: CGRect, in windows: [[String: Any]]) -> Bool {
        let dockLayer = CGWindowLevelForKey(.dockWindow)
        return windows.contains { window in
            guard (window[kCGWindowLayer as String] as? NSNumber)?.int32Value == dockLayer,
                  (window[kCGWindowAlpha as String] as? NSNumber)?.doubleValue ?? 1 > 0,
                  let bounds = window[kCGWindowBounds as String] as? NSDictionary,
                  let frame = CGRect(dictionaryRepresentation: bounds as CFDictionary), frame.intersects(display),
                  let pid = window[kCGWindowOwnerPID as String] as? NSNumber else { return false }
            return NSRunningApplication(processIdentifier: pid.int32Value)?.bundleIdentifier == "com.apple.dock"
        }
    }

    func fetchFrame(_ completion: @escaping @MainActor (CGRect?) -> Void) {
        guard !fetching else { return }
        fetching = true
        queue.async { [weak self] in
            let frame = Self.readDockFrame()
            Task { @MainActor in
                self?.fetching = false
                completion(frame)
            }
        }
    }

    nonisolated private static func readDockFrame() -> CGRect? {
        guard let getRect = dynamicCoreDockGetRect, let getOrientation = dynamicCoreDockGetOrientation else {
            return nil
        }
        var rect = CGRect.zero
        var orientation: Int32 = 0
        var pin: Int32 = 0
        getRect(&rect)
        getOrientation(&orientation, &pin)
        // A bottom Dock reports orientation 2 even while hidden.
        guard orientation == 2, rect.width > 60, rect.height > 16 else { return nil }
        return rect
    }
}
