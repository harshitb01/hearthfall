import AppKit
import SpriteKit

enum DesktopWeather: String, CaseIterable {
    case snow = "Snow"
    case rain = "Rain"
    case leaves = "Leaves"
    case fireflies = "Fireflies"
    case clear = "Clear Skies"

    static var saved: Self {
        get { UserDefaults.standard.string(forKey: "desktopWeather").flatMap(Self.init(rawValue:)) ?? .snow }
        set { UserDefaults.standard.set(newValue.rawValue, forKey: "desktopWeather") }
    }

    var particleCount: Int {
        switch self {
        case .snow, .clear: return 0
        case .rain: return 180
        case .leaves: return 36
        case .fireflies: return 44
        }
    }
}

@MainActor final class WeatherEffects: SKNode {
    private struct Particle {
        let node: SKSpriteNode
        let speed: CGFloat
        let phase: CGFloat
    }

    private var particles: [Particle] = []
    private lazy var glowTexture = makeBulbTexture()
    private lazy var leafTexture = makeLeafTexture()
    private lazy var rainTexture = SKTexture(image: NSImage(size: CGSize(width: 4, height: 40), flipped: false) { rect in
        NSGradient(starting: .white, ending: NSColor.white.withAlphaComponent(0))?.draw(in: rect, angle: 90)
        return true
    })
    private let leafColors = [
        NSColor(srgbRed: 0.86, green: 0.23, blue: 0.11, alpha: 1),
        NSColor(srgbRed: 0.97, green: 0.45, blue: 0.13, alpha: 1),
        NSColor(srgbRed: 0.97, green: 0.68, blue: 0.20, alpha: 1),
        NSColor(srgbRed: 0.64, green: 0.30, blue: 0.14, alpha: 1),
    ]

    func reset() {
        removeAllChildren()
        particles.removeAll()
    }

    func step(_ dt: CGFloat, time: CGFloat, in size: CGSize, weather: DesktopWeather) {
        let count = Cfg.saveBattery ? weather.particleCount / 2 : weather.particleCount
        guard count > 0, size.width > 0, size.height > 0 else { return }
        while particles.count > count { particles.removeLast().node.removeFromParent() }
        while particles.count < count { addParticle(for: weather, in: size) }

        for particle in particles {
            let node = particle.node
            var point = node.position
            let phase = particle.phase
            switch weather {
            case .rain:
                let wind = 90 + Cfg.windBias * 210
                point.x += wind * dt
                point.y -= particle.speed * dt
                node.zRotation = atan2(wind, particle.speed)
            case .leaves:
                point.x += (38 + Cfg.windBias * 115 + 38 * sin(time * 1.8 + phase)) * dt
                point.y -= (particle.speed + 16 * sin(time * 2.1 + phase)) * dt
                node.zRotation += (0.65 + 1.25 * sin(phase)) * dt
                node.xScale = 0.68 + 0.32 * cos(time * 2.4 + phase)
            case .fireflies:
                point.x += (Cfg.windBias * 30 + particle.speed * sin(time * 0.7 + phase)) * dt
                point.y += particle.speed * cos(time * 0.59 + phase * 1.7) * dt
                let glow = 0.5 + 0.5 * sin(time * (1 + particle.speed * 0.045) + phase)
                node.alpha = 0.05 + glow * glow * 0.85
            case .snow, .clear:
                return
            }

            if point.x < -45 { point.x = size.width + 45 }
            if point.x > size.width + 45 { point.x = -45 }
            if point.y < -45 {
                point = CGPoint(x: rnd(-30, size.width + 30), y: size.height + rnd(30, 65))
            } else if weather == .fireflies && point.y > size.height + 45 {
                point.y = -45
            }
            node.position = point
        }
    }

    private func addParticle(for weather: DesktopWeather, in size: CGSize) {
        let node: SKSpriteNode
        let speed: CGFloat
        switch weather {
        case .rain:
            node = SKSpriteNode(texture: rainTexture, color: NSColor(srgbRed: 0.65, green: 0.81, blue: 0.96, alpha: 1),
                                size: CGSize(width: rnd(1.2, 2.8), height: rnd(21, 47)))
            node.alpha = rnd(0.34, 0.72)
            speed = rnd(600, 1040)
        case .leaves:
            let length = rnd(16, 35)
            node = SKSpriteNode(texture: leafTexture, color: leafColors.randomElement() ?? .orange,
                                size: CGSize(width: length, height: length))
            node.zRotation = rnd(0, 2 * .pi)
            node.alpha = rnd(0.68, 0.98)
            speed = rnd(38, 97)
        case .fireflies:
            let diameter = rnd(9, 24)
            node = SKSpriteNode(texture: glowTexture, color: .init(srgbRed: 0.88, green: 0.98, blue: 0.46, alpha: 1),
                                size: CGSize(width: diameter, height: diameter))
            speed = rnd(12, 32)
        case .snow, .clear:
            return
        }
        node.colorBlendFactor = 1
        node.position = CGPoint(x: rnd(0, size.width), y: rnd(0, size.height))
        addChild(node)
        particles.append(Particle(node: node, speed: speed, phase: rnd(0, 2 * .pi)))
    }

    private func makeLeafTexture() -> SKTexture {
        let image = NSImage(size: CGSize(width: 48, height: 48), flipped: false) { _ in
            let leaf = NSBezierPath()
            leaf.move(to: CGPoint(x: 10, y: 7))
            leaf.curve(to: CGPoint(x: 42, y: 43), controlPoint1: CGPoint(x: 4, y: 28), controlPoint2: CGPoint(x: 23, y: 39))
            leaf.curve(to: CGPoint(x: 10, y: 7), controlPoint1: CGPoint(x: 43, y: 25), controlPoint2: CGPoint(x: 32, y: 8))
            leaf.close()
            NSGradient(starting: .lightGray, ending: .white)?.draw(in: leaf, angle: 42)

            let veins = NSBezierPath()
            veins.move(to: CGPoint(x: 5, y: 3))
            veins.curve(to: CGPoint(x: 37, y: 36), controlPoint1: CGPoint(x: 16, y: 8), controlPoint2: CGPoint(x: 29, y: 21))
            veins.move(to: CGPoint(x: 19, y: 16))
            veins.line(to: CGPoint(x: 28, y: 14))
            veins.move(to: CGPoint(x: 26, y: 23))
            veins.line(to: CGPoint(x: 24, y: 31))
            NSColor.black.withAlphaComponent(0.32).setStroke()
            veins.lineWidth = 1.2
            veins.stroke()
            return true
        }
        return SKTexture(image: image)
    }
}
