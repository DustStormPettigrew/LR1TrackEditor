using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LR1Tools.Scene.Assembly;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene.Tests
{
    internal static class BillboardChecks
    {
        internal static void Run(string gameData, Action<bool, string> assert)
        {
            TrackSceneDocument document = TrackSceneDocument.Open(Path.Combine(gameData, "RACEC0R3", "RACEC0R3.RAB"));
            TrackRenderBillboard[] sprites = TrackRenderData.FromScene(document.Scene).Billboards
                .Where(item => Path.GetFileName(item.SourcePath).Equals("MGMMN.WDB", StringComparison.OrdinalIgnoreCase)).ToArray();
            assert(sprites.Length == 4, "C0R3 main world exposes all four sprites to rendering");
            TrackRenderBillboard welding = sprites.Single(item => item.MaterialName.Equals("welder", StringComparison.OrdinalIgnoreCase));
            assert(welding.Position == new Vector3(-630.31445f, -455.66595f, 60.74179f)
                && Math.Abs(welding.Width - 12.970404f) < 0.0001f && Math.Abs(welding.Height - 12.158858f) < 0.0001f
                && welding.PivotAxis == Vector3.UnitZ && welding.CullRadius == 500, "welding sprite retains native placement, dimensions, axis and distance");
            assert(welding.DurationFrames == 3 && welding.FrameRate == 30 && welding.MaterialKeys.Count == 3,
                "welding sprite resolves SPRITE.GDB table zero, slot zero and Mgmmn MAB track one");
            assert(welding.SampleMaterial(0) == "welder" && welding.SampleMaterial(1.25 / 30) == "welder2"
                && welding.SampleMaterial(2.25 / 30) == "welder" && welding.SampleMaterial(3.25 / 30) == "welder"
                && welding.SampleMaterial(4.25 / 30) == "welder2", "WELDER and WELDER2 play and loop at native key times");
            assert(sprites.Any(item => item.MaterialName == "mmplanet" && item.PivotAxis == null)
                && sprites.Any(item => item.MaterialName == "mmradish" && item.PivotAxis == Vector3.UnitZ),
                "named materials and both free and locked sprite orientations remain distinct");

            var sparse = new TrackRenderBillboard
            {
                MaterialName = "base", DurationFrames = 10, FrameRate = 10,
                MaterialKeys = new[] { new TrackRenderMaterialKey { Frame = 2, MaterialName = "early" },
                    new TrackRenderMaterialKey { Frame = 7, MaterialName = "late" } }
            };
            assert(sparse.SampleMaterial(0) == "late" && sparse.SampleMaterial(0.25) == "early"
                && sparse.SampleMaterial(0.65) == "early" && sparse.SampleMaterial(0.75) == "late"
                && sparse.SampleMaterial(1.25) == "early", "sparse MAB keys use preceding timeline key with native wrap fallback");
            assert(new TrackRenderBillboard { MaterialName = "base" }.SampleMaterial(9) == "base"
                && sparse.SampleMaterial(double.NaN) == "base", "missing or invalid animation safely retains base material");

            Vector3 eye = welding.Position + new Vector3(0, -10, 3);
            assert(welding.TryCreateQuad(eye, Vector3.UnitX, Vector3.UnitZ, out TrackBillboardQuad quad),
                "welding sprite creates a visible quad near the course");
            assert(Vector3.Distance((quad.TopLeft + quad.BottomRight) * 0.5f, welding.Position) < 0.0001f
                && Math.Abs(Vector3.Distance(quad.TopLeft, quad.TopRight) - welding.Width) < 0.0001f
                && Math.Abs(Vector3.Distance(quad.TopLeft, quad.BottomLeft) - welding.Height) < 0.0001f,
                "sprite corners preserve the native center and size");
            assert(Vector3.Normalize(quad.TopLeft - quad.BottomLeft) == Vector3.UnitZ,
                "axis-locked welding effect remains upright");
            assert(welding.TryCreateQuad(eye, Vector3.UnitY, Vector3.UnitZ, out TrackBillboardQuad rotated)
                && Vector3.Dot(Vector3.Normalize(rotated.TopRight - rotated.TopLeft), Vector3.UnitY) > 0.999f,
                "locked sprite turns with the camera");
            var free = new TrackRenderBillboard { Width = 2, Height = 4 };
            assert(free.TryCreateQuad(new Vector3(0, -10, 0), Vector3.UnitX, Vector3.UnitZ, out TrackBillboardQuad freeQuad)
                && freeQuad.TopLeft == new Vector3(1, 0, -2) && freeQuad.BottomRight == new Vector3(-1, 0, 2),
                "free sprite UV corners follow matched negative-camera-up basis");
            var scaledAxis = new TrackRenderBillboard { Width = 2, Height = 4, PivotAxis = Vector3.UnitZ * 2 };
            assert(scaledAxis.TryCreateQuad(new Vector3(0, -10, 0), Vector3.UnitX, Vector3.UnitZ, out TrackBillboardQuad scaledQuad)
                && scaledQuad.TopLeft == new Vector3(-2, 0, 4), "locked sprite retains native pivot-axis scale");
            var mirrored = new TrackRenderBillboard { Width = -2, Height = 4, PivotAxis = Vector3.UnitZ };
            assert(mirrored.TryCreateQuad(new Vector3(0, -10, 0), Vector3.UnitX, Vector3.UnitZ, out TrackBillboardQuad mirroredQuad)
                && mirroredQuad.TopLeft == new Vector3(1, 0, 2), "signed native sprite dimensions preserve UV mirroring");
            assert(!welding.TryCreateQuad(welding.Position + Vector3.UnitX * 501, Vector3.UnitX, Vector3.UnitZ, out _)
                && !welding.TryCreateQuad(welding.Position, Vector3.UnitX, Vector3.UnitZ, out _),
                "native distance limit and coincident camera hide the sprite safely");

            TrackObject hidden = document.Scene.Objects.First(item => item.Metadata.TryGetValue("NativeType", out string type) && type == "Billboard");
            int visible = TrackRenderData.FromScene(document.Scene).Billboards.Count;
            hidden.Visible = false;
            assert(TrackRenderData.FromScene(document.Scene).Billboards.Count == visible - 1, "hidden sprites are excluded from render input");

            int courses = 0, count = 0;
            foreach (string directory in Directory.GetDirectories(gameData, "RACEC*").OrderBy(path => path))
            {
                string rab = Path.Combine(directory, Path.GetFileName(directory) + ".RAB");
                if (!File.Exists(rab)) continue;
                TrackScene scene = TrackSceneDocument.Open(rab).Scene;
                TrackRenderData render = TrackRenderData.FromScene(scene);
                int nativeCount = scene.Objects.Count(item => item.Metadata.TryGetValue("NativeType", out string type) && type == "Billboard");
                assert(render.Billboards.Count == nativeCount && render.Billboards.All(item => !string.IsNullOrWhiteSpace(item.MaterialName)),
                    Path.GetFileName(directory) + " projects every sprite and resolves its material");
                count += render.Billboards.Count;
                courses++;
            }
            assert(courses > 0 && count > 0, "sprite regression covers " + count + " assembled sprites across " + courses + " courses");
        }
    }
}
