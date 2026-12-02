import AppKit
import SpriteKit

@MainActor final class FrostEffect: SKNode {
    private var frostTiles: [SKSpriteNode] = []
    private var frostColumns = 0
    private let frostStep: CGFloat = 40
    private var canvas: CGSize = .zero
    private var lastBrush: CGPoint?

    var isEnabled: Bool {
        get { !isHidden }
        set {
            isHidden = !newValue
            lastBrush = nil
            if newValue { makeFrost() }
            else { removeAllChildren(); frostTiles.removeAll() }
        }
    }

    override init() {
        super.init()
        zPosition = 24
        isHidden = true
    }

    required init?(coder: NSCoder) { fatalError("Use init()") }

    func layout(in size: CGSize) {
        guard size != canvas else { return }
        canvas = size
        if isEnabled { makeFrost() }
    }

    private func makeFrost() {
        lastBrush = nil
        removeAllChildren()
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
                addChild(tile)
            }
        }
    }

    func brush(at point: CGPoint) {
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
}
