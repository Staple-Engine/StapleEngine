using MessagePack;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Staple.Internal;

[JsonConverter(typeof(JsonStringEnumConverter<SceneObjectKind>))]
public enum SceneObjectKind
{
    Entity,
}

[JsonConverter(typeof(JsonStringEnumConverter<SceneComponentParameterType>))]
public enum SceneComponentParameterType
{
    Bool,
    Int,
    Float,
    String,
    Vector2,
    Vector3,
    Vector4,
    Array,
}

[Serializable]
[MessagePackObject]
public class SceneObjectTransform
{
    [Key(0)]
    public Vector3Holder position;

    [Key(1)]
    public Vector3Holder rotation;

    [Key(2)]
    public Vector3Holder scale;
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(Vector3Holder))]
[JsonSerializable(typeof(SceneObjectTransform))]

internal partial class SceneObjectTransformSerializationContext : JsonSerializerContext
{
}

[Serializable]
[MessagePackObject]
public class SceneComponent
{
    [Key(0)]
    public string type;

    [Key(1)]
    [JsonIgnore]
    [NonSerialized]
    [StapleNonSerialized]
    public Dictionary<string, object> parameters = [];

    [IgnoreMember]
    public Dictionary<string, object> data = [];
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Dictionary<string, object>))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(Vector2Holder))]
[JsonSerializable(typeof(Vector3Holder))]
[JsonSerializable(typeof(Vector4Holder))]

internal partial class SceneComponentSerializationContext : JsonSerializerContext
{
}

[Serializable]
[MessagePackObject]
[DebuggerDisplay("SceneObject {name}")]
public class SceneObject
{
    [Key(0)]
    public SceneObjectKind kind;

    [Key(1)]
    public string name;

    [Key(2)]
    public int ID;

    [Key(3)]
    public int parent;

    [Key(4)]
    public SceneObjectTransform transform = new();

    [Key(5)]
    public SceneComponent[] components = [];

    [Key(6)]
    public string layer;

    [Key(7)]
    public bool enabled;

    [Key(8)]
    public string prefabGuid;

    [Key(9)]
    public int prefabLocalID;

    [Key(10)]
    public EntityHierarchyVisibility hierarchyVisibility;
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(SceneObject))]
[JsonSerializable(typeof(List<SceneObject>))]
[JsonSerializable(typeof(JsonStringEnumConverter<SceneObjectKind>))]
[JsonSerializable(typeof(JsonStringEnumConverter<EntityHierarchyVisibility>))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(SceneObjectTransform))]
[JsonSerializable(typeof(Vector2Holder))]
[JsonSerializable(typeof(Vector3Holder))]
[JsonSerializable(typeof(Vector4Holder))]
[JsonSerializable(typeof(List<SceneComponent>))]
internal partial class SceneObjectSerializationContext : JsonSerializerContext
{
}

[MessagePackObject]
public class SceneLightSettings
{
    [Key(0)]
    public bool useGlobalLightSettings = true;

    [Key(1)]
    public bool enableLighting = true;

    [Key(2)]
    public Color ambientLight = new("#363A42FF");

    [Key(3)]
    public FogType fogType = FogType.None;

    [Key(4)]
    public Color fogColor = new("#363A42FF");

    [Key(5)]
    public float fogDensity = 0.01f;

    [Key(6)]
    public float fogStart = 1;

    [Key(7)]
    public float fogEnd = 15;
}

[MessagePackObject]
public class SerializableSceneHeader
{
    [IgnoreMember]
    public readonly static char[] ValidHeader =
    [
        'S', 'S', 'C', 'E'
    ];

    [IgnoreMember]
    public const byte ValidVersion = 1;

    [Key(0)]
    public char[] header = ValidHeader;

    [Key(1)]
    public byte version = ValidVersion;
}

[MessagePackObject]
public class SceneDataContainer
{
    [Key(0)]
    public SceneObject[] objects = [];

    [Key(1)]
    public SceneLightSettings lightSettings = new();
}

[MessagePackObject]
public class SerializableScene
{
    [Key(0)]
    public string guid = Guid.NewGuid().ToString();

    [Key(1)]
    public SceneDataContainer container = new();

    [Key(2)]
    public string typeName = typeof(Scene).FullName;
}

[JsonSourceGenerationOptions(IncludeFields = true, WriteIndented = true)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(SceneObject[]))]
[JsonSerializable(typeof(SceneLightSettings))]
[JsonSerializable(typeof(SceneObject))]
[JsonSerializable(typeof(SceneDataContainer))]
internal partial class SceneDataContainerSerializationContext : JsonSerializerContext
{
}
