using Staple.Internal;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Staple.Editor;

/// <summary>
/// Loads and generates thumbnails for textures and other assets in the project browser
/// </summary>
internal class ThumbnailCache
{
    private const int ThumbnailSize = 128;

    private class TextureInfo
    {
        public Texture texture;
        public string cachePath;
    }

    private enum RenderRequestType
    {
        Texture,
        Thumbnail,
        Mesh,
        Material,
        Prefab,
    }

    private class RenderRequest
    {
        public string path;
        public RenderRequestType type;
        public bool persistentCache;
    }

    private static readonly Dictionary<string, TextureInfo> cachedThumbnails = [];
    private static readonly Dictionary<string, Texture> cachedTextures = [];
    private static readonly List<Texture> pendingDestructionTextures = [];
    private static readonly Dictionary<string, RawTextureData> cachedTextureData = [];
    private static readonly Dictionary<string, Texture> persistentTextures = [];

    private static readonly Dictionary<string, RenderRequest> pendingRenderRequests = [];
    private static readonly Dictionary<string, RenderRequest> pendingMainThreadRenderRequests = [];
    private static readonly Lock renderRequestLock = new();
    private static bool mayRenderInMainThread = true;

    private static VertexBuffer lightBuffer;

    internal static string basePath;

    /// <summary>
    /// Attempts to get the texture data for an asset
    /// </summary>
    /// <param name="path">The path of the asset</param>
    /// <param name="textureData">The asset's texture data</param>
    /// <returns>Whether it succeeded</returns>
    public static bool TryGetTextureData(string path, out RawTextureData textureData)
    {

        lock (renderRequestLock)
        {
            return cachedTextureData.TryGetValue(path, out textureData);
        }
    }

    /// <summary>
    /// Attempts to get a texture
    /// </summary>
    /// <param name="path">The texture's path</param>
    /// <param name="texture">The texture</param>
    /// <returns>Whether it succeeded</returns>
    public static bool TryGetTexture(string path, out Texture texture)
    {

        lock (renderRequestLock)
        {
            return cachedTextures.TryGetValue(path, out texture);
        }
    }

    private static void MainThreadRenderTask(RenderRequest request)
    {
        void Cleanup()
        {
            pendingMainThreadRenderRequests.Remove(request.path);

            Task.Delay(25).ContinueWith((_) =>
            {
                ThreadHelper.Dispatch(() =>
                {
                    mayRenderInMainThread = true;
                });
            });

            MemoryUtils.GarbageCollect(false);
        }

        switch (request.type)
        {
            case RenderRequestType.Mesh:
                {
                    var platform = Platform.CurrentPlatform;

                    if (!platform.HasValue)
                    {
                        Cleanup();

                        break;
                    }

                    var cachePath = EditorUtils.GetLocalPath(request.path);

                    var guid = AssetDatabase.GetAssetGuid(cachePath);

                    if (guid == null && AssetDatabase.GetAssetType(request.path) == typeof(Mesh).FullName)
                    {
                        guid = request.path;
                    }

                    if (guid == null)
                    {
                        Cleanup();

                        break;
                    }

                    var thumbnailPath = Path.Combine(basePath, "Cache", "Thumbnails");

                    try
                    {
                        Directory.CreateDirectory(thumbnailPath);
                    }
                    catch (Exception)
                    {
                    }

                    thumbnailPath = Path.Combine(thumbnailPath, EditorUtils.GetLocalPath(request.path));

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(thumbnailPath));
                    }
                    catch (Exception)
                    {
                    }

                    var lastModified = DateTime.MinValue;
                    var lastLocalModified = lastModified;

                    try
                    {
                        if (File.Exists(thumbnailPath))
                        {
                            lastModified = File.GetLastWriteTime(thumbnailPath);
                        }
                    }
                    catch (Exception)
                    {
                        lastLocalModified = DateTime.Now;
                    }

                    try
                    {
                        lastLocalModified = File.GetLastWriteTime(request.path);
                    }
                    catch (Exception)
                    {
                    }

                    RawTextureData rawTextureData;

                    if (lastLocalModified >= lastModified)
                    {
                        var mesh = ResourceManager.instance.LoadMeshAsset(cachePath, true);

                        if (mesh == null || mesh.Meshes.Length == 0)
                        {
                            Cleanup();

                            break;
                        }

                        var renderTarget = RenderTarget.Create(ThumbnailSize, ThumbnailSize);

                        if(renderTarget == null)
                        {
                            Cleanup();

                            return;
                        }

                        var tempEntity = Mesh.InstanceMesh("TEMP", mesh);

                        if(!tempEntity.IsValid)
                        {
                            Cleanup();

                            renderTarget.Destroy();

                            return;
                        }

                        var meshRenderers = tempEntity.GetComponentsInChildren<MeshRenderer>();
                        var skinnedMeshRenderers = tempEntity.GetComponentsInChildren<SkinnedMeshRenderer>();

                        tempEntity.Transform.LocalPosition = -mesh.Bounds.center;// / 2;

                        tempEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), true);

