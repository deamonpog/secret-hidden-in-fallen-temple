using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds test buttons under the WorldGenerator inspector: preview a plan with a new seed or the
/// debug seed (Edit or Play mode, drawn as gizmos), and reroll the run in Play mode. Shows the
/// summary of the last plan. It sits in an Editor folder, so builds leave it out.
/// </summary>
[CustomEditor(typeof(WorldGenerator))]
public class WorldGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        WorldGenerator generator = (WorldGenerator)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Map plan tests", EditorStyles.boldLabel);

        if (GUILayout.Button("Preview plan with a new seed"))
        {
            generator.PreviewNewPlan();
            SceneView.RepaintAll();
        }

        if (GUILayout.Button("Preview plan with the debug seed"))
        {
            generator.PreviewDebugPlan();
            SceneView.RepaintAll();
        }

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("Reroll run (Play mode)"))
            {
                generator.RerollRun();
            }
        }

        if (!string.IsNullOrEmpty(generator.PlanSummary))
        {
            EditorGUILayout.HelpBox(generator.PlanSummary, MessageType.None);
        }
    }
}