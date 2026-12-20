using Staple.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Staple;

/// <summary>
/// Material resource
/// </summary>
public sealed class Material : IGuidAsset
{
    internal MaterialResource materialResource;

    public const string MainColorProperty = "mainColor";
    public const string MainTextureProperty = "mainTexture";

    public static readonly StringID MainColorPropertyHash = MainColorProperty;
    public static readonly StringID MainTexturePropertyHash = MainTextureProperty;

    internal static Texture whiteTexture;

    public static Texture WhiteTexture
    {
        get
        {
            if (whiteTexture != null)
            {
                return whiteTexture;
            }
            
            var pixels = Enumerable.Repeat((byte)255, 64 * 64 * 4).ToArray();

            whiteTexture = Texture.CreatePixels("WHITE", pixels, 64, 64, new TextureMetadata()
            {
                filter = TextureFilter.Linear,
                format = TextureMetadataFormat.RGBA8,
                type = TextureType.Texture,
                useMipmaps = false,
            }, TextureFormat.RGBA8);

            return whiteTexture;
        }
    }

    internal Dictionary<StringID, ShaderHandle> shaderHandles = [];

    internal HashSet<int> shaderKeywords = [];

    internal StringID ShaderVariantKey { get; private set; } = "";

    internal bool needsVariantKeyUpdate = true;

    /// <summary>
    /// The material's main color
    /// </summary>
    public Color MainColor
    {
        get => materialResource != null && materialResource.parameters.TryGetValue(MainColorPropertyHash, out var p) ? p.colorValue : Color.White;

        set => SetColor(MainColorProperty, value);
    }

    /// <summary>
    /// The material's main texture
    /// </summary>
    public Texture MainTexture
    {
        get => materialResource != null && materialResource.parameters.TryGetValue(MainTexturePropertyHash, out var p) &&
            !(p.textureValue?.Disposed ?? true) ?
            p.textureValue : WhiteTexture;

        set => SetTexture(MainTextureProperty, value);
    }

    /// <summary>
    /// Whether to override the culling mode for this material. Set to <see cref="null"/> to disable the override.
    /// </summary>
    public CullingMode? OverrideCullingMode;

    /// <summary>
    /// Culling mode for this material
    /// </summary>
    public CullingMode CullingMode => OverrideCullingMode ?? materialResource?.metadata?.cullingMode ?? CullingMode.Back;

    /// <summary>
    /// Whether to override the material render queue for this material. Set to <see cref="null"/> to disable the override.
    /// </summary>
    public MaterialRenderQueue? OverrideMaterialRenderQueue;

    /// <summary>
    /// Render Queue for this material
    /// </summary>
    public MaterialRenderQueue RenderQueue => OverrideMaterialRenderQueue ?? ((materialResource?.metadata?.overrideShaderRenderQueue ?? false) ?
        materialResource.metadata.renderQueue : shaderInstance?.renderQueue) ?? MaterialRenderQueue.Opaque;

    /// <summary>
    /// Whether to override the material render queue offset. Set to <see cref="null"/> to disable the override.
    /// </summary>
    public int? OverrideRenderQueueOffset;

    /// <summary>
    /// Render Queue Offset for this material
    /// </summary>
    public int RenderQueueOffset => OverrideRenderQueueOffset ??
        ((materialResource?.metadata?.overrideShaderRenderQueue ?? false) ? materialResource.metadata.renderQueueOffset :
        shaderInstance?.renderQueueOffset) ?? 0;

    /// <summary>
    /// The render Queue Index for this material. Used to sort the rendering of each object
    /// </summary>
    internal int RenderQueueIndex => (int)RenderQueue + RenderQueueOffset;

    /// <summary>
    /// Whether to override the blend mode for this material. Set to <see cref="null"/> to disable the override.
    /// </summary>
    public (BlendMode source, BlendMode destination)? OverrideBlendMode;

    internal bool needsHashUpdate = true;
    internal int stateHash;

    public int StateHash
    {
        get
        {
            if (!needsHashUpdate)
            {
                return stateHash;
            }
            
            needsHashUpdate = false;

            UpdateStateHash();

            return stateHash;
        }
    }

