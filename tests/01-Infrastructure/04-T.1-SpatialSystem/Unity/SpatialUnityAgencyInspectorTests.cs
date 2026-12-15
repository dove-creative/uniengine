#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS && UNITY_EDITOR
using System;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    public partial class SpatialUnityAgency2DTests
    {
        [Test]
        public void InspectorAppliesInitialAndExplicitBoundsToCommonSpace()
        {
            var agency = Attach(AddScene(true), false);
            AgencyInspectorTests.Verify(agency, () => SpatialUnityWorlds.Connect(agency), 4,
                N.Vector2.One, N.Vector2.One * 3f);
        }

        [Test]
        public void AttachedDefaultWorldRejectsManualSimulationBeforeAwake()
        {
            var agency = Attach(AddScene(), false);
            AgencyInspectorTests.SetManual(agency);
            Assert.Throws<NotSupportedException>(() => SpatialUnityWorlds.Connect(agency));
        }
    }

    public partial class SpatialUnityAgency3DTests
    {
        [Test]
        public void InspectorAppliesInitialAndExplicitBoundsToCommonSpace()
        {
            var agency = Attach(AddScene(true), false);
            AgencyInspectorTests.Verify(agency, () => SpatialUnityWorlds.Connect(agency), 6,
                N.Vector3.One, N.Vector3.One * 3f);
        }

        [Test]
        public void AttachedDefaultWorldRejectsManualSimulationBeforeAwake()
        {
            var agency = Attach(AddScene(), false);
            AgencyInspectorTests.SetManual(agency);
            Assert.Throws<NotSupportedException>(() => SpatialUnityWorlds.Connect(agency));
        }
    }

    internal static class AgencyInspectorTests
    {
        public static void SetManual(U.MonoBehaviour agency)
        {
            using var settings = new SerializedObject(agency);
            settings.FindProperty("_simulationMode").intValue = (int)SpatialSimulationMode.Manual;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Verify<TPosition>(U.MonoBehaviour agency, Func<CollisionSpace<TPosition>> connect, int walls,
            TPosition initialMax, TPosition editedMax)
        {
            var editor = Editor.CreateEditor(agency);
            var host = new U.GameObject("Inspector test panel");
            host.SetActive(false);
            var panel = U.ScriptableObject.CreateInstance<PanelSettings>();
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = panel;
                host.SetActive(true);
                var initial = editor.CreateInspectorGUI();
                Assert.That(initial.Q<PropertyField>().enabledSelf, Is.True);
                Assert.That(initial.Q<Button>().enabledSelf, Is.False);
                SetManual(agency);
                var settings = editor.serializedObject;
                settings.Update();
                var mode = settings.FindProperty("_boundsMode");
                mode.intValue = (int)SpatialBoundsMode.Physical;
                SetMax(-1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => connect());
                SetMax(1f);
                using var space = connect();
                agency.gameObject.SetActive(true);
                Assert.That(space.Agency.SimulationMode, Is.EqualTo(SpatialSimulationMode.Manual));
                Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Physical));
                Assert.That(space.Bounds.Value.Max, Is.EqualTo(initialMax));
                Assert.That(space.Agency.ColliderObjects.Count, Is.EqualTo(walls));

                var root = editor.CreateInspectorGUI();
                document.rootVisualElement.Add(root);
                root.Bind(settings);
                Assert.That(root.Q<PropertyField>().enabledSelf, Is.False);
                var maxField = root.Query<PropertyField>().Where(field => field.bindingPath == "_max").First();
                maxField.BindProperty(settings.FindProperty("_max"));
                var apply = root.Query<Button>().Where(button => button.text == "Apply Bounds").First();
                Assert.That(apply.enabledSelf, Is.True);
                var error = root.Query<HelpBox>().Where(box => box.messageType == HelpBoxMessageType.Error).First();

                SetMax(-2f);
                Submit();
                Assert.That(error.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(error.text, Is.Not.Empty);
                Assert.That(space.Bounds.Value.Max, Is.EqualTo(initialMax));
                Assert.That(space.Agency.ColliderObjects.Count, Is.EqualTo(walls));

                if (typeof(TPosition) == typeof(N.Vector2)) maxField.Q<Vector2Field>().value = U.Vector2.one * 3f;
                else maxField.Q<Vector3Field>().value = U.Vector3.one * 3f;
                mode.intValue = (int)SpatialBoundsMode.Logical;
                settings.ApplyModifiedPropertiesWithoutUndo();
                space.Update(0.02f);
                Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Physical));
                Assert.That(space.Bounds.Value.Max, Is.EqualTo(initialMax));
                Submit();
                Assert.That(error.style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
                Assert.That(space.Bounds.Value.Max, Is.EqualTo(editedMax));
                Assert.That(space.Agency.ColliderObjects, Is.Empty);

                mode.intValue = (int)SpatialBoundsMode.None;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Submit();
                Assert.That(space.HasBounds, Is.False);
                space.Dispose();
                ((IDisposable)agency).Dispose();
                var disposed = editor.CreateInspectorGUI();
                Assert.That(disposed.Q<Button>().enabledSelf, Is.False);
                Assert.That(disposed.Q<HelpBox>().text, Is.EqualTo("Disposed"));
                Assert.That(disposed.Q<HelpBox>().style.display.value, Is.EqualTo(DisplayStyle.Flex));
                settings.Update();
                Assert.That(settings.FindProperty("_simulationMode").intValue,
                    Is.EqualTo((int)SpatialSimulationMode.Manual));
                var max = settings.FindProperty("_max");
                Assert.That(typeof(TPosition) == typeof(N.Vector2) ? max.vector2Value.x : max.vector3Value.x,
                    Is.EqualTo(3f));

                void SetMax(float value)
                {
                    var property = settings.FindProperty("_max");
                    if (typeof(TPosition) == typeof(N.Vector2)) property.vector2Value = U.Vector2.one * value;
                    else property.vector3Value = U.Vector3.one * value;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }

                void Submit()
                {
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = apply;
                    apply.SendEvent(submit);
                }
            }
            finally
            {
                U.Object.DestroyImmediate(host);
                U.Object.DestroyImmediate(panel);
                U.Object.DestroyImmediate(editor);
            }
        }
    }
}
#endif
