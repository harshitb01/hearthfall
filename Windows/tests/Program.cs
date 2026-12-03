using System;
using System.Linq;
using System.Numerics;
using Hearthfall.Windows;

static void Check(bool result, string message)
{
    if (!result) throw new InvalidOperationException(message);
}

static Scene MakeScene(bool buddies = false)
{
    var scene = new Scene(new Options { Buddies = buddies, Trees = false, Weather = Weather.Clear }, new Random(41));
    scene.Resize(800, 500);
    return scene;
}

var scene = MakeScene();
var floor = scene.Banks.Single();
Array.Fill(floor.Depth, 9);
scene.Step(.03f, new Vector2(105, 491));
scene.Step(.03f, new Vector2(162, 491));
var ball = scene.Props.Single();
Check(ball.Kind == PropKind.Ball && ball.Size > 3 && ball.Position.X < 162, "A sweep should gently start rolling a snowball");
ball.Size = 28;
var snow = floor.Depth.Sum();
scene.Step(.03f, new Vector2(235, 491));
Check(ball.Size == 28 && floor.Depth.Sum() < snow, "Full-size balls should keep picking up snow");

var pointer = ball.Position;
Check(scene.Press(pointer, 10, .5), "An exposed snowball should accept a pointer press");
scene.LetGo(pointer, 10.02, .5);
Check(scene.Props.Contains(ball), "An ordinary click should keep the snowball");
Check(scene.CanPress(pointer, 10.12, .5) && scene.Press(pointer, 10.12, .5), "The second click should find the same snowball");
scene.LetGo(pointer, 10.13, .5);
Check(!scene.Props.Contains(ball) && scene.Powder.Count > 0, "A double-click should turn the ball to powder");

scene.BuildSnowman();
Check(scene.SnowmenBuilt == 1 && scene.Props.Count == 3, "Build snowman should create a connected stack");
var head = scene.Props[^1];
pointer = head.Position;
scene.Press(pointer, 11, .5);
scene.LetGo(pointer, 11.01, .5);
scene.Press(pointer, 11.14, .5);
scene.LetGo(pointer, 11.15, .5);
Check(scene.Props.Count == 0, "Double-clicking the head should clear the whole stack");

scene = MakeScene();
var window = new DesktopWindow(89, new Frame(106, 130, 605, 215));
scene.SyncWindows([window], .1f);
var bank = scene.Banks[0];
scene.FlySanta();
for (var i = 0; i < 170; i++) scene.Step(.035f);
var gift = scene.Props.First(p => p.Kind == PropKind.Gift && p.Support == bank);
var saved = gift.Position;
scene.SyncWindows([window with { Bounds = new Frame(126, 142, 605, 215) }], .13f);
Check(Vector2.Distance(gift.Position, saved + new Vector2(20, 12)) < .01f, "Window moves should carry Santa's gifts");
scene.SyncWindows([], .1f);
Check(gift.Support == null, "A closed window should release its gifts");
for (var i = 0; i < 92; i++) scene.Step(.035f);
Check(gift.Support == scene.Banks[^1], "A released gift should settle below");

scene = MakeScene(true);
scene.Step(.03f);
var buddy = scene.Props.First(p => p.Kind == PropKind.Buddy);
pointer = buddy.Position;
scene.Press(pointer, 21, .5);
scene.LetGo(pointer, 21.01, .5);
scene.Press(pointer, 21.17, .5);
scene.LetGo(pointer, 21.18, .5);
Check(buddy.Support == null && Math.Abs(buddy.Velocity.X) > 100 && buddy.Velocity.Y < 0, "Buddies should hop clear");
scene.Options.Weather = Weather.Rain;
scene.Options.Frost = true;
scene.Step(.03f, new Vector2(148, 146));
Check(scene.Air.Count == 150 && scene.Ice.Contains((byte)0), "Weather selection and pointer frost clearing should work");
Console.WriteLine("Windows scene checks passed.");
