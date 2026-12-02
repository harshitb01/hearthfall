import Cocoa
import SpriteKit

struct Layer {
    let size: ClosedRange<CGFloat>
    let visualScale: ClosedRange<CGFloat>
    let speed: ClosedRange<CGFloat>
    let alpha: ClosedRange<CGFloat>
    let sway: ClosedRange<CGFloat>
    let wind: CGFloat
    let z: CGFloat
}

let layers: [Layer] = [
    Layer(size: 1.7...3.0, visualScale: 0.75...1.04, speed: 22...37, alpha: 0.46...0.82, sway: 4...12, wind: 0.50, z: 1),
    Layer(size: 3.0...5.2, visualScale: 0.76...1.28, speed: 38...63, alpha: 0.68...1.00, sway: 9...19, wind: 0.85, z: 2),
    Layer(size: 6.0...9.0, visualScale: 1.15...1.90, speed: 57...86, alpha: 0.27...0.55, sway: 14...31, wind: 1.25, z: 7),
]

@inline(__always) func rnd(_ a: CGFloat, _ b: CGFloat) -> CGFloat { CGFloat.random(in: a...b) }

@MainActor func makeFlakeTexture(soft: Bool = false) -> SKTexture {
    let s: CGFloat = 64
    let img = NSImage(size: NSSize(width: s, height: s), flipped: false) { _ in
        guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
        let colors = [
            CGColor(red: 1, green: 1, blue: 1, alpha: 1),
            CGColor(red: 0.98, green: 0.99, blue: 1, alpha: 0.84),
            CGColor(red: 0.87, green: 0.93, blue: 1, alpha: 0.20),
            CGColor(red: 0.82, green: 0.90, blue: 1, alpha: 0),
        ] as CFArray
        let locs: [CGFloat] = soft ? [0, 0.13, 0.50, 1] : [0, 0.61, 0.85, 1]
        guard let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: locs) else { return false }
        let c = CGPoint(x: s / 2, y: s / 2)
        ctx.drawRadialGradient(grad, startCenter: c, startRadius: 0, endCenter: c, endRadius: s / 2, options: [])
        return true
    }
    return SKTexture(image: img)
}

@MainActor func makeClumpTexture() -> SKTexture {
    let img = NSImage(size: CGSize(width: 48, height: 40), flipped: false) { _ in
        guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
        let shape = CGMutablePath()
        shape.move(to: CGPoint(x: 2, y: 13))
        shape.addQuadCurve(to: CGPoint(x: 10, y: 26), control: CGPoint(x: 0, y: 23))
        shape.addQuadCurve(to: CGPoint(x: 23, y: 35), control: CGPoint(x: 12, y: 39))
        shape.addQuadCurve(to: CGPoint(x: 32, y: 30), control: CGPoint(x: 31, y: 38))
        shape.addQuadCurve(to: CGPoint(x: 45, y: 20), control: CGPoint(x: 46, y: 33))
        shape.addQuadCurve(to: CGPoint(x: 37, y: 8), control: CGPoint(x: 49, y: 12))
        shape.addQuadCurve(to: CGPoint(x: 16, y: 7), control: CGPoint(x: 27, y: 1))
        shape.addQuadCurve(to: CGPoint(x: 2, y: 13), control: CGPoint(x: 5, y: 3))
        shape.closeSubpath()
        ctx.addPath(shape)
        ctx.clip()
        guard let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
            CGColor(red: 0.84, green: 0.88, blue: 0.92, alpha: 1),
            CGColor(red: 0.98, green: 0.99, blue: 1, alpha: 1),
        ] as CFArray, locations: [0, 1]) else { return false }
        ctx.drawLinearGradient(gradient, start: CGPoint(x: 28, y: 3), end: CGPoint(x: 19, y: 35), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
        return true
    }
    return SKTexture(image: img)
}

