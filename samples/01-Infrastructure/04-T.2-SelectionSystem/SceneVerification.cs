using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.SelectionSystem
{
    internal static class SceneVerification
    {
        private const float Step = 0.05f;
        private static int _checks;


        public static void Run()
        {
            _checks = 0;
            VerifyFocus();
            VerifyClick();
            VerifyCycling();
            VerifyDrag();
            VerifyMasks();
            VerifySubjects();
            VerifyDisposal();
            Console.WriteLine($"SelectionSystem scene verification passed ({_checks} checks).");
        }

        private static void VerifyFocus()
        {
            using var scene = CreateScene();
            Require(scene.Hovered == null, "nothing is focused before the pointer enters");
            scene.MovePointer(At(scene, "보병 3"));
            scene.Advance(Step);
            Require(NameOf(scene, scene.Hovered) == "보병 3", "the focus follows the pointer");
            Require(Selected(scene), "the focus does not change the selection");
            scene.LeavePointer();
            Require(scene.Hovered == null, "leaving the viewport clears the focus");
            scene.MovePointer(new Vector2(-1f, -1f));
            scene.Advance(Step);
            Require(scene.Hovered == null, "a position outside the view finds nothing");

            // From here on the pointer stays still and only the patrol moves.
            scene.MovePointer(scene.View.ToScreen(new Vector2(0f, -3.5f)));
            scene.Advance(Step);
            Require(scene.Hovered == null, "the patrol starts away from the pointer");
            Require(AdvanceUntil(scene, () => NameOf(scene, scene.Hovered) == "정찰병"),
                "the focus finds the patrol that passes under a still pointer");
            Require(AdvanceUntil(scene, () => scene.Hovered == null), "the focus ends when the patrol has passed");
        }

        private static void VerifyClick()
        {
            using var scene = CreateScene();
            var empty = scene.View.ToScreen(new Vector2(0f, -2.4f));
            scene.Click(At(scene, "보병 3"));
            Require(Selected(scene, "보병 3"), "a click selects the target");
            scene.Click(At(scene, "드론"));
            Require(Selected(scene, "드론"), "a click replaces the selection");
            scene.Click(At(scene, "감시탑"), SelectType.Additional);
            Require(Selected(scene, "드론", "감시탑"), "an additional click adds the target");
            scene.Click(At(scene, "드론"), SelectType.Subtractive);
            Require(Selected(scene, "감시탑"), "a subtractive click removes the target");
            scene.Click(empty, SelectType.Additional);
            scene.Click(empty, SelectType.Subtractive);
            Require(Selected(scene, "감시탑"), "adding or removing nothing keeps the selection");
            scene.Click(empty);
            Require(Selected(scene), "a click on an empty place clears the selection");
        }

        private static void VerifyCycling()
        {
            using var scene = CreateScene();
            var position = scene.View.ToScreen(new Vector2(-4.8f, 2.25f));
            scene.Click(position);
            Require(Selected(scene, "보병 1"), "overlapping targets prefer the handle created first");
            scene.Cycle(position);
            Require(Selected(scene, "보병 2"), "cycling continues after the clicked target");
            scene.Advance(Step);
            scene.Cycle(position);
            Require(Selected(scene, "지휘소"), "an update between two clicks keeps the cycling order");
            scene.Cycle(position);
            Require(Selected(scene, "보병 1"), "cycling returns to the first target");

            scene.Cycle(position);
            var moved = position + Vector2.One;
            scene.Cycle(moved);
            Require(Selected(scene, "보병 1"), "another position restarts cycling");
            scene.Cycle(moved);
            Require(Selected(scene, "보병 2"), "cycling continues at the new position");
            scene.View.Zoom(moved, 1.5f);
            scene.Cycle(moved);
            Require(Selected(scene, "보병 1"), "a changed view restarts cycling at the same position");
        }

        private static void VerifyDrag()
        {
            using var scene = CreateScene();
            var click = scene.Hub.Selector;
            var start = scene.View.ToScreen(new Vector2(-5.8f, 3.2f));
            var end = scene.View.ToScreen(new Vector2(-2.7f, 1.4f));
            scene.Click(At(scene, "감시탑"));
            scene.BeginDrag(start);
            Require(scene.IsDragging && scene.Hub.Selector is RectangularSelector2D, "a drag swaps the selector");
            scene.Drag(end);
            scene.Advance(Step);
            Require(Matches(scene, scene.Candidates, "보병 1", "보병 2", "보병 3", "지휘소"),
                "a drag previews its candidates");
            Require(Selected(scene, "감시탑"), "the preview does not change the selection");
            scene.CancelDrag();
            Require(Selected(scene, "감시탑") && scene.Candidates.Count == 0, "a canceled drag keeps the selection");
            Require(ReferenceEquals(scene.Hub.Selector, click), "a canceled drag restores the click selector");

            scene.BeginDrag(end);
            scene.EndDrag(start, SelectType.Additional);
            Require(Selected(scene, "감시탑", "보병 1", "보병 2", "보병 3", "지휘소"),
                "a reversed drag adds the same targets");
            Require(ReferenceEquals(scene.Hub.Selector, click), "an applied drag restores the click selector");
            scene.Click(At(scene, "드론"));
            Require(Selected(scene, "드론"), "the next click selects a single target again");

            // This area is inside the bounds of the rotated warehouse but outside its shape.
            scene.BeginDrag(scene.View.ToScreen(new Vector2(3.1f, 3.5f)));
            scene.EndDrag(scene.View.ToScreen(new Vector2(3.4f, 3.2f)));
            Require(Selected(scene), "a drag tests the actual shape instead of its bounds");
            scene.BeginDrag(At(scene, "드론"));
            scene.EndDrag(At(scene, "드론"));
            Require(Selected(scene, "드론"), "a drag without any size still finds the shape under it");

            // Zooming around the pointer keeps both corners at their places in the world.
            scene.BeginDrag(start);
            scene.Drag(end);
            scene.View.Zoom(end, 0.8f);
            scene.Advance(Step);
            Require(Vector2.Distance(scene.DragStart, start) > 1f
                && Vector2.Distance(scene.View.ToWorld(scene.DragStart), new Vector2(-5.8f, 3.2f)) < 0.001f,
                "a zoom keeps the start of a drag in the world");
            Require(Matches(scene, scene.Candidates, "보병 1", "보병 2", "보병 3", "지휘소"),
                "a zoom keeps the candidates of a drag");
            scene.CancelDrag();
        }

        private static void VerifyMasks()
        {
            using var scene = CreateScene();
            var soldier = At(scene, "보병 3");
            var start = scene.View.ToScreen(new Vector2(-5.8f, 3.2f));
            var end = scene.View.ToScreen(new Vector2(-2.7f, 1.4f));
            scene.SetSelectable(false, true);
            scene.Click(soldier);
            Require(Selected(scene, "지휘소"), "a click skips the masked unit");
            Require(NameOf(scene, scene.Hovered) == "보병 3", "the focus keeps its own masks");
            scene.Click(At(scene, "감시탑"));
            scene.BeginDrag(start);
            scene.EndDrag(end);
            Require(Selected(scene, "지휘소"), "a drag skips the masked units");

            scene.SetSelectable(true, false);
            Require(Selected(scene, "지휘소"), "changing the masks keeps the selection");
            scene.BeginDrag(start);
            scene.EndDrag(end);
            Require(Selected(scene, "보병 1", "보병 2", "보병 3"), "a drag skips the masked structure");
            scene.SetSelectable(false, false);
            scene.Click(soldier);
            Require(Selected(scene), "nothing is selectable without any mask");
        }

        private static void VerifySubjects()
        {
            using var scene = CreateScene();
            var turret = At(scene, "포탑");
            var body = scene.View.ToScreen(new Vector2(0.7f, -1.5f));
            scene.Click(turret);
            Require(Selected(scene, "포탑"), "the turret is selected without the body");
            scene.Click(body, SelectType.Additional);
            Require(Selected(scene, "포탑", "차체"), "the body is selected as another target");
            Require(scene.Selection.Selections.Select(handle => handle.Subject).Distinct().Count() == 1,
                "both handles have one Subject");
            scene.Click(turret, SelectType.Subtractive);
            Require(Selected(scene, "차체"), "removing the turret keeps the body");
        }

        private static void VerifyDisposal()
        {
            using var scene = CreateScene();
            SelectionChange last = null;
            var turret = scene.Items.First(item => item.Name == "포탑").Handle;
            scene.Click(At(scene, "포탑"));
            scene.Click(At(scene, "드론"), SelectType.Additional);
            scene.Selection.Changed += change => last = change;
            turret.Dispose();
            Require(Selected(scene, "드론"), "the selection drops a disposed handle by itself");
            Require(last != null && last.Removed.Count == 1 && ReferenceEquals(last.Removed[0], turret),
                "Changed reports the disposed handle");
            Require(scene.Events[0].Contains("포탑"), "the log names the disposed handle");
            scene.Reset();
            Require(Selected(scene) && scene.Items.Count == 11, "a reset restores every handle");

            scene.Click(At(scene, "보병 3"));
            scene.DeleteSelected();
            Require(Selected(scene) && scene.Items.Count == 10, "a deletion removes the selected handle");
            Require(NameOf(scene, scene.Hovered) == "지휘소", "the focus moves on to the target below");
            scene.Click(At(scene, "정찰병"));
            scene.DeleteSelected();
            scene.Advance(Step);
            Require(scene.Items.Count == 9, "the scene advances without the patrol");

            var handle = scene.Items[0].Handle;
            scene.Dispose();
            Require(handle.IsDisposed && scene.Selection.IsDisposed, "scene disposal releases owned objects");
        }

        private static SelectionDemoScene CreateScene()
        {
            var scene = new SelectionDemoScene();
            scene.View.Resize(new Vector2(900f, 640f));
            scene.View.Fit(SelectionDemoScene.AreaMin, SelectionDemoScene.AreaMax);
            return scene;
        }

        private static Vector2 At(SelectionDemoScene scene, string name) =>
            scene.View.ToScreen(scene.Items.First(item => item.Name == name).Handle.Pose.Position);

        private static bool AdvanceUntil(SelectionDemoScene scene, Func<bool> condition)
        {
            for (int i = 0; i < 200; i++)
            {
                if (condition()) return true;
                scene.Advance(Step);
            }

            return false;
        }

        private static string NameOf(SelectionDemoScene scene, ColliderHandle handle) =>
            handle == null ? null : scene.ItemOf(handle).Name;

        private static bool Selected(SelectionDemoScene scene, params string[] names) =>
            Matches(scene, scene.Selection.Selections, names);

        private static bool Matches(
            SelectionDemoScene scene,
            IReadOnlyList<ColliderHandle> handles,
            params string[] names) =>
            handles.Count == names.Length && handles.All(handle => names.Contains(NameOf(scene, handle)));

        private static void Require(bool condition, string contract)
        {
            if (!condition) throw new InvalidOperationException("Scenario verification failed: " + contract);
            _checks++;
        }
    }
}
