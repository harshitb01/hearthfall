import Cocoa
import SpriteKit

// MARK: - Scene

final class SnowScene: SKScene {
    enum CleanupSurface {
        case ground
        case dock
        case window(Int)
    }

    struct ActiveSweeper {
        var node: SKNode
        var pushWave: SKShapeNode
        var frostedNode: SKNode? = nil
        var frostedWave: SKShapeNode? = nil
        let surface: CleanupSurface
        var prevFrontX: CGFloat
        let frontOffset: CGFloat
        var baseSpeed: CGFloat
        var speed: CGFloat
        let endX: CGFloat
        var waveMass: CGFloat = 0
    }

    final class GarlandBulb {
        let pivot: SKNode
        let sprite: SKSpriteNode
        let core: SKShapeNode
        let baseColor: NSColor
        let phase: CGFloat
        var lastTouchT: CGFloat = -10
        var touchBoost: CGFloat = 0
        init(pivot: SKNode, sprite: SKSpriteNode, core: SKShapeNode, baseColor: NSColor, phase: CGFloat) {
            self.pivot = pivot; self.sprite = sprite; self.core = core; self.baseColor = baseColor; self.phase = phase
        }
    }
    var lastGarlandMouse = CGPoint.zero

    var flakes: [Flake] = []
    var pool: [Flake] = []
    private var activeClumps = 0
    var piles: [Int: Pile] = [:]                 // window number -> snow on top of it
    var order: [(id: Int, rect: CGRect)] = []    // windows from front to back
    var ground: Pile?
    var tex: SKTexture?
    var softSnowTex: SKTexture?
    var clumpTex: SKTexture?
    let nightSky = SKSpriteNode()
    var bulbTex: SKTexture?
    var lastT: TimeInterval = 0
    var pollAcc: CGFloat = 0
    var t: CGFloat = 0
    let myPID = getpid()
    let world = SKNode()
    let frost = FrostEffect()
    let weatherEffects = WeatherEffects()
    private(set) var weather = DesktopWeather.saved
    let garlandScene = SKScene()
    let garlandRoot = SKNode()
    var garlandBulbs: [GarlandBulb] = []
    let dockTracker = DockTracker()
    var dockPile: Pile?
    var dockRect: CGRect?
    var dockGlassRect: CGRect?
    private var dockIsHidden = false
    var dockAcc: CGFloat = 1
    var lastDockHoverShakeT: CGFloat = -10
    var wasMouseInDock = false
    var lastDockHoverMouse = CGPoint.zero
    var balls: [Snowball] = []
    weak var activeBall: Snowball?
    var lastRollMouse: CGPoint?
    var ballTex: SKTexture?
    var dragBall: Snowball?
    var dragTarget = CGPoint.zero
    var dragOffset = CGPoint.zero
    var dragVel = CGVector.zero
    @MainActor private enum DesktopProp {
        case buddy(SnowBuddy), tree(ChristmasTree), snowball(Snowball)

        var node: SKNode {
            switch self {
            case .buddy(let buddy): return buddy.root
            case .tree(let tree): return tree.node
            case .snowball(let ball): return ball.node
            }
        }
    }
    private var pressedProp: (target: DesktopProp, point: CGPoint, repeated: Bool)?
    private var lastPropClick: (target: DesktopProp, point: CGPoint, time: TimeInterval)?
    var speckTex: SKTexture?
    var cleanupActive = false
    var cleanupCheckAcc: CGFloat = 0
    var cleanupGraceUntil: CGFloat = 0
    var sweepers: [ActiveSweeper] = []
    var groundOutsideDockCrop: SKCropNode?
    var groundInsideDockCrop: SKCropNode?
    var spaceGraceUntil: CGFloat = 0
    var lastSweepT: CGFloat = 0
    var lastReindeerT: CGFloat = 0
    final class DroppedGift {
        let node: SKNode
        var vel: CGVector
        var rotVel: CGFloat
        var resting = false
        var restAge: CGFloat = 0
        var bounced = false
        var fadeStarted = false
        var claimed = false
        weak var restingPile: Pile?
        let waveID: Int
        let halfH: CGFloat
        init(node: SKNode, vel: CGVector, rotVel: CGFloat, halfH: CGFloat, waveID: Int = 0) {
            self.node = node; self.vel = vel; self.rotVel = rotVel; self.halfH = halfH; self.waveID = waveID
        }

        @MainActor func resumeFalling(velocity: CGVector = .zero) {
            resting = false
            bounced = false
            restingPile = nil
            node.isHidden = false
            vel = velocity
        }
    }

    var reindeer: SKNode?
    var reindeerDir: CGFloat = 1
    var santaDropAcc: CGFloat = 0
    var santaFlightCount = 0
    var santaDropActiveThisFlight = false
    var droppedGifts: [DroppedGift] = []
    final class ChristmasTree {
        let node: SKNode
        var onDock: Bool
        weak var windowPile: Pile?
        var windowOffsetX: CGFloat = 0
        var anchorFrac: CGFloat
        var baseScale: CGFloat
        var targetScale: CGFloat
        var currentScale: CGFloat
        var targetX: CGFloat
        var targetY: CGFloat
        var giftsHung: [SKNode] = []
        var lastWaveID: Int = -1
        var hungInWave: Int = 0
        var tapCombo: Int = 0
        var lastTapTime: CGFloat = -10
        var falling = false
        var vx: CGFloat = 0
        var vy: CGFloat = 0
        var rotVel: CGFloat = 0
        var removing = false
        init(node: SKNode, onDock: Bool, anchorFrac: CGFloat, baseScale: CGFloat, x: CGFloat, y: CGFloat) {
            self.node = node; self.onDock = onDock; self.anchorFrac = anchorFrac
            self.baseScale = baseScale; self.targetScale = baseScale; self.currentScale = baseScale
            self.targetX = x; self.targetY = y
        }
    }

    var treeRoot = SKNode()
    var trees: [ChristmasTree] = []
    var draggedTree: ChristmasTree?
    var treeDragOffset = CGPoint.zero
    var meteorAcc: CGFloat = 18.0
    var snowfallEnabled = true
    var hasFullscreenApp = false
    var onFullscreenChange: ((Bool) -> Void)?
    static let dockID = -2

    // 圣诞桌面卡通伙伴群（6 位原创角色：小萌狗、小企鹅、小麋鹿、姜饼人、北极熊、圣诞小精灵）
    enum BuddyKind: Int, CaseIterable { case puppy, penguin, reindeer, gingerbread, polarBear, elf }
    enum BuddyAction { case stroll, idle, throwBall, buildSnowman }
    final class SnowBuddy {
        let kind: BuddyKind
        let root: SKNode
        let body: SKNode
        let pawF: SKNode
        var x: CGFloat
        var y: CGFloat
        var vx: CGFloat = 0
        var vy: CGFloat = 0
        var dir: CGFloat
        var speed: CGFloat
        var prefersDock: Bool
        var groundSide: CGFloat   // -1 偏左屏幕底部, +1 偏右屏幕底部
        weak var windowPile: Pile?
        var hasParachute = false
        var parachuteNode: SKNode?
        var wallSide: Int = 0     // -1 吸附在屏幕左边, +1 吸附在屏幕右边, 0 未吸附
        var wallTimer: CGFloat = 0
        var wallClimbDir: CGFloat = 1
        var wallCooldown: CGFloat = 6.0
        var jellyWobbleT: CGFloat = 0
        var action: BuddyAction = .stroll
        var timer: CGFloat
        var snowmanCooldown: CGFloat
        var falling = false
        var lastThrowT: CGFloat = -10
        var lastSnowballReactionT: CGFloat = -10
        var reactionIndex = 0
        var treeCooldown: CGFloat
        var snowmanInteractCooldown: CGFloat
        var peerCooldown: CGFloat
        var tapCount = 0
        var lastTapT: CGFloat = -10
        var ladderNode: SKNode?
        var ladderStart = CGPoint.zero
        var ladderEnd = CGPoint.zero
        var ladderProgress: CGFloat = -1
        var ladderTargetPrefersDock = false
        var ladderCooldown: CGFloat = 2.0
        var cannonCooldown: CGFloat = 11.0
        var cannonActiveUntil: CGFloat = -10
        var lastShotT: CGFloat = -10

        init(kind: BuddyKind, root: SKNode, body: SKNode, pawF: SKNode,
             x: CGFloat, y: CGFloat, dir: CGFloat, speed: CGFloat,
             prefersDock: Bool, groundSide: CGFloat, offset: CGFloat) {
            self.kind = kind
            self.root = root
            self.body = body
            self.pawF = pawF
            self.x = x
            self.y = y
            self.dir = dir
            self.speed = speed
            self.prefersDock = prefersDock
            self.groundSide = groundSide
            self.timer = 1.6 + offset
            self.snowmanCooldown = 5.0 + offset * 4.0
            self.treeCooldown = 2.0 + offset
            self.snowmanInteractCooldown = 3.0 + offset
            self.peerCooldown = 5.0 + offset
        }
    }
    var buddies: [SnowBuddy] = []
    var draggedBuddy: SnowBuddy?
    var buddyDragOffset = CGPoint.zero
    var buddyDragTarget = CGPoint.zero
    var buddyDragVel = CGVector.zero

    /// Called when the user swipes to another Space: the whole window list changes at
    /// once, which must not be mistaken for windows closing or being dragged.
    func noteSpaceChange() {
        spaceGraceUntil = t + 1.0
        pollAcc = CGFloat(Cfg.pollInterval)
        dockAcc = 1
    }

    override func didMove(to view: SKView) {
        backgroundColor = .clear
        tex = makeFlakeTexture()
        softSnowTex = makeFlakeTexture(soft: true)
        clumpTex = makeClumpTexture()
        ballTex = makeSnowballTexture()
        speckTex = makeSpeckTexture()
        bulbTex = makeBulbTexture()
        garlandScene.backgroundColor = .clear
        nightSky.zPosition = -5
        garlandScene.addChild(nightSky)
        garlandScene.addChild(garlandRoot)
        layoutNightSky()
        addChild(world)
        weatherEffects.zPosition = 3
        addChild(weatherEffects)
        treeRoot.zPosition = 5.5
        world.addChild(treeRoot)
        addChild(frost)
        frost.layout(in: size)
        resetGround()
        rebuildGarlands()
        setupBuddiesIfNeeded()
        rebuildTrees()
        if weather == .snow {
            for _ in 0..<Cfg.effectiveTargetFlakes { spawnFlake(y: rnd(0, size.height)) }
        }
    }

    override func didChangeSize(_ oldSize: CGSize) {
        guard tex != nil else { return }
        frost.layout(in: size)
        layoutNightSky()
        resetGround()
        rebuildGarlands()
        rebuildTrees()
        weatherEffects.reset()
    }

    func setWeather(_ selection: DesktopWeather) {
        guard weather != selection else { return }
        weather = selection
        DesktopWeather.saved = selection
        weatherEffects.reset()
        if selection != .snow {
            for index in flakes.indices.reversed() where !flakes[index].isClump { recycle(at: index) }
        }
    }

    /// Thin deep-blue night band along the top edge only: gives the garland a night sky
    /// to glow against while leaving the working area of the desktop untouched.
    func layoutNightSky() {
        let bandH = max(120, size.height * 0.20)
        let img = NSImage(size: NSSize(width: 4, height: 256), flipped: false) { r in
            guard let ctx = NSGraphicsContext.current?.cgContext,
                  let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
                      CGColor(red: 0.03, green: 0.07, blue: 0.20, alpha: 0.0),
                      CGColor(red: 0.04, green: 0.09, blue: 0.24, alpha: 0.10),
                      CGColor(red: 0.05, green: 0.10, blue: 0.28, alpha: 0.30),
                  ] as CFArray, locations: [0, 0.55, 1]) else { return false }
            ctx.drawLinearGradient(g, start: .zero, end: CGPoint(x: 0, y: r.height), options: [])
            return true
        }
        nightSky.texture = SKTexture(image: img)
        nightSky.size = CGSize(width: size.width, height: bandH)
        nightSky.anchorPoint = CGPoint(x: 0, y: 1)
        nightSky.position = CGPoint(x: 0, y: size.height)
    }

    func resetGround() {
        for b in balls where b.pile === ground { b.drop(vel: .zero) }
        ground?.remove()
        let g = Pile(minX: 0, topY: 0, width: size.width, maxH: Cfg.groundPileMax, parent: world)
        g.allowMoundGrowth = true
        ground = g
    }

    func clearAll() {
        while !flakes.isEmpty { recycle(at: flakes.count - 1) }
        weatherEffects.reset()
        for sweeper in sweepers {
            sweeper.node.removeAllActions()
            sweeper.node.removeFromParent()
            sweeper.frostedNode?.removeAllActions()
            sweeper.frostedNode?.removeFromParent()
        }
        sweepers.removeAll()
        groundOutsideDockCrop?.removeFromParent()
        groundOutsideDockCrop = nil
        groundInsideDockCrop?.removeFromParent()
        groundInsideDockCrop = nil
        cleanupActive = false
        cleanupGraceUntil = t
        reindeer?.removeAllActions()
        reindeer?.removeFromParent()
        reindeer = nil
        for g in droppedGifts {
            g.node.removeAllActions()
            g.node.removeFromParent()
        }
        droppedGifts.removeAll()
        activeBall = nil
        lastRollMouse = nil
        dragBall = nil
        pressedProp = nil
        lastPropClick = nil
        for b in balls {
            removeDecor(stackOf: b)
            b.node.removeFromParent()
        }
        balls.removeAll()
        for p in piles.values { p.clear() }
        dockPile?.clear()
        ground?.clear()
        for p in piles.values { p.redraw() }
        dockPile?.redraw()
        ground?.redraw()
    }

    // MARK: Flake pool

    func obtain() -> Flake {
        let f = pool.popLast() ?? Flake(texture: tex!)
        world.addChild(f.node)
        flakes.append(f)
        return f
    }

    func recycle(at i: Int) {
        let f = flakes[i]
        if f.isClump { activeClumps -= 1 }
        f.node.removeFromParent()
        flakes.swapAt(i, flakes.count - 1)
        flakes.removeLast()
        pool.append(f)
    }

    func spawnFlake(y: CGFloat? = nil, burst: Bool = false) {
        let f = obtain()
        let r = CGFloat.random(in: 0...1)
        let li = r < 0.44 ? 0 : (r < 0.91 ? 1 : 2)
        let L = layers[li]
        f.inFront = li == 2 || (li == 0 && CGFloat.random(in: 0...1) < Cfg.inFrontFraction)
        f.isClump = false
        f.ignoreID = -1
        f.canSettle = false
        f.settleBelowY = .greatestFiniteMagnitude
        f.discardOnLanding = false
        f.size = CGFloat.random(in: L.size)
        let speedMul = burst ? rnd(1.15, 1.55) : 1.0
        f.vel = CGVector(dx: burst ? rnd(-35, 35) : 0, dy: -CGFloat.random(in: L.speed) * Cfg.fallSpeed * speedMul)
        f.swayAmp = CGFloat.random(in: L.sway)
        f.swayFreq = rnd(0.6, 1.6)
        f.phase = rnd(0, 6.28)
        f.windFactor = L.wind
        f.nearCamera = li == 2
        switch li {
        case 0: f.node.texture = tex
        case 1: f.node.texture = clumpTex
        default: f.node.texture = softSnowTex
        }
        f.node.zRotation = rnd(0, 2 * .pi)
        f.spin = rnd(-1.9, 1.9)
        f.baseAlpha = CGFloat.random(in: L.alpha)
        f.baseVisualSize = f.size * CGFloat.random(in: L.visualScale)
        f.node.zPosition = L.z
        let spawnY = y ?? size.height + rnd(2, 30)
        f.node.position = CGPoint(x: rnd(-40, size.width + 40), y: spawnY)
        styleSnowflake(f)
    }

    private var clumpBudget: Int { max(0, (Cfg.saveBattery ? 320 : Cfg.maxClumps) - activeClumps) }

    func spawnClump(at p: CGPoint, vel: CGVector, sourceID: Int,
                    canSettle: Bool = false, settleBelowY: CGFloat = .greatestFiniteMagnitude,
                    discardOnLanding: Bool = false, snowLoad: CGFloat = 3.6) {
        guard clumpBudget > 0 else { return }
        let f = obtain()
        activeClumps += 1
        f.isClump = true
        f.node.texture = clumpTex
        f.node.zRotation = rnd(0, 2 * .pi)
        f.spin = rnd(-8, 8)
        f.snowLoad = snowLoad
        f.rebounds = 0
        f.inFront = false
        f.size = discardOnLanding ? rnd(1.8, 5) : min(13, 4 + snowLoad.squareRoot() * rnd(0.85, 1.6))
        f.vel = vel
        f.ignoreID = sourceID
        f.ignoreUntil = t + 0.35
        f.canSettle = canSettle
        f.settleBelowY = settleBelowY
        f.discardOnLanding = discardOnLanding
        f.node.alpha = discardOnLanding ? rnd(0.32, 0.74) : rnd(0.85, 1)
        f.node.size = CGSize(width: f.size * rnd(0.68, 1.26), height: f.size * rnd(0.55, 1.03))
        f.node.zPosition = 6
        f.node.position = p
    }

    func release(_ p: Pile, vel: CGVector, id: Int, fraction: CGFloat = 1) {
        let fling = CGVector(dx: max(-540, min(540, vel.dx * 0.65)),
                             dy: max(-240, min(400, vel.dy * 0.6)))
        for b in balls where b.pile === p && (fraction >= 0.6 || (b.r < 12 && abs(fling.dx) > 145)) {
            b.drop(vel: CGVector(dx: fling.dx * 0.62 + rnd(-25, 25), dy: fling.dy * 0.45 + rnd(16, 48)),
                   keepStack: true)
        }
        let budget = min(Cfg.saveBattery ? 64 : 150, clumpBudget)
        if budget > 0 {
            let span = max(2, (p.count + budget - 1) / budget)
            for start in stride(from: 0, to: p.count, by: span) {
                let columns = start..<min(p.count, start + span)
                let share = min(1, fraction * (fraction == 1 ? 1 : rnd(0.45, 1.50)))
                var load: CGFloat = 0, weightedX: CGFloat = 0, weightedY: CGFloat = 0
                for c in columns where !p.occ[c] {
                    let take = p.h[c] * share
                    load += take
                    weightedX += p.colX(c) * take
                    weightedY += (p.h[c] - take * 0.5) * take
                }
                guard load > 0.36 else { continue }
                for c in columns where !p.occ[c] { p.h[c] *= 1 - share }
                p.dirty = true
                let origin = CGPoint(x: weightedX / load, y: p.topY + weightedY / load)
                let launch = CGVector(dx: fling.dx + rnd(-65, 65), dy: fling.dy + rnd(-28, 77))
                spawnClump(at: origin, vel: launch, sourceID: id, canSettle: true,
                           settleBelowY: p.topY, snowLoad: load)
            }
        }
        if fraction == 1 { p.clear() }
    }

    // MARK: Per-frame update

    override func update(_ currentTime: TimeInterval) {
        if lastT == 0 { lastT = currentTime }
        let dt = CGFloat(min(currentTime - lastT, 1.0 / 20.0))
        lastT = currentTime
        t += dt
        pollAcc += dt
        if Double(pollAcc) >= Cfg.pollInterval {
            pollWindows(dt: pollAcc)
            pollAcc = 0
        }
        let pointer = NSEvent.mouseLocation
        let origin = view?.window?.frame.origin ?? .zero
        let mouse = CGPoint(x: pointer.x - origin.x, y: pointer.y - origin.y)
        if frost.isEnabled { frost.brush(at: mouse) }
        if snowfallEnabled { weatherEffects.step(dt, time: t, in: size, weather: weather) }
        stepGarlands(dt)
        stepFlakes(dt)
        stepSantaGifts(dt)
        stepTrees(dt)
        stepBuddies(dt)
        stepMeteor(dt)
        stepDockHoverShake()
        let overPanel = (NSApp.delegate as? AppDelegate)?.isPointOverSettings(pointer) ?? false
        if Cfg.snowballsEnabled {
            if let b = dragBall {
                lastRollMouse = nil
                stepDrag(b, dt)
            } else {
                updateRolling(dt, at: mouse, engaged: !overPanel && NSEvent.pressedMouseButtons == 0)
            }
        } else {
            dragBall = nil
            activeBall = nil
            lastRollMouse = nil
        }
        stepBalls(dt)
        updateMouseCapture(at: mouse, overPanel: overPanel)
        if cleanupActive {
            stepCleanup(dt)
        } else {
            cleanupCheckAcc += dt
            if cleanupCheckAcc >= 1.0 {
                cleanupCheckAcc = 0
                // Sweep when the ground fills up, or on a fixed timer since the last sweep
                if Cfg.autoClear && (groundFullness() >= Cfg.cleanupThreshold || t - lastSweepT >= Cfg.sweepInterval) {
                    startCleanup()
                }
                if !cleanupActive, reindeer == nil, t - lastReindeerT >= Cfg.reindeerInterval {
                    startReindeer()
                }
            }
        }
    }

    // MARK: Dragging & snowmen

    /// The overlay normally lets every click through. Only while the mouse is over a snowball (or dragging one)
    /// does it catch clicks, so you can grab the ball without clicking the window underneath.
    func giftAt(_ m: CGPoint) -> Int? {
        for i in droppedGifts.indices.reversed() {
            let g = droppedGifts[i]
            guard !g.claimed, !g.fadeStarted, !g.node.isHidden else { continue }
            let dx = m.x - g.node.position.x
            let dy = m.y - g.node.position.y
            if dx * dx + dy * dy <= 22 * 22 { return i }
        }
        return nil
    }

    func updateMouseCapture(at m: CGPoint, overPanel: Bool) {
        guard let w = view?.window else { return }
        let hitBall = Cfg.snowballsEnabled && ballAt(m) != nil
        let hitBuddy = buddyAt(m) != nil
        let hitGift = giftAt(m) != nil
        let hitTree = treeAt(m) != nil
        let repeatClick = recentProp(at: m, time: ProcessInfo.processInfo.systemUptime) != nil
        let capture = pressedProp != nil || dragBall != nil || draggedBuddy != nil || draggedTree != nil ||
            (!overPanel && (hitBall || hitBuddy || hitGift || hitTree || repeatClick))
        if w.ignoresMouseEvents == capture { w.ignoresMouseEvents = !capture }
    }

    /// The visible, resting snowball under a point (top of a stack first)
    func ballAt(_ m: CGPoint) -> Snowball? {
        var best: Snowball?
        for b in balls where !b.falling && !b.node.isHidden {
            let dx = m.x - b.x, dy = m.y - b.y
            if dx * dx + dy * dy <= (b.r + 2) * (b.r + 2), best == nil || b.y > best!.y { best = b }
        }
        return best
    }

    func above(_ b: Snowball) -> Snowball? { balls.first { $0.below === b } }

    func base(of b: Snowball) -> Snowball {
        var x = b
        while let y = x.below { x = y }
        return x
    }

    /// Balls in a stack from the bottom up
    func stack(from base: Snowball) -> [Snowball] {
        var out = [base]
        while let a = above(out.last!), out.count < 10 { out.append(a) }
        return out
    }

    override func mouseDown(with event: NSEvent) {
        pressProp(at: event.location(in: self), time: ProcessInfo.processInfo.systemUptime)
    }

    func pressProp(at m: CGPoint, time: TimeInterval) {
        pressedProp = nil
        if let target = recentProp(at: m, time: time) {
            pressedProp = (target, m, true)
            return
        }
        lastPropClick = nil
        if let buddy = buddyAt(m) {
            pressedProp = (.buddy(buddy), m, false)
            return
        }
        if let gi = giftAt(m) {
            let g = droppedGifts[gi]
            g.claimed = true
            let gx = g.node.position.x, gy = g.node.position.y
            droppedGifts.remove(at: gi)
            g.node.run(.sequence([.group([.scale(to: 1.5, duration: 0.14), .fadeOut(withDuration: 0.22)]), .removeFromParent()]))
            spawnBurstParticles(at: CGPoint(x: gx, y: gy + 10), hearts: true)
            let prize = makeMiniPrizeNode(kind: Int.random(in: 0...3))
            prize.position = CGPoint(x: gx, y: gy + 10); prize.zPosition = 13; prize.setScale(0.2)
            world.addChild(prize)
            let rise = SKAction.moveBy(x: 0, y: 42, duration: 0.55); rise.timingMode = .easeOut
            prize.run(.sequence([.group([.scale(to: 1.2, duration: 0.25), rise]), .wait(forDuration: 0.9), .fadeOut(withDuration: 0.35), .removeFromParent()]))
            return
        }
        if let tr = treeAt(m) {
            pressedProp = (.tree(tr), m, false)
        } else if Cfg.snowballsEnabled, let ball = ballAt(m) {
            pressedProp = (.snowball(ball), m, false)
        }
    }

    private func startDragging(_ prop: DesktopProp, at m: CGPoint) {
        switch prop {
        case .buddy(let buddy):
            detachBuddy(buddy)
            buddy.windowPile = nil
            buddy.falling = false
            buddy.vx = 0
            buddy.vy = 0
            buddy.jellyWobbleT = 0.50
            draggedBuddy = buddy
            buddyDragTarget = m
            buddyDragVel = .zero
            buddyDragOffset = CGPoint(x: buddy.x - m.x, y: buddy.y - m.y)
        case .tree(let tree):
            draggedTree = tree
            tree.falling = false
            treeDragOffset = CGPoint(x: tree.node.position.x - m.x, y: tree.node.position.y - m.y)
        case .snowball(let ball):
            startDraggingSnowball(ball, at: m)
        }
    }

    private func recentProp(at point: CGPoint, time: TimeInterval) -> DesktopProp? {
        guard let click = lastPropClick else { return nil }
        guard time - click.time <= NSEvent.doubleClickInterval, propIsAvailable(click.target) else {
            lastPropClick = nil
            return nil
        }
        // The first click can make a buddy hop away from the pointer before the second click.
        return hypot(point.x - click.point.x, point.y - click.point.y) <= 12 ? click.target : nil
    }

    private func propIsAvailable(_ prop: DesktopProp) -> Bool {
        guard prop.node.parent != nil, !prop.node.isHidden else { return false }
        switch prop {
        case .buddy(let buddy):
            return Cfg.dockBuddyEnabled && buddies.contains { $0 === buddy }
        case .tree(let tree):
            return Cfg.christmasTreesEnabled && !tree.removing && !tree.falling && trees.contains { $0 === tree }
        case .snowball(let ball):
            return Cfg.snowballsEnabled && !ball.falling && !ball.markedForRemoval && balls.contains { $0 === ball }
        }
    }

    private func detachBuddy(_ buddy: SnowBuddy) {
        removeParachute(buddy, floatAway: false)
        buddy.ladderNode?.removeFromParent()
        buddy.ladderNode = nil
        buddy.ladderProgress = -1
        buddy.wallSide = 0
    }

    private func clearProp(_ prop: DesktopProp) {
        switch prop {
        case .buddy(let buddy):
            let surface = buddySurfaceBounds(for: buddy)
            let direction: CGFloat = surface.maxX - buddy.x >= buddy.x - surface.minX ? 1 : -1
            detachBuddy(buddy)
            buddy.dir = direction
            buddy.root.xScale = direction
            buddy.action = .stroll
            buddy.timer = 1.3
            buddy.lastThrowT = t
            buddy.vx = direction * 245
            buddy.vy = 235
            buddy.falling = true
            buddy.jellyWobbleT = 0.58
            spawnBurstParticles(at: CGPoint(x: buddy.x, y: buddy.y + 16), hearts: true)
        case .tree(let tree):
            let point = tree.node.position
            let direction: CGFloat = point.x < size.width / 2 ? 1 : -1
            tree.node.removeAction(forKey: "treeTap")
            tree.onDock = false
            tree.windowPile = nil
            tree.falling = true
            tree.vx = direction * 235
            tree.vy = 155
            tree.rotVel = -direction * 1.4
            spawnBurstParticles(at: CGPoint(x: point.x, y: point.y + 8), hearts: false)
        case .snowball(let ball):
            let parts = stack(from: base(of: ball))
            for part in parts {
                poof(part)
                part.node.run(.sequence([
                    .group([.scale(to: 0.15, duration: 0.24), .fadeOut(withDuration: 0.24)]),
                    .removeFromParent(),
                ]))
            }
            balls.removeAll { candidate in parts.contains { $0 === candidate } }
            if let activeBall, parts.contains(where: { $0 === activeBall }) { self.activeBall = nil }
            lastRollMouse = nil
        }
    }

    private func startDraggingSnowball(_ b: Snowball, at m: CGPoint) {
        if b.below == nil && above(b) != nil {
            // Grabbing the base of a stacked snowman moves the entire snowman together
            b.pile = nil
            b.slideVx = 0
            b.dragging = true
            for (idx, x) in stack(from: b).enumerated() { x.node.zPosition = 8.0 + CGFloat(idx) * 0.3 }
        } else {
            // Grabbing an upper ball unstacks anything above it
            var a = above(b)
            while let x = a {
                a = above(x)
                x.drop(vel: CGVector(dx: rnd(-50, 50), dy: rnd(40, 100)))
            }
            removeDecor(stackOf: b)
            b.pile = nil
            b.below = nil
            b.slideVx = 0
            b.dragging = true
            b.node.zPosition = 8                 // in front while dragging
        }
        dragBall = b
        activeBall = nil
        dragOffset = CGPoint(x: b.x - m.x, y: b.y - m.y)
        dragTarget = m
        dragVel = .zero
    }

    override func mouseDragged(with event: NSEvent) {
        movePropPress(to: event.location(in: self))
    }

    func movePropPress(to m: CGPoint) {
        if let press = pressedProp {
            guard hypot(m.x - press.point.x, m.y - press.point.y) >= 8 else { return }
            pressedProp = nil
            lastPropClick = nil
            guard propIsAvailable(press.target) else { return }
            startDragging(press.target, at: press.point)
        }
        if draggedBuddy != nil {
            buddyDragTarget = m
            return
        }
        if let tr = draggedTree {
            tr.node.position = CGPoint(x: m.x + treeDragOffset.x, y: m.y + treeDragOffset.y)
            return
        }
        dragTarget = m
    }

    override func mouseUp(with event: NSEvent) {
        releaseProp(at: event.location(in: self), time: ProcessInfo.processInfo.systemUptime)
    }

    func releaseProp(at m: CGPoint, time: TimeInterval) {
        if let press = pressedProp {
            pressedProp = nil
            guard hypot(m.x - press.point.x, m.y - press.point.y) < 8, propIsAvailable(press.target) else {
                lastPropClick = nil
                return
            }
            if press.repeated {
                lastPropClick = nil
                clearProp(press.target)
            } else {
                lastPropClick = (press.target, press.point, time)
                switch press.target {
                case .buddy(let buddy): triggerBuddyReaction(buddy)
                case .tree(let tree): triggerTreeTap(tree)
                case .snowball: break
                }
            }
            return
        }
        if let tr = draggedTree {
            draggedTree = nil
            let curP = tr.node.position
            if let dr = dockRect, dr.width > 80,
               m.x >= dr.minX - 36 && m.x <= dr.maxX + 36 && (m.y >= dr.maxY * 0.42 && curP.y <= dr.maxY + 42) {
                tr.onDock = true
                tr.windowPile = nil
                tr.baseScale = 0.84
                tr.targetScale = tr.baseScale * (1.0 + CGFloat(tr.giftsHung.count) * 0.14)
                let inset: CGFloat = 12
                let usable = max(10, dr.width - inset * 2)
                tr.anchorFrac = max(0.0, min(1.0, (m.x - (dr.minX + inset)) / usable))
                tr.targetX = dr.minX + inset + usable * tr.anchorFrac
                tr.targetY = dr.maxY + Cfg.dockTopOffset - 1
                tr.falling = false
            } else {
                var placedOnWindow = false
                for item in order {
                    guard let wp = piles[item.id], wp.width > 70,
                          curP.x >= wp.minX + 16 && curP.x <= wp.minX + wp.width - 16,
                          abs(curP.y - wp.topY) < 28,
                          let c = wp.col(at: curP.x), !wp.occ[c] else { continue }
                    tr.onDock = false
                    tr.windowPile = wp
                    tr.windowOffsetX = curP.x - wp.minX
                    tr.baseScale = 0.80
                    tr.targetScale = tr.baseScale * (1.0 + CGFloat(tr.giftsHung.count) * 0.14)
                    tr.targetX = curP.x
                    tr.targetY = wp.topY - 1
                    tr.falling = false
                    placedOnWindow = true
                    break
                }
                if !placedOnWindow {
                    tr.onDock = false
                    tr.windowPile = nil
                    tr.baseScale = 1.12
                    tr.targetScale = tr.baseScale * (1.0 + CGFloat(tr.giftsHung.count) * 0.14)
                    tr.targetX = max(36, min(size.width - 36, curP.x))
                    tr.targetY = 2
                    tr.anchorFrac = tr.targetX / max(1, size.width)
                    if curP.y > 14 {
                        tr.falling = true; tr.vx = 0; tr.vy = 0; tr.rotVel = 0
                    }
                }
            }
            return
        }
        if let buddy = draggedBuddy {
            draggedBuddy = nil
            buddy.body.zRotation = 0
            if (buddy.x <= 68 || buddy.x >= size.width - 68) && buddy.y > 60 {
                // 拖拽到桌面左/右边缘松手：直接紧紧吸附到屏幕侧面，等一会儿自己跳下来
                attachBuddyToWall(buddy, side: buddy.x < size.width * 0.5 ? -1 : 1)
            } else {
                // 甩飞抛出：带上惯性速度飞往桌面任意上方区域，下落时自动张开圣诞降落伞！
                buddy.prefersDock = false
                buddy.windowPile = nil
                buddy.falling = true
                buddy.vx = max(-950, min(950, buddyDragVel.dx * 0.62))
                buddy.vy = max(-550, min(880, buddyDragVel.dy * 0.62))
                buddy.jellyWobbleT = 0.58
            }
            return
        }
        guard let b = dragBall else { return }
        dragBall = nil
        b.dragging = false
        if above(b) == nil, let target = stackTarget(for: b) {
            b.below = target
            b.vel = .zero
            let st = stack(from: base(of: b))
            for (i, x) in st.enumerated() { x.node.zPosition = 6.5 + CGFloat(i) * 0.3 }
            if st.count == 3 { makeSnowman(st) }
        } else {
            for (idx, x) in stack(from: b).enumerated() { x.node.zPosition = 6.5 + CGFloat(idx) * 0.3 }
            // Let go: drops intact (even a full snowman) and lands on any lower window / Dock / ground
            b.drop(vel: CGVector(dx: max(-600, min(600, dragVel.dx * 0.5)),
                                 dy: max(-400, min(400, dragVel.dy * 0.5))),
                   keepStack: true, thrownByPlayer: true)
        }
    }

    func stepDrag(_ b: Snowball, _ dt: CGFloat) {
        let target = CGPoint(x: dragTarget.x + dragOffset.x, y: dragTarget.y + dragOffset.y)
        if dt > 0 {
            let v = CGVector(dx: (target.x - b.x) / dt, dy: (target.y - b.y) / dt)
            // Frame-rate independent exponential smoothing (matches 60Hz feel on 120Hz ProMotion)
            let blend = 1 - pow(0.7, dt * 60)
            dragVel = CGVector(dx: dragVel.dx * (1 - blend) + v.dx * blend,
                               dy: dragVel.dy * (1 - blend) + v.dy * blend)
        }
        b.specks.zRotation -= (target.x - b.x) / b.r
        b.x = target.x
        b.y = target.y
    }

    /// A ball dropped just above another ball (that isn't already a full snowman) gets stacked on it
    func stackTarget(for b: Snowball) -> Snowball? {
        var best: Snowball?
        var bestDist = CGFloat.greatestFiniteMagnitude
        for c in balls where c !== b && !c.falling && !c.dragging && !c.node.isHidden {
            guard above(c) == nil, stack(from: base(of: c)).count < 3 else { continue }
            let dx = abs(b.x - c.x), dy = b.y - c.y
            guard dx < c.r * 0.9 + b.r * 0.3, dy > 0, dy < c.r + b.r + 30 else { continue }
            if dx < bestDist { best = c; bestDist = dx }
        }
        return best
    }

    func removeDecor(stackOf b: Snowball) {
        for x in stack(from: base(of: b)) {
            x.decor?.removeFromParent()
            x.decor = nil
        }
    }

    /// Three stacked balls become a snowman: face and scarf on the head, buttons and stick arms on the body
    func makeSnowman(_ st: [Snowball]) {
        let body = st[1], head = st[2]
        removeDecor(stackOf: head)
        let R = head.r

        let h = SKNode()
        h.zPosition = 0.5
        for sx in [-1.0, 1.0] as [CGFloat] {
            let eye = SKShapeNode(circleOfRadius: max(1, R * 0.09))
            eye.fillColor = NSColor(calibratedWhite: 0.08, alpha: 1)
            eye.strokeColor = .clear
            eye.position = CGPoint(x: sx * R * 0.3, y: R * 0.22)
            h.addChild(eye)
        }
        let nose = CGMutablePath()
        nose.move(to: CGPoint(x: R * 0.02, y: R * 0.06))
        nose.addLine(to: CGPoint(x: R * 0.75, y: -R * 0.04))
        nose.addLine(to: CGPoint(x: R * 0.02, y: -R * 0.12))
        nose.closeSubpath()
        let carrot = SKShapeNode(path: nose)
        carrot.fillColor = NSColor(calibratedRed: 0.96, green: 0.52, blue: 0.13, alpha: 1)
        carrot.strokeColor = .clear
        h.addChild(carrot)
        for k in 0..<5 {
            let a = CGFloat.pi * (1.2 + 0.15 * CGFloat(k))
            let dot = SKShapeNode(circleOfRadius: max(0.7, R * 0.05))
            dot.fillColor = NSColor(calibratedWhite: 0.1, alpha: 1)
            dot.strokeColor = .clear
            dot.position = CGPoint(x: cos(a) * R * 0.42, y: sin(a) * R * 0.42 - R * 0.05)
            h.addChild(dot)
        }
        let red = NSColor(calibratedRed: 0.82, green: 0.16, blue: 0.18, alpha: 1)
        let scarf = SKShapeNode(rect: CGRect(x: -R * 0.85, y: -R * 0.98, width: R * 1.7, height: R * 0.3),
                                cornerRadius: R * 0.12)
        scarf.fillColor = red
        scarf.strokeColor = .clear
        h.addChild(scarf)
        let tail = SKShapeNode(rect: CGRect(x: R * 0.3, y: -R * 1.55, width: R * 0.28, height: R * 0.7),
                               cornerRadius: R * 0.08)
        tail.fillColor = red
        tail.strokeColor = .clear
        tail.zRotation = -0.15
        h.addChild(tail)

        // Cute little top hat
        let hatDark = NSColor(calibratedWhite: 0.14, alpha: 1)
        let brim = SKShapeNode(rectOf: CGSize(width: R * 1.55, height: max(2.2, R * 0.22)), cornerRadius: R * 0.08)
        brim.fillColor = hatDark
        brim.strokeColor = .clear
        brim.position = CGPoint(x: 0, y: R * 0.88)
        h.addChild(brim)
        let crown = SKShapeNode(rectOf: CGSize(width: R * 1.0, height: R * 0.85), cornerRadius: R * 0.1)
        crown.fillColor = hatDark
        crown.strokeColor = .clear
        crown.position = CGPoint(x: 0, y: R * 1.32)
        h.addChild(crown)
        let band = SKShapeNode(rectOf: CGSize(width: R * 1.02, height: max(1.6, R * 0.18)))
        band.fillColor = red
        band.strokeColor = .clear
        band.position = CGPoint(x: 0, y: R * 1.03)
        h.addChild(band)

        head.node.addChild(h)
        head.decor = h
        Stats.shared.addSnowman()

        let B = body.r
        let bd = SKNode()
        bd.zPosition = 0.5
        for k in 0..<3 {
            let btn = SKShapeNode(circleOfRadius: max(0.8, B * 0.07))
            btn.fillColor = NSColor(calibratedWhite: 0.08, alpha: 1)
            btn.strokeColor = .clear
            btn.position = CGPoint(x: 0, y: B * (0.35 - 0.33 * CGFloat(k)))
            bd.addChild(btn)
        }
        let brown = NSColor(calibratedRed: 0.42, green: 0.28, blue: 0.16, alpha: 1)
        for sx in [-1.0, 1.0] as [CGFloat] {
            let arm = CGMutablePath()
            arm.move(to: CGPoint(x: sx * B * 0.85, y: B * 0.15))
            arm.addLine(to: CGPoint(x: sx * B * 1.75, y: B * 0.65))
            arm.move(to: CGPoint(x: sx * B * 1.4, y: B * 0.45))
            arm.addLine(to: CGPoint(x: sx * B * 1.55, y: B * 0.85))
            let stick = SKShapeNode(path: arm)
            stick.strokeColor = brown
            stick.lineWidth = max(1.2, B * 0.09)
            stick.lineCap = .round
            bd.addChild(stick)
        }
        body.node.addChild(bd)
        body.decor = bd
    }

    // MARK: Snowballs

    /// Is the mouse inside the snow band of this pile (a bit below the edge up to a bit above the snow)?
    func mouseOver(_ p: Pile, _ m: CGPoint) -> Bool {
        guard let c = p.col(at: m.x), !p.occ[c] else { return false }
        return m.y >= p.topY - 6 && m.y <= p.topY + p.h[c] + 14
    }

    /// Which snow surface is the mouse hovering over? Dock first, then windows front to back, then the ground.
    func surfaceUnderMouse(_ m: CGPoint) -> Pile? {
        // Hovering over a snowball counts as hovering over the snow it sits on. Without this, a big ball
        // stops rolling as soon as the cursor rises above the thin snow band, which makes pushing jerky.
        for b in balls where !b.falling && !b.dragging && !b.node.isHidden && b.below == nil {
            guard let p = b.pile, abs(m.x - b.x) < b.r + 8 else { continue }
            if m.y >= p.topY - 6 && m.y <= b.y + b.r + 8 { return p }
        }
        if let d = dockPile, mouseOver(d, m) { return d }
        if let dr = dockRect, dr.contains(m) { return nil }
        for item in order {
            if let p = piles[item.id], mouseOver(p, m) { return p }
            if item.rect.contains(m) { return nil }      // over a window's content
        }
        if let g = ground, mouseOver(g, m) { return g }
        return nil
    }

    func updateRolling(_ dt: CGFloat, at m: CGPoint, engaged: Bool) {
        guard engaged else {
            activeBall = nil
            lastRollMouse = nil
            return
        }
        let previous = lastRollMouse ?? m
        lastRollMouse = m
        guard dt > 0 else { return }

        if let ball = activeBall, let pile = ball.pile, !ball.falling, !ball.node.isHidden, above(ball) == nil,
           abs(m.y - pile.topY) < max(42, ball.y - pile.topY + ball.r + 14) {
            // Keep pushing past the rim so the ball can roll off the ledge.
            rollTowardCursor(ball, on: pile, x: m.x, dt: dt)
            return
        }
        activeBall = nil

        let dx = m.x - previous.x
        let dy = m.y - previous.y
        guard abs(dx) >= max(0.1, abs(dy)) else { return }

        // A fast sweep can cross a snow patch between two pointer samples.
        let steps = max(1, min(32, Int(ceil(abs(dx) / Cfg.colW))))
        for step in 0...steps {
            let progress = CGFloat(step) / CGFloat(steps)
            let point = CGPoint(x: previous.x + dx * progress, y: previous.y + dy * progress)
            guard let pile = surfaceUnderMouse(point) else { continue }
            if let ball = balls.first(where: { !$0.falling && !$0.dragging && !$0.node.isHidden &&
                $0.pile === pile && abs($0.x - point.x) < $0.r + 10 }) {
                guard above(ball) == nil else { return }
                activeBall = ball
                rollTowardCursor(ball, on: pile, x: m.x, dt: dt)
                return
            }
            guard let column = pile.col(at: point.x), !pile.occ[column], pile.h[column] > 0.5,
                  let ballTex, let speckTex else { continue }
            let ball = Snowball(body: ballTex, specks: speckTex)
            ball.x = point.x
            ball.pile = pile
            ball.y = pile.surface(column) + ball.r
            ball.layout()
            world.addChild(ball.node)
            balls.append(ball)
            activeBall = ball
            trimBalls()
            rollTowardCursor(ball, on: pile, x: m.x, dt: dt)
            return
        }
    }

    private func rollTowardCursor(_ b: Snowball, on p: Pile, x: CGFloat, dt: CGFloat) {
        let oldX = b.x
        let margin = p === ground ? b.r : -2
        let target = min(max(x, p.minX + margin), p.minX + p.width - margin)
        let rollX = oldX + (target - oldX) * (1 - exp(-42 * dt))
        let moved = rollX - oldX
        let speed = max(-320, min(320, moved / dt))
        b.slideVx += (speed - b.slideVx) * (1 - exp(-24 * dt))
        if abs(moved) > 0.01 {
            roll(b, on: p, to: rollX)
            guard !b.falling else { return }
            if abs(b.x - oldX) > 0.01 {
                push(from: b, oldX: oldX, dir: moved > 0 ? 1 : -1, on: p)
            }
        }
        if p !== ground && p.col(at: b.x) == nil {
            activeBall = nil
            b.drop(vel: CGVector(dx: b.slideVx + (b.x < p.minX ? -35 : 35), dy: 8), keepStack: true)
        }
    }

    /// Roll across the snow, growing the ball up to its maximum radius.
    func roll(_ b: Snowball, on p: Pile, to targetX: CGFloat) {
        let travel = targetX - b.x
        guard abs(travel) > 0.01 else { return }
        let contact = rollingBuddyContact(for: b, on: p, travel: travel)
        let newX = contact?.x ?? targetX
        let moved = newX - b.x
        var collected: CGFloat = 0
        let from = min(b.x, newX) - b.r * 0.8
        let to = max(b.x, newX) + b.r * 0.8
        let frac = 1 - exp(-0.42 * abs(moved) / b.r)
        if let c0 = p.col(at: max(from, p.minX)), let c1 = p.col(at: min(to, p.minX + p.width - 0.01)), c0 <= c1 {
            for c in c0...c1 where !p.occ[c] {
                let take = p.h[c] * frac
                p.h[c] -= take
                collected += take
            }
        }
        if collected > 0 {
            p.dirty = true
            // Ball area grows by the snow area it picked up
            let area = CGFloat.pi * b.r * b.r + collected * Cfg.colW
            b.r = min(Cfg.ballMaxRadius, (area / .pi).squareRoot())
        }
        if collected > 0.7, abs(moved) > 2, let c = p.col(at: newX) {
            spawnClump(at: CGPoint(x: newX, y: p.surface(c)), vel: CGVector(dx: rnd(-24, 24), dy: rnd(32, 69)),
                       sourceID: -3, discardOnLanding: true)
        }
        b.x = newX
        b.specks.zRotation -= moved / b.r     // roll
        if let contact {
            reactToRolledSnowball(contact.buddy, ball: b, on: p, direction: travel > 0 ? 1 : -1)
        }
    }

    /// The moving ball pushes any ball it touches in front of it; that ball can push the next one, and so on.
    /// A ball pushed past the end of a surface falls off.
    func push(from b: Snowball, oldX: CGFloat, dir: CGFloat, on p: Pile) {
        // Look for balls ahead of where the pusher *was*: after a fast mouse move it may already have
        // jumped past a ball, and that ball must still be pushed instead of being passed through.
        let ahead = balls
            .filter { $0 !== b && !$0.falling && !$0.dragging && $0.below == nil && $0.pile === p && ($0.x - oldX) * dir > 0 }
            .sorted { abs($0.x - oldX) < abs($1.x - oldX) }
        var pusher = b
        for o in ahead {
            let need = pusher.x + dir * (pusher.r + o.r)     // where o must be to just touch the pusher
            guard (need - o.x) * dir > 0 else { break }       // not touching: the chain stops here
            let lo = p === ground ? (p.minX + o.r) : p.minX
            let hi = p === ground ? (p.minX + p.width - o.r) : (p.minX + p.width)
            if need < lo || need > hi {
                o.x = need
                o.drop(vel: CGVector(dx: dir * 140, dy: 25), keepStack: true, burst: false)
            } else {
                roll(o, on: p, to: need)
                if o.falling { break }
            }
            pusher = o
        }
    }

    func trimBalls() {
        while balls.count > Cfg.maxBalls,
              let i = balls.firstIndex(where: { !$0.falling && !$0.dragging && $0.decor == nil && $0 !== activeBall }) {
            balls[i].node.removeFromParent()
            balls.remove(at: i)
        }
    }

    func shatterStack(_ baseBall: Snowball, on p: Pile) {
        let st = stack(from: base(of: baseBall))
        removeDecor(stackOf: baseBall)
        for (idx, part) in st.enumerated() {
            if idx == 0 {
                splat(part, on: p)
            } else {
                poof(part)
            }
            part.below = nil
            part.pile = nil
            if part !== baseBall {
                part.markedForRemoval = true
            }
        }
    }

    func stepBalls(_ dt: CGFloat) {
        let settleBlend = 1 - exp(-32 * dt)
        var i = balls.count - 1
        while i >= 0 {
            let b = balls[i]
            if b.markedForRemoval {
                b.node.removeFromParent()
                balls.remove(at: i)
                i -= 1
                continue
            }
            var gone = false
            if b.falling {
                if (b.burstOnLand || b.shooter != nil), b.decor != nil {
                    b.decor?.removeFromParent(); b.decor = nil
                }
                b.node.zPosition = 6.5
                let previous = CGPoint(x: b.x, y: b.y)
                b.vel.dy -= Cfg.gravity * dt
                b.x += b.vel.dx * dt
                b.y += b.vel.dy * dt
                if b.decor == nil && above(b) == nil {
                    b.specks.zRotation -= b.vel.dx * dt / b.r
                }
                let landing = b.vel.dy < 0 ? snowContact(from: CGPoint(x: previous.x, y: previous.y - b.r),
                                                         to: CGPoint(x: b.x, y: b.y - b.r)) : nil
                if b.thrownByPlayer && b.vel.dy < 0 && b.decor == nil && above(b) == nil {
                    let end = landing.map { CGPoint(x: $0.x, y: $0.pile.surface($0.col) + b.r) }
                        ?? CGPoint(x: b.x, y: b.y)
                    if let contact = thrownBuddyContact(from: previous, to: end, radius: b.r),
                       reactToThrownSnowball(contact.buddy, ball: b, at: contact.point) {
                        b.layout()
                        i -= 1
                        continue
                    }
                }
                if let (p, c, x) = landing {
                    b.thrownByPlayer = false
                    let surface = p.surface(c)
                    let fallDist = b.dropStartY - (surface + b.r)
                    b.x = x
                    b.y = surface + b.r
                    let shouldShatter: Bool = {
                        if b.burstOnLand || b.shooter != nil { return true }
                        if p === ground { return fallDist > 150 || abs(b.vel.dy) > 550 }
                        if p === dockPile { return fallDist > 95 || abs(b.vel.dy) > 250 }
                        return false
                    }()
                    if shouldShatter {
                        shatterStack(b, on: p)
                        gone = true
                    } else if above(b) == nil, b.decor == nil,
                              let target = stackTarget(for: b),
                              abs(target.y - (p.topY + target.r)) < 60 {
                        // Rolled off a higher window directly onto another resting snowball -> stack!
                        b.falling = false
                        b.pile = nil
                        b.below = target
                        b.vel = .zero
                        let st = stack(from: base(of: b))
                        for (idx, x) in st.enumerated() { x.node.zPosition = 6.5 + CGFloat(idx) * 0.3 }
                        if st.count == 3 { makeSnowman(st) }
                    } else {
                        // Rolled/dropped onto a window below (or gently set on Dock): land intact!
                        b.falling = false
                        b.pile = p
                        b.slideVx = max(-170, min(170, b.vel.dx * 0.42))
                        b.vel = .zero
                        b.y = surface + b.r - 0.5
                        for (idx, x) in stack(from: b).enumerated() { x.node.zPosition = 6.5 + CGFloat(idx) * 0.3 }
                        for _ in 0..<5 {
                            spawnClump(at: CGPoint(x: b.x + rnd(-b.r, b.r), y: p.topY + 2),
                                       vel: CGVector(dx: rnd(-70, 70), dy: rnd(30, 100)),
                                       sourceID: -3, discardOnLanding: true)
                        }
                    }
                } else if b.shooter != nil, Cfg.christmasTreesEnabled, let hitTree = treeAt(CGPoint(x: b.x, y: b.y)) {
                    // 雪球砸中圣诞树：溅起雪雾并晃动圣诞树
                    triggerTreeTap(hitTree)
                    poof(b)
                    gone = true
                } else if b.shooter != nil, let hitSnowman = balls.first(where: { $0 !== b && !$0.falling && $0.decor != nil && hypot(b.x - $0.x, b.y - $0.y) < $0.r + b.r + 4 }) {
                    // 炮弹雪球砸中雪人：震散雪人并爆开雪雾
                    for part in stack(from: base(of: hitSnowman)) {
                        removeDecor(stackOf: part)
                        part.drop(vel: CGVector(dx: rnd(-120, 120), dy: rnd(90, 210)), keepStack: false, burst: true)
                    }
                    poof(b)
                    gone = true
                } else if b.shooter != nil, let hitBuddy = buddies.first(where: { $0 !== b.shooter && !$0.falling && $0.wallSide == 0 && t - $0.lastShotT > 0.7 && abs(b.x - $0.x) < 22 && abs(b.y - ($0.y + 18)) < 26 }) {
                    // 炮弹雪球打中其他卡通伙伴：惊跳冒星花！
                    hitBuddy.vy = 200
                    hitBuddy.falling = true
                    spawnBurstParticles(at: CGPoint(x: hitBuddy.x, y: hitBuddy.y + 30), hearts: false)
                    poof(b)
                    gone = true
                } else if b.y < -b.r * 2 || b.x < -100 || b.x > size.width + 100 {
                    gone = true
                }
            } else if b.dragging {
                // position is set by stepDrag
            } else if let under = b.below {
                if !balls.contains(where: { $0 === under }) {
                    b.drop(vel: .zero, keepStack: false, burst: false)
                } else {
                    b.x = under.x
                    b.y = under.y + under.r + b.r * 0.82   // stays stacked even while base falls/slides/drags
                    b.node.isHidden = under.node.isHidden
                }
            } else if let p = b.pile {
                if b !== activeBall {
                    if abs(b.slideVx) > 2 {
                        let oldX = b.x
                        let nextX = oldX + b.slideVx * dt
                        if above(b) == nil {
                            roll(b, on: p, to: nextX)
                            if !b.falling && abs(b.x - oldX) > 0.01 {
                                push(from: b, oldX: oldX, dir: b.slideVx > 0 ? 1 : -1, on: p)
                            }
                        } else {
                            b.x = nextX
                        }
                        b.slideVx *= exp(-5.6 * dt)
                    } else {
                        b.slideVx = 0
                    }
                }
                if !b.falling {
                    if p !== ground && p.col(at: b.x) == nil {
                        // Rolled past the edge of a window or Dock onto whatever is below
                        b.drop(vel: CGVector(dx: b.slideVx, dy: 5), keepStack: true, burst: false)
                    } else {
                        if p === ground {
                            b.x = min(max(b.x, p.minX + b.r), p.minX + p.width - b.r)
                        }
                        if let c = p.col(at: b.x) {
                            b.node.isHidden = p.occ[c]     // hidden behind a window in front
                            let contactY = p.surface(c) + b.r - min(p.h[c], b.r * 0.36) - 0.5
                            b.y += (contactY - b.y) * settleBlend
                        } else {
                            b.node.isHidden = true
                        }
                    }
                }
            } else {
                b.drop(vel: .zero)                 // lost its support (e.g. the ball below was removed)
            }
            if gone {
                b.node.removeFromParent()
                balls.remove(at: i)
            } else {
                b.layout()
            }
            i -= 1
        }
        // Clean up any upper snowman balls marked for removal when their base shattered this frame
        for j in balls.indices.reversed() where balls[j].markedForRemoval {
            balls[j].node.removeFromParent()
            balls.remove(at: j)
        }
        // Sync upper tiers of stacked snowmen in bottom-up order so they never lag 1 frame behind a moving/falling base
        for baseBall in balls where baseBall.below == nil && above(baseBall) != nil {
            var cur = baseBall
            while let nxt = above(cur) {
                nxt.x = cur.x
                nxt.y = cur.y + cur.r + nxt.r * 0.82
                nxt.node.isHidden = cur.node.isHidden
                nxt.layout()
                cur = nxt
            }
        }
    }

    /// Returns the first surface crossed in this frame.
    func landingSurface(x: CGFloat, from top: CGFloat, to bottom: CGFloat) -> Pile? {
        snowContact(from: CGPoint(x: x, y: top), to: CGPoint(x: x, y: bottom))?.pile
    }

    func snowContact(from start: CGPoint, to end: CGPoint, includeWindows: Bool = true,
                     ignoring sourceID: Int? = nil, below ledgeY: CGFloat = .greatestFiniteMagnitude) -> (pile: Pile, col: Int, x: CGFloat)? {
        let drop = start.y - end.y
        guard drop > 0 else { return nil }
        let dx = end.x - start.x
        let minX = min(start.x, end.x), maxX = max(start.x, end.x)
        var hit: (pile: Pile, col: Int, x: CGFloat)?
        var highest = end.y
        func check(_ p: Pile, id: Int) {
            guard sourceID != id, p.topY < ledgeY - 0.5, p.topY <= start.y,
                  let first = p.col(at: max(minX, p.minX)),
                  let last = p.col(at: min(maxX, (p.minX + p.width).nextDown)), first <= last else { return }
            for c in first...last where !p.occ[c] {
                let surface = p.surface(c)
                guard surface > highest, surface <= start.y else { continue }
                let x = start.x + dx * ((start.y - surface) / drop)
                guard p.col(at: x) == c else { continue }
                highest = surface
                hit = (p, c, x)
            }
        }
        if let d = dockPile { check(d, id: Self.dockID) }
        if includeWindows {
            for item in order {
                if let p = piles[item.id] { check(p, id: item.id) }
            }
        }
        if let g = ground {
            check(g, id: -4)
            // The floor also catches objects that start inside a bank or behind a window.
            if hit == nil, sourceID != -4, g.topY < ledgeY - 0.5,
               let c = g.col(at: end.x), end.y < g.surface(c) {
                return (g, c, end.x)
            }
        }
        return hit
    }

    /// A falling ball bursts where it lands: its snow becomes a mound on that surface, plus a puff of powder
    func splat(_ b: Snowball, on p: Pile) {
        if let c0 = p.col(at: b.x) {
            let snow = CGFloat.pi * b.r * b.r * 0.7 / Cfg.colW     // ball area -> total column height
            let half = max(2, Int(b.r * 1.4 / Cfg.colW))
            var sum: CGFloat = 0
            for o in -half...half { sum += 1 - abs(CGFloat(o)) / CGFloat(half + 1) }
            for o in -half...half {
                let i = c0 + o
                guard i >= 0, i < p.count, !p.occ[i] else { continue }
                let w = (1 - abs(CGFloat(o)) / CGFloat(half + 1)) / sum
                p.h[i] = min(p.caps[i], p.h[i] + snow * w)
            }
            p.dirty = true
        }
        for _ in 0..<min(14, Int(b.r * 0.6) + 2) {
            spawnClump(at: CGPoint(x: b.x + rnd(-b.r, b.r), y: b.y - b.r * 0.5 + rnd(0, b.r * 0.5)),
                       vel: CGVector(dx: b.vel.dx * 0.2 + rnd(-90, 90), dy: rnd(60, 180)),
                       sourceID: -3, discardOnLanding: true)
        }
    }

    /// A falling snowball bursts into loose snow when it hits the ground
    func poof(_ b: Snowball) {
        let n = min(40, Int(b.r * 1.6))
        for _ in 0..<n {
            spawnClump(at: CGPoint(x: b.x + rnd(-b.r, b.r), y: b.y + rnd(-b.r * 0.5, b.r * 0.5)),
                       vel: CGVector(dx: b.vel.dx * 0.3 + rnd(-90, 90), dy: rnd(40, 170)),
                       sourceID: -3, discardOnLanding: true)
        }
    }

    // Read all window frames (macOS origin is top-left, SpriteKit is bottom-left, so flip y)
    func pollWindows(dt: CGFloat) {
        let H = size.height
        // Display bounds in the same top-left global coordinates CGWindowBounds uses,
        // so each window is size-checked against the screen it actually sits on
        let myDisplay = CGDisplayBounds(CGMainDisplayID())
        var displays: [CGRect] = []
        var dispCount: UInt32 = 0
        var dispIDs = [CGDirectDisplayID](repeating: 0, count: 16)
        if CGGetActiveDisplayList(16, &dispIDs, &dispCount) == .success {
            displays = (0..<Int(dispCount)).map { CGDisplayBounds(dispIDs[$0]) }
        }
        if displays.isEmpty { displays = [myDisplay] }
        var newOrder: [(id: Int, rect: CGRect)] = []
        var foundFullscreen = false
        let info = Cfg.useWindowPositions
            ? CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]]
            : nil
        if let info {
            for w in info {
                guard let layerN = w[kCGWindowLayer as String] as? NSNumber, layerN.intValue == 0,
                      let pidN = w[kCGWindowOwnerPID as String] as? NSNumber, pidN.int32Value != myPID,
                      let numN = w[kCGWindowNumber as String] as? NSNumber,
                      let bd = w[kCGWindowBounds as String] as? NSDictionary,
                      let b = CGRect(dictionaryRepresentation: bd as CFDictionary) else { continue }
                let alpha = (w[kCGWindowAlpha as String] as? NSNumber)?.doubleValue ?? 1
                if alpha < 0.05 || b.width < 80 || b.height < 40 { continue }
                // Windows living on another display never collect snow in this overlay
                if !b.intersects(myDisplay) { continue }
                func overlap(_ d: CGRect) -> CGFloat {
                    let i = d.intersection(b)
                    return i.isNull ? 0 : i.width * i.height
                }
                let host = displays.max(by: { overlap($0) < overlap($1) }) ?? myDisplay
                if b.width >= host.width * 0.99 && b.height >= host.height * 0.99 {
                    let owner = (w[kCGWindowOwnerName as String] as? String) ?? ""
                    if owner != "Finder" && owner != "Dock" && owner != "Wallpaper" {
                        foundFullscreen = true
                    }
                    continue
                }
                // Fullscreen or maximized windows act as the backdrop: no pile on top,
                // no ground occlusion, so the snow falls through and collects at the bottom.
                if b.width >= host.width * 0.92 && b.height >= host.height * 0.85 { continue }
                newOrder.append((id: numN.intValue,
                                 rect: CGRect(x: b.minX, y: H - b.maxY, width: b.width, height: b.height)))
            }
        }

        if foundFullscreen != hasFullscreenApp {
            hasFullscreenApp = foundFullscreen
            spaceGraceUntil = t + 1.0
            onFullscreenChange?(foundFullscreen)
        }

        // During a Space switch the whole list swaps out at once; departing windows
        // vanish silently (no snow burst) and arriving ones must not look "dragged"
        let spaceSwitching = t < spaceGraceUntil

        // Closed / minimized windows (or Snow on Windows disabled): drop snow
        let alive = Cfg.snowOnWindows ? Set(newOrder.map { $0.id }) : Set<Int>()
        for (id, pile) in piles where !alive.contains(id) {
            if !spaceSwitching { release(pile, vel: .zero, id: id) }
            pile.remove()
            piles[id] = nil
        }

        if Cfg.snowOnWindows {
            // 紧贴窗口顶部左右圆角肩部内缘，避免积雪与底层蓝灰阴影悬空凸出窗口圆角
            let winInset: CGFloat
            if #available(macOS 26.0, *) {
                winInset = 10.0
            } else {
                winInset = 6.5
            }
            for item in newOrder {
                let id = item.id, r = item.rect
                let pileMinX = r.minX + winInset
                let pileW = max(24, r.width - winInset * 2)
                if let pile = piles[id] {
                    moveWindowPile(pile, id: id, minX: pileMinX, topY: r.maxY, width: pileW,
                                   dt: dt, canShake: !spaceSwitching)
                } else {
                    piles[id] = Pile(minX: pileMinX, topY: r.maxY, width: pileW, maxH: Cfg.windowPileMax, parent: world)
                }
            }
        }
        order = Cfg.snowOnWindows ? newOrder : []

        if Cfg.snowOnDock || Cfg.christmasTreesEnabled || Cfg.dockBuddyEnabled {
            // Check visibility in every existing window snapshot. Dock geometry is slower to fetch.
            dockIsHidden = info.map { !DockTracker.isVisible(on: myDisplay, in: $0) } ?? false
            dockAcc += dt
            let dockPollInterval: CGFloat = NSEvent.mouseLocation.y < 150 ? 0.09 : 0.45
            if dockIsHidden {
                dockAcc = 1
                if dockRect != nil { applyDockFrame(nil) }
            } else if dockAcc >= dockPollInterval {
                updateDock()
            }
        }

        computeOcclusion()
        for p in piles.values { p.redraw() }
        dockPile?.redraw()
        ground?.redraw()
    }

    func moveWindowPile(_ pile: Pile, id: Int, minX: CGFloat, topY: CGFloat, width: CGFloat,
                        dt: CGFloat, canShake: Bool) {
        let oldMinX = pile.minX
        let oldWidth = pile.width
        let resizing = abs(width - oldWidth) > 0.5
        let dx = resizing ? 0 : minX - oldMinX
        let dy = topY - pile.topY
        let moving = resizing || dx != 0 || dy != 0
        let velocity = canShake && !resizing && dt > 0 ? CGVector(dx: dx / dt, dy: dy / dt) : .zero
        let shake = pile.shake(velocity: velocity, at: t, enabled: canShake && !resizing)
        guard moving || shake != nil else { return }
        if resizing {
            pile.resize(minX: minX, width: width)
        } else {
            pile.minX = minX
        }
        pile.topY = topY

        for b in balls where b.pile === pile {
            b.x += dx
            b.y += dy
            if pile.col(at: b.x) == nil { b.drop(vel: .zero, keepStack: true) }
        }
        if let shake { release(pile, vel: shake.fling, id: id, fraction: shake.fraction) }

        let flingX = shake.map { max(-220, min(220, $0.fling.dx * 0.3)) } ?? 0
        let hardShake = (shake?.fraction ?? 0) > 0.46
        for buddy in buddies where buddy.windowPile === pile && !buddy.falling {
            buddy.x += dx
            buddy.y += dy
            if hardShake || pile.col(at: buddy.x) == nil {
                buddy.windowPile = nil
                buddy.falling = true
                buddy.vx = flingX
                buddy.vy = 30
            }
        }
        for g in droppedGifts where g.resting && g.restingPile === pile {
            // Preserve where the gift sits along the ledge when either edge moves.
            let offset = (g.node.position.x - oldMinX) / oldWidth
            g.node.position.x = pile.minX + offset * pile.width
            g.node.position.y += dy
            if hardShake || pile.col(at: g.node.position.x) == nil {
                g.resumeFalling(velocity: CGVector(dx: flingX, dy: 20))
            }
        }
        for tr in trees where !tr.falling && !tr.removing && tr.windowPile === pile && hardShake {
            tr.windowPile = nil
            tr.node.isHidden = false
            tr.falling = true
            tr.vx = flingX
            tr.vy = 40
        }
    }

    private func updateDock() {
        dockTracker.fetchFrame { [weak self] frame in
            guard let self, !self.dockIsHidden else { return }
            self.dockAcc = 0
            self.applyDockFrame(frame)
        }
    }

    private func applyDockFrame(_ f: CGRect?) {
        guard Cfg.snowOnDock || Cfg.christmasTreesEnabled || Cfg.dockBuddyEnabled else { return }
        var r: CGRect? = nil
        var glass: CGRect? = nil
        if let f = f {
            // f 是外层 Dock 毛玻璃胶囊区域（顶部左上原点坐标），转换为场景左下原点坐标
            let rawBottomY = size.height - f.maxY
            let rawTopY = size.height - f.minY
            var glassTopY = rawTopY - 4.0
            if let screen = NSScreen.screens.first {
                let reserved = screen.visibleFrame.minY - screen.frame.minY
                if reserved > 10 && reserved <= rawTopY + 2 {
                    glassTopY = reserved - 4.0
                }
            }
            let glassBottomY = max(5.0, rawBottomY + 5.0)
            if f.midX >= 0 && f.midX < size.width && f.width > f.height && rawBottomY < 40 && glassTopY > 12 {
                let gRect = CGRect(x: f.minX, y: glassBottomY, width: f.width, height: max(12, glassTopY - glassBottomY))
                // 鼠标悬停在 Dock 上触发图标放大时，若未开启“Dock 放大震落积雪”，保持积雪宽度稳定不裁边
                if !Cfg.dockHoverDropSnow, dockRect != nil, dockGlassRect != nil {
                    let m = NSEvent.mouseLocation
                    if gRect.insetBy(dx: -36, dy: -26).contains(m) {
                        return
                    }
                }
                glass = gRect
                // 顶部积雪内收紧贴两侧圆角肩部：完整覆盖最左 Finder 与最右废纸篓/最小化窗口，同时绝不悬空
                let snowInset: CGFloat
                if #available(macOS 26.0, *) {
                    snowInset = 8.0
                } else {
                    snowInset = 6.5
                }
                r = CGRect(x: gRect.minX + snowInset, y: gRect.minY,
                           width: max(60, gRect.width - snowInset * 2), height: gRect.height)
            }
        } else if !dockIsHidden, let screen = NSScreen.screens.first {
            let reserved = screen.visibleFrame.minY - screen.frame.minY
            if reserved > 20 {
                let width = size.width * 0.65
                let x = (size.width - width) * 0.5
                let height = max(12, reserved - 9)
                glass = CGRect(x: x - 8, y: 5, width: width + 16, height: height)
                r = CGRect(x: x, y: 5, width: width, height: height)
            }
        }
        if let old = dockRect, let r = r,
           abs(old.minX - r.minX) < 0.5, abs(old.width - r.width) < 0.5, abs(old.maxY - r.maxY) < 0.5,
           (Cfg.snowOnDock == (dockPile != nil)) {
            dockGlassRect = glass
            return
        }
        // Dock 尺寸变化（应用放大/打开新应用）：若开启“Dock 放大震落积雪”，将 Dock 积雪与所有雪球/雪人向上震散；关闭则平滑保留
        let prevDockPile = dockPile
        if let p = prevDockPile {
            if dockIsHidden {
                // Losing the Dock should remove its snow quietly, even with magnification shake enabled.
                for b in balls where b.pile === p { b.drop(vel: .zero, keepStack: true) }
                for b in buddies where b.prefersDock && b.windowPile == nil && b.y > 2 && !b.falling
                    && b.wallSide == 0 && b.ladderNode == nil && b !== draggedBuddy {
                    b.vx = 0
                    b.vy = 0
                    b.falling = true
                }
            } else if Cfg.dockHoverDropSnow || r == nil || !Cfg.snowOnDock {
                // 震落全部 Dock 积雪以及停在 Dock 上的所有雪球与雪人（含三层雪人上层球）
                let shakeVel = Cfg.dockHoverDropSnow ? CGVector(dx: rnd(-70, 70), dy: 210) : .zero
                for b in balls where !b.falling && !b.dragging && base(of: b).pile === p {
                    removeDecor(stackOf: b)
                    b.drop(vel: CGVector(dx: rnd(-115, 115), dy: rnd(130, 250)))
                }
                release(p, vel: shakeVel, id: SnowScene.dockID)
            }
            p.remove()
            dockPile = nil
        }
        dockRect = r
        dockGlassRect = glass
        computeOcclusion()
        if let r = r, Cfg.snowOnDock {
            let newPile = Pile(minX: r.minX, topY: r.maxY + Cfg.dockTopOffset, width: r.width,
                               maxH: Cfg.dockPileMax, parent: world)
            if !Cfg.dockHoverDropSnow, let oldP = prevDockPile {
                newPile.copySnow(from: oldP)
                for b in balls where b.pile === oldP {
                    b.pile = newPile
                    b.y = newPile.topY + b.r - 1.5
                    b.x = max(newPile.minX + b.r, min(newPile.minX + newPile.width - b.r, b.x))
                    b.layout()
                }
            }
            dockPile = newPile
        }
        if trees.isEmpty { rebuildTrees() } else { syncTreeTargets() }
    }

    // Parts of a window top hidden behind a front window get no snow and aren't drawn
    func computeOcclusion() {
        for (i, item) in order.enumerated() {
            guard let p = piles[item.id] else { continue }
            for c in 0..<p.count {
                let pt = CGPoint(x: p.colX(c), y: p.topY + 1)
                var o = pt.x < 0 || pt.x > size.width || pt.y > size.height
                if !o {
                    for j in 0..<i where order[j].rect.contains(pt) { o = true; break }
                }
                if o != p.occ[c] {
                    p.occ[c] = o
                    p.dirty = true
                }
            }
        }
        if let g = ground {
            let newGap: (minX: CGFloat, maxX: CGFloat, maxH: CGFloat)? = {
                guard let gr = dockGlassRect ?? dockRect else { return nil }
                return (gr.minX, gr.maxX, max(5.5, gr.minY + 0.5))
            }()
            let gapChanged = (g.dockGapZone == nil) != (newGap == nil)
                || (g.dockGapZone != nil && newGap != nil && (abs(g.dockGapZone!.minX - newGap!.minX) > 0.5 || abs(g.dockGapZone!.maxX - newGap!.maxX) > 0.5))
            if gapChanged {
                g.dockGapZone = newGap
                g.caps = (0..<g.count).map { i in
                    let edgeDist = min(CGFloat(i) + 0.5, CGFloat(g.count - i) - 0.5) * Cfg.colW
                    let t = min(1, edgeDist / (g.maxH * 2.2))
                    return g.maxH * t.squareRoot()
                }
                g.applyDockGapCap()
            }
            for c in 0..<g.count {
                let x = g.colX(c)
                let pt = CGPoint(x: x, y: 1)
                var o = false
                for item in order where item.rect.contains(pt) { o = true; break }
                if o != g.occ[c] {
                    g.occ[c] = o
                    g.dirty = true
                }
            }
        }
    }

    @inline(__always) func styleSnowflake(_ f: Flake) {
        let diameter = f.baseVisualSize * Cfg.flakeSizeScale
        if f.nearCamera {
            let smear = min(5, hypot(f.vel.dx, f.vel.dy) * 0.024)
            f.node.zRotation = atan2(f.vel.dx, -f.vel.dy)
            f.node.size = CGSize(width: diameter, height: diameter + smear)
            f.node.alpha = f.baseAlpha
        } else {
            let flutter = 0.88 + 0.12 * sin(t * 2.5 * f.swayFreq + f.phase)
            f.node.size = CGSize(width: diameter * flutter, height: diameter)
            f.node.alpha = f.baseAlpha * flutter
        }
    }

    func rescaleFlakeSpeeds(from oldSpeed: CGFloat, to newSpeed: CGFloat) {
        guard oldSpeed > 0.01 else { return }
        let ratio = newSpeed / oldSpeed
        for f in flakes where !f.isClump {
            f.vel.dy *= ratio
        }
    }

    func stepFlakes(_ dt: CGFloat) {
        // A few sines at different frequencies add up to gusty wind, scaled by snow intensity + user windBias
        let gust = (14 * sin(t * 0.11) + 9 * sin(t * 0.37 + 1.3) + 6 * sin(t * 0.9 + 0.4)) * Cfg.gustScale
        let wind = Cfg.windBias * 150 + gust
        var normal = 0
        var i = flakes.count - 1
        while i >= 0 {
            let f = flakes[i]
            var p = f.node.position
            var previous = p

            if f.isClump {
                f.vel.dy = max(-920, f.vel.dy - Cfg.gravity * (f.discardOnLanding ? 0.42 : 1) * dt)
                f.vel.dx *= exp(-(f.discardOnLanding ? 2.2 : 0.95) * dt)
                p.x += (f.vel.dx + wind * (f.discardOnLanding ? 0.50 : 0.18)) * dt
                p.y += f.vel.dy * dt
                f.node.zRotation += f.spin * dt
                if f.discardOnLanding { f.node.alpha *= exp(-3.4 * dt) }
            } else {
                let flutter = sin(t * f.swayFreq + f.phase)
                let eddy = 12 * sin(t * 0.78 + p.y * 0.011 + p.x * 0.003)
                let airSpeed = (wind + eddy) * f.windFactor + flutter * f.swayAmp
                f.vel.dx += (airSpeed - f.vel.dx) * (1 - exp(-3.5 * dt))
                p.x += f.vel.dx * dt
                p.y += f.vel.dy * (1 + 0.12 * flutter) * dt
                if p.x < -40 || p.x > size.width + 40 {
                    p.x += p.x < -40 ? size.width + 80 : -size.width - 80
                    previous.x = p.x
                }
                f.node.zRotation += dt * f.spin
            }

            var gone = false
            let source = f.isClump && (f.canSettle || t < f.ignoreUntil) ? f.ignoreID : nil
            if let (pile, c, x) = snowContact(from: previous, to: p, includeWindows: !f.inFront,
                                              ignoring: source, below: f.settleBelowY) {
                let surface = pile.surface(c)
                let deposit = !f.discardOnLanding && !pile.occ[c] && (f.canSettle || (!cleanupActive && t >= cleanupGraceUntil))
                if deposit && f.canSettle && f.rebounds == 0 && f.vel.dy < -180 && f.snowLoad > 2.5 {
                    f.rebounds = 1
                    f.vel.dy *= -0.24
                    f.vel.dx *= 0.52
                    p = CGPoint(x: x, y: surface + 0.65)
                    f.spin *= 0.6
                } else {
                    if deposit {
                        let fallLoad = f.size * (pile === dockPile ? 0.58 * Cfg.dockGain : 0.58)
                        pile.add(at: c, amount: f.isClump ? f.snowLoad : fallLoad)
                        if pile === dockPile && !f.isClump, let g = ground, let gc = g.col(at: x), !g.occ[gc] {
                            g.add(at: gc, amount: f.size * 0.44)
                        }
                    }
                    if !f.isClump { Stats.shared.addFlakeLanded() }
                    gone = true
                }
            }
            if !gone {
                // Flakes that fall "behind" a window disappear
                if !f.inFront && !f.isClump {
                    for item in order where item.rect.contains(p) { gone = true; break }
                }
                if p.y < -20 { gone = true }
                if f.isClump && (p.x < -80 || p.x > size.width + 80) { gone = true }
                if f.discardOnLanding && f.node.alpha < 0.025 { gone = true }
            }

            if gone {
                recycle(at: i)
            } else {
                if !f.isClump {
                    styleSnowflake(f)
                    normal += 1
                }
                f.node.position = p
            }
            i -= 1
        }

        // Top up flakes (max 14 per frame so switching to blizzard fills the sky quickly)
        if snowfallEnabled && weather == .snow {
            let deficit = min(14, Cfg.effectiveTargetFlakes - normal)
            if deficit > 0 { for _ in 0..<deficit { spawnFlake() } }
        }
    }

}
