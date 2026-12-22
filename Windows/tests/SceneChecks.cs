using System;
using System.Collections.Generic;
using System.Linq;
using static Hearthfall.Checks;

namespace Hearthfall;

// The Mac's scripts/check-snow.swift for the Windows scene, plus what is particular to a taskbar. Being part of the class,
// these checks can reach everything the app keeps private.
internal sealed partial class SnowScene
{
    private const double Step = 1 / 30.0;

    internal static void RunChecks()
    {
        CheckDrifts();
        CheckRolling();
        CheckBuddySnowballs();
        CheckGiftSupports();
        CheckPropClicks();
        CheckTaskbar();
        CheckWindows();
        CheckControls();
    }

    /// <summary>An empty scene without falling snow.</summary>
    private static SnowScene MakeScene()
    {
        Cfg.BuddiesEnabled = Cfg.ChristmasTreesEnabled = false;
        var scene = new SnowScene(new(640, 480), Weather.Clear);
        Cfg.BuddiesEnabled = Cfg.ChristmasTreesEnabled = true;
        return scene;
    }

    private Pile AddLedge(nint id, double minX, double topY, double width, double maxH = 16)
    {
        order.Add((id, default));
        return piles[id] = new(minX, topY, width, maxH, world);
    }

    private Snowball AddBall(double x, double y, Pile? pile = null)
    {
        var ball = new Snowball(ballTexture, speckTexture) { R = 8, X = x, Y = y, Pile = pile };
        ball.Layout();
        world.AddChild(ball.Node);
        balls.Add(ball);
        return ball;
    }

    private Buddy AddBuddy(BuddyKind kind, double x, Pile pile)
    {
        SpawnBuddy(kind, 0, false);
        var buddy = buddies[^1];
        (buddy.X, buddy.Y, buddy.WindowPile) = (x, pile.TopY, pile == ground ? null : pile);
        buddy.Node.Position = new(x, pile.TopY);
        return buddy;
    }

    private void Tap(Pt at, double time)
    {
        PressProp(at, time);
        ReleaseProp(at, time);
    }

    private static bool Same(double a, double b) => Math.Abs(a - b) < .001;

    private static void CheckDrifts()
    {
        var scene = MakeScene();
        var ledge = scene.AddLedge(1, 100, 240, 240);
        ledge.Add(ledge.Count / 2, 12);
        ledge.H[ledge.Count / 2] = 12;
        var snow = ledge.Total;
        for (var i = 0; i < 30; i++) ledge.Relax();
        Need(Same(ledge.Total, snow), "Slumping must conserve snow");
        Need(ledge.Col(99.9) is null && ledge.Col(340) is null, "Snow should respect the bounds of a ledge");

        scene.MoveWindowPile(ledge, 1, 103, 241, 240, Step, true);
        Need(ledge.MinX == 103 && ledge.TopY == 241 && scene.flakes.Count == 0 && Same(ledge.Total, snow), "A gentle move should carry the whole drift");
        scene.MoveWindowPile(ledge, 1, 126, 241, 240, Step, true);
        var airborne = scene.flakes.Sum(f => f.SnowLoad);
        Need(airborne > 0 && Same(ledge.Total + airborne, snow), "A shake should carry some of the drift into the air without losing any");

        var lower = scene.AddLedge(2, 30, 110, 420, 32);
        scene.order.Reverse();
        Need(scene.SnowContact(new(300, 280), new(300, 90))?.Pile == ledge, "Snow should land on the highest window, not the front one");
        Need(scene.SnowContact(new(350, 245), new(375, 205)) is { } edge && edge.Pile == ledge && edge.X < 366, "The whole path should count at the end of a ledge");
        scene.ClearAll();
        scene.SpawnClump(new(220, 114), new(0, -220), 1, true, ledge.TopY, snowLoad: 8);
        scene.StepFlakes(Step);
        Need(lower.Total == 0 && scene.flakes is [{ Rebounds: 1 }], "Hard impacts should bounce before settling");
        for (var i = 0; i < 20; i++) scene.StepFlakes(Step);
        Need(Same(lower.Total, 8) && scene.flakes.Count == 0, "Clumps should settle on the lower ledge");
    }

