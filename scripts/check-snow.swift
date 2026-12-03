import Cocoa
import SpriteKit

// swiftc Sources/[A-Z]*.swift scripts/check-snow.swift -o /tmp/check-hearthfall-snow && /tmp/check-hearthfall-snow
@main @MainActor struct CheckSnow {
    static func main() {
        let scene = SnowScene(size: CGSize(width: 640, height: 480))
        scene.tex = makeFlakeTexture()
        scene.softSnowTex = scene.tex
        scene.clumpTex = makeClumpTexture()
        scene.ballTex = makeSnowballTexture()
        scene.speckTex = makeSpeckTexture()
        scene.snowfallEnabled = false

        let ledge = Pile(minX: 100, topY: 240, width: 240, maxH: 16, parent: scene.world)
        let floor = Pile(minX: 0, topY: 0, width: 640, maxH: 24, parent: scene.world)
        scene.piles[1] = ledge
        scene.order = [(1, .zero)]
        scene.ground = floor
        let center = ledge.count / 2
        ledge.add(at: center, amount: 12)
        ledge.h[center] = 12
        let initial = ledge.total
        for _ in 0..<30 { _ = ledge.relax() }
        precondition(abs(ledge.total - initial) < 0.001, "Slumping must conserve snow")
        precondition(ledge.col(at: 99.9) == nil && ledge.col(at: 340) == nil, "Respect ledge bounds")

        let dt = CGFloat(1) / 30
        scene.moveWindowPile(ledge, id: 1, minX: 103, topY: 241, width: 240, dt: dt, canShake: true)
        precondition(ledge.minX == 103 && ledge.topY == 241 && scene.flakes.isEmpty && abs(ledge.total - initial) < 0.001,
                     "A gentle move should carry the whole drift")
        scene.moveWindowPile(ledge, id: 1, minX: 126, topY: 241, width: 240, dt: dt, canShake: true)
        let airborne = scene.flakes.reduce(CGFloat.zero) { $0 + $1.snowLoad }
        precondition(airborne > 0 && ledge.total > 0 && abs(ledge.total + airborne - initial) < 0.001,
                     "A shake should carry part of the drift into the air")

        let lower = Pile(minX: 30, topY: 110, width: 420, maxH: 32, parent: scene.world)
        scene.piles[2] = lower
        scene.order = [(2, .zero), (1, .zero)]
        let upperHit = scene.landingSurface(x: 300, from: 280, to: 90)
        precondition(upperHit === ledge, "Fall through the window list in physical height order")
        let edgeHit = scene.snowContact(from: CGPoint(x: 350, y: 245), to: CGPoint(x: 375, y: 205))
        precondition(edgeHit?.pile === ledge && (edgeHit?.x ?? 0) < 366, "Test the trajectory at the ledge edge")
        scene.clearAll()
        scene.spawnClump(at: CGPoint(x: 220, y: 114), vel: CGVector(dx: 0, dy: -220), sourceID: 1,
                         canSettle: true, settleBelowY: ledge.topY, snowLoad: 8)
        scene.stepFlakes(dt)
        precondition(lower.total == 0 && scene.flakes.first?.rebounds == 1, "Hard impacts bounce before settling")
        for _ in 0..<20 { scene.stepFlakes(dt) }
        precondition(abs(lower.total - 8) < 0.001 && scene.flakes.isEmpty, "Clumps should settle on the lower ledge")

        for c in 20...120 { floor.h[c] = 6 }
        let start = CGPoint(x: 120, y: 6)
        let end = CGPoint(x: 168, y: 6)
        scene.updateRolling(dt, at: start, engaged: false)
        scene.updateRolling(dt, at: end, engaged: false)
        precondition(scene.balls.isEmpty, "An unavailable pointer should leave the snow alone")
        scene.updateRolling(dt, at: CGPoint(x: start.x, y: 60), engaged: true)
        scene.updateRolling(dt, at: start, engaged: true)
        precondition(scene.balls.isEmpty, "A vertical pass should leave the snow alone")
        let floorSnow = floor.total
        scene.updateRolling(dt, at: end, engaged: true)
        guard let ball = scene.activeBall else { preconditionFailure("A sideways sweep should form a snowball") }
        precondition(ball.r > Cfg.ballStartRadius && floor.total < floorSnow, "Rolling snowballs should grow from the drift")
        precondition(ball.x > start.x && ball.x < end.x, "A fast sweep should ease the ball toward the cursor")
        for _ in 0..<8 { scene.updateRolling(dt, at: end, engaged: true) }
        precondition(scene.balls.count == 1 && abs(ball.x - end.x) < 0.1, "The same ball should catch up smoothly")
        let farther = CGPoint(x: end.x + 24, y: end.y)
        scene.updateRolling(dt, at: farther, engaged: true)
        let releaseX = ball.x
        scene.updateRolling(dt, at: farther, engaged: false)
        scene.stepBalls(dt)
        precondition(ball.x > releaseX, "A released ball should keep rolling")

        ball.r = Cfg.ballMaxRadius - 0.01
        scene.roll(ball, on: floor, to: 240)
        precondition(ball.r == Cfg.ballMaxRadius, "Snowball growth should stop at the radius limit")
        let snowAtMaxRadius = floor.total
        scene.roll(ball, on: floor, to: 280)
        precondition(floor.total < snowAtMaxRadius && ball.r == Cfg.ballMaxRadius,
                     "A full-size ball should keep picking up snow at the same radius")

        scene.clearAll()
        floor.clear()
        for c in 39...43 { floor.h[c] = 0.8 }
        scene.updateRolling(dt, at: CGPoint(x: 96, y: 5), engaged: true)
        scene.updateRolling(dt, at: CGPoint(x: 160, y: 5), engaged: true)
        precondition(scene.activeBall?.pile === floor, "A sweep should pick up a thin patch between pointer samples")

        scene.clearAll()
        ledge.clear()
        for c in (ledge.count - 14)..<ledge.count { ledge.h[c] = 6 }
        scene.updateRolling(dt, at: CGPoint(x: 332, y: ledge.topY + 5), engaged: true)
        scene.updateRolling(dt, at: CGPoint(x: 353, y: ledge.topY + 5), engaged: true)
        guard let edgeBall = scene.activeBall else { preconditionFailure("A window ledge should support rolling") }
        let pastEdge = CGPoint(x: 390, y: ledge.topY + 5)
        for _ in 0..<8 { scene.updateRolling(dt, at: pastEdge, engaged: true) }
        precondition(edgeBall.falling && edgeBall.vel.dx > 0, "The ball should keep its momentum off the rim")

        checkBuddySnowballs(scene, floor: floor, ledge: ledge, dt: dt)
        checkGiftSupports(dt: dt)
        checkPropClicks(dt: dt)
        print("Snow physics checks passed.")
    }

