using Hexa.NET.ImGui;
using Hexa.NET.ImGuizmo;
using Staple.Internal;
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Staple.Editor;

internal partial class StapleEditor
{
    private const float MinComponentIconDistance = 2;

    private Lazy<VertexLayout> gridVertexLayout = new(() =>
    {
        return VertexLayoutBuilder.CreateNew()
            .Add(VertexAttribute.Position, VertexAttributeType.Float3)
            .Add(VertexAttribute.Color0, VertexAttributeType.Float4)
            .Build();
    });

    [StructLayout(LayoutKind.Sequential, Pack = 0)]
    private struct GridVertex
    {
        public Vector3 position;
        public Color color;
    }

    private VertexBuffer gridVertexBuffer;

    private IndexBuffer gridIndexBuffer;

    private float lastGridSize;

    private ExpandableContainer<GridVertex> gridVertices = new(false);

    private ExpandableContainer<uint> gridIndices = new(false);

    private void RenderGrid(Camera camera, Color majorColor, Color minorColor, Color centerColor)
    {
        var gridSize = Math.Ceil(camera.farPlane - camera.nearPlane);

        if(lastGridSize != gridSize ||
            (gridVertexBuffer?.Disposed ?? false) ||
            (gridIndexBuffer?.Disposed ?? false))
        {
            lastGridSize = gridSize;

            gridVertices.Clear();
            gridIndices.Clear();

            gridVertexBuffer?.Destroy();
            gridIndexBuffer?.Destroy();

            gridVertexBuffer = null;
            gridIndexBuffer = null;

            //Based on ImGuizmo DrawGrid
            for (var f = -gridSize; f <= gridSize; f++)
            {
                for (var direction = 0; direction < 2; direction++)
                {
                    var from = new Vector3(direction != 0 ? -gridSize : f, 0, direction != 0 ? f : -gridSize);
                    var to = new Vector3(direction != 0 ? gridSize : f, 0, direction != 0 ? f : gridSize);

                    var color = majorColor;

                    if (Math.Abs(f) % 10 < Math.Epsilon)
                    {
                        color = minorColor;
                    }

                    if (Math.Abs(f) < Math.Epsilon)
                    {
                        color = centerColor;
                    }

                    gridIndices.Add((uint)gridVertices.Length);
                    gridIndices.Add((uint)(gridVertices.Length + 1));

                    gridVertices.Add(new()
                    {
                        position = from,
                        color = color,
                    });

                    gridVertices.Add(new()
                    {
                        position = to,
                        color = color,
                    });
                }
            }

            gridVertexBuffer = VertexBuffer.Create(gridVertices.Contents, gridVertexLayout.Value);
            gridIndexBuffer = IndexBuffer.Create(gridIndices.Contents);
        }

        if(!(gridVertexBuffer?.Disposed ?? true) &&
            !(gridIndexBuffer?.Disposed ?? true))
        {
            Graphics.RenderGeometry(gridVertexBuffer, gridIndexBuffer, 0, 0, gridIndices.Length, gridMaterial, Matrix4x4.Identity, 
                MeshTopology.Lines, true);
        }
    }

