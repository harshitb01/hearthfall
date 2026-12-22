// Writes Windows/Core/Inter.glyphs, the outlines the Windows app draws its text with. Run it only to change the
// character set or weights:
//   swift scripts/bake-lettering.swift <Inter variable font> Windows/Core/Inter.glyphs
//
// File layout (little endian, zlib compressed). Lengths are in 1/2048 of the font size.
//   u8 face count, then for each face:
//     u16 glyph count, then for each glyph: u16 character, u16 advance, u16 command count, commands
//       command: u8 kind (0 move, 1 line, 2 quadratic curve, 3 close) and its points as i16 x, y (control point first)
//     u16 kerning pair count, then for each pair: u16 left, u16 right, i16 adjustment
import CoreText
import Foundation

let units: CGFloat = 2048
let ascii = Array(UInt16(0x20)...0x7E)
let symbols: [UInt16] = [0xB7, 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x2190, 0x2192, 0x2212]
let latin = Array(UInt16(0xA0)...0xFF).filter { $0 != 0xAD && $0 != 0xB7 }
// Song titles and dates also use accented letters. The thin face is the skeleton of the clock's rounded lettering.
let faces: [(weight: Double, characters: [UInt16])] = [
    (400, ascii + symbols), (510, ascii + symbols + latin), (600, ascii + symbols + latin), (700, ascii + symbols + latin), (100, ascii + symbols + latin),
]

guard CommandLine.arguments.count == 3,
      let source = (CTFontManagerCreateFontDescriptorsFromURL(URL(fileURLWithPath: CommandLine.arguments[1]) as CFURL) as? [CTFontDescriptor])?.first
else { fatalError("usage: bake-lettering.swift <Inter variable font> <output>") }

var output = Data()
func put(_ value: Int) { withUnsafeBytes(of: Int16(truncatingIfNeeded: value).littleEndian) { output.append(contentsOf: $0) } }
func put(_ point: CGPoint) { put(Int(point.x.rounded())); put(Int(point.y.rounded())) }

output.append(UInt8(faces.count))
for face in faces {
    let axes = [NSNumber(value: 0x77676874): face.weight, NSNumber(value: 0x6F70737A): 14] as [NSNumber: Any]
    let font = CTFontCreateWithFontDescriptor(CTFontDescriptorCreateCopyWithAttributes(source, [kCTFontVariationAttribute: axes] as CFDictionary), units, nil)
    var byName: [String: CGGlyph] = [:]
    for glyph in 0..<CGGlyph(CTFontGetGlyphCount(font)) { if let name = CTFontCopyNameForGlyph(font, glyph) { byName[name as String] = glyph } }
    var glyphs: [UInt16: CGGlyph] = [:]
    var advances: [UInt16: CGFloat] = [:]
    put(face.characters.count)
    for character in face.characters {
        var unit = character, glyph = CGGlyph(0), advance = CGSize.zero
        guard CTFontGetGlyphsForCharacters(font, &unit, &glyph, 1) else { fatalError("no glyph for U+\(String(character, radix: 16))") }
        CTFontGetAdvancesForGlyphs(font, .horizontal, &glyph, &advance, 1)
        glyphs[character] = glyph
        advances[character] = advance.width
        // Some builds of Inter show fixed-width digits and alternate forms of 1, 3, 4, 6, 9, I and l by default.
        // "one.tf.ss01" is such a form of "one", and the plain one looks like the Mac's.
        if let name = CTFontCopyNameForGlyph(font, glyph) as String?, let plain = byName[String(name.prefix { $0 != "." })] {
            glyph = plain
            CTFontGetAdvancesForGlyphs(font, .horizontal, &glyph, &advance, 1)
        }
        var commands: [(UInt8, [CGPoint])] = []
        CTFontCreatePathForGlyph(font, glyph, nil)?.applyWithBlock { element in
            let e = element.pointee
            switch e.type {
            case .moveToPoint: commands.append((0, [e.points[0]]))
            case .addLineToPoint: commands.append((1, [e.points[0]]))
            case .addQuadCurveToPoint: commands.append((2, [e.points[0], e.points[1]]))
            case .closeSubpath: commands.append((3, []))
            default: fatalError("unexpected curve")
            }
        }
        put(Int(character)); put(Int(advance.width.rounded())); put(commands.count)
        for (kind, points) in commands { output.append(kind); points.forEach(put) }
    }

    // Shape every pair and keep the ones that move.
    var pairs: [(UInt16, UInt16, Int)] = []
    for left in ascii where left != 0x20 {
        for right in ascii where right != 0x20 {
            let text = String(utf16CodeUnits: [left, right], count: 2)
            let line = CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: [
                NSAttributedString.Key(kCTFontAttributeName as String): font, NSAttributedString.Key(kCTLigatureAttributeName as String): 0]))
            guard let run = (CTLineGetGlyphRuns(line) as? [CTRun])?.first, CTRunGetGlyphCount(run) == 2 else { continue }
            var shaped = [CGGlyph](repeating: 0, count: 2), places = [CGPoint](repeating: .zero, count: 2)
            CTRunGetGlyphs(run, CFRange(), &shaped)
            CTRunGetPositions(run, CFRange(), &places)
            let shift = Int((places[1].x - advances[left]!).rounded())
            if shaped == [glyphs[left]!, glyphs[right]!], abs(shift) >= 8 { pairs.append((left, right, shift)) }
        }
    }
    put(pairs.count)
    for (left, right, shift) in pairs { put(Int(left)); put(Int(right)); put(shift) }
    print("weight \(Int(face.weight)): \(face.characters.count) characters, \(pairs.count) kerning pairs")
}
let packed = try (output as NSData).compressed(using: .zlib) as Data
try packed.write(to: URL(fileURLWithPath: CommandLine.arguments[2]))
print("\(output.count) bytes, \(packed.count) compressed")
