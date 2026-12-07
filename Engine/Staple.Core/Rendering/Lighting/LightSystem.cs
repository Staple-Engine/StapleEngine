using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Staple.Internal;

/// <summary>
/// Light rendering system
/// </summary>
public sealed class LightSystem
{
    /// <summary>
    /// Normal light count
    /// </summary>
    public const int MaxLights = 32;

    /// <summary>
    /// Maximum lights (platform-specific)
    /// </summary>
    public int PlatformMaxLights = MaxLights;

    /// <summary>
    /// The total lights we use
    /// </summary>
    public int PlatformTotalLights => PlatformMaxLights;

    /// <summary>
    /// Enable or disable the light system
    /// </summary>
    public static bool Enabled
    {
        get
        {
            if (Scene.Current?.lightSettings is SceneLightSettings settings && !settings.useGlobalLightSettings)
            {
                return settings.enableLighting;
            }

            return field;
        }

        set
        {
            field = value;
        }
    }

    /// <summary>
    /// The ambient light color
    /// </summary>
    public Color AmbientColor
    {
        get
        {
            if(OverrideAmbientColor != null)
            {
                return OverrideAmbientColor.Value;
            }

            if (Scene.Current?.lightSettings is SceneLightSettings settings && !settings.useGlobalLightSettings)
            {
                return settings.ambientLight;
            }

            return AppSettings.Active.ambientLight;
        }
    }

    /// <summary>
    /// All current lights
    /// </summary>
    public Span<Light> Lights => OverrideLights != null ? OverrideLights.AsSpan() : lightQuery.Contents;

    /// <summary>
    /// Override the lights used by the light system
    /// </summary>
    public static Light[] OverrideLights = null;

    /// <summary>
    /// Override the ambient color
    /// </summary>
    public static Color? OverrideAmbientColor = null;

    private readonly SceneQuery<Light> lightQuery = new();

    private readonly ExpandableContainer<Vector4> lightData = new(false);

    private readonly Lazy<VertexLayout> lightBufferLayout = new(() =>
    {
        return VertexLayoutBuilder.CreateNew()
            .Add(VertexAttribute.Position, VertexAttributeType.Float4)
            .Build();
    });

    private VertexBuffer emptyBuffer;

    private readonly ExpandableContainer<Light> cachedLights = new(false);

    private static readonly Vector4[] emptyBufferData =
        [
            new(0, 1, 1, 1), //0 lights, ambient color (pure white)
            new(0, 0, 0, 0), //0 platform lights, fog mode, fog exp, fog exp square
            new(0, 0, 0, 0), //fog linear x, fog linear y, 0, 0
            new(0, 0, 0, 0), //fog color
        ];

    public static readonly LightSystem Instance = new();

    /// <summary>
    /// Called at the start of a frame
    /// </summary>
    internal void StartFrame()
    {
    }