    internal void UpdateStateHash()
    {
        var hashCode = new HashCode();

        hashCode.Add(Guid.GuidHash);
        hashCode.Add(ShaderVariantKey);
        hashCode.Add(RenderQueueIndex);

        void HandleParameter(StringID key, MaterialResourceParameter parameter)
        {
            hashCode.Add(key);
            hashCode.Add(parameter.type);

            switch (parameter.type)
            {
                case MaterialParameterType.Int:

                    hashCode.Add(parameter.intValue);

                    break;

                case MaterialParameterType.Color:

                    hashCode.Add(parameter.colorValue);

                    break;

                case MaterialParameterType.Float:

                    hashCode.Add(parameter.floatValue);

                    break;

                case MaterialParameterType.Matrix3x3:

                    hashCode.Add(parameter.matrix3x3Value);

                    break;

                case MaterialParameterType.Matrix4x4:

                    hashCode.Add(parameter.matrix4x4Value);

                    break;

                case MaterialParameterType.Texture:

                    hashCode.Add(parameter.textureValue != null ? parameter.textureValue.Guid.GuidHash : 0);

                    break;

                case MaterialParameterType.TextureWrap:

                    hashCode.Add(parameter.textureWrapValue);

                    break;

                case MaterialParameterType.Vector2:

                    hashCode.Add(parameter.vector2Value);

                    break;

                case MaterialParameterType.Vector3:

                    hashCode.Add(parameter.vector3Value);

                    break;

                case MaterialParameterType.Vector4:

                    hashCode.Add(parameter.vector4Value);

                    break;
            }
        }

        foreach (var pair in materialResource.parameters)
        {
            HandleParameter(pair.Key, pair.Value);
        }

        foreach (var pair in materialResource.instanceParameters)
        {
            HandleParameter(pair.Key, pair.Value);
        }

        stateHash = hashCode.ToHashCode();
    }

    public GuidHasher Guid => materialResource?.Guid ?? new();

    /// <summary>
    /// Whether this material has been disposed and is now invalid.
    /// </summary>
    public bool Disposed => (materialResource?.Disposed ?? true);

    public bool IsValid => !Disposed && materialResource?.shader != null && !materialResource.shader.Disposed;

    /// <summary>
    /// Valid shader keywords
    /// </summary>
    public Span<string> Keywords => materialResource?.shader?.shaderResource?.metadata?.variants is string[] variants ? variants.AsSpan() : default;

    private ShaderResource.ShaderInstance shaderInstance;

    /// <summary>
    /// Gets the current shader program, if valid.
    /// </summary>
    internal IShaderProgram ShaderProgram
    {
        get
        {
            if(Disposed)
            {
                return null;
            }

            if (!needsVariantKeyUpdate)
            {
                return shaderInstance?.program;
            }
            
            needsVariantKeyUpdate = false;

            UpdateVariantKey();

            return shaderInstance?.program;
        }
    }

    public Material()
    {
    }

    /// <summary>
    /// Creates a copy of another material. Note that the material <see cref="Guid"/> is changed slightly for the clone.
    /// </summary>
    /// <param name="sourceMaterial">The source material, if any</param>
    /// <remarks>The new material's Guid will have a `-1` appended at the end, to separate it from the main material</remarks>
    public Material(Material sourceMaterial)
    {
        if(sourceMaterial == null || sourceMaterial.Disposed)
        {
            return;
        }

        materialResource = sourceMaterial.materialResource?.Clone();
        shaderHandles = [with(sourceMaterial.shaderHandles)];

        MainColor = sourceMaterial.MainColor;
        MainTexture = sourceMaterial.MainTexture;
    }

    ~Material()
    {
        Destroy();
    }

    /// <summary>
    /// Destroys this material's resources.
    /// </summary>
    public void Destroy()
    {
        if(Disposed)
        {
            return;
        }

        materialResource = null;
    }

    public static object Create(string path) => ResourceManager.instance.LoadMaterial(path);

    internal void SetShader(Shader shader)
    {
        materialResource?.parameters.Clear();
        materialResource?.parameterArray.Clear();
        materialResource?.shader = shader;

        needsVariantKeyUpdate = true;
    }