    static func checkPropClicks(dt: CGFloat) {
        let scene = SnowScene(size: CGSize(width: 640, height: 480))
        scene.tex = makeFlakeTexture()
        scene.clumpTex = makeClumpTexture()
        let ballTexture = makeSnowballTexture()
        let specks = makeSpeckTexture()
        let floor = Pile(minX: 0, topY: 0, width: 640, maxH: 20, parent: scene.world)
        scene.ground = floor
        let interval = NSEvent.doubleClickInterval / 2

        func tap(_ point: CGPoint, at time: TimeInterval) {
            scene.pressProp(at: point, time: time)
            scene.releaseProp(at: point, time: time)
        }

        func ball(x: CGFloat, y: CGFloat) -> Snowball {
            let ball = Snowball(body: ballTexture, specks: specks)
            ball.r = 8
            ball.x = x
            ball.y = y
            ball.layout()
            scene.world.addChild(ball.node)
            scene.balls.append(ball)
            return ball
        }

        let base = ball(x: 180, y: 8)
        base.pile = floor
        let top = ball(x: 180, y: 23)
        top.below = base
        let head = CGPoint(x: top.x, y: top.y)
        tap(head, at: 10)
        precondition(base.pile === floor && top.below === base, "A single click should keep a snowman intact")
        tap(head, at: 10 + interval)
        precondition(scene.balls.isEmpty && !scene.flakes.isEmpty, "Double-clicking any tier should dissolve the whole stack")

        let throwable = ball(x: 300, y: 8)
        throwable.pile = floor
        let snowball = CGPoint(x: throwable.x, y: throwable.y)
        tap(snowball, at: 20)
        scene.pressProp(at: snowball, time: 20 + interval)
        let end = CGPoint(x: 345, y: 140)
        scene.movePropPress(to: end)
        scene.stepDrag(throwable, dt)
        scene.releaseProp(at: end, time: 20 + interval)
        precondition(throwable.falling && throwable.thrownByPlayer && throwable.node.parent != nil,
                     "Dragging on the second click should still throw the ball")

        let buddy = scene.spawnSingleBuddy(kind: .penguin, animatePop: false)
        buddy.x = 125
        buddy.y = 0
        buddy.root.position = CGPoint(x: buddy.x, y: buddy.y)
        let face = CGPoint(x: buddy.x, y: buddy.y + 22)
        tap(face, at: 30)
        buddy.x += 40
        buddy.root.position.x = buddy.x
        tap(face, at: 30 + interval)
        precondition(buddy.falling && buddy.vx > 0, "A second click should reach the same moving buddy")

        let treeNode = scene.makeChristmasTree(scale: 1, phase: 0)
        treeNode.position = CGPoint(x: 480, y: 2)
        scene.treeRoot.addChild(treeNode)
        let tree = SnowScene.ChristmasTree(node: treeNode, onDock: false, anchorFrac: 0.75, baseScale: 1, x: 480, y: 2)
        scene.trees.append(tree)
        let branches = CGPoint(x: 480, y: 35)
        tap(branches, at: 40)
        tap(branches, at: 40 + NSEvent.doubleClickInterval + 0.1)
        precondition(!tree.falling, "Separate clicks should keep playing the regular tree reaction")
        tap(branches, at: 40 + NSEvent.doubleClickInterval + 0.1 + interval)
        for _ in 0..<22 { scene.stepTrees(dt) }
        precondition(!tree.falling && tree.node.position.x < 410, "A double-click should move the tree away")

        let (box, halfH) = scene.makeChristmasGiftBox(style: 0)
        box.position = CGPoint(x: 540, y: 80)
        scene.world.addChild(box)
        scene.droppedGifts.append(SnowScene.DroppedGift(node: box, vel: .zero, rotVel: 0, halfH: halfH))
        tap(box.position, at: 50)
        precondition(scene.droppedGifts.isEmpty, "A gift should still open on one click")
    }