    /// <summary>
    /// Finds all visible lights in a frustum. You should call this when applying lighting to multiple render steps within the same camera.
    /// </summary>
    /// <param name="frustum">The camera's frustum culler</param>
    /// <param name="cameraPosition">The position of the camera</param>
    /// <param name="layerMask">The layer mask of the camera</param>
    /// <param name="lightBuffer">The light buffer to store the data into</param>
    /// <returns>Whether we gathered data or not</returns>
    internal void GatherVisibleLights(FrustumCuller frustum, Vector3 cameraPosition, LayerMask layerMask, ref VertexBuffer lightBuffer)
    {
        if (emptyBuffer?.Disposed ?? true)
        {
            emptyBuffer = VertexBuffer.Create(emptyBufferData, lightBufferLayout.Value, RenderBufferFlags.GraphicsRead);
        }

        if (!Enabled)
        {
            lightBuffer = emptyBuffer;

            return;
        }

        cachedLights.Clear();
        lightData.Clear();

        var targets = Lights;
        BoundingSphere sphere = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool PointLightTest(Light light)
        {
            sphere.center = light.Transform.Position;
            sphere.radius = light.range;

            return frustum.SphereTest(in sphere) != FrustumResult.Invisible;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool CullLight(Light light)
        {
            return light.type switch
            {
                LightType.Directional => true,
                LightType.Point => PointLightTest(light),
                _ => false,
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int CompareLights(Light a, Light b)
        {
            //Both directional? same
            if (a.type == LightType.Directional && b.type == LightType.Directional)
            {
                return 0;
            }

            //A is directional? A is more important
            if (a.type == LightType.Directional && b.type != LightType.Directional)
            {
                return -1;
            }

            //Same for B
            if (b.type == LightType.Directional)
            {
                return 1;
            }

            //Otherwise, distance

            var aDistance = (a.Transform.Position - cameraPosition).LengthSquared();
            var bDistance = (b.Transform.Position - cameraPosition).LengthSquared();

            return aDistance.CompareTo(bDistance);
        }

        for (var i = 0; i < targets.Length; i++)
        {
            var target = targets[i];

            if (!target.Entity.IsValid ||
                !target.Enabled ||
                !layerMask.HasLayer(target.Entity.Layer) ||
                !CullLight(target))
            {
                continue;
            }

            cachedLights.Add(target);
        }

        cachedLights.Contents.Sort(CompareLights);

        lightData.Add(new(cachedLights.Length, AmbientColor.r, AmbientColor.g, AmbientColor.b));

        if(Scene.Current?.lightSettings is SceneLightSettings settings)
        {
            lightData.Add(new(PlatformMaxLights, (float)settings.fogType, settings.fogDensity / Math.Sqrt(Math.LN2), settings.fogDensity / Math.LN2));
            lightData.Add(new(-1 / (settings.fogEnd - settings.fogStart), settings.fogEnd / (settings.fogEnd - settings.fogStart), 0, 0));
            lightData.Add(new(settings.fogColor.r, settings.fogColor.g, settings.fogColor.b, 0));
        }
        else
        {
            lightData.Add(new(PlatformMaxLights, 0, 0, 0));
            lightData.Add(new(0, 0, 0, 0));
            lightData.Add(new(0, 0, 0, 0));
        }

        foreach (var light in cachedLights.Contents)
        {
            var t = light.Transform;
            var p = t.Position;
            var forward = t.Forward;

            if (light.type == LightType.Directional)
            {
                p = -forward;
            }

            lightData.Add(new((float)light.type, p.X, p.Y, p.Z));

            var intensity = light.intensity;

            lightData.Add(light.color.WithAlpha(intensity));

            var extras = Vector4.Zero;

            switch (light.type)
            {
                case LightType.Point:

                    extras.X = 1.0f / Math.Max(light.range * light.range, 0.00001f);

                    break;
            }

            lightData.Add(extras);
        }

        if((lightBuffer?.Disposed ?? true) || lightBuffer == emptyBuffer)
        {
            lightBuffer = VertexBuffer.Create(lightData.Contents, lightBufferLayout.Value, RenderBufferFlags.GraphicsRead);
        }
        else
        {
            lightBuffer.Update(lightData.Contents);
        }
    }

    /// <summary>
    /// Applies light properties to the next render pass
    /// </summary>
    /// <param name="material">The material to use</param>
    /// <param name="cameraPosition">The position of the camera</param>
    /// <param name="disableLighting">Whether lighting should be disabled</param>
    internal bool ApplyLightProperties(ref RenderState state)
    {
        if (!Enabled)
        {
            state.ApplyStorageBufferIfNeeded("StapleLightData", emptyBuffer);

            return false;
        }

        var lightData = RenderSystem.CurrentCamera.lightData;

        state.ApplyStorageBufferIfNeeded("StapleLightData", (lightData?.Disposed ?? true) ? emptyBuffer : lightData);

        return true;
    }

    /// <summary>
    /// Sets the maximum amount of lights to use for lighting
    /// </summary>
    /// <param name="count">The maximum amount of lights</param>
    public void SetMaxLightCount(int count)
    {
        count = Math.ClampToInt(count, 0, 1000);

        PlatformMaxLights = count;
    }
}