                        var camera = new Camera()
                        {
                            cameraType = CameraType.Perspective,
                            clearMode = CameraClearMode.SolidColor,
                            clearColor = Color.Clear,
                            nearPlane = 0.001f,
                            farPlane = 1000,
                            fov = 90,
                            cullingLayers = new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                        };

                        var size = Math.Max(mesh.Bounds.size.X, mesh.Bounds.size.Y, mesh.Bounds.size.Z);
                        var distance = size * 0.5f / Math.Tan(camera.fov * 0.5f * Math.Deg2Rad) * 2;

                        var cameraTransform = new Transform
                        {
                            LocalRotation = Quaternion.Euler(30, -30, 0),
                        };

                        cameraTransform.Position -= cameraTransform.Forward * distance;

                        var overrideLights = LightSystem.OverrideLights;
                        var overrideAmbientColor = LightSystem.OverrideAmbientColor;

                        var lightEntity = Entity.Create("RenderLight", out Transform lightTransform, out Light light);

                        lightEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), false);

                        lightTransform.LocalRotation = Quaternion.Euler(30, 0, 0);

                        light.type = LightType.Directional;
                        light.color = Color.White;

                        var cameraTransformMatrix = cameraTransform.Matrix;
                        var cameraProjection = Camera.ProjectionCustomSize(camera, Vector2Int.One * ThumbnailSize);

                        LightSystem.OverrideLights = [light];

                        LightSystem.OverrideAmbientColor = Color.Black;

                        RenderSystem.Render(renderTarget, camera.clearMode, camera.clearColor, new(0, 0, 1, 1),
                            in cameraTransformMatrix, in cameraProjection, cameraTransform.Position, cameraTransform.Forward,
                            new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                            () =>
                            {
                                RenderSystem.Instance.RenderEntity(camera, cameraTransform,
                                    tempEntity, tempEntity.GetComponent<Transform>(), false);
                            },
                            ref lightBuffer);

                        LightSystem.OverrideLights = overrideLights;
                        LightSystem.OverrideAmbientColor = overrideAmbientColor;

                        renderTarget.GetColorTexture(0).ReadPixels((texture, data) =>
                        {
                            tempEntity.Destroy();
                            lightEntity.Destroy();

                            if (texture == null || data == null)
                            {
                                Cleanup();

                                renderTarget.Destroy();

                                return;
                            }

                            if(texture.Format == TextureFormat.BGRA8)
                            {
                                for(var i = 0; i < data.Length; i+=4)
                                {
                                    (data[i], data[i + 2]) = (data[i + 2], data[i]);
                                }
                            }

                            var rawTextureData = new RawTextureData()
                            {
                                colorComponents = StandardTextureColorComponents.RGBA,
                                width = texture.Width,
                                height = texture.Height,
                                data = data,
                            };

                            renderTarget.Destroy();

                            try
                            {
                                var pngData = rawTextureData.EncodePNG();

                                File.WriteAllBytes(thumbnailPath, pngData);
                            }
                            catch (Exception)
                            {
                            }

                            texture = Texture.CreatePixels(request.path, rawTextureData.data,
                                (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                                new TextureMetadata()
                                {
                                    useMipmaps = false,
                                },
                                TextureFormat.RGBA8);

                            if (texture != null)
                            {
                                lock (renderRequestLock)
                                {
                                    cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                                    {
                                        texture = texture,
                                        cachePath = cachePath,
                                    });

                                    cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                                }
                            }

                            Cleanup();
                        });

                        return;
                    }

                    try
                    {
                        var data = File.ReadAllBytes(thumbnailPath);

                        rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                    }
                    catch (Exception)
                    {
                        Cleanup();

                        break;
                    }

                    if (rawTextureData == null)
                    {
                        Cleanup();

                        break;
                    }

                    var texture = Texture.CreatePixels(request.path, rawTextureData.data,
                        (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                        new TextureMetadata()
                        {
                            useMipmaps = false,
                        },
                        TextureFormat.RGBA8);

                    if (texture != null)
                    {
                        lock (renderRequestLock)
                        {
                            cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                            {
                                texture = texture,
                                cachePath = cachePath,
                            });

                            cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                        }
                    }

                    Cleanup();
                }

                break;
            case RenderRequestType.Prefab:
                {
                    var platform = Platform.CurrentPlatform;

                    if (!platform.HasValue)
                    {
                        Cleanup();

                        break;
                    }

                    var cachePath = EditorUtils.GetLocalPath(request.path);

                    var guid = AssetDatabase.GetAssetGuid(cachePath);

                    if (guid == null && AssetDatabase.GetAssetType(request.path) == typeof(Mesh).FullName)
                    {
                        guid = request.path;
                    }

                    if (guid == null)
                    {
                        Cleanup();

                        break;
                    }

                    var thumbnailPath = Path.Combine(basePath, "Cache", "Thumbnails");

                    try
                    {
                        Directory.CreateDirectory(thumbnailPath);
                    }
                    catch (Exception)
                    {
                    }

                    thumbnailPath = Path.Combine(thumbnailPath, EditorUtils.GetLocalPath(request.path));

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(thumbnailPath));
                    }
                    catch (Exception)
                    {
                    }

                    var lastModified = DateTime.MinValue;
                    var lastLocalModified = lastModified;

                    try
                    {
                        if (File.Exists(thumbnailPath))
                        {
                            lastModified = File.GetLastWriteTime(thumbnailPath);
                        }
                    }
                    catch (Exception)
                    {
                        lastLocalModified = DateTime.Now;
                    }

                    try
                    {
                        lastLocalModified = File.GetLastWriteTime(request.path);
                    }
                    catch (Exception)
                    {
                    }

                    RawTextureData rawTextureData;

                    if (lastLocalModified >= lastModified)
                    {
                        var prefab = ResourceManager.instance.LoadPrefab(cachePath, true);

                        if (prefab == null)
                        {
                            Cleanup();

                            break;
                        }

                        var renderTarget = RenderTarget.Create(ThumbnailSize, ThumbnailSize);

                        if (renderTarget == null)
                        {
                            Cleanup();

                            return;
                        }

                        var tempEntity = SceneSerialization.InstantiatePrefab(default, prefab.data);

                        if (!tempEntity.IsValid)
                        {
                            Cleanup();

                            renderTarget.Destroy();

                            return;
                        }

                        var bounds = new List<Vector3>();

                        void GatherBounds(Entity entity)
                        {
                            if(entity.Transform is not Transform t)
                            {
                                return;
                            }

                            bounds.Add(t.Position);

                            if (entity.TryGetComponent<Renderable>(out var renderable))
                            {
                                try
                                {
                                    Mesh mesh = null;

                                    if (renderable.GetType().GetField(nameof(MeshRenderer.mesh), BindingFlags.Instance | BindingFlags.Public)
                                        is FieldInfo f &&
                                        f.GetValue(renderable) is Mesh m)
                                    {
                                        mesh = m;
                                    }
                                    else if (renderable.GetType().GetProperty(nameof(MeshRenderer.mesh), BindingFlags.Instance | BindingFlags.Public)
                                        is PropertyInfo p &&
                                        p.GetGetMethod()?.Invoke(renderable, []) is Mesh m2)
                                    {
                                        mesh = m2;
                                    }

                                    if(mesh != null)
                                    {
                                        var corners = mesh.bounds.Transform(t).Corners;

                                        foreach (var corner in corners)
                                        {
                                            bounds.Add(corner);
                                        }
                                    }
                                }
                                catch(Exception e)
                                {
                                }
                            }

                            foreach(var child in t.Children)
                            {
                                GatherBounds(child.Entity);
                            }
                        }

                        GatherBounds(tempEntity);

                        var prefabBounds = AABB.CreateFromPoints(CollectionsMarshal.AsSpan(bounds));

                        tempEntity.Transform.LocalPosition = -prefabBounds.center;// / 2;

                        tempEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), true);

                        var camera = new Camera()
                        {
                            cameraType = CameraType.Perspective,
                            clearMode = CameraClearMode.SolidColor,
                            clearColor = Color.Clear,
                            nearPlane = 0.001f,
                            farPlane = 1000,
                            fov = 90,
                            cullingLayers = new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                        };

                        var size = Math.Max(prefabBounds.size.X, prefabBounds.size.Y, prefabBounds.size.Z);
                        var distance = size * 0.5f / Math.Tan(camera.fov * 0.5f * Math.Deg2Rad) * 2;

                        var cameraTransform = new Transform
                        {
                            LocalRotation = Quaternion.Euler(30, -30, 0),
                        };

                        cameraTransform.Position -= cameraTransform.Forward * distance;

                        var overrideLights = LightSystem.OverrideLights;
                        var overrideAmbientColor = LightSystem.OverrideAmbientColor;

                        var lightEntity = Entity.Create("RenderLight", out Transform lightTransform, out Light light);

                        lightEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), false);

                        lightTransform.LocalRotation = Quaternion.Euler(30, 0, 0);

                        light.type = LightType.Directional;
                        light.color = Color.White;

                        var cameraTransformMatrix = cameraTransform.Matrix;
                        var cameraProjection = Camera.ProjectionCustomSize(camera, Vector2Int.One * ThumbnailSize);

                        LightSystem.OverrideLights = [light];

                        LightSystem.OverrideAmbientColor = Color.Black;

                        RenderSystem.Render(renderTarget, camera.clearMode, camera.clearColor, new(0, 0, 1, 1),
                            in cameraTransformMatrix, in cameraProjection, cameraTransform.Position, cameraTransform.Forward,
                            new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                            () =>
                            {
                                RenderSystem.Instance.RenderEntity(camera, cameraTransform,
                                    tempEntity, tempEntity.GetComponent<Transform>(), false);
                            },
                            ref lightBuffer);

                        LightSystem.OverrideLights = overrideLights;
                        LightSystem.OverrideAmbientColor = overrideAmbientColor;

                        renderTarget.GetColorTexture(0).ReadPixels((texture, data) =>
                        {
                            tempEntity.Destroy();
                            lightEntity.Destroy();

                            if (texture == null || data == null)
                            {
                                Cleanup();

                                renderTarget.Destroy();

                                return;
                            }

                            if (texture.Format == TextureFormat.BGRA8)
                            {
                                for (var i = 0; i < data.Length; i += 4)
                                {
                                    (data[i], data[i + 2]) = (data[i + 2], data[i]);
                                }
                            }

                            var rawTextureData = new RawTextureData()
                            {
                                colorComponents = StandardTextureColorComponents.RGBA,
                                width = texture.Width,
                                height = texture.Height,
                                data = data,
                            };

                            renderTarget.Destroy();

                            try
                            {
                                var pngData = rawTextureData.EncodePNG();

                                File.WriteAllBytes(thumbnailPath, pngData);
                            }
                            catch (Exception)
                            {
                            }

                            texture = Texture.CreatePixels(request.path, rawTextureData.data,
                                (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                                new TextureMetadata()
                                {
                                    useMipmaps = false,
                                },
                                TextureFormat.RGBA8);

                            if (texture != null)
                            {
                                lock (renderRequestLock)
                                {
                                    cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                                    {
                                        texture = texture,
                                        cachePath = cachePath,
                                    });

                                    cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                                }
                            }

                            Cleanup();
                        });

                        return;
                    }

                    try
                    {
                        var data = File.ReadAllBytes(thumbnailPath);

                        rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                    }
                    catch (Exception)
                    {
                        Cleanup();

                        break;
                    }

                    if (rawTextureData == null)
                    {
                        Cleanup();

                        break;
                    }

                    var texture = Texture.CreatePixels(request.path, rawTextureData.data,
                        (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                        new TextureMetadata()
                        {
                            useMipmaps = false,
                        },
                        TextureFormat.RGBA8);

                    if (texture != null)
                    {
                        lock (renderRequestLock)
                        {
                            cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                            {
                                texture = texture,
                                cachePath = cachePath,
                            });

                            cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                        }
                    }

                    Cleanup();
                }

                break;

            case RenderRequestType.Material:
                {
                    var platform = Platform.CurrentPlatform;

                    if (!platform.HasValue)
                    {
                        Cleanup();

                        break;
                    }

                    var cachePath = EditorUtils.GetLocalPath(request.path);

                    var guid = AssetDatabase.GetAssetGuid(cachePath);

                    if(guid == null && AssetDatabase.GetAssetType(request.path) == typeof(Material).FullName)
                    {
                        guid = request.path;
                    }

                    if (guid == null)
                    {
                        Cleanup();

                        break;
                    }

                    var material = ResourceManager.instance.LoadMaterial(cachePath, true);

                    if (material == null || !material.IsValid)
                    {
                        Cleanup();

                        break;
                    }

                    var thumbnailPath = Path.Combine(basePath, "Cache", "Thumbnails");

                    try
                    {
                        Directory.CreateDirectory(thumbnailPath);
                    }
                    catch (Exception)
                    {
                    }

                    thumbnailPath = Path.Combine(thumbnailPath, EditorUtils.GetLocalPath(request.path));

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(thumbnailPath));
                    }
                    catch (Exception)
                    {
                    }

                    var lastModified = DateTime.MinValue;
                    var lastLocalModified = lastModified;

                    try
                    {
                        if (File.Exists(thumbnailPath))
                        {
                            lastModified = File.GetLastWriteTime(thumbnailPath);
                        }
                    }
                    catch (Exception)
                    {
                        lastLocalModified = DateTime.Now;
                    }

                    try
                    {
                        lastLocalModified = File.GetLastWriteTime(request.path);
                    }
                    catch (Exception)
                    {
                    }

                    RawTextureData rawTextureData;

                    if (lastLocalModified >= lastModified)
                    {
                        var renderTarget = RenderTarget.Create(ThumbnailSize, ThumbnailSize);

                        if (renderTarget == null)
                        {
                            Cleanup();

                            return;
                        }

                        var tempEntity = Entity.CreatePrimitive("TEMP", EntityPrimitiveType.Sphere, false, out var _, out MeshRenderer meshRenderer,
                            out _);

                        if (!tempEntity.IsValid)
                        {
                            Cleanup();

                            renderTarget.Destroy();

                            return;
                        }

                        meshRenderer.materials = [.. Enumerable.Repeat(material, meshRenderer.materials.Count)];

                        tempEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), true);

                        var camera = new Camera()
                        {
                            cameraType = CameraType.Perspective,
                            clearMode = CameraClearMode.SolidColor,
                            clearColor = Color.Clear,
                            nearPlane = 0.001f,
                            farPlane = 1000,
                            fov = 90,
                            cullingLayers = new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                            viewport = new(0, 0, ThumbnailSize / (float)Screen.Width, ThumbnailSize / (float)Screen.Height),
                        };

                        var distance = 0.5f / Math.Tan(camera.fov * 0.5f * Math.Deg2Rad) + 0.35f;

                        var cameraTransform = new Transform
                        {
                            LocalRotation = Quaternion.Euler(30, -30, 0),
                        };

                        cameraTransform.Position -= cameraTransform.Forward * distance;

                        var overrideLights = LightSystem.OverrideLights;
                        var overrideAmbientColor = LightSystem.OverrideAmbientColor;

                        var lightEntity = Entity.Create("RenderLight", out Transform lightTransform, out Light light);

                        lightEntity.SetLayer((uint)LayerMask.NameToLayer(StapleEditor.RenderTargetLayerName), false);

                        light.type = LightType.Directional;
                        light.color = Color.White;

                        var cameraTransformMatrix = cameraTransform.Matrix;
                        var cameraProjection = Camera.ProjectionCustomSize(camera, Vector2Int.One * ThumbnailSize);

                        LightSystem.OverrideLights = [light];

                        LightSystem.OverrideAmbientColor = Color.Black;

                        RenderSystem.Render(renderTarget, camera.clearMode, camera.clearColor, new(0, 0, 1, 1),
                            in cameraTransformMatrix, in cameraProjection, cameraTransform.Position, cameraTransform.Forward,
                            new(LayerMask.GetMask(StapleEditor.RenderTargetLayerName)),
                            () =>
                            {
                                RenderSystem.Instance.RenderEntity(camera, cameraTransform,
                                    tempEntity, tempEntity.GetComponent<Transform>(), false);
                            },
                            ref lightBuffer);

                        LightSystem.OverrideLights = overrideLights;
                        LightSystem.OverrideAmbientColor = overrideAmbientColor;

                        renderTarget.GetColorTexture(0).ReadPixels((texture, data) =>
                        {
                            tempEntity.Destroy();
                            lightEntity.Destroy();

                            if (texture == null || data == null)
                            {
                                renderTarget.Destroy();

                                Cleanup();

                                return;
                            }

                            if (texture.Format == TextureFormat.BGRA8)
                            {
                                for (var i = 0; i < data.Length; i += 4)
                                {
                                    (data[i], data[i + 2]) = (data[i + 2], data[i]);
                                }
                            }

                            var rawTextureData = new RawTextureData()
                            {
                                colorComponents = StandardTextureColorComponents.RGBA,
                                width = texture.Width,
                                height = texture.Height,
                                data = data,
                            };

                            renderTarget.Destroy();

                            try
                            {
                                var pngData = rawTextureData.EncodePNG();

                                File.WriteAllBytes(thumbnailPath, pngData);
                            }
                            catch (Exception)
                            {
                            }

                            texture = Texture.CreatePixels(request.path, rawTextureData.data,
                                (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                                new TextureMetadata()
                                {
                                    useMipmaps = false,
                                },
                                TextureFormat.RGBA8);

                            if (texture != null)
                            {
                                lock (renderRequestLock)
                                {
                                    cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                                    {
                                        texture = texture,
                                        cachePath = cachePath,
                                    });

                                    cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                                }
                            }

                            Cleanup();
                        });

                        return;
                    }

                    try
                    {
                        var data = File.ReadAllBytes(thumbnailPath);

                        rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                    }
                    catch (Exception)
                    {
                        Cleanup();

                        break;
                    }

                    if (rawTextureData == null)
                    {
                        Cleanup();

                        break;
                    }

                    var texture = Texture.CreatePixels(request.path, rawTextureData.data,
                        (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                        new TextureMetadata()
                        {
                            useMipmaps = false,
                        },
                        TextureFormat.RGBA8);

                    if (texture != null)
                    {
                        lock (renderRequestLock)
                        {
                            cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                            {
                                texture = texture,
                                cachePath = cachePath,
                            });

                            cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                        }
                    }

                    Cleanup();
                }

                break;
        }
    }

    private static void RenderTask(object state)
    {
        if(state is not RenderRequest request)
        {
            return;
        }

        void Cleanup()
        {
            lock(renderRequestLock)
            {
                pendingRenderRequests.Remove(request.path);
            }
        }

        switch (request.type)
        {
            case RenderRequestType.Texture:

                {
                    RawTextureData rawTextureData;

                    try
                    {
                        var data = File.ReadAllBytes(request.path);

                        rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                    }
                    catch (System.Exception)
                    {
                        Cleanup();

                        break;
                    }

                    if (rawTextureData == null)
                    {
                        Cleanup();

                        break;
                    }

                    ThreadHelper.Dispatch(() =>
                    {
                        var texture = Texture.CreatePixels(request.path, rawTextureData.data,
                            (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                            new TextureMetadata()
                            {
                                filter = TextureFilter.Point,
                                format = TextureMetadataFormat.RGBA8,
                                type = TextureType.Texture,
                                useMipmaps = false,
                            },
                            TextureFormat.RGBA8);

                        if (texture == null)
                        {
                            Cleanup();

                            return;
                        }

                        lock(renderRequestLock)
                        {
                            if (request.persistentCache)
                            {
                                persistentTextures.AddOrSetKey(request.path, texture);
                            }
                            else
                            {
                                if (cachedTextures.TryGetValue(request.path, out var t))
                                {
                                    t?.Destroy();
                                }

                                cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                                cachedTextures.AddOrSetKey(request.path, texture);
                            }
                        }

                        Cleanup();
                    });
                }

                break;

            case RenderRequestType.Thumbnail:

                {
                    var platform = Platform.CurrentPlatform;

                    if (!platform.HasValue)
                    {
                        Cleanup();

                        break;
                    }

                    var cachePath = EditorUtils.GetAssetCachePath(basePath, request.path, platform.Value);

                    var thumbnailPath = Path.Combine(basePath, "Cache", "Thumbnails");

                    try
                    {
                        Directory.CreateDirectory(thumbnailPath);
                    }
                    catch (Exception)
                    {
                    }

                    thumbnailPath = Path.Combine(thumbnailPath, EditorUtils.GetLocalPath(request.path));

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(thumbnailPath));
                    }
                    catch (Exception)
                    {
                    }

                    var lastModified = DateTime.MinValue;
                    var lastLocalModified = lastModified;

                    try
                    {
                        if (File.Exists(thumbnailPath))
                        {
                            lastModified = File.GetLastWriteTime(thumbnailPath);
                        }
                    }
                    catch (Exception)
                    {
                        lastLocalModified = DateTime.Now;
                    }

                    try
                    {
                        lastLocalModified = File.GetLastWriteTime(request.path);
                    }
                    catch (Exception)
                    {
                    }

                    RawTextureData rawTextureData = null;

                    bool LoadRaw()
                    {
                        if (lastLocalModified >= lastModified)
                        {
                            try
                            {
                                var data = File.ReadAllBytes(request.path);

                                rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                            }
                            catch (Exception)
                            {
                                return false;
                            }

                            if (rawTextureData == null)
                            {
                                return false;
                            }

                            try
                            {
                                rawTextureData.Resize(ThumbnailSize, ThumbnailSize);

                                var pngData = rawTextureData.EncodePNG();

                                File.WriteAllBytes(thumbnailPath, pngData);
                            }
                            catch (Exception)
                            {
                                return false;
                            }

                            return true;
                        }
                        else
                        {
                            try
                            {
                                var data = File.ReadAllBytes(thumbnailPath);

                                rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
                            }
                            catch (Exception)
                            {
                                return false;
                            }

                            if (rawTextureData == null)
                            {
                                return false;
                            }

                            return true;
                        }
                    }

                    if(!LoadRaw() && AssetDatabase.GetAssetType(request.path) != typeof(Texture).FullName)
                    {
                        Cleanup();

                        break;
                    }

                    ThreadHelper.Dispatch(() =>
                    {
                        Texture texture = null;

                        if(rawTextureData != null)
                        {
                            texture = Texture.CreatePixels(request.path, rawTextureData.data,
                                (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                                new TextureMetadata()
                                {
                                    useMipmaps = false,
                                },
                                TextureFormat.RGBA8);
                        }
                        else
                        {
                            texture = Resources.Load<Texture>(request.path);
                        }

                        if (texture != null)
                        {
                            lock(renderRequestLock)
                            {
                                cachedThumbnails.AddOrSetKey(request.path, new TextureInfo()
                                {
                                    texture = texture,
                                    cachePath = cachePath,
                                });

                                if(rawTextureData != null)
                                {
                                    cachedTextureData.AddOrSetKey(request.path, rawTextureData);
                                }
                                else
                                {
                                    cachedTextureData.Remove(request.path);
                                }
                            }
                        }

                        Cleanup();
                    });
                }

                break;
        }
    }

    private static void QueueRequest(string path, RenderRequest request)
    {
        lock (renderRequestLock)
        {
            if (pendingRenderRequests.ContainsKey(path))
            {
                return;
            }

            pendingRenderRequests.Add(path, request);

            ThreadPool.QueueUserWorkItem(RenderTask, request);
        }
    }

    private static void QueueMainThreadRequest(string path, RenderRequest request)
    {
        lock(renderRequestLock)
        {
            if (pendingMainThreadRenderRequests.ContainsKey(path))
            {
                return;
            }

            pendingMainThreadRenderRequests.Add(path, request);
        }
    }

    /// <summary>
    /// Attempts to get a texture from a path
    /// </summary>
    /// <param name="path">The path of the texture</param>
    /// <param name="persistentCache">Whether to add to the persistent cache (so it won't be cleared when changing folders)</param>
    /// <param name="force">Whether to force load</param>
    /// <returns></returns>
    public static Texture GetTexture(string path, bool persistentCache = false, bool force = false)
    {
        if(!Path.IsPathRooted(path))
        {
            var t = GetTexture(Path.Combine(basePath, path));

            return t;
        }

        Texture texture;

        lock (renderRequestLock)
        {
            if (persistentCache)
            {
                if (persistentTextures.TryGetValue(path, out texture))
                {
                    return texture;
                }
            }
            else
            {
                if (cachedTextures.TryGetValue(path, out texture))
                {
                    return texture;
                }
            }
        }

        if(force)
        {
            RawTextureData rawTextureData;

            try
            {
                var data = File.ReadAllBytes(path);

                rawTextureData = Texture.LoadStandard(data, StandardTextureColorComponents.RGBA);
            }
            catch (Exception)
            {
                return null;
            }

            if (rawTextureData == null)
            {
                return null;
            }

            texture = Texture.CreatePixels(path, rawTextureData.data, (ushort)rawTextureData.width, (ushort)rawTextureData.height,
                new TextureMetadata()
                {
                    filter = TextureFilter.Point,
                    format = TextureMetadataFormat.RGBA8,
                    type = TextureType.Texture,
                    useMipmaps = false,
                },
                TextureFormat.RGBA8);

            if (texture == null)
            {
                return null;
            }

            lock (renderRequestLock)
            {
                if (persistentCache)
                {
                    persistentTextures.AddOrSetKey(path, texture);
                }
                else
                {
                    if (cachedTextures.TryGetValue(path, out var t))
                    {
                        t?.Destroy();
                    }

                    cachedTextureData.AddOrSetKey(path, rawTextureData);
                    cachedTextures.AddOrSetKey(path, texture);
                }
            }

            return texture;
        }

        QueueRequest(path, new RenderRequest()
        {
            path = path,
            type = RenderRequestType.Texture,
            persistentCache = persistentCache,
        });

        return null;
    }

    /// <summary>
    /// Checks if there's a cached thumbnail for a path
    /// </summary>
    /// <param name="path">The path</param>
    /// <returns>Whether there's a cached thumbnail</returns>
    public static bool HasCachedThumbnail(string path)
    {
        lock(renderRequestLock)
        {
            return cachedThumbnails.TryGetValue(path, out var t) && t.texture != null && !t.texture.Disposed;
        }
    }

    /// <summary>
    /// Attempts to get a texture for a thumbnail at a specified path
    /// </summary>
    /// <param name="path">The path</param>
    /// <returns>The texture, or null</returns>
    public static Texture GetThumbnail(string path)
    {
        var extension = Path.GetExtension(path);

        if (string.IsNullOrEmpty(extension) ||
            string.IsNullOrEmpty(path) ||
            extension.Length > 0 &&
            (!AssetSerialization.TextureExtensions.Contains(extension[1..]) &&
            !AssetSerialization.MeshExtensions.Contains(extension[1..]) &&
            extension != $".{AssetSerialization.MaterialExtension}") &&
            extension != $".{AssetSerialization.PrefabExtension}")
        {
            return null;
        }

        lock (renderRequestLock)
        {
            if (cachedThumbnails.TryGetValue(path, out var t))
            {
                return t.texture;
            }

            if (pendingRenderRequests.ContainsKey(path) ||
                pendingMainThreadRenderRequests.ContainsKey(path))
            {
                return null;
            }
        }

        var type = RenderRequestType.Thumbnail;

        if((extension.Length > 0 && AssetSerialization.MeshExtensions.Contains(extension[1..])) ||
            AssetDatabase.GetAssetType(path) == typeof(Mesh).FullName)
        {
            type = RenderRequestType.Mesh;

            QueueMainThreadRequest(path, new RenderRequest()
            {
                path = path,
                type = type,
            });

            return null;
        }
        else if(extension == $".{AssetSerialization.MaterialExtension}" || AssetDatabase.GetAssetType(path) == typeof(Material).FullName)
        {
            type = RenderRequestType.Material;

            QueueMainThreadRequest(path, new RenderRequest()
            {
                path = path,
                type = type,
            });

            return null;
        }
        else if (extension == $".{AssetSerialization.PrefabExtension}" || AssetDatabase.GetAssetType(path) == typeof(Prefab).FullName)
        {
            type = RenderRequestType.Prefab;

            QueueMainThreadRequest(path, new RenderRequest()
            {
                path = path,
                type = type,
            });

            return null;
        }

        QueueRequest(path, new RenderRequest()
        {
            path = path,
            type = type,
        });

        return null;
    }

    /// <summary>
    /// Called at the start of a new frame
    /// </summary>
    public static void OnFrameStart()
    {
        foreach(var texture in pendingDestructionTextures)
        {
            texture.Destroy();
        }

        pendingDestructionTextures.Clear();

        lock(renderRequestLock)
        {
            if(pendingMainThreadRenderRequests.Count > 0 && mayRenderInMainThread)
            {
                var current = pendingMainThreadRenderRequests.FirstOrDefault();

                pendingMainThreadRenderRequests.Remove(current.Key);

                mayRenderInMainThread = false;

                MainThreadRenderTask(current.Value);
            }
        }
    }

    /// <summary>
    /// Removes a pending render request
    /// </summary>
    /// <param name="path">The path of the request</param>
    public static void RemoveRenderRequest(string path)
    {
        lock (renderRequestLock)
        {
            pendingRenderRequests.Remove(path);
            pendingMainThreadRenderRequests.Remove(path);
        }
    }

    /// <summary>
    /// Clears all cached textures (Except persistent cache)
    /// </summary>
    public static void Clear()
    {
        lock(renderRequestLock)
        {
            try
            {
                var thumbnailPath = Path.Combine(basePath, "Cache", "Thumbnails");

                Directory.Delete(thumbnailPath, true);
            }
            catch(Exception)
            {
            }

            foreach (var pair in cachedThumbnails)
            {
                pendingDestructionTextures.Add(pair.Value.texture);
            }

            foreach (var pair in cachedTextures)
            {
                pendingDestructionTextures.Add(pair.Value);
            }

            cachedThumbnails.Clear();
            cachedTextureData.Clear();
            pendingRenderRequests.Clear();
            pendingMainThreadRenderRequests.Clear();
        }
    }

    /// <summary>
    /// Clears a single cached texture
    /// </summary>
    /// <param name="path">The path of the texture</param>
    public static void ClearSingle(string path)
    {
        lock(renderRequestLock)
        {
            if (cachedThumbnails.TryGetValue(path, out var t))
            {
                cachedThumbnails.Remove(path);
                cachedTextureData.Remove(path);

                pendingDestructionTextures.Add(t.texture);
            }

            if (cachedTextures.TryGetValue(path, out var texture))
            {
                cachedTextures.Remove(path);

                pendingDestructionTextures.Add(texture);
            }
        }
    }
}