    static func checkGiftSupports(dt: CGFloat) {
        let scene = SnowScene(size: CGSize(width: 640, height: 480))
        scene.tex = makeFlakeTexture()
        scene.clumpTex = makeClumpTexture()
        var upper: Pile? = Pile(minX: 100, topY: 240, width: 240, maxH: 16, parent: scene.world)
        let lower = Pile(minX: 40, topY: 90, width: 440, maxH: 16, parent: scene.world)
        scene.piles[1] = upper
        scene.piles[2] = lower
        scene.order = [(1, .zero), (2, .zero)]

        let (node, halfH) = scene.makeChristmasGiftBox(style: 0)
        node.position = CGPoint(x: 160, y: 240 + halfH + 2)
        scene.world.addChild(node)
        let gift = SnowScene.DroppedGift(node: node, vel: CGVector(dx: 0, dy: -70), rotVel: 0, halfH: halfH)
        scene.droppedGifts.append(gift)
        scene.stepSantaGifts(dt)
        precondition(gift.resting && gift.restingPile === upper, "A gift should settle on the upper ledge")

        scene.moveWindowPile(upper!, id: 1, minX: 130, topY: 245, width: 240, dt: dt, canShake: false)
        scene.stepSantaGifts(dt)
        precondition(node.position == CGPoint(x: 190, y: 245 + halfH - 1), "The gift should follow the window")
        scene.moveWindowPile(upper!, id: 1, minX: 170, topY: 260, width: 160, dt: dt, canShake: false)
        let column = upper!.col(at: 210)!
        upper!.h[column] = 4
        upper!.occ[column] = true
        scene.stepSantaGifts(dt)
        precondition(node.position == CGPoint(x: 210, y: 264 + halfH - 1), "A resized ledge should carry the gift and support it on the snow")
        precondition(node.isHidden && scene.giftAt(node.position) == nil, "A covered gift should be out of the way")

        upper?.remove()
        scene.piles[1] = nil
        scene.order.removeFirst()
        upper = nil
        precondition(gift.restingPile == nil)
        let oldY = node.position.y
        scene.stepSantaGifts(dt)
        precondition(!gift.resting && !node.isHidden && node.position.y < oldY, "A gift should fall as soon as its window disappears")
        for _ in 0..<80 { scene.stepSantaGifts(dt) }
        precondition(gift.resting && gift.restingPile === lower, "A falling gift should land on the next ledge")

        gift.restAge = 37
        scene.stepSantaGifts(dt)
        precondition(gift.fadeStarted && scene.droppedGifts.contains { $0 === gift })
        scene.moveWindowPile(lower, id: 2, minX: 50, topY: 100, width: 440, dt: dt, canShake: false)
        precondition(node.position.x == 220 && scene.giftAt(node.position) == nil, "A fading gift should keep following its window")
        node.removeFromParent()
        scene.stepSantaGifts(dt)
        precondition(scene.droppedGifts.isEmpty)
    }