    private void UpdateTextureBindingData()
    {
        if (materialResource == null ||
            shaderInstance == null)
        {
            materialResource.vertexSamplers = null;
            materialResource.fragmentSamplers = null;

            return;
        }

        var vertexTextureCount = shaderInstance.vertexTextureBindings.Count;
        var fragmentTextureCount = shaderInstance.fragmentTextureBindings.Count;

        var (vertexSamplers, fragmentSamplers, vertexTextureBindings, fragmentTextureBindings, parameters) =
            (materialResource.vertexSamplers, materialResource.fragmentSamplers, materialResource.vertexTextureBindings,
            materialResource.fragmentTextureBindings, materialResource.parameters);

        if (vertexSamplers == null || vertexSamplers.Length != vertexTextureCount)
        {
            Array.Resize(ref vertexSamplers, vertexTextureCount);
        }

        if (fragmentSamplers == null || fragmentSamplers.Length != fragmentTextureCount)
        {
            Array.Resize(ref fragmentSamplers, fragmentTextureCount);
        }

        for(var i = 0; i < vertexSamplers.Length; i++)
        {
            vertexSamplers[i] = WhiteTexture;
        }

        for (var i = 0; i < fragmentSamplers.Length; i++)
        {
            fragmentSamplers[i] = WhiteTexture;
        }

        vertexTextureBindings.Clear();
        fragmentTextureBindings.Clear();

        foreach(var (key, binding) in shaderInstance.vertexTextureBindings)
        {
            if (!parameters.TryGetValue(key, out var p))
            {
                continue;
            }

            vertexTextureBindings.Add(key, binding);

            vertexSamplers[binding] = p.textureValue;
        }

        foreach (var (key, binding) in shaderInstance.fragmentTextureBindings)
        {
            if (!parameters.TryGetValue(key, out var p))
            {
                continue;
            }

            fragmentTextureBindings.Add(key, binding);

            fragmentSamplers[binding] = p.textureValue;
        }

        (materialResource.vertexSamplers, materialResource.fragmentSamplers) =
            (vertexSamplers, fragmentSamplers);
    }

    private void UpdateVariantKey()
    {
        ShaderVariantKey = "";

        needsHashUpdate = true;

        if ((materialResource?.shader?.Disposed ?? true) ||
            materialResource.shader.shaderResource.metadata.type != ShaderType.VertexFragment)
        {
            return;
        }

        var c = shaderKeywords.Count;

        foreach(var pair in materialResource.shader.shaderResource.instances)
        {
            if(pair.Value.keyPieces.Length != c)
            {
                continue;
            }

            var found = false;

            foreach(var piece in pair.Value.keyPieces)
            {
                found |= !shaderKeywords.Contains(piece);

                if(found)
                {
                    break;
                }
            }

            if(found)
            {
                continue;
            }

            ShaderVariantKey = pair.Key;

            shaderInstance = materialResource.shader.shaderResource.instances.TryGetValue(ShaderVariantKey, out var instance) ?
                instance : null;

            UpdateTextureBindingData();

            foreach(var parameter in materialResource.parameterArray.Contents)
            {
                parameter.shaderHandle = materialResource.shader.GetUniformHandle(parameter.key, ShaderVariantKey);
            }

            break;
        }
    }

    /// <summary>
    /// Enables a shader keyword
    /// </summary>
    /// <param name="name">The keyword</param>
    public void EnableShaderKeyword(string name)
    {
        if(materialResource?.shader == null ||
            materialResource.shader.Disposed ||
            (!materialResource.shader.shaderResource.metadata.variants.Contains(name) &&
            !Shader.DefaultVariants.Contains(name)))
        {
            return;
        }

        var length = shaderKeywords.Count;

        shaderKeywords.Add(name.GetHashCode());

        if (length != shaderKeywords.Count)
        {
            UpdateVariantKey();
        }
    }

    /// <summary>
    /// Disables a shader keyword
    /// </summary>
    /// <param name="name">The keyword</param>
    public void DisableShaderKeyword(string name)
    {
        var length = shaderKeywords.Count;

        shaderKeywords.Remove(name.GetHashCode());

        if (length != shaderKeywords.Count)
        {
            UpdateVariantKey();
        }
    }

    /// <summary>
    /// Checks whether a shader keyword is enabled for this material
    /// </summary>
    /// <param name="name">The keyword</param>
    /// <returns>Whether it is enabled</returns>
    public bool IsShaderKeywordEnabled(string name)
    {
        return shaderKeywords.Contains(name.GetHashCode());
    }