// Snowball body: lit from the top-left, bluish shade at the bottom-right (this part never rotates)
@MainActor func makeSnowballTexture() -> SKTexture {
    let s: CGFloat = 128
    let img = NSImage(size: NSSize(width: s, height: s), flipped: false) { _ in
        guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
        ctx.addEllipse(in: CGRect(x: 1, y: 1, width: s - 2, height: s - 2))
        ctx.clip()
        let colors = [
            CGColor(red: 1.00, green: 1.00, blue: 1.00, alpha: 1),
            CGColor(red: 0.94, green: 0.96, blue: 1.00, alpha: 1),
            CGColor(red: 0.68, green: 0.75, blue: 0.88, alpha: 1),
        ] as CFArray
        let locs: [CGFloat] = [0, 0.55, 1]
        guard let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: locs) else { return false }
        ctx.drawRadialGradient(grad,
                               startCenter: CGPoint(x: s * 0.38, y: s * 0.64), startRadius: 0,
                               endCenter: CGPoint(x: s * 0.5, y: s * 0.5), endRadius: s * 0.55,
                               options: [.drawsAfterEndLocation])
        return true
    }
    return SKTexture(image: img)
}

// Little grey-blue specks on top of the body; this layer rotates so you can see the ball roll
@MainActor func makeSpeckTexture() -> SKTexture {
    let s: CGFloat = 128
    let img = NSImage(size: NSSize(width: s, height: s), flipped: false) { _ in
        guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
        ctx.addEllipse(in: CGRect(x: 6, y: 6, width: s - 12, height: s - 12))
        ctx.clip()
        for _ in 0..<82 {
            let d = rnd(1.5, 6)
            ctx.setFillColor(CGColor(red: 0.60, green: 0.72, blue: 0.84, alpha: rnd(0.18, 0.53)))
            ctx.fillEllipse(in: CGRect(x: rnd(6, s - 14), y: rnd(6, s - 14), width: d, height: d))
        }
        return true
    }
    return SKTexture(image: img)
}

@MainActor func makeBulbTexture() -> SKTexture {
    let s: CGFloat = 48
    let img = NSImage(size: NSSize(width: s, height: s), flipped: false) { _ in
        guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
        let colors = [
            CGColor(red: 1, green: 1, blue: 1, alpha: 1.0),
            CGColor(red: 1, green: 1, blue: 1, alpha: 0.72),
            CGColor(red: 1, green: 1, blue: 1, alpha: 0.18),
            CGColor(red: 1, green: 1, blue: 1, alpha: 0.0),
        ] as CFArray
        let locs: [CGFloat] = [0, 0.24, 0.56, 1]
        guard let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: locs) else { return false }
        let c = CGPoint(x: s / 2, y: s / 2)
        ctx.drawRadialGradient(grad, startCenter: c, startRadius: 0, endCenter: c, endRadius: s / 2, options: [])
        return true
    }
    return SKTexture(image: img)
}

// MARK: - Snowball

@MainActor final class Snowball {
    let node = SKNode()
    let body: SKSpriteNode
    let specks: SKSpriteNode
    var x: CGFloat = 0
    var y: CGFloat = 0
    var r: CGFloat = Cfg.ballStartRadius
    weak var pile: Pile?         // the surface it rests on (nil while falling, dragged or stacked)
    weak var below: Snowball?    // the ball it is stacked on (snowman), if any
    var falling = false
    var dragging = false
    var vel = CGVector.zero
    var slideVx: CGFloat = 0     // horizontal roll momentum carried onto a lower surface after landing
    var burstOnLand = false      // true for projectiles/shake; false for edge roll-offs/drops so they land intact
    var thrownByPlayer = false
    var dropStartY: CGFloat = 0
    var markedForRemoval = false
    var decor: SKNode?           // snowman face / scarf / buttons drawn on this ball
    weak var shooter: SnowScene.SnowBuddy?

    init(body bodyTex: SKTexture, specks speckTex: SKTexture) {
        body = SKSpriteNode(texture: bodyTex)
        specks = SKSpriteNode(texture: speckTex)
        specks.zPosition = 0.1
        specks.zRotation = rnd(0, 6.28)
        node.zPosition = 6.5
        node.addChild(body)
        node.addChild(specks)
    }