    static func checkBuddySnowballs(_ scene: SnowScene, floor: Pile, ledge: Pile, dt: CGFloat) {
        scene.clearAll()

        func buddy(_ kind: SnowScene.BuddyKind, at x: CGFloat, on pile: Pile) -> SnowScene.SnowBuddy {
            let buddy = scene.spawnSingleBuddy(kind: kind, animatePop: false)
            buddy.x = x
            buddy.y = pile.topY
            buddy.windowPile = pile === ledge ? ledge : nil
            buddy.root.position = CGPoint(x: x, y: pile.topY)
            return buddy
        }

        func ball(at x: CGFloat) -> Snowball {
            let ball = Snowball(body: scene.ballTex!, specks: scene.speckTex!)
            ball.r = 8
            ball.x = x
            ball.y = 8
            ball.pile = floor
            ball.layout()
            scene.balls.append(ball)
            return ball
        }

        let above = buddy(.puppy, at: 330, on: ledge)
        let penguin = buddy(.penguin, at: 250, on: floor)
        let returned = ball(at: 340)
        scene.roll(returned, on: floor, to: 165)
        precondition(returned.falling && returned.vel.dx > 0 && returned.x == 270,
                     "A fast sweep should get the same ball back from a penguin on its surface")
        precondition(above.lastSnowballReactionT < scene.t && penguin.lastSnowballReactionT == scene.t)
        let through = ball(at: 340)
        scene.roll(through, on: floor, to: 240)
        precondition(!through.falling && through.x == 240, "Buddy reactions should have a short cooldown")

        scene.clearAll()
        let reindeer = buddy(.reindeer, at: 420, on: floor)
        let rolling = ball(at: 350)
        scene.updateRolling(dt, at: CGPoint(x: 350, y: 8), engaged: true)
        scene.updateRolling(dt, at: CGPoint(x: 460, y: 8), engaged: true)
        precondition(reindeer.falling && reindeer.vy > 0 && scene.activeBall === rolling && !rolling.falling,
                     "A reindeer should hop while the player keeps rolling")
        scene.updateRolling(dt, at: CGPoint(x: 460, y: 8), engaged: true)
        precondition(rolling.x > 420, "The ball should carry on past the hopping buddy")

        scene.clearAll()
        let elf = buddy(.elf, at: 535, on: floor)
        let coast = ball(at: 515)
        coast.slideVx = 120
        scene.stepBalls(dt)
        precondition(coast.falling && coast.pile == nil && coast.vel.dx > 0 && coast.vel.dy > 0,
                     "An elf should pop a coasting ball forward into the air")

        scene.clearAll()
        scene.t += 2
        let thrown = ball(at: penguin.x)
        thrown.y = 75
        thrown.drop(vel: CGVector(dx: 0, dy: -2500), thrownByPlayer: true)
        scene.stepBalls(dt)
        precondition(thrown.falling && thrown.vel.dy > 0 && thrown.y > penguin.y + 22 &&
                     penguin.lastSnowballReactionT == scene.t,
                     "A penguin should return a fast drop before it reaches the snow")

        scene.clearAll()
        scene.t += 2
        penguin.falling = false
        let blocked = ball(at: penguin.x)
        blocked.y = ledge.topY + 65
        blocked.drop(vel: CGVector(dx: 0, dy: -9000), thrownByPlayer: true)
        scene.stepBalls(dt)
        precondition(blocked.pile === ledge && penguin.lastSnowballReactionT < scene.t,
                     "A window ledge should shield a buddy below it")

        scene.clearAll()
        reindeer.falling = false
        let dodged = ball(at: reindeer.x)
        dodged.y = 75
        dodged.drop(vel: CGVector(dx: 0, dy: -2500), thrownByPlayer: true)
        scene.stepBalls(dt)
        precondition(reindeer.falling && abs(reindeer.vx) > 100 && !scene.balls.contains { $0 === dodged },
                     "A reindeer should hop aside while the snowball continues down")

        scene.clearAll()
        let volleyed = ball(at: elf.x - 5)
        volleyed.y = 75
        volleyed.drop(vel: CGVector(dx: 0, dy: -2500), thrownByPlayer: true)
        scene.stepBalls(dt)
        precondition(volleyed.falling && volleyed.vel.dx < 0 && volleyed.vel.dy > 200,
                     "An elf should volley a snowball that comes down from above")

        scene.clearAll()
        scene.t += 2
        let nearMiss = ball(at: 575)
        nearMiss.y = 75
        nearMiss.drop(vel: CGVector(dx: 0, dy: -2500), thrownByPlayer: true)
        scene.stepBalls(dt)
        precondition(!scene.balls.contains { $0 === nearMiss } && elf.lastSnowballReactionT < scene.t,
                     "A near miss should land normally")
    }
}
