#if UNITY_2022_3_OR_NEWER && UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    [CustomEditor(typeof(CollisionAgency2DUnity))]
    internal sealed class CollisionAgency2DUnityEditor : CollisionAgencyUnityEditor { }

    [CustomEditor(typeof(CollisionAgency3DUnity))]
    internal sealed class CollisionAgency3DUnityEditor : CollisionAgencyUnityEditor { }

    internal abstract class CollisionAgencyUnityEditor : Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var agency = (IUnityAgencySettings)target;
            var root = new VisualElement();
            var simulation = new PropertyField(serializedObject.FindProperty("_simulationMode"));
            var bounds = new VisualElement();
            bounds.Add(new PropertyField(serializedObject.FindProperty("_boundsMode")));
            bounds.Add(new PropertyField(serializedObject.FindProperty("_min")));
            bounds.Add(new PropertyField(serializedObject.FindProperty("_max")));
            var apply = new Button { text = "Apply Bounds" };
            var status = new HelpBox("Disposed", HelpBoxMessageType.Info);
            var error = new HelpBox(string.Empty, HelpBoxMessageType.Error);
            error.style.display = DisplayStyle.None;
            root.Add(simulation);
            root.Add(bounds);
            apply.clicked += Apply;
            root.Add(apply);
            root.Add(status);
            root.Add(error);
            Refresh();
            root.schedule.Execute(Refresh).Every(100);
            return root;

            void Refresh()
            {
                if (!target) return;
                simulation.SetEnabled(!agency.IsInitialized && !agency.IsDisposed);
                bounds.SetEnabled(!agency.IsDisposed);
                apply.SetEnabled(EditorApplication.isPlaying && agency.CanApplyBounds);
                status.style.display = agency.IsDisposed ? DisplayStyle.Flex : DisplayStyle.None;
                if (agency.IsDisposed) error.style.display = DisplayStyle.None;
            }

            void Apply()
            {
                try
                {
                    serializedObject.ApplyModifiedProperties();
                    agency.ApplyBounds();
                    error.style.display = DisplayStyle.None;
                }
                catch (Exception exception)
                {
                    error.text = exception.Message;
                    error.style.display = DisplayStyle.Flex;
                }
                Refresh();
            }
        }
    }
}
#endif
