import AppKit
import AVFoundation
import SpriteKit

/// The overlay draws these effects itself and keeps all interaction in memory.
@MainActor final class HearthEffects: SKNode {
    private let fireplace = SKNode()
    private let frost = SKNode()
    private let globe = SKNode()
    private var flames: [SKShapeNode] = []
    private var globeFlakes: [SKShapeNode] = []
    private var frostTiles: [SKSpriteNode] = []
    private var frostColumns = 0
    private let frostStep: CGFloat = 40
    private var canvas: CGSize = .zero
    private var lastBrush: CGPoint?
    private var player: AVAudioPlayer?

    var fireOn: Bool {
        get { !fireplace.isHidden }
        set {
            fireplace.isHidden = !newValue
            if !newValue { stopSound() }
        }
    }
    var frostOn: Bool {
        get { !frost.isHidden }
        set {
            frost.isHidden = !newValue
            lastBrush = nil
            if newValue { makeFrost() }
            else { frost.removeAllChildren(); frostTiles.removeAll() }
        }
    }
    var globeOn: Bool {
        get { !globe.isHidden }
        set { globe.isHidden = !newValue }
    }
    var soundOn: Bool { player?.isPlaying == true }

    override init() {
        super.init()
        zPosition = 25
        frost.zPosition = -1
        addChild(frost)
        addChild(fireplace)
        addChild(globe)
        frost.isHidden = true
        globe.isHidden = true
        makeFireplace()
        makeGlobe()
    }

    required init?(coder: NSCoder) { fatalError("Use init()") }

    func layout(in size: CGSize) {
        guard size != canvas else { return }
        canvas = size
        fireplace.position = CGPoint(x: min(100, size.width * 0.20), y: 36)
        globe.position = CGPoint(x: max(65, size.width - 82), y: 84)
        if frostOn { makeFrost() }
    }

    func step(time: CGFloat, pointer: CGPoint?) {
        if fireOn {
            for (index, flame) in flames.enumerated() {
                let phase = time * CGFloat(5 + index) + CGFloat(index * 13)
                flame.yScale = 0.89 + 0.17 * sin(phase) + 0.07 * sin(phase * 1.7)
                flame.zRotation = 0.10 * sin(phase * 0.74)
            }
        }
        if globeOn {
            for (index, flake) in globeFlakes.enumerated() {
                let phase = CGFloat(index) * 2.39996
                let radius = 7 + CGFloat((index * 17) % 15) * 2.4
                let angle = phase + time * (0.56 + CGFloat(index % 3) * 0.14)
                flake.position = CGPoint(x: cos(angle) * radius, y: sin(angle) * radius)
            }
        }
        if frostOn, let pointer { brush(at: pointer) }
    }

    func toggleSound() {
        if soundOn { stopSound(); return }
        guard fireOn else { return }
        do {
            let audio = try AVAudioPlayer(data: Self.crackleWAV())
            audio.numberOfLoops = -1
            audio.volume = 0.28
            if audio.play() { player = audio }
        } catch {
            NSSound.beep()
        }
    }

    func stopSound() {
        player?.stop()
        player = nil
    }

    private func makeFireplace() {
        func rect(_ w: CGFloat, _ h: CGFloat, _ x: CGFloat, _ y: CGFloat, _ color: NSColor, corner: CGFloat = 5) {
            let node = SKShapeNode(rectOf: CGSize(width: w, height: h), cornerRadius: corner)
            node.fillColor = color
            node.strokeColor = .clear
            node.position = CGPoint(x: x, y: y)
            fireplace.addChild(node)
        }
        let glow = SKSpriteNode(texture: Self.glowTexture(), size: CGSize(width: 154, height: 145))
        glow.position.y = 40
        fireplace.addChild(glow)
        let stone = NSColor(srgbRed: 0.27, green: 0.18, blue: 0.17, alpha: 1)
        rect(116, 9, 0, 2, stone)
        rect(101, 76, 0, 41, stone, corner: 10)
        rect(76, 58, 0, 34, NSColor(srgbRed: 0.10, green: 0.07, blue: 0.09, alpha: 1), corner: 9)
        rect(117, 12, 0, 79, NSColor(srgbRed: 0.51, green: 0.31, blue: 0.23, alpha: 1))
        for row in 0..<3 {
            let y = CGFloat(16 + row * 18)
            let color = NSColor(srgbRed: 0.44, green: 0.27, blue: 0.22, alpha: 0.85)
            rect(10, 2, -44, y, color, corner: 1)
            rect(10, 2, 44, y, color, corner: 1)
        }
        rect(51, 7, -3, 13, NSColor(srgbRed: 0.49, green: 0.22, blue: 0.13, alpha: 1), corner: 3)
        for (index, x) in [-23, -10, 2, 15, 23].enumerated() {
            let height = CGFloat([22, 37, 50, 34, 23][index])
            let path = CGMutablePath()
            path.move(to: CGPoint(x: -9, y: 0))
            path.addCurve(to: CGPoint(x: 2, y: height), control1: CGPoint(x: -14, y: height * 0.5),
                          control2: CGPoint(x: 0, y: height * 0.55))
            path.addQuadCurve(to: CGPoint(x: 9, y: 0), control: CGPoint(x: 18, y: height * 0.31))
            path.closeSubpath()
            let node = SKShapeNode(path: path)
            node.fillColor = index == 2 ? .systemYellow : (index % 2 == 0 ? .systemRed : .systemOrange)
            node.strokeColor = .clear
            node.position = CGPoint(x: x, y: 14)
            fireplace.addChild(node)
            flames.append(node)
        }
    }

    private func makeGlobe() {
        let glass = SKShapeNode(circleOfRadius: 46)
        glass.fillColor = NSColor(srgbRed: 0.08, green: 0.20, blue: 0.35, alpha: 0.89)
        glass.strokeColor = NSColor(srgbRed: 0.68, green: 0.89, blue: 1, alpha: 0.9)
        glass.lineWidth = 2
        globe.addChild(glass)
        let ground = SKShapeNode(ellipseOf: CGSize(width: 61, height: 14))
        ground.fillColor = .white
        ground.strokeColor = .clear
        ground.position.y = -25
        globe.addChild(ground)
        for y in [-17, -6, 5] {
            let branch = CGMutablePath()
            branch.move(to: CGPoint(x: -14, y: y))
            branch.addLine(to: CGPoint(x: 0, y: y + 24))
            branch.addLine(to: CGPoint(x: 14, y: y))
            branch.closeSubpath()
            let tree = SKShapeNode(path: branch)
            tree.fillColor = NSColor(srgbRed: 0.14, green: 0.58, blue: 0.47, alpha: 1)
            tree.strokeColor = .clear
            globe.addChild(tree)
        }
        let stand = SKShapeNode(rectOf: CGSize(width: 93, height: 14), cornerRadius: 5)
        stand.fillColor = NSColor(srgbRed: 0.54, green: 0.36, blue: 0.20, alpha: 1)
        stand.strokeColor = .clear
        stand.position.y = -48
        globe.addChild(stand)
        for index in 0..<23 {
            let flake = SKShapeNode(circleOfRadius: index % 4 == 0 ? 1.8 : 0.8)
            flake.fillColor = .white
            flake.strokeColor = .clear
            flake.alpha = 0.72
            globe.addChild(flake)
            globeFlakes.append(flake)
        }
    }

    private func makeFrost() {
        lastBrush = nil
        frost.removeAllChildren()
        frostTiles.removeAll()
        guard canvas.width > 0, canvas.height > 0 else { return }
        frostColumns = Int(ceil(canvas.width / frostStep))
        let rows = Int(ceil(canvas.height / frostStep))
        let texture = Self.frostTexture()
        for row in 0..<rows {
            for column in 0..<frostColumns {
                let tile = SKSpriteNode(texture: texture, size: CGSize(width: frostStep, height: frostStep))
                tile.position = CGPoint(x: (CGFloat(column) + 0.5) * frostStep, y: (CGFloat(row) + 0.5) * frostStep)
                tile.zRotation = CGFloat((row + column * 3) % 4) * .pi / 2
                tile.alpha = CGFloat(0.47 + Double((row * 7 + column * 13) % 9) * 0.035)
                frostTiles.append(tile)
                frost.addChild(tile)
            }
        }
    }

