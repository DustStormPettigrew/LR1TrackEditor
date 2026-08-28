using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using LibLR1;
using LR1Tools.Contracts;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                TestCameraPathVisibility();
                foreach (var pair in new[] { (PWB.COLOR_BLUE, "Blue"), (PWB.COLOR_YELLOW, "Yellow"),
                    (PWB.COLOR_RED, "Red"), (PWB.COLOR_GREEN, "Green") })
                {
                    var native = new PWB_ColorBrick { Color = pair.Item1 };
                    Check(native.ColorString() == pair.Item2, "PWB label matches native color " + pair.Item2);
                    Check(new Brick { Color = native.ColorString() }.ColorByte() == pair.Item1, "PWB label round-trips without changing color");
                }
                string path = args.Length > 0 ? args[0] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\R1_F_0.RRB";
                Check(new PWB_ColorBrick { Color = 0xff }.ColorString() == "Unknown", "unknown brick colors remain inspectable");
                RRB route = new RRB(path);
                var file = new RRBFile(route, path);
                Check(file.DisplayPointCount == route.PathPoints.Length + 1, "desktop route includes all node endpoints plus origin");
                Vector3 delta = new Vector3(1, -1, 0.5f);
                foreach (int index in new[] { 0, 1, route.LoopPointIndex + 1, route.PathPoints.Length - 1, route.PathPoints.Length })
                {
                    Vector3[] before = file.points.Select(point => point.Position).ToArray();
                    Vector3 loopBefore = file.LoopPosition;
                    file.MoveDisplayPoint(index, delta);
                    for (int point = 0; point < before.Length; point++)
                    {
                        Vector3 expected = before[point] + (point == index ? delta : Vector3.Zero);
                        if (Vector3.Distance(file.points[point].Position, expected) > 0.002f)
                            throw new Exception("Moving display point " + index + " unexpectedly moved point " + point);
                    }
                    Vector3 expectedLoop = loopBefore + (index == route.LoopPointIndex + 1 ? delta : Vector3.Zero);
                    Check(Vector3.Distance(file.LoopPosition, expectedLoop) < 0.002f, "edit " + index + " preserves loop anchor consistency");
                    file.MoveDisplayPoint(index, -delta);
                }
                int loopIndex = route.LoopPointIndex + 1;
                Vector3 loopOffset = file.LoopPosition - file.points[loopIndex].Position;
                file.MoveDisplayPoint(loopIndex, new Vector3(0.013f, -0.017f, 0.03f));
                Check(Vector3.Distance(file.LoopPosition - file.points[loopIndex].Position, loopOffset) < 0.0001f,
                    "fractional edits keep loop pose aligned with fixed-point node movement");
                Console.WriteLine("PASS desktop camera, color and route regressions (no GUI startup; no source writes)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static void TestCameraPathVisibility()
        {
            var path = new TrackPath { Name = "camera" };
            path.Nodes.Add(new TrackPathNode { Position = System.Numerics.Vector3.Zero });
            path.Nodes.Add(new TrackPathNode { Position = System.Numerics.Vector3.One });
            var entry = new CameraPathEntry(path);
            Check(entry.Vertices.All(vertex => vertex.Color == Color.LimeGreen), "camera path vertices are green");
            var general = new CheckBox { DataContext = entry };
            var cameraTab = new CheckBox { DataContext = entry };
            using var generalBinding = general.Bind(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CameraPathEntry.Visible)) { Mode = BindingMode.TwoWay, FallbackValue = false, TargetNullValue = false });
            using var cameraBinding = cameraTab.Bind(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CameraPathEntry.Visible)) { Mode = BindingMode.TwoWay });
            Check(general.IsChecked == true && cameraTab.IsChecked == true, "both camera visibility controls initialize checked");
            general.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            Check(!entry.Visible && cameraTab.IsChecked == false, "General checkbox hides camera path and updates Camera Path checkbox");
            cameraTab.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Check(entry.Visible && general.IsChecked == true, "Camera Path checkbox shows path and updates General checkbox");
            general.DataContext = null;
            Check(general.IsChecked == false, "General camera checkbox clears when the imported path is unloaded");
            var replacement = new CameraPathEntry(path);
            general.DataContext = replacement;
            cameraTab.DataContext = replacement;
            general.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            Check(!replacement.Visible && cameraTab.IsChecked == false && entry.Visible,
                "reloading binds both checkboxes to the new camera without changing the old path");
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            Console.WriteLine("ok - " + description);
        }
    }
}
