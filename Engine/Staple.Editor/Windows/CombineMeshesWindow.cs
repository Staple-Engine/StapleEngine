using Staple.Internal;
using System.Collections.Generic;
using System.IO;

namespace Staple.Editor;

internal class CombineMeshesWindow : EditorWindow
{
    private Transform targetContainer;
    private bool removeRenderers;
    private bool destroyEmptyEntities;

    [MenuItem("Tools/Mesh Combiner")]
    public static void ShowThis()
    {
        GetWindow<CombineMeshesWindow>();
    }

    public CombineMeshesWindow()
    {
        title = "Combine Meshes";

        windowFlags = EditorWindowFlags.Resizable;
    }

    public override void OnGUI()
    {
        targetContainer = (Transform)EditorGUI.ComponentField("Mesh Container", typeof(Transform), targetContainer, "CombineMeshesWindow.Container");

        removeRenderers = EditorGUI.Toggle("Remove mesh renderers after baking", "CombineMeshWindow.RemoveRenderers", removeRenderers);

        destroyEmptyEntities = EditorGUI.Toggle("Destroy empty entities after renderers are removed", "CombineMeshWindow.DestroyEmpty", destroyEmptyEntities);

        EditorGUI.Disabled(!(targetContainer?.Entity.IsValid ?? false),
            () =>
            {
                EditorGUI.Button("Combine Mesh Renderers", "CombineMeshesWindow.Combine",
                    () =>
                    {
                        var data = MeshUtilities.CombineMeshes(targetContainer);

                        if(data == null || data.combinedMeshes.Count == 0)
                        {
                            EditorUtils.ShowMessageBox("The container had no valid Mesh Renderers", "Information", null);

                            return;
                        }

                        var serialized = data.ToAsset();

                        if(serialized == null || serialized.entries.Count == 0)
                        {
                            EditorUtils.ShowMessageBox("Failed to process the mesh data", "Error", null);

                            return;
                        }

                        serialized.Guid.Guid = GuidGenerator.Generate().ToString();

                        Platform.platformProvider.ShowSaveFileDialog("Save combined mesh data", "OK", "Cancel",
                            Path.Combine(StapleEditor.instance.BasePath, "Assets", "CombinedMeshAsset"),
                            new()
                            {
                                { "Staple Asset", "asset" }, { "All Files", "*" }
                            },
                            (result) =>
                            {
                                if (result.Length != 1)
                                {
                                    return;
                                }

                                if (StapleEditor.SaveAsset(result[0], serialized))
                                {
                                    var renderers = new List<MeshRenderer>(targetContainer.Entity.GetComponentsInChildren<MeshRenderer>(true));

                                    if (!removeRenderers)
                                    {
                                        return;
                                    }

                                    if (destroyEmptyEntities)
                                    {
                                        bool Any()
                                        {
                                            var any = false;

                                            for(var i = renderers.Count - 1; i >= 0; i--)
                                            {
                                                var renderer = renderers[i];
                                                var counter = 0;

                                                renderer.Entity.IterateComponents((c) =>
                                                {
                                                    counter++;
                                                });

                                                renderer.Entity.RemoveComponent<MeshRenderer>();

                                                if (counter <= 2 && renderer.Transform != null && renderer.Transform.ChildCount == 0)
                                                {
                                                    renderer.Entity.Destroy();

                                                    renderers.RemoveAt(i);

                                                    any = true;
                                                }
                                            }

                                            return any;
                                        }

                                        //Do several iterations 
                                        while (Any()) ;
                                    }
                                    else
                                    {
                                        foreach (var renderer in renderers)
                                        {
                                            renderer.Entity.RemoveComponent<MeshRenderer>();
                                        }
                                    }
                                }
                                else
                                {
                                    EditorUtils.ShowMessageBox("Failed to save the mesh data", "Error", null);
                                }
                            },
                            null);
                    });
            });
    }
}