    private func brush(at point: CGPoint) {
        guard !frostTiles.isEmpty, CGRect(origin: .zero, size: canvas).contains(point) else { lastBrush = nil; return }
        let previous = lastBrush ?? point
        let distance = hypot(point.x - previous.x, point.y - previous.y)
        guard lastBrush == nil || distance >= 4 else { return }
        let samples = max(1, Int(ceil(distance / 24)))
        for sample in 0...samples {
            let ratio = CGFloat(sample) / CGFloat(samples)
            let center = CGPoint(x: previous.x + (point.x - previous.x) * ratio,
                                 y: previous.y + (point.y - previous.y) * ratio)
            let col = Int(center.x / frostStep)
            let row = Int(center.y / frostStep)
            for y in max(0, row - 2)...(row + 2) {
                for x in max(0, col - 2)...min(frostColumns - 1, col + 2) {
                    let index = y * frostColumns + x
                    guard index < frostTiles.count else { continue }
                    let tile = frostTiles[index]
                    guard tile.alpha > 0, tile.action(forKey: "scrape") == nil,
                          hypot(tile.position.x - center.x, tile.position.y - center.y) < 66 else { continue }
                    tile.run(.fadeOut(withDuration: 0.15), withKey: "scrape")
                }
            }
        }
        lastBrush = point
    }

    private static func glowTexture() -> SKTexture {
        let image = NSImage(size: NSSize(width: 144, height: 144), flipped: false) { rect in
            let glow = NSGradient(starting: NSColor.systemOrange.withAlphaComponent(0.53), ending: .clear)
            glow?.draw(in: rect, relativeCenterPosition: .zero)
            return true
        }
        return SKTexture(image: image)
    }

    private static func frostTexture() -> SKTexture {
        let image = NSImage(size: NSSize(width: 80, height: 80), flipped: false) { rect in
            NSColor(srgbRed: 0.67, green: 0.88, blue: 1, alpha: 0.40).setFill()
            rect.fill()
            NSColor.white.withAlphaComponent(0.48).setStroke()
            let branches = NSBezierPath()
            branches.lineWidth = 1.0
            for start in [CGPoint(x: 18, y: 28), CGPoint(x: 54, y: 53)] {
                for index in 0..<6 {
                    let angle = CGFloat(index) * .pi / 3
                    let direction = CGPoint(x: cos(angle), y: sin(angle))
                    branches.move(to: start)
                    branches.line(to: CGPoint(x: start.x + direction.x * 24, y: start.y + direction.y * 24))
                    for sign in [-1.0, 1.0] {
                        let fork = CGPoint(x: start.x + direction.x * 16, y: start.y + direction.y * 16)
                        let turn = angle + sign * .pi * 0.64
                        branches.move(to: fork)
                        branches.line(to: CGPoint(x: fork.x + cos(turn) * 7, y: fork.y + sin(turn) * 7))
                    }
                }
            }
            branches.stroke()
            return true
        }
        return SKTexture(image: image)
    }

    private static func crackleWAV() -> Data {
        let rate = 22_050
        let samples = rate * 8
        var wave = Data("RIFF".utf8)
        func write<T: FixedWidthInteger>(_ value: T) {
            var bytes = value.littleEndian
            withUnsafeBytes(of: &bytes) { wave.append(contentsOf: $0) }
        }
        write(UInt32(36 + samples * 2))
        wave.append(contentsOf: "WAVEfmt ".utf8)
        write(UInt32(16))
        write(UInt16(1))
        write(UInt16(1))
        write(UInt32(rate))
        write(UInt32(rate * 2))
        write(UInt16(2))
        write(UInt16(16))
        wave.append(contentsOf: "data".utf8)
        write(UInt32(samples * 2))
        var low: Float = 0
        var ember: Float = 0
        for index in 0..<samples {
            let white = Float.random(in: -1...1)
            low = 0.94 * low + 0.06 * white
            if Int.random(in: 0..<950) == 0 { ember = Float.random(in: 0.16...0.61) }
            let sample = low * 0.28 + white * ember
            ember *= 0.975
            let fade = min(1, Float(min(index, samples - index - 1)) / 1850)
            write(Int16(sample * fade * Float(Int16.max)))
        }
        return wave
    }
}