    /// <summary>
    /// Sets a color property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The color value</param>
    public void SetColor(string name, Color value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if(Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetColor(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a color property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Color GetColor(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return Color.White;
        }

        return materialResource.GetColor(name, source);
    }

    /// <summary>
    /// Checks whether this material has a color property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasColor(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Color);
    }

    /// <summary>
    /// Sets an int property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The int value</param>
    public void SetInt(string name, int value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetInt(name, value, source, ShaderVariantKey,
            (keyword) => EnableShaderKeyword(keyword),
            (keyword) => DisableShaderKeyword(keyword));
    }

    /// <summary>
    /// Gets an int property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public int GetInt(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetInt(name, source);
    }

    /// <summary>
    /// Checks whether this material has an int property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasInt(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Int);
    }

    /// <summary>
    /// Sets a float property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The float value</param>
    public void SetFloat(string name, float value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetFloat(name, value, source, ShaderVariantKey,
            (keyword) => EnableShaderKeyword(keyword),
            (keyword) => DisableShaderKeyword(keyword));
    }

    /// <summary>
    /// Gets a float property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public float GetFloat(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetFloat(name, source);
    }

    /// <summary>
    /// Checks whether this material has a float property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasFloat(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Float);
    }

    /// <summary>
    /// Sets a Vector2 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Vector2 value</param>
    public void SetVector2(string name, Vector2 value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetVector2(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a Vector2 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Vector2 GetVector2(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetVector2(name, source);
    }

    /// <summary>
    /// Checks whether this material has a Vector2 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasVector2(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Vector2);
    }

    /// <summary>
    /// Sets a Vector3 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Vector3 value</param>
    public void SetVector3(string name, Vector3 value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetVector3(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a Vector3 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Vector3 GetVector3(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetVector3(name, source);
    }

    /// <summary>
    /// Checks whether this material has a Vector3 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasVector3(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Vector3);
    }

    /// <summary>
    /// Sets a Vector4 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Vector4 value</param>
    public void SetVector4(string name, Vector4 value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetVector4(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a Vector4 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Vector4 GetVector4(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetVector4(name, source);
    }

    /// <summary>
    /// Checks whether this material has a Vector2 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasVector4(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Vector4);
    }

    /// <summary>
    /// Sets a Texture property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Texture value</param>
    public void SetTexture(string name, Texture value)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetTexture(name, value, ShaderVariantKey,
            (keyword) => EnableShaderKeyword(keyword),
            (keyword) => DisableShaderKeyword(keyword), WhiteTexture);
    }

    /// <summary>
    /// Checks whether this material has a Vector2 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasTexture(string name)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, MaterialParameterSource.Uniform, MaterialParameterType.Texture);
    }

    /// <summary>
    /// Gets a Texture property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Texture GetTexture(string name)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetTexture(name);
    }

    /// <summary>
    /// Sets a Matrix3x3 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Matrix3x3 value</param>
    public void SetMatrix3x3(string name, Matrix3x3 value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetMatrix3x3(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a Matrix3x3 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Matrix3x3 GetMatrix3x3(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return default;
        }

        return materialResource.GetMatrix3x3(name, source);
    }

    /// <summary>
    /// Checks whether this material has a Matrix3x3 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasMatrix3x3(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Matrix3x3);
    }

    /// <summary>
    /// Sets a Matrix4x4 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Matrix4x4 value</param>
    public void SetMatrix4x4(string name, Matrix4x4 value, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return;
        }

        needsHashUpdate = true;

        materialResource.SetMatrix4x4(name, value, source, ShaderVariantKey);
    }

    /// <summary>
    /// Gets a Matrix4x4 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    public Matrix4x4 GetMatrix4x4(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if(Disposed)
        {
            return default;
        }

        return materialResource.GetMatrix4x4(name, source);
    }

    /// <summary>
    /// Checks whether this material has a Matrix4x4 property
    /// </summary>
    /// <param name="name">Property name</param>
    public bool HasMatrix4x4(string name, MaterialParameterSource source = MaterialParameterSource.Uniform)
    {
        if (Disposed)
        {
            return false;
        }

        return materialResource.HasParameter(name, source, MaterialParameterType.Matrix4x4);
    }

    /// <summary>
    /// Gets and caches a shader handle from a name
    /// </summary>
    /// <param name="name">The uniform name</param>
    /// <returns>The shader handle, or null</returns>
    internal ShaderHandle GetShaderHandle(StringID name)
    {
        if(Disposed)
        {
            return default;
        }

        if(shaderHandles.TryGetValue(name, out var shaderHandle))
        {
            return shaderHandle;
        }

        shaderHandle = materialResource.shader.GetUniformHandle(name, ShaderVariantKey);

        if(shaderHandle.IsValid)
        {
            shaderHandles.Add(name, shaderHandle);
        }

        return shaderHandle;
    }

    /// <summary>
    /// Applies the default properties of this material to the shader
    /// </summary>
    /// <param name="state">The render state to apply to</param>
    internal void ApplyProperties(ref RenderState state)
    {
        if(materialResource?.shader == null || shaderInstance == null)
        {
            state.shader = null;
            state.shaderInstance = null;

            return;
        }

        var (shader, parameters, vertexTextureBindings, fragmentTextureBindings, vertexSamplers, fragmentSamplers) =
            (materialResource.shader, materialResource.parameterArray, materialResource.vertexTextureBindings, materialResource.fragmentTextureBindings,
            materialResource.vertexSamplers, materialResource.fragmentSamplers);

        var (sourceBlend, destinationBlend) = OverrideBlendMode ?? (shaderInstance.sourceBlend, shaderInstance.destinationBlend);

        state.shader = shader;
        state.shaderInstance = shaderInstance;
        state.sourceBlend = sourceBlend;
        state.destinationBlend = destinationBlend;
        state.cull = CullingMode;
        state.enableDepth = shaderInstance.enableDepth;
        state.enableZWrite = shaderInstance.enableZWrite;
        state.depthTest = shaderInstance.depthTest;
        state.renderQueue = RenderQueue;
        state.renderQueueIndex = RenderQueueIndex;

        foreach (var parameter in parameters.Contents)
        {
            if(!parameter.shaderHandle.IsValid)
            {
                continue;
            }

            switch (parameter.type)
            {
                case MaterialParameterType.Texture:

                    if (parameter.textureValue?.Disposed ?? true)
                    {
                        continue;
                    }

                    if (vertexTextureBindings.TryGetValue(parameter.key, out var binding))
                    {
                        vertexSamplers[binding] = parameter.textureValue;
                    }

                    if (fragmentTextureBindings.TryGetValue(parameter.key, out binding))
                    {
                        fragmentSamplers[binding] = parameter.textureValue;
                    }

                    break;

                case MaterialParameterType.Matrix3x3:

                    shader.SetMatrix3x3(ShaderVariantKey, parameter.shaderHandle, parameter.matrix3x3Value);

                    break;

                case MaterialParameterType.Matrix4x4:

                    shader.SetMatrix4x4(ShaderVariantKey, parameter.shaderHandle, parameter.matrix4x4Value);

                    break;

                case MaterialParameterType.Float:

                    shader.SetFloat(ShaderVariantKey, parameter.shaderHandle, parameter.floatValue);

                    break;

                case MaterialParameterType.Int:

                    shader.SetFloat(ShaderVariantKey, parameter.shaderHandle, parameter.intValue);

                    break;

                case MaterialParameterType.Vector2:

                    shader.SetVector2(ShaderVariantKey, parameter.shaderHandle, parameter.vector2Value);

                    break;

                case MaterialParameterType.Vector3:

                    shader.SetVector3(ShaderVariantKey, parameter.shaderHandle, parameter.vector3Value);

                    break;

                case MaterialParameterType.Vector4:

                    shader.SetVector4(ShaderVariantKey, parameter.shaderHandle, parameter.vector4Value);

                    break;

                case MaterialParameterType.Color:

                    shader.SetColor(ShaderVariantKey, parameter.shaderHandle, parameter.colorValue);

                    break;
            }
        }

        state.vertexTextures = vertexSamplers;
        state.fragmentTextures = fragmentSamplers;

        (materialResource.vertexSamplers, materialResource.fragmentSamplers) = (vertexSamplers, fragmentSamplers);
    }
}