    func layout() {
        node.position = CGPoint(x: x, y: y)
        let d = CGSize(width: r * 2, height: r * 2)
        body.size = d
        specks.size = d
    }

    func drop(vel v: CGVector, keepStack: Bool = false, burst: Bool = false, thrownByPlayer: Bool = false) {
        falling = true
        dragging = false
        pile = nil
        if !keepStack { below = nil }
        slideVx = 0
        burstOnLand = burst
        self.thrownByPlayer = thrownByPlayer
        dropStartY = y
        markedForRemoval = false
        node.isHidden = false
        vel = v
    }
}

// MARK: - Flake

@MainActor final class Flake {
    let node: SKSpriteNode
    var vel = CGVector.zero
    var size: CGFloat = 4
    var swayAmp: CGFloat = 0
    var swayFreq: CGFloat = 1
    var phase: CGFloat = 0
    var windFactor: CGFloat = 1
    var spin: CGFloat = 0
    var snowLoad: CGFloat = 0
    var rebounds = 0
    var inFront = false          // true = falls in front of windows (ignores them), lands on Dock / ground
    var isClump = false          // true = clump sliding off a surface (affected by gravity)
    var ignoreID = -1            // don't land right back on the surface it came from
    var ignoreUntil: CGFloat = 0
    var canSettle = false         // ledge clumps can pile below even during cleanup
    var settleBelowY = CGFloat.greatestFiniteMagnitude
    var discardOnLanding = false // cleanup bursts vanish instead of ever re-piling
    var nearCamera = false
    var baseAlpha: CGFloat = 1
    var baseVisualSize: CGFloat = 8

    init(texture: SKTexture) { node = SKSpriteNode(texture: texture) }
}

// MARK: - Snow pile (a height map drawn as a smooth white mound)

@MainActor final class Pile {
    var minX: CGFloat { didSet { root.position.x = minX } }
    var topY: CGFloat { didSet { root.position.y = topY } }
    private(set) var width: CGFloat
    var maxH: CGFloat
    var h: [CGFloat]
    var caps: [CGFloat]          // max height per column, tapering at both ends so it looks rounded
    var occ: [Bool]              // whether this column is hidden behind a window in front
    var allowMoundGrowth = false // 地面不清理时允许自然堆积隆起形成连绵雪丘
    var dockGapZone: (minX: CGFloat, maxX: CGFloat, maxH: CGFloat)? = nil
    private let root = SKNode()
    private let body = SKShapeNode()
    private let shade = SKShapeNode()
    private let powder = SKShapeNode()
    private let grain = SKShapeNode()
    private var velocity = CGVector.zero
    private var nextShed: CGFloat = 0
    var dirty = false

