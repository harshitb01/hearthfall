import AppKit

@MainActor func makeWinterBackdrop() -> NSImage {
    let size = NSSize(width: 1440, height: 900)
    return NSImage(size: size, flipped: false) { bounds in
        guard let context = NSGraphicsContext.current?.cgContext else { return false }

        func color(_ rgb: Int) -> CGColor {
            CGColor(srgbRed: CGFloat((rgb >> 16) & 255) / 255,
                    green: CGFloat((rgb >> 8) & 255) / 255,
                    blue: CGFloat(rgb & 255) / 255, alpha: 1)
        }

        func polygon(_ points: [(CGFloat, CGFloat)], _ rgb: Int) {
            context.beginPath()
            context.addLines(between: points.map { CGPoint(x: $0.0, y: $0.1) })
            context.closePath()
            context.setFillColor(color(rgb))
            context.fillPath()
        }

        func rectangle(_ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ height: CGFloat, _ rgb: Int) {
            context.setFillColor(color(rgb))
            context.fill(CGRect(x: x, y: y, width: width, height: height))
        }

        func light(_ x: CGFloat, _ y: CGFloat, radius: CGFloat, rgb: Int) {
            let tint = color(rgb)
            let colors = [tint.copy(alpha: 0.56) ?? tint, tint.copy(alpha: 0) ?? tint] as CFArray
            guard let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(),
                                            colors: colors, locations: nil) else { return }
            let center = CGPoint(x: x, y: y)
            context.drawRadialGradient(gradient, startCenter: center, startRadius: 0,
                                       endCenter: center, endRadius: radius, options: [])
        }

        let sky = [color(0x55536e), color(0x222b48), color(0x111827)] as CFArray
        if let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: sky,
                                     locations: [0, 0.51, 1]) {
            context.drawLinearGradient(gradient, start: .zero, end: CGPoint(x: 0, y: bounds.height), options: [])
        }

        light(288, 665, radius: 112, rgb: 0xaabaea)
        context.setFillColor(color(0xe7e5ee))
        context.fillEllipse(in: CGRect(x: 257, y: 634, width: 62, height: 62))
        for index in 0..<65 {
            let x = CGFloat((97 * index * index + 181 * index + 17) % 1440)
            let y = CGFloat(465 + (43 * index * index + 107 * index + 71) % 435)
            let diameter: CGFloat = index % 9 == 0 ? 2.7 : 1.25
            context.setFillColor(color(index % 9 == 0 ? 0xddddeb : 0x777e9d))
            context.fillEllipse(in: CGRect(x: x, y: y, width: diameter, height: diameter))
        }

        polygon([(0, 258), (0, 442), (166, 539), (337, 436), (489, 560), (663, 420),
                 (869, 524), (1029, 455), (1203, 620), (1440, 470), (1440, 258)], 0x424761)
        polygon([(1073, 513), (1203, 620), (1340, 533), (1255, 546), (1202, 570), (1177, 547)], 0x676d88)
        polygon([(0, 186), (0, 370), (246, 395), (494, 325), (828, 394), (1126, 365),
                 (1440, 410), (1440, 186)], 0x2b394f)
        polygon([(0, 0), (0, 210), (260, 254), (465, 222), (655, 232), (993, 295),
                 (1220, 275), (1440, 292), (1440, 0)], 0x4f627a)
        polygon([(0, 0), (0, 157), (182, 181), (412, 106), (677, 124), (1018, 207),
                 (1223, 179), (1440, 199), (1440, 0)], 0x37465e)

        func pine(_ x: CGFloat, _ y: CGFloat, height: CGFloat, rgb: Int) {
            rectangle(x - height * 0.026, y, height * 0.052, height * 0.35, rgb)
            for tier in 0..<3 {
                let base = y + height * CGFloat(0.14 + 0.225 * Double(tier))
                let half = height * CGFloat(0.25 - 0.049 * Double(tier))
                polygon([(x - half, base), (x, base + height * 0.41), (x + half, base)], rgb)
            }
        }

        for index in 0..<30 {
            let x = CGFloat(index * 50)
            let y = CGFloat(240 + (index * 13) % 48)
            pine(x, y, height: CGFloat(47 + (index * 29) % 66), rgb: 0x283749)
        }
        for (x, y, height) in [(36, 102, 321), (132, 119, 242), (239, 151, 177),
                               (1245, 170, 143), (1346, 103, 285), (1421, 63, 368)] {
            pine(CGFloat(x), CGFloat(y), height: CGFloat(height), rgb: 0x162838)
        }

        // Warm light pools on the snow below the cabin windows.
        light(964, 221, radius: 144, rgb: 0xd3864e)
        rectangle(853, 245, 240, 106, 0x553b3d)
        rectangle(1019, 343, 29, 87, 0x553d43)
        rectangle(1014, 421, 39, 10, 0x8991a5)
        for row in 0..<6 {
            rectangle(853, CGFloat(248 + row * 16), 240, 3, 0x795445)
        }
        polygon([(822, 340), (922, 436), (998, 367), (1061, 367), (1123, 329), (927, 329)], 0x2f3244)
        polygon([(815, 343), (922, 448), (1002, 378), (1067, 378), (1132, 333),
                 (1087, 341), (1057, 363), (992, 362), (921, 424), (835, 338)], 0xb4bdcc)
        rectangle(945, 245, 33, 63, 0x342833)
        for x: CGFloat in [879, 1015] {
            light(x + 20, 294, radius: 49, rgb: 0xe58a3c)
            rectangle(x - 4, 270, 48, 47, 0x342833)
            rectangle(x, 274, 40, 39, 0xefae61)
            rectangle(x + 18, 274, 4, 39, 0x7b4f41)
            rectangle(x, 291, 40, 4, 0x7b4f41)
        }
        return true
    }
}