    private static void CheckRolling()
    {
        var scene = MakeScene();
        var floor = scene.ground;
        for (var c = 20; c <= 120; c++) floor.H[c] = 6;
        Pt start = new(120, 6), end = new(168, 6);
        scene.UpdateRolling(Step, start, false);
        scene.UpdateRolling(Step, end, false);
        Need(scene.balls.Count == 0, "An unavailable pointer should leave the snow alone");
        scene.UpdateRolling(Step, new(start.X, 60), true);
        scene.UpdateRolling(Step, start, true);
        Need(scene.balls.Count == 0, "A vertical pass should leave the snow alone");
        var snow = floor.Total;
        scene.UpdateRolling(Step, end, true);
        Need(scene.activeBall is not null, "A sideways sweep should form a snowball");
        var ball = scene.activeBall!;
        Need(ball.R > Cfg.BallStartRadius && floor.Total < snow, "Rolling snowballs should grow from the drift");
        Need(ball.X > start.X && ball.X < end.X, "A fast sweep should ease the ball toward the pointer");
        for (var i = 0; i < 8; i++) scene.UpdateRolling(Step, end, true);
        Need(scene.balls.Count == 1 && Math.Abs(ball.X - end.X) < .1, "The same ball should catch up smoothly");
        var farther = end + new Pt(24, 0);
        scene.UpdateRolling(Step, farther, true);
        var released = ball.X;
        scene.UpdateRolling(Step, farther, false);
        scene.StepBalls(Step);
        Need(ball.X > released, "A released ball should keep rolling");

        ball.R = Cfg.BallMaxRadius - .01;
        scene.Roll(ball, floor, 240);
        Need(ball.R == Cfg.BallMaxRadius, "Snowball growth should stop at the radius limit");
        snow = floor.Total;
        scene.Roll(ball, floor, 280);
        Need(floor.Total < snow && ball.R == Cfg.BallMaxRadius, "A full-size ball should keep picking up snow at the same radius");

        scene.ClearAll();
        for (var c = 39; c <= 43; c++) floor.H[c] = .8;
        scene.UpdateRolling(Step, new(96, 5), true);
        scene.UpdateRolling(Step, new(160, 5), true);
        Need(scene.activeBall?.Pile == floor, "A sweep should pick up a thin patch between pointer samples");

        scene.ClearAll();
        var ledge = scene.AddLedge(1, 126, 241, 240);
        for (var c = ledge.Count - 14; c < ledge.Count; c++) ledge.H[c] = 6;
        scene.UpdateRolling(Step, new(332, ledge.TopY + 5), true);
        scene.UpdateRolling(Step, new(353, ledge.TopY + 5), true);
        Need(scene.activeBall is not null, "A window ledge should support rolling");
        ball = scene.activeBall!;
        for (var i = 0; i < 8; i++) scene.UpdateRolling(Step, new(390, ledge.TopY + 5), true);
        Need(ball.Falling && ball.Vel.X > 0, "The ball should keep its momentum off the rim");
    }