    private static let snowGradient: SKTexture = {
        let image = NSImage(size: CGSize(width: 4, height: 64), flipped: false) { rect in
            guard let ctx = NSGraphicsContext.current?.cgContext,
                  let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
                    CGColor(red: 0.66, green: 0.77, blue: 0.88, alpha: 1),
                    CGColor(red: 0.84, green: 0.91, blue: 0.96, alpha: 1),
                    CGColor(red: 0.98, green: 0.99, blue: 1, alpha: 1),
                  ] as CFArray, locations: [0, 0.35, 0.80]) else { return false }
            ctx.drawLinearGradient(gradient, start: .zero, end: CGPoint(x: 0, y: rect.height), options: .drawsAfterEndLocation)
            return true
        }
        return SKTexture(image: image)
    }()

    init(minX: CGFloat, topY: CGFloat, width: CGFloat, maxH: CGFloat, parent: SKNode) {
        self.minX = minX
        self.topY = topY
        self.width = width
        self.maxH = maxH
        let n = max(1, Int((width / Cfg.colW).rounded(.up)))
        h = Array(repeating: 0, count: n)
        occ = Array(repeating: false, count: n)
        caps = Self.makeCaps(count: n, maxH: maxH)
        for node in [shade, body, powder, grain] {
            node.strokeColor = .clear
            node.lineWidth = 0
            root.addChild(node)
        }
        root.position = CGPoint(x: minX, y: topY)
        root.zPosition = 5
        shade.fillColor = NSColor(calibratedRed: 0.15, green: 0.27, blue: 0.42, alpha: 0.38)
        shade.position.y = -0.85
        shade.zPosition = -0.05
        body.fillColor = .white
        body.fillTexture = Self.snowGradient
        powder.fillColor = NSColor(calibratedRed: 0.98, green: 0.99, blue: 1, alpha: 0.48)
        powder.zPosition = 0.05
        grain.fillColor = NSColor(calibratedRed: 0.55, green: 0.69, blue: 0.83, alpha: 0.22)
        grain.zPosition = 0.07
        parent.addChild(root)
    }

    private static func makeCaps(count n: Int, maxH: CGFloat) -> [CGFloat] {
        (0..<n).map { i in
            let edgeDist = min(CGFloat(i) + 0.5, CGFloat(n - i) - 0.5) * Cfg.colW
            let t = min(1, edgeDist / (maxH * 2.2))
            return maxH * t.squareRoot()
        }
    }

    func updateMaxH(_ newMaxH: CGFloat) {
        guard abs(newMaxH - maxH) > 0.2 else { return }
        maxH = newMaxH
        caps = Self.makeCaps(count: count, maxH: maxH)
        applyDockGapCap()
        var changed = false
        for i in 0..<count where h[i] > caps[i] {
            h[i] = caps[i]
            changed = true
        }
        if changed { dirty = true }
    }

    func applyDockGapCap() {
        guard let gap = dockGapZone else { return }
        var changed = false
        for i in 0..<count {
            let x = colX(i)
            if x >= gap.minX && x <= gap.maxX {
                if caps[i] > gap.maxH { caps[i] = gap.maxH; changed = true }
                if h[i] > caps[i] { h[i] = caps[i]; changed = true }
            }
        }
        if changed { dirty = true }
    }

    var count: Int { h.count }
    var total: CGFloat { h.reduce(0, +) }

    func col(at x: CGFloat) -> Int? {
        let local = x - minX
        guard local >= 0, local < width else { return nil }
        return Int(local / Cfg.colW)
    }
    private func localX(_ c: Int) -> CGFloat {
        let left = CGFloat(c) * Cfg.colW
        return (left + min(left + Cfg.colW, width)) * 0.5
    }
    func colX(_ c: Int) -> CGFloat { minX + localX(c) }
    func surface(_ c: Int) -> CGFloat { topY + h[c] }

    func resize(minX newMinX: CGFloat, width newWidth: CGFloat) {
        let oldMinX = minX, oldWidth = width, oldSnow = h
        minX = newMinX
        width = newWidth
        let n = max(1, Int((width / Cfg.colW).rounded(.up)))
        caps = Self.makeCaps(count: n, maxH: maxH)
        occ = Array(repeating: false, count: n)
        h = (0..<n).map { c in
            let x = colX(c) - oldMinX
            return x >= 0 && x < oldWidth ? min(caps[c], oldSnow[Int(x / Cfg.colW)]) : 0
        }
        dirty = true
    }

    func shake(velocity current: CGVector, at time: CGFloat, enabled: Bool) -> (fling: CGVector, fraction: CGFloat)? {
        let kickX = velocity.dx - current.dx
        let kickY = velocity.dy - current.dy
        velocity = current
        let stress = max(abs(kickX) * 0.7, max(0, kickY) * 0.65, abs(current.dx) * 0.24)
        guard enabled, stress > 130, time >= nextShed else { return nil }
        nextShed = time + 0.13
        return (CGVector(dx: current.dx * 0.65 + kickX, dy: current.dy * 0.45 + max(0, kickY) * 0.8),
                min(0.84, 0.17 + (stress - 130) / 485))
    }

    func add(at c: Int, amount: CGFloat) {
        for o in -3...3 {
            let i = c + o
            guard i >= 0, i < count, !occ[i] else { continue }
            let w = CGFloat(4 - abs(o)) / 16
            var nextH = h[i] + amount * w
            let inGap = dockGapZone.map { let x = colX(i); return x >= $0.minX && x <= $0.maxX } ?? false
            if allowMoundGrowth && !inGap && nextH >= caps[i] * 0.94 {
                // 不清理底部积雪时，局部持续堆高形成起伏的大雪堆（最高达基础厚度的 2.3 倍）
                let wave = 0.72 + 0.28 * sin(CGFloat(i) * 0.045)
                let moundCeiling = maxH * (1.75 + 0.55 * wave)
                let edgeDist = min(CGFloat(i) + 0.5, CGFloat(count - i) - 0.5) * Cfg.colW
                let edgeT = min(1, edgeDist / (moundCeiling * 1.8))
                let maxCap = moundCeiling * edgeT.squareRoot()
                if caps[i] < maxCap {
                    caps[i] = min(maxCap, caps[i] + amount * w * 0.35)
                }
            }
            nextH = min(caps[i], nextH)
            h[i] = nextH
        }
        dirty = true
    }

    func copySnow(from old: Pile) {
        for i in 0..<count {
            let x = colX(i)
            if let oc = old.col(at: x) {
                h[i] = min(caps[i], old.h[oc])
            }
        }
        dirty = true
    }

    func relax() -> Bool {
        guard count > 1 else { return false }
        var moved = false
        for i in 0..<(count - 1) where !occ[i] && !occ[i + 1] {
            let d = h[i] - h[i + 1]
            let high = d > 0 ? i : i + 1
            let low = d > 0 ? i + 1 : i
            let transfer = min((abs(d) - 1.25) * 0.32, caps[low] - h[low])
            guard transfer > 0.015 else { continue }
            h[high] -= transfer
            h[low] += transfer
            moved = true
        }
        return moved
    }

    func clear() {
        for i in 0..<count { h[i] = 0 }
        dirty = true
    }

    func redraw() {
        guard dirty else { return }
        dirty = relax()
        let profile = CGMutablePath()
        let crest = CGMutablePath()
        let flecks = CGMutablePath()
        var c = 0
        while c < count {
            guard !occ[c], h[c] > 0.2 else { c += 1; continue }
            let first = c
            while c + 1 < count && !occ[c + 1] && h[c + 1] > 0.2 { c += 1 }
            let last = c
            let start = CGPoint(x: CGFloat(first) * Cfg.colW, y: 0)
            let end = CGPoint(x: min(width, CGFloat(last + 1) * Cfg.colW), y: 0)
            profile.move(to: start)
            crest.move(to: start)
            for i in first...last {
                let point = CGPoint(x: localX(i), y: h[i])
                let next = i < last ? CGPoint(x: localX(i + 1), y: h[i + 1]) : end
                let mid = i < last ? CGPoint(x: (point.x + next.x) * 0.5, y: (point.y + next.y) * 0.5) : end
                profile.addQuadCurve(to: mid, control: point)
                crest.addQuadCurve(to: mid, control: point)
                if h[i] > 2.5 {
                    let seed = CGFloat((i * 37) % 29) / 29
                    let d = 0.35 + seed * 0.45
                    flecks.addEllipse(in: CGRect(x: point.x + seed - 0.75, y: h[i] * (0.19 + seed * 0.58),
                                                 width: d, height: d * 0.8))
                }
            }
            profile.closeSubpath()
            for i in stride(from: last, through: first, by: -1) {
                let lower = h[i] * (0.48 + 0.08 * sin(CGFloat(i) * 0.26))
                let point = CGPoint(x: localX(i), y: lower)
                let previous = i > first ? CGPoint(x: localX(i - 1), y: h[i - 1] * (0.48 + 0.08 * sin(CGFloat(i - 1) * 0.26))) : start
                let mid = i > first ? CGPoint(x: (point.x + previous.x) * 0.5, y: (point.y + previous.y) * 0.5) : start
                crest.addQuadCurve(to: mid, control: point)
            }
            crest.closeSubpath()
            c += 1
        }
        body.path = profile.isEmpty ? nil : profile
        shade.path = body.path
        powder.path = crest.isEmpty ? nil : crest
        grain.path = flecks.isEmpty ? nil : flecks
    }

    func remove() {
        root.removeFromParent()
    }
}