    /// <summary>
    /// Renders the scene
    /// </summary>
    public void RenderScene()
    {
        ImGuizmo.SetDrawlist(ImGui.GetWindowDrawList());
        ImGuizmo.SetOrthographic(false);
        ImGuizmo.SetRect(0, 0, window.Width, window.Height);

        var hasGizmos = cachedGizmoEditors.Count > 0;

        var projection = Camera.Projection(camera);
        var world = cameraTransform.Matrix;

        Matrix4x4.Invert(world, out var view);

        camera.UpdateFrustum(in view, in projection);

        if (selectedEntity.IsValid &&
            selectedEntity.TryGetComponent<Transform>(out var selectedTransform))
        {
            var enable = !forceSelectionFlags.HasFlag(EditorForceSelectionFlags.HideTransformHandles);

            ImGuizmo.Enable(enable);

            if(enable)
            {
                unsafe
                {
                    float* snap = null;
                    float* localBound = null;
                    float[] snaps = [1, 1, 1];

                    if (Input.GetKey(KeyCode.LeftShift))
                    {
                        snap = (float*)Unsafe.AsPointer(ref snaps[0]);
                    }

                    var matrix = Matrix4x4.TRS(selectedTransform.Position, selectedTransform.Scale, selectedTransform.Rotation);
                    var delta = Matrix4x4.Identity;

                    if (ImGuizmo.Manipulate(ref view.M11, ref projection.M11, transformOperation, transformMode, ref matrix.M11,
                        ref delta.M11, snap, localBound, snap))
                    {
                        Matrix4x4.Invert(selectedTransform.Parent?.Matrix ?? Matrix4x4.Identity, out var invParent);

                        var local = matrix * invParent;

                        if (Matrix4x4.Decompose(local, out var scale, out var rotation, out var position))
                        {
                            switch (transformOperation)
                            {
                                case ImGuizmoOperation.Rotate:

                                    selectedTransform.LocalRotation = rotation;

                                    break;

                                case ImGuizmoOperation.Translate:

                                    selectedTransform.LocalPosition = position;

                                    break;

                                case ImGuizmoOperation.Scale:

                                    selectedTransform.LocalScale = scale;

                                    break;
                            }
                        }
                    }
                }

                if (ImGuizmo.IsUsing())
                {
                    if (!transforming)
                    {
                        transforming = true;

                        transformPosition = selectedTransform.LocalPosition;
                        transformRotation = selectedTransform.LocalRotation;
                        transformScale = selectedTransform.LocalScale;
                    }
                }
                else if (transforming)
                {
                    transforming = false;

                    var t = selectedTransform;

                    var currentPosition = selectedTransform.LocalPosition;
                    var currentRotation = selectedTransform.LocalRotation;
                    var currentScale = selectedTransform.LocalScale;

                    var oldPosition = transformPosition;
                    var oldRotation = transformRotation;
                    var oldScale = transformScale;

                    undoStack.AddItem("Transform",
                        () =>
                        {
                            t.LocalPosition = currentPosition;
                            t.LocalRotation = currentRotation;
                            t.LocalScale = currentScale;
                        },
                        () =>
                        {
                            t.LocalPosition = oldPosition;
                            t.LocalRotation = oldRotation;
                            t.LocalScale = oldScale;
                        });
                }
            }
        }
        else
        {
            ImGuizmo.Enable(false);
        }

        var renderSystem = RenderSystem.Instance;

        RenderSystem.Instance.UpdateEntityTransforms(World.Current);
        RenderSystem.RenderStats.Clear();

        CleanInvalidRigidBodies();

        foreach (var systemInfo in renderSystem.renderSystems)
        {
            systemInfo.system.Prepare();
        }

        RenderSystem.CurrentCamera.camera = camera;
        RenderSystem.CurrentCamera.transform = cameraTransform;
        RenderSystem.CurrentCamera.lightData = camera.lightBuffer;

        var cameraMatrix = cameraTransform.Matrix;

        var firstCamera = (World.Current?.SortedCameras.Length ?? 0) > 0 ? World.Current.SortedCameras[0] : null;
        var clearColor = firstCamera?.clearMode == CameraClearMode.SolidColor ? firstCamera.clearColor : ClearColor;

        RenderSystem.Render(null, CameraClearMode.SolidColor, clearColor, new(0, 0, 1, 1),
            in cameraMatrix, in projection, cameraTransform.Position, cameraTransform.Forward,
            LayerMask.Everything,
            () =>
            {
                if (World.Current != null)
                {
                    foreach (var entity in renderQueue.disabledEntities)
                    {
                        ClearEntityBody(entity);
                    }

                    renderQueue.disabledEntities.Clear();

                    RenderSystem.Instance.ClearCullingStates();

                    if(firstCamera?.clearMode == CameraClearMode.Skybox && (firstCamera.skyMaterial?.IsValid ?? false))
                    {
                        firstCamera.RenderSky(cameraTransform);
                    }
                }

                foreach (var system in renderQueue.renderQueue.Contents)
                {
                    if(system.renderData != null)
                    {
                        continue;
                    }

                    system.renderSystem.system.Prepare();
                }

                foreach (var renderable in renderQueue.renderables.Contents)
                {
                    if (renderable == null)
                    {
                        continue;
                    }

                    if (renderable.cullingState == CullingState.Invisible)
                    {
                        continue;
                    }

                    renderable.isVisible = renderable.Enabled &&
                        !renderable.forceRenderingOff;

                    if (renderable.isVisible)
                    {
                        renderable.isVisible = camera.IsVisible(renderable.bounds);

                        renderable.cullingState = renderable.isVisible ? CullingState.Visible : CullingState.Invisible;
                    }
                }

                foreach (var system in renderQueue.renderQueue.Contents)
                {
                    if (system.renderData == null)
                    {
                        continue;
                    }

                    foreach(var item in system.renderData.Renderables)
                    {
                        if (!sceneTransformTracker.ShouldUpdateComponent(item.entity, item.transform))
                        {
                            continue;
                        }

                        ReplaceEntityBodyIfNeeded(item.entity, item.renderable.bounds);
                    }

                    system.renderSystem.system.UpdateRenderDataVisibility(system.renderData, camera, cameraTransform);

                    system.renderSystem.system.Prepare();
                }

                var shouldSort = cameraTransform.Version != cameraTransformVersion;

                foreach (var renderIndex in renderQueue.renderIndices)
                {
                    foreach (var system in renderQueue.renderQueue.Contents)
                    {
                        var needsSorting = system.renderSystem.isRenderable && shouldSort;

                        if (system.renderData != null)
                        {
                            if (needsSorting)
                            {
                                var renderQueue = RenderSystem.GetRenderQueue(renderIndex);

                                var sortMode = RenderSystem.RenderQueueSortMode(renderQueue);

                                system.renderData.Sort(renderIndex, cameraTransform.Position, sortMode);
                            }

                            system.renderData.Submit(renderIndex);

                            continue;
                        }

                        if (!system.queue.TryGetValue(renderIndex, out var container) ||
                            container.queue.Empty)
                        {
                            continue;
                        }

                        var queue = container.queue;

                        try
                        {
                            system.renderSystem.system.Preprocess(queue);

                            if (system.renderSystem.isRenderable && !queue.Empty)
                            {
                                var items = queue.Renderables;

                                for (var i = 0; i < items.Length; i++)
                                {
                                    ref var item = ref items[i];

                                    var renderable = item.renderable;
                                    var transform = item.transform;

                                    if (renderable.Enabled)
                                    {
                                        if (!renderable.isVisible)
                                        {
                                            RenderSystem.RenderStats.culledDrawCalls++;
                                        }

                                        if (sceneTransformTracker.ShouldUpdateComponent(item.entity, transform))
                                        {
                                            ReplaceEntityBodyIfNeeded(item.entity, renderable.bounds);
                                        }
                                    }
                                    else
                                    {
                                        ClearEntityBody(item.entity);
                                    }
                                }

                                if (needsSorting)
                                {
                                    var renderQueue = RenderSystem.GetRenderQueue(renderIndex);

                                    var sortMode = RenderSystem.RenderQueueSortMode(renderQueue);

                                    queue.Sort(cameraTransform.Position, sortMode);
                                }
                            }

                            system.renderSystem.system.Process(queue, camera, cameraTransform, renderIndex);

                            system.renderSystem.system.Submit();
                        }
                        catch (Exception e)
                        {
                            Log.Error($"[{system.renderSystem.system.GetType()}] {e}");
                        }
                    }
                }

                if (hasGizmos && !forceSelectionFlags.HasFlag(EditorForceSelectionFlags.HideGizmos))
                {
                    var counter = 0;

                    selectedEntity.IterateComponents((component) =>
                    {
                        if (cachedGizmoEditors.TryGetValue(counter++, out var editor))
                        {
                            try
                            {
                                editor.OnGizmo(selectedEntity, selectedEntity.GetComponent<Transform>(), component);
                            }
                            catch (Exception e)
                            {
                                Log.Debug($"[{editor.GetType().FullName}]: {e}");
                            }
                        }
                    });
                }

                if(debugSpatialInfo)
                {
                    foreach(var pair in renderSystem.spatialEntities)
                    {
                        var aabb = RenderSystem.MakeSpatialAABB(pair.Key);

                        Gizmo.WireframeBox(aabb.center, Quaternion.Identity, aabb.size, Color.White);
                    }
                }

                if(showGrid)
                {
                    RenderGrid(camera, new(0.7f, 0.7f, 0.7f, 0.8f), new(0.8f, 0.8f, 0.8f, 0.8f), new(0.2f, 0.2f, 0.2f, 0.8f));
                }
            },
            ref camera.lightBuffer);

        cameraTransformVersion = cameraTransform.Version;
    }
}