    private static void CheckBuddySnowballs()
    {
        var scene = MakeScene();
        var floor = scene.ground;
        var ledge = scene.AddLedge(1, 126, 241, 240);
        Snowball Throw(double x, double y, double speed)
        {
            var ball = scene.AddBall(x, y);
            ball.Drop(new(0, -speed), thrownByPlayer: true);
            scene.StepBalls(Step);
            return ball;
        }

        Buddy above = scene.AddBuddy(BuddyKind.Puppy, 330, ledge), penguin = scene.AddBuddy(BuddyKind.Penguin, 250, floor);
        var returned = scene.AddBall(340, 8, floor);
        scene.Roll(returned, floor, 165);
        Need(returned.Falling && returned.Vel.X > 0 && returned.X == 270, "A fast sweep should get the same ball back from a penguin on its surface");
        Need(above.LastSnowballReaction < scene.t && penguin.LastSnowballReaction == scene.t, "Only the friend on that surface should react");
        var through = scene.AddBall(340, 8, floor);
        scene.Roll(through, floor, 240);
        Need(!through.Falling && through.X == 240, "Friends' reactions should have a short cooldown");

        scene.ClearAll();
        var reindeer = scene.AddBuddy(BuddyKind.Reindeer, 420, floor);
        var rolling = scene.AddBall(350, 8, floor);
        scene.UpdateRolling(Step, new(350, 8), true);
        scene.UpdateRolling(Step, new(460, 8), true);
        Need(reindeer.Falling && reindeer.Vy > 0 && scene.activeBall == rolling && !rolling.Falling, "A reindeer should hop while the player keeps rolling");
        scene.UpdateRolling(Step, new(460, 8), true);
        Need(rolling.X > 420, "The ball should carry on past the hopping friend");

        scene.ClearAll();
        var elf = scene.AddBuddy(BuddyKind.Elf, 535, floor);
        var coasting = scene.AddBall(515, 8, floor);
        coasting.SlideVx = 120;
        scene.StepBalls(Step);
        Need(coasting.Falling && coasting.Pile is null && coasting.Vel is { X: > 0, Y: > 0 }, "An elf should pop a coasting ball forward into the air");

        scene.ClearAll();
        scene.t += 2;
        var thrown = Throw(penguin.X, 75, 2500);
        Need(thrown.Falling && thrown.Vel.Y > 0 && thrown.Y > penguin.Y + 22 && penguin.LastSnowballReaction == scene.t,
            "A penguin should return a fast drop before it reaches the snow");

        scene.ClearAll();
        scene.t += 2;
        penguin.Falling = false;
        var blocked = Throw(penguin.X, ledge.TopY + 65, 9000);
        Need(blocked.Pile == ledge && penguin.LastSnowballReaction < scene.t, "A window ledge should shield a friend below it");

        scene.ClearAll();
        reindeer.Falling = false;
        var dodged = Throw(reindeer.X, 75, 2500);
        Need(reindeer.Falling && Math.Abs(reindeer.Vx) > 100 && !scene.balls.Contains(dodged), "A reindeer should hop aside while the snowball continues down");

        scene.ClearAll();
        var volleyed = Throw(elf.X - 5, 75, 2500);
        Need(volleyed.Falling && volleyed.Vel is { X: < 0, Y: > 200 }, "An elf should volley a snowball that comes down from above");

        scene.ClearAll();
        scene.t += 2;
        var missed = Throw(575, 75, 2500);
        Need(!scene.balls.Contains(missed) && elf.LastSnowballReaction < scene.t, "A near miss should land normally");
    }

    private static void CheckGiftSupports()
    {
        var scene = MakeScene();
        Pile upper = scene.AddLedge(1, 100, 240, 240), lower = scene.AddLedge(2, 40, 90, 440);
        var (box, half) = PropArt.GiftBox(0);
        box.Position = new(160, 240 + half + 2);
        scene.world.AddChild(box);
        var gift = new DroppedGift(box, half, 0) { Vel = new(0, -70) };
        scene.droppedGifts.Add(gift);
        scene.StepSantaGifts(Step);
        Need(gift.Resting && gift.RestingPile == upper, "A gift should settle on the upper ledge");

        scene.MoveWindowPile(upper, 1, 130, 245, 240, Step, false);
        scene.StepSantaGifts(Step);
        Need(Same(box.X, 190) && Same(box.Y, 245 + half - 1), "The gift should follow the window");
        scene.MoveWindowPile(upper, 1, 170, 260, 160, Step, false);
        var column = upper.Col(210)!.Value;
        upper.H[column] = 4;
        upper.Occ[column] = true;
        scene.StepSantaGifts(Step);
        Need(Same(box.X, 210) && Same(box.Y, 264 + half - 1), "A resized ledge should carry the gift and support it on the snow");
        Need(box.IsHidden && scene.GiftAt(box.Position) is null, "A covered gift should be out of the way");

        upper.Remove();
        scene.piles.Remove(1);
        scene.order.RemoveAt(0);
        var before = box.Y;
        scene.StepSantaGifts(Step);
        Need(!gift.Resting && !box.IsHidden && box.Y < before, "A gift should fall as soon as its window disappears");
        for (var i = 0; i < 80; i++) scene.StepSantaGifts(Step);
        Need(gift.Resting && gift.RestingPile == lower, "A falling gift should land on the next ledge");

        gift.RestAge = 37;
        scene.StepSantaGifts(Step);
        Need(gift.Fading && scene.droppedGifts.Contains(gift), "An old gift should fade");
        scene.MoveWindowPile(lower, 2, 50, 100, 440, Step, false);
        Need(Same(box.X, 220) && scene.GiftAt(box.Position) is null, "A fading gift should keep following its window");
        box.RemoveFromParent();
        scene.StepSantaGifts(Step);
        Need(scene.droppedGifts.Count == 0, "A faded gift should be gone");
    }

