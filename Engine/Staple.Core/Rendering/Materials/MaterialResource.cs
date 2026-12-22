using System;
using System.Collections.Generic;
using System.Numerics;

namespace Staple.Internal;

internal class MaterialResource
{
    public Shader shader;
    public MaterialMetadata metadata;

    public readonly Dictionary<StringID, int> vertexTextureBindings = [];
    public readonly Dictionary<StringID, int> fragmentTextureBindings = [];

    public Texture[] vertexSamplers;

    public Texture[] fragmentSamplers;

    public Dictionary<StringID, MaterialResourceParameter> parameters = [];

    public Dictionary<StringID, MaterialResourceParameter> instanceParameters = [];

    public ExpandableContainer<MaterialResourceParameter> parameterArray = new(false);

    public GuidHasher Guid = new();

    public bool Disposed => shader?.Disposed ?? true;

    public MaterialResource Clone()
    {
        var outValue = new MaterialResource()
        {
            shader = shader,
            metadata = metadata,
            vertexSamplers = MemoryUtils.SafeCloneArray(vertexSamplers),
            fragmentSamplers = MemoryUtils.SafeCloneArray(fragmentSamplers),
        };

        outValue.Guid.Guid = $"{Guid.Guid}-1";

        foreach(var pair in vertexTextureBindings)
        {
            outValue.vertexTextureBindings.Add(pair.Key, pair.Value);
        }

        foreach (var pair in fragmentTextureBindings)
        {
            outValue.fragmentTextureBindings.Add(pair.Key, pair.Value);
        }

        foreach (var parameter in parameterArray.Contents)
        {
            var p = parameter.Clone();

            outValue.parameters.Add(parameter.key, p);
            outValue.parameterArray.Add(p);
        }

        foreach (var parameter in instanceParameters)
        {
            outValue.instanceParameters.Add(parameter.Key, parameter.Value.Clone());
        }

        return outValue;
    }