    private static void CheckPropClicks()
    {
        var scene = MakeScene();
        var floor = scene.ground;
        var pause = scene.DoubleClickSeconds / 2;

        Snowball bottom = scene.AddBall(180, 8, floor), top = scene.AddBall(180, 23);
        top.Below = bottom;
        Pt head = new(top.X, top.Y);
        scene.Tap(head, 10);
        Need(bottom.Pile == floor && top.Below == bottom, "A single click should keep a snowman intact");
        scene.Tap(head, 10 + pause);
        Need(scene.balls.Count == 0 && scene.flakes.Count > 0, "Double-clicking any tier should dissolve the whole stack");

        var ball = scene.AddBall(300, 8, floor);
        Pt at = new(ball.X, ball.Y), end = new(345, 140);
        scene.Tap(at, 20);
        scene.PressProp(at, 20 + pause);
        scene.MovePropPress(end);
        scene.StepDrag(ball, Step);
        scene.ReleaseProp(end, 20 + pause);
        Need(ball is { Falling: true, ThrownByPlayer: true, Node.Parent: not null }, "Dragging on the second click should still throw the ball");

        var buddy = scene.AddBuddy(BuddyKind.Penguin, 125, floor);
        Pt face = new(buddy.X, buddy.Y + 22);
        scene.Tap(face, 30);
        buddy.X += 40;
        buddy.Node.X = buddy.X;
        scene.Tap(face, 30 + pause);
        Need(buddy.Falling && buddy.Vx > 0, "A second click should reach the same moving friend");

        var tree = scene.AddTree(480, false, .75, 1, 0);
        Pt branches = new(480, 35);
        scene.Tap(branches, 40);
        var later = 40 + scene.DoubleClickSeconds + .1;
        scene.Tap(branches, later);
        Need(!tree.Falling, "Separate clicks should keep playing the regular tree reaction");
        scene.Tap(branches, later + pause);
        for (var i = 0; i < 22; i++) scene.StepTrees(Step);
        Need(!tree.Falling && tree.Node.X < 410, "A double-click should move the tree away");

        var (box, half) = PropArt.GiftBox(0);
        box.Position = new(540, 80);
        scene.world.AddChild(box);
        scene.droppedGifts.Add(new(box, half, 0));
        scene.Tap(box.Position, 50);
        Need(scene.droppedGifts.Count == 0, "A gift should still open on one click");

        // Windows can take the mouse away in the middle of a drag.
        ball = scene.AddBall(300, 8, floor);
        scene.PressProp(new(300, 8), 60);
        scene.MovePropPress(new(320, 90));
        Need(ball.Dragging && scene.dragBall == ball, "Moving the pressed pointer should pick up the ball");
        scene.CancelPress();
        Need(ball.Falling && scene.dragBall is null, "Losing the mouse should let go of the ball");
    }

    private static void CheckTaskbar()
    {
        var scene = MakeScene();
        var taskbar = 48.0;
        scene.ReadDesktop = () => new([], taskbar);
        var time = 0.0;
        void Run(double seconds)
        {
            for (var end = time + seconds; time < end; time += Step) scene.Tick(time);
        }

        Run(.2);
        var ground = scene.ground;
        Need(scene.onTaskbar && ground.TopY == 47, "Snow should collect along the taskbar's top edge");
        ground.H[50] = 5;
        var ball = scene.AddBall(300, 55, ground);
        var buddy = scene.AddBuddy(BuddyKind.PolarBear, 400, ground);
        taskbar = 0;
        Run(.3);
        Need(!scene.onTaskbar && ground.TopY == 0 && ground.H[50] > 3, "A hiding taskbar should let its snow down to the bottom of the screen");
        Need(!ball.Falling && Math.Abs(ball.Y - ball.R) < 2 && buddy.Y < 1, "Whatever stands on the taskbar should ride along with it");
        taskbar = 48;
        Run(.3);
        Need(ground.TopY == 47 && !ball.Falling && ball.Y > 50 && buddy.Y > 46, "The returning taskbar should lift everything back up");

        scene.SetSnowOnTaskbar(false);
        Need(ground.Total == 0 && ball.Falling, "Turning taskbar snow off should shake it all off");
        Cfg.SnowOnTaskbar = true;

        // Trees that belong on the taskbar leave with it.
        Cfg.ChristmasTreePlacement = 0;
        scene.RebuildTrees();
        Run(.1);
        Need(scene.trees.Count == 2 && scene.trees.TrueForAll(t => t.OnTaskbar && !t.Node.IsHidden), "Two trees should stand on the taskbar");
        taskbar = 0;
        Run(.1);
        Need(scene.trees.TrueForAll(t => t.Node.IsHidden) && scene.TreeAt(scene.trees[0].Node.Position + new Pt(0, 20)) is null, "They should be out of sight while it is hidden");
    }

    private static void CheckWindows()
    {
        var scene = MakeScene();
        Cfg.BuddiesEnabled = false; // They would throw snowballs of their own.
        Sz screen = new(640, 480);
        List<DesktopWindow> windows = [new(7, new(80, 130, 300, 160), screen), new(8, new(200, 60, 320, 300), screen)];
        scene.ReadDesktop = () => new(windows, 0);
        List<bool> reports = [];
        scene.FullscreenChanged = reports.Add;
        var time = 0.0;
        void Run(double seconds)
        {
            for (var end = time + seconds; time < end; time += Step) scene.Tick(time);
        }

        Run(1.2);
        Need(scene.piles.Count == 2 && scene.piles[7] is { MinX: 90, TopY: 290, Width: 280 }, "Every window should get a ledge clear of its rounded corners");
        Need(!scene.piles[8].Occ[60], "The window behind should collect snow where it shows");
        Array.Fill(scene.piles[7].H, 6);
        windows[0] = windows[0] with { Frame = new(82, 131, 300, 160) };
        Run(.1);
        Need(scene.piles[7].MinX == 92 && scene.flakes.Count == 0, "A slowly dragged window should keep its snow");

        DroppedGift? gift = null;
        for (var flight = 0; flight < 6 && gift is null; flight++)
        {
            // Santa's gifts can miss the window.
            scene.StartReindeer(true);
            for (var i = 0; i < 400 && gift is null; i++)
            {
                Run(Step);
                gift = scene.droppedGifts.Find(g => g.RestingPile == scene.piles[7]);
            }
        }
        Need(gift is not null, "Santa should leave a gift on the window");
        var at = gift!.Node.Position;
        windows[0] = windows[0] with { Frame = new(84, 133, 300, 160) };
        Run(.1);
        Need(gift.Resting && Math.Abs(gift.Node.X - at.X - 2) < .1 && Math.Abs(gift.Node.Y - at.Y - 2) < 1, "Moving the window should carry its gift");
        windows.RemoveAt(0);
        Run(.1);
        Need(!gift.Resting && scene.piles.Count == 1 && scene.flakes.Exists(f => f.IsClump), "Closing the window should drop its gift and snow");

        scene.ClearAll();
        Array.Fill(scene.piles[8].H, 6);
        scene.NoteDesktopSwitch();
        windows.Clear();
        Run(.1);
        Need(scene.piles.Count == 0 && scene.flakes.Count == 0, "Windows on another virtual desktop should leave without a burst");

        Run(1);
        windows.Add(new(9, new(0, 0, 640, 480), screen, Maximized: true));
        Run(.1);
        Need(scene.piles.Count == 0 && !scene.HasFullscreenApp, "Snow should fall through a maximised window");
        windows[0] = windows[0] with { Maximized = false };
        Run(.1);
        Need(scene.HasFullscreenApp && reports is [true], "A full-screen app should be reported once");
        windows.Clear();
        Run(.1);
        Need(!scene.HasFullscreenApp && reports is [true, false], "Leaving full screen should be reported too");

        Cfg.UseWindowPositions = false;
        windows.Add(new(7, new(80, 130, 300, 160), screen));
        Run(.1);
        Need(scene.piles.Count == 0, "Without window positions there should be no ledges");
        Cfg.UseWindowPositions = Cfg.BuddiesEnabled = true;
    }