    public bool HasParameter(StringID name, MaterialParameterSource source, MaterialParameterType type)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) && p.type == type;
    }

    public void SetColor(string name, Color value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Color)
                {
                    parameter.colorValue = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Color,
                    colorValue = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Color)
                {
                    parameter.colorValue = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Color,
                    colorValue = value,
                });
            }
        }
    }

    public Color GetColor(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.colorValue : Color.White;
    }

    public void SetInt(string name, int value, MaterialParameterSource source, StringID shaderVariantKey,
        Action<string> enableShaderKeyword, Action<string> disableShaderKeyword)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type != MaterialParameterType.Int)
                {
                    return;
                }

                parameter.intValue = value;
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Int,
                    intValue = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }

            if (parameter.shaderHandle.Variant == null)
            {
                return;
            }

            if (parameter.intValue <= 0)
            {
                disableShaderKeyword(parameter.shaderHandle.Variant);
            }
            else
            {
                enableShaderKeyword(parameter.shaderHandle.Variant);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Int)
                {
                    parameter.intValue = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Int,
                    intValue = value,
                });
            }
        }
    }

    public int GetInt(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.intValue : default;
    }

    public void SetFloat(string name, float value, MaterialParameterSource source, StringID shaderVariantKey,
        Action<string> enableShaderKeyword, Action<string> disableShaderKeyword)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type != MaterialParameterType.Float)
                {
                    return;
                }

                parameter.floatValue = value;
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Float,
                    floatValue = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }

            if (parameter.shaderHandle.Variant == null)
            {
                return;
            }

            if (parameter.floatValue <= 0)
            {
                disableShaderKeyword(parameter.shaderHandle.Variant);
            }
            else
            {
                enableShaderKeyword(parameter.shaderHandle.Variant);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Float)
                {
                    parameter.floatValue = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Float,
                    floatValue = value,
                });
            }
        }
    }

    public float GetFloat(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.floatValue : default;
    }

    public void SetVector2(string name, Vector2 value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector2)
                {
                    parameter.vector2Value = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector2,
                    vector2Value = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector2)
                {
                    parameter.vector2Value = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector2,
                    vector2Value = value,
                });
            }
        }
    }

    public Vector2 GetVector2(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.vector2Value : default;
    }

    public void SetVector3(string name, Vector3 value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector3)
                {
                    parameter.vector3Value = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector3,
                    vector3Value = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector3)
                {
                    parameter.vector3Value = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector3,
                    vector3Value = value,
                });
            }
        }
    }

    public Vector3 GetVector3(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.vector3Value : default;
    }

    /// <summary>
    /// Sets a Vector4 property's value
    /// </summary>
    /// <param name="name">Property name</param>
    /// <param name="value">The Vector4 value</param>
    public void SetVector4(string name, Vector4 value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector4)
                {
                    parameter.vector4Value = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector4,
                    vector4Value = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Vector4)
                {
                    parameter.vector4Value = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Vector4,
                    vector4Value = value,
                });
            }
        }
    }

    public Vector4 GetVector4(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.vector4Value : default;
    }

    public void SetTexture(string name, Texture value, StringID shaderVariantKey, Action<string> enableShaderKeyword,
        Action<string> disableShaderKeyword, Texture whiteTexture)
    {
        var original = value;

        if (parameters.TryGetValue(name, out var parameter))
        {
            if (parameter.type != MaterialParameterType.Texture)
            {
                return;
            }

            if (value == null)
            {
                if (!string.IsNullOrEmpty(parameter.shaderHandle.DefaultValue))
                {
                    if (parameter.shaderHandle.DefaultValue == whiteTexture.Guid.Guid)
                    {
                        value = whiteTexture;
                    }
                    else
                    {
                        value = ResourceManager.instance.LoadTexture(parameter.shaderHandle.DefaultValue);
                    }
                }
                else
                {
                    value = whiteTexture;
                }
            }

            parameter.textureValue = value;
            parameter.hasTexture = value != null;
        }
        else
        {
            value ??= whiteTexture;

            parameter = new MaterialResourceParameter()
            {
                key = name,
                name = name,
                type = MaterialParameterType.Texture,
                textureValue = value,
                hasTexture = value != null,
                shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
            };

            parameters.AddOrSetKey(name, parameter);
            parameterArray.Add(parameter);
        }

        if (parameter.hasTexture)
        {
            var sizeName = $"{parameter.name}Size";

            var sizeHandle = shader.GetUniformHandle(sizeName, shaderVariantKey);

            if (sizeHandle.TryGetUniform(shader, out var uniform))
            {
                if (uniform.uniform.type == ShaderUniformType.Vector2)
                {
                    SetVector2(sizeName, parameter.textureValue.Size, MaterialParameterSource.Uniform, shaderVariantKey);
                }
                else if (uniform.uniform.type == ShaderUniformType.Vector4)
                {
                    var size = (Vector2)parameter.textureValue.Size;
                    var inverseSize = Vector2.One / size;

                    SetVector4(sizeName, new(size.X, size.Y, inverseSize.X, inverseSize.Y), MaterialParameterSource.Uniform, shaderVariantKey);
                }
            }
        }

        if (parameter.shaderHandle.Variant == null)
        {
            return;
        }

        //Textures are replaced with White by default - Ensure we only enable variants if it's not White
        if (parameter.hasTexture && (original != null || value.Guid.Guid != "WHITE"))
        {
            enableShaderKeyword(parameter.shaderHandle.Variant);
        }
        else
        {
            disableShaderKeyword(parameter.shaderHandle.Variant);
        }
    }

    public Texture GetTexture(string name)
    {
        return parameters.TryGetValue(name, out var p) ? p.textureValue : default;
    }

    public void SetMatrix3x3(string name, Matrix3x3 value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Matrix3x3)
                {
                    parameter.matrix3x3Value = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Matrix3x3,
                    matrix3x3Value = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Matrix3x3)
                {
                    parameter.matrix3x3Value = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Matrix3x3,
                    matrix3x3Value = value,
                });
            }
        }
    }

    public Matrix3x3 GetMatrix3x3(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.matrix3x3Value : Matrix3x3.Identity;
    }

    public void SetMatrix4x4(string name, Matrix4x4 value, MaterialParameterSource source, StringID shaderVariantKey)
    {
        if (source == MaterialParameterSource.Uniform)
        {
            if (parameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Matrix4x4)
                {
                    parameter.matrix4x4Value = value;
                }
            }
            else
            {
                parameter = new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Matrix4x4,
                    matrix4x4Value = value,
                    shaderHandle = shader.GetUniformHandle(name, shaderVariantKey),
                };

                parameters.AddOrSetKey(name, parameter);
                parameterArray.Add(parameter);
            }
        }
        else
        {
            if (instanceParameters.TryGetValue(name, out var parameter))
            {
                if (parameter.type == MaterialParameterType.Matrix4x4)
                {
                    parameter.matrix4x4Value = value;
                }
            }
            else
            {
                instanceParameters.AddOrSetKey(name, new MaterialResourceParameter()
                {
                    key = name,
                    name = name,
                    type = MaterialParameterType.Matrix4x4,
                    matrix4x4Value = value,
                });
            }
        }
    }

    public Matrix4x4 GetMatrix4x4(string name, MaterialParameterSource source)
    {
        var container = source == MaterialParameterSource.Uniform ? parameters : instanceParameters;

        return container.TryGetValue(name, out var p) ? p.matrix4x4Value : Matrix4x4.Identity;
    }
}