    private static void CheckControls()
    {
        var scene = MakeScene();
        var built = Stats.SnowmenBuilt;
        scene.BuildRandomSnowman();
        Need(Stats.SnowmenBuilt == built + 1 && scene.balls.Count == 3, "Build Snowman should make a connected stack");
        var top = scene.balls[^1];
        Pt head = new(top.X, top.Y);
        scene.Tap(head, 11);
        scene.Tap(head, 11.14);
        Need(scene.balls.Count == 0, "Double-clicking the head should clear the whole stack");

        scene.SetWeather(Weather.Rain);
        scene.Frost.IsEnabled = true;
        var pointer = new Pt(148, 146);
        scene.ReadPointer = () => pointer;
        var time = 0.0;
        void Run(double seconds)
        {
            for (var end = time + seconds; time < end; time += Step) scene.Tick(time);
        }
        Run(1);
        Need(scene.weatherEffects.Children.Count > 50, "Choosing Rain should make it rain");
        Need(scene.Frost.Children.Any(n => n.Alpha == 0) && scene.Frost.Children.Any(n => n.Alpha > .4), "The pointer should clear the frost it touches");
        scene.SetWeather(Weather.Snow);
        Run(3);
        Need(scene.flakes.Count(f => !f.IsClump) == Cfg.EffectiveTargetFlakes && scene.weatherEffects.Children.Count == 0, "Choosing Snow should make it snow");
        Cfg.SaveBattery = true;
        Need(Cfg.EffectiveTargetFlakes == 140, "Low Power should halve the snow");
        Cfg.SaveBattery = false;

        Cfg.BuddiesEnabled = false;
        var trips = Stats.PlowTrips;
        Array.Fill(scene.ground.H, 8);
        scene.PreviewPlowStyle();
        Need(scene.IsPlowing && Stats.PlowTrips == trips + 1, "Plow Now should send out a plow");
        Run(Cfg.SweepDuration + .5);
        Need(!scene.IsPlowing && scene.sweepers.Count == 0 && scene.ground.Total == 0, "The plow should clear the ground and leave");

        Cfg.BuddiesEnabled = true;
        while (Cfg.BuddyCounts.Sum() < MaxBuddies)
            foreach (var kind in Enum.GetValues<BuddyKind>()) scene.AdjustBuddyCount(kind, 1);
        scene.AdjustBuddyCount(BuddyKind.Elf, 1);
        Need(Cfg.BuddyCounts.Sum() == MaxBuddies && Cfg.BuddyCounts.Max() <= MaxPerBuddy && scene.buddies.Count == MaxBuddies, "There should be room for fourteen friends");
        foreach (var kind in Enum.GetValues<BuddyKind>()) for (var i = 0; i < MaxPerBuddy; i++) scene.AdjustBuddyCount(kind, -1);
        Need(scene.buddies.Count == 0 && !Cfg.BuddiesEnabled, "Everyone should be able to leave");
        Array.Fill(Cfg.BuddyCounts, 1);
        Cfg.BuddiesEnabled = true;

        scene.Resize(new(1600, 900));
        Run(.1);
        Need(scene.ground.Width == 1600 && scene.bulbs.Count > 0 && scene.trees.TrueForAll(t => t.Node.X < 1600), "A new screen size should lay everything out again");
    }
}
