using Staple;
using Staple.Internal;
using System.Numerics;
using System.Text.Json;

namespace CoreTests;

internal class AssetSerializationTests
{
    public enum NewEnum
    {
        A,
        B
    }

    [Flags]
    public enum NewFlagEnum
    {
        A = (1 << 1),
        B = (1 << 2),
    }

    internal class StapleTypesAsset : IStapleAsset
    {
        public byte b;
        public sbyte sb;
        public ushort us;
        public short s;
        public uint ui;
        public int i;
        public ulong ul;
        public long l;
        public float f;
        public double d;
        public bool bo;
        public string str;
        public Vector2 v2;
        public Vector3 v3;
        public Vector4 v4;
        public Quaternion q;
        public Vector2Int v2i;
        public Vector3Int v3i;
        public Vector4Int v4i;
        public NewEnum ne;
        public NewFlagEnum nfe;
        public Color c;
        public Color32 c32;
        public LayerMask lm;
        public Rect r;
        public RectFloat rf;
        public IGuidAsset asset;
    }

    internal class SimplePathAsset : IGuidAsset
    {
        private readonly GuidHasher guidhasher = new();

        public GuidHasher Guid => guidhasher;

        public static object Create(string guid)
        {
            var a = new SimplePathAsset();

            a.Guid.Guid = guid;

            return a;
        }
    }

    internal class SimpleAsset : IStapleAsset
    {
        public int intValue = 1;
        public string stringValue = "test";
        public List<int> numbers = new(new int[] { 1, 2, 3 });

        public IGuidAsset pathAsset = (SimplePathAsset)SimplePathAsset.Create("a/b/c");

        public NewEnum enumValue = NewEnum.A;

        internal int notSerialized = 0;

        [Staple.NonSerialized]
        public int notSerialized2 = 0;
    }

    internal class HexAsset : IStapleAsset
    {
        [SerializeOptimized]
        public List<int> values = [];
    }

    internal class HexDebugAsset : IStapleAsset
    {
        [SerializeOptimized]
        public List<byte> values = [];
    }

    internal class SerializableAsset : IStapleAsset
    {
        [Serializable]
        public class InnerClass
        {
            [Serializable]
            public class InnerInnerClass
            {
                public int value = 3;
            }

            public InnerInnerClass container;
        }

        public InnerClass container;
    }

    internal class PrimitiveAsset : IStapleAsset
    {
        public bool[] flags;

        [SerializeOptimized]
        public int[] values;

        public float[] floatValues;

        public IGuidAsset[] assets;

        public string[] strings;
    }

    internal class SerializeFieldAsset : IStapleAsset
    {
        private int hiddenField;

        [SerializeField]
        private int serializedField;

        public void SetHiddenField(int value)
        {
            hiddenField = value;
        }

        public void SetSerializedField(int value)
        {
            serializedField = value;
        }

        public int GetHiddenField() => hiddenField;

        public int GetSerializedField() => serializedField;
    }

    internal class SerializePropertyAsset : IStapleAsset
    {
        private int hiddenField { get; set; }

        [SerializeField]
        private int serializedField { get; set; }

        public int invalidField { get; private set; } = 1;

        [Staple.NonSerialized]
        public int dontSerializeField { get; set; } = 2;

        public void SetHiddenField(int value)
        {
            hiddenField = value;
        }

        public void SetSerializedField(int value)
        {
            serializedField = value;
        }

        public void SetInvalidField(int value)
        {
            invalidField = value;
        }

        public int GetHiddenField() => hiddenField;

        public int GetSerializedField() => serializedField;
    }

    internal class OptimizedSerializationTest : IStapleAsset
    {
        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.Compress | SerializeOptimizedAttribute.OptionFlags.UseBase64)]
        public Vector3[] values;

        public int test;

        public string str = "asdf";
    }

    internal class ArraysListsTest : IStapleAsset
    {
        public Vector3[] vectorValues;

        public List<Vector3> vectorListValues = [];

        public int[] intValues;

        public List<int> intListValues = [];

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.Compress)]
        public Vector3[] compressedVectors;

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.Compress)]
        public List<Vector3> compressedVectorsList = [];

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.Compress | SerializeOptimizedAttribute.OptionFlags.UseBase64)]
        public Vector3[] compressedBase64Vectors;

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.Compress | SerializeOptimizedAttribute.OptionFlags.UseBase64)]
        public List<Vector3> compressedBase64VectorsList = [];

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.UseBase64)]
        public Vector3[] base64Vectors;

        [SerializeOptimized(SerializeOptimizedAttribute.OptionFlags.UseBase64)]
        public List<Vector3> base64VectorsList = [];
    }

    [Test]
    public void TestSerialize()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SimpleAsset
        {
            intValue = 2,
            stringValue = "different",
        };

        asset.numbers.Clear();
        asset.numbers.Add(123);

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.EqualTo(null));

        Assert.That(result.typeName, Is.EqualTo(typeof(SimpleAsset).ToString()));

        Assert.That(result.parameters, Has.Count.EqualTo(5));

        Assert.Multiple(() =>
        {
            Assert.That(result.parameters.ContainsKey(nameof(SimpleAsset.intValue)), Is.True);
            Assert.That(result.parameters.ContainsKey(nameof(SimpleAsset.stringValue)), Is.True);
            Assert.That(result.parameters.ContainsKey(nameof(SimpleAsset.numbers)), Is.True);
            Assert.That(result.parameters.ContainsKey(nameof(SimpleAsset.pathAsset)), Is.True);
            Assert.That(result.parameters.ContainsKey(nameof(SimpleAsset.enumValue)), Is.True);
        });

        Assert.Multiple(() =>
        {
            Assert.That(result.parameters[nameof(SimpleAsset.intValue)].typeName, Is.EqualTo(typeof(int).ToString()));
            Assert.That(result.parameters[nameof(SimpleAsset.stringValue)].typeName, Is.EqualTo(typeof(string).ToString()));
            Assert.That(result.parameters[nameof(SimpleAsset.numbers)].typeName, Is.EqualTo(typeof(List<int>).ToString()));
            Assert.That(result.parameters[nameof(SimpleAsset.pathAsset)].typeName, Is.EqualTo(typeof(SimplePathAsset).ToString()));
            Assert.That(result.parameters[nameof(SimpleAsset.enumValue)].typeName, Is.EqualTo(typeof(NewEnum).ToString()));

            Assert.That(result.parameters[nameof(SimpleAsset.intValue)].value, Is.EqualTo(asset.intValue));
            Assert.That(result.parameters[nameof(SimpleAsset.stringValue)].value, Is.EqualTo(asset.stringValue));
            Assert.That(result.parameters[nameof(SimpleAsset.numbers)].value, Is.EqualTo(asset.numbers));
            Assert.That(result.parameters[nameof(SimpleAsset.pathAsset)].value, Is.EqualTo(asset.pathAsset.Guid.Guid));
            Assert.That(result.parameters[nameof(SimpleAsset.enumValue)].value, Is.EqualTo(asset.enumValue.ToString()));
        });

        asset.pathAsset = (SimplePathAsset)SimplePathAsset.Create("/abc/Cache/Staging/Windows/valid path");

        result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result.parameters[nameof(SimpleAsset.pathAsset)].value, Is.EqualTo("valid path"));
    }

    [Test]
    public void TestDeserialize()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SimpleAsset
        {
            intValue = 2,
            stringValue = "different",
            enumValue = NewEnum.B,
        };

        asset.numbers.Clear();
        asset.numbers.Add(123);

        asset.pathAsset = (SimplePathAsset)SimplePathAsset.Create("/abc/Cache/Staging/Windows/valid path");

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.EqualTo(null));

        var newResult = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(newResult, Is.Not.EqualTo(null));

        Assert.That(newResult, Is.TypeOf<SimpleAsset>());

        var newAsset = newResult as SimpleAsset;

        Assert.That(newAsset, Is.Not.EqualTo(null));

        Assert.That(newAsset.intValue, Is.EqualTo(asset.intValue));
        Assert.That(newAsset.stringValue, Is.EqualTo(asset.stringValue));
        Assert.That(newAsset.numbers, Is.EqualTo(asset.numbers));
        Assert.That(newAsset.pathAsset != null);
        Assert.That(newAsset.pathAsset.Guid.Guid, Is.EqualTo("valid path"));
        Assert.That(newAsset.enumValue, Is.EqualTo(asset.enumValue));
    }

    [Test]
    public void TestSerializeSerializable()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SerializableAsset
        {
            container = new()
            {
                container = null,
            }
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.EqualTo(null));

        Assert.That(result.typeName, Is.EqualTo(typeof(SerializableAsset).ToString()));

        Assert.That(result.parameters, Has.Count.EqualTo(1));

        Assert.Multiple(() =>
        {
            Assert.That(result.parameters.ContainsKey(nameof(SerializableAsset.container)), Is.True);
            Assert.That(result.parameters[nameof(SerializableAsset.container)].value, Is.TypeOf(typeof(SerializableStapleAssetContainer)));

            if (result.parameters.TryGetValue(nameof(SerializableAsset.container), out var parameter))
            {
                Assert.That(parameter.typeName, Is.EqualTo(typeof(SerializableAsset.InnerClass).ToString()));
                Assert.That(parameter.value, Is.TypeOf<SerializableStapleAssetContainer>());

                if (parameter.value is SerializableStapleAssetContainer container)
                {
                    Assert.That(container.typeName, Is.EqualTo(typeof(SerializableAsset.InnerClass).ToString()));
                    Assert.That(container.fields, Has.Count.EqualTo(0));
                }
            }
        });

        asset.container.container = new();

        result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.Multiple(() =>
        {
            Assert.That(result.parameters.ContainsKey(nameof(SerializableAsset.container)), Is.True);
            Assert.That(result.parameters[nameof(SerializableAsset.container)].value, Is.TypeOf(typeof(SerializableStapleAssetContainer)));

            if (result.parameters.TryGetValue(nameof(SerializableAsset.container), out var parameter))
            {
                Assert.That(parameter.typeName, Is.EqualTo(typeof(SerializableAsset.InnerClass).ToString()));
                Assert.That(parameter.value, Is.TypeOf<SerializableStapleAssetContainer>());

                if (parameter.value is SerializableStapleAssetContainer container)
                {
                    Assert.That(container.typeName, Is.EqualTo(typeof(SerializableAsset.InnerClass).ToString()));
                    Assert.That(container.fields, Has.Count.EqualTo(1));

                    Assert.That(container.fields.ContainsKey(nameof(SerializableAsset.InnerClass.container)), Is.True);

                    Assert.That(container.fields[nameof(SerializableAsset.InnerClass.container)].value, Is.TypeOf<SerializableStapleAssetContainer>());

                    if (container.fields[nameof(SerializableAsset.InnerClass.container)].value is SerializableStapleAssetContainer innerContainer)
                    {
                        Assert.That(innerContainer.typeName, Is.EqualTo(typeof(SerializableAsset.InnerClass.InnerInnerClass).ToString()));

                        Assert.That(innerContainer.fields.Count, Is.EqualTo(1));

                        Assert.That(innerContainer.fields.ContainsKey(nameof(SerializableAsset.InnerClass.InnerInnerClass.value)));

                        if (innerContainer.fields.TryGetValue(nameof(SerializableAsset.InnerClass.InnerInnerClass), out var innerParameter))
                        {
                            Assert.That(innerParameter.typeName, Is.EqualTo(typeof(int).ToString()));

                            Assert.That(innerParameter.value, Is.TypeOf<int>());

                            if (innerParameter.value is int intValue)
                            {
                                Assert.That(intValue, Is.EqualTo(asset.container.container.value));
                            }
                        }
                    }
                }
            }
        });
    }

    [Test]
    public void TestPrimitiveSerialization()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new PrimitiveAsset
        {
            assets = new IGuidAsset[10],
            flags = [false, true, false],
            floatValues = [1, 2.5f, 1.5f],
            strings = ["a", "b", "c"],
            values = [1, 2, 3]
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(PrimitiveAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(5));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<PrimitiveAsset>());

        if(deserialized is PrimitiveAsset newAsset)
        {
            Assert.That(newAsset.assets.Length, Is.EqualTo(10));
            Assert.That(newAsset.flags, Is.EqualTo(new bool[] { false, true, false }));
            Assert.That(newAsset.floatValues, Is.EqualTo(new float[] { 1, 2.5f, 1.5f }));
            Assert.That(newAsset.strings, Is.EqualTo(new string[] { "a", "b", "c" }));
            Assert.That(newAsset.values, Is.EqualTo(new int[] { 1, 2, 3 }));
        }
    }

    [Test]
    public void TestPrimitiveSerializationText()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new PrimitiveAsset
        {
            assets = new IGuidAsset[10],
            flags = [false, true, false],
            floatValues = [1, 2.5f, 1.5f],
            strings = ["a", "b", "c"],
            values = [1, 2, 3]
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(PrimitiveAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(5));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Text);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<PrimitiveAsset>());

        if (deserialized is PrimitiveAsset newAsset)
        {
            Assert.That(newAsset.assets.Length, Is.EqualTo(10));
            Assert.That(newAsset.flags, Is.EqualTo(new bool[] { false, true, false }));
            Assert.That(newAsset.floatValues, Is.EqualTo(new float[] { 1, 2.5f, 1.5f }));
            Assert.That(newAsset.strings, Is.EqualTo(new string[] { "a", "b", "c" }));
            Assert.That(newAsset.values, Is.EqualTo(new int[] { 1, 2, 3 }));
        }
    }

    [Test]
    public void TestPrimitiveListSerializationText()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new HexAsset
        {
            values = [1, 2, 3]
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(HexAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(1));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Text);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<HexAsset>());

        if (deserialized is HexAsset newAsset)
        {
            Assert.That(newAsset.values, Is.Not.Null);
            Assert.That(newAsset.values.Count, Is.EqualTo(3));
            Assert.That(newAsset.values[0], Is.EqualTo(1));
            Assert.That(newAsset.values[1], Is.EqualTo(2));
            Assert.That(newAsset.values[2], Is.EqualTo(3));
        }
    }

    [Test]
    public void TestPrimitiveListSerialization()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new HexAsset
        {
            values = [1, 2, 3]
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(HexAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(1));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<HexAsset>());

        if (deserialized is HexAsset newAsset)
        {
            Assert.That(newAsset.values, Is.Not.Null);
            Assert.That(newAsset.values.Count, Is.EqualTo(3));
            Assert.That(newAsset.values[0], Is.EqualTo(1));
            Assert.That(newAsset.values[1], Is.EqualTo(2));
            Assert.That(newAsset.values[2], Is.EqualTo(3));
        }
    }

    [Test]
    public void TestSerializeField()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SerializeFieldAsset();

        asset.SetSerializedField(2);
        asset.SetHiddenField(1);

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(SerializeFieldAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(1));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<SerializeFieldAsset>());

        if (deserialized is SerializeFieldAsset newAsset)
        {
            Assert.That(newAsset.GetHiddenField(), Is.EqualTo(0));
            Assert.That(newAsset.GetSerializedField(), Is.EqualTo(2));
        }
    }

    [Test]
    public void TestSerializeProperty()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SerializePropertyAsset();

        asset.SetSerializedField(2);
        asset.SetHiddenField(1);
        asset.SetInvalidField(123);
        asset.dontSerializeField = 123;

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(SerializePropertyAsset).ToString()));

        Assert.That(result.parameters.Count, Is.EqualTo(1));

        var deserialized = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(deserialized, Is.Not.Null);

        Assert.That(deserialized, Is.TypeOf<SerializePropertyAsset>());

        if (deserialized is SerializePropertyAsset newAsset)
        {
            Assert.That(newAsset.GetHiddenField(), Is.EqualTo(0));
            Assert.That(newAsset.GetSerializedField(), Is.EqualTo(2));
            Assert.That(newAsset.invalidField, Is.EqualTo(1));
            Assert.That(newAsset.dontSerializeField, Is.EqualTo(2));
        }
    }

    [Test]
    public void TestDeserializeJson()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new SimpleAsset
        {
            intValue = 2,
            stringValue = "different",
            enumValue = NewEnum.B,
        };

        asset.numbers.Clear();
        asset.numbers.Add(123);

        asset.pathAsset = (SimplePathAsset)SimplePathAsset.Create("/abc/Cache/Staging/Windows/valid path");

        var result = StapleSerializer.SerializeContainer(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.EqualTo(null));

        var jsonText = JsonSerializer.Serialize(result, StapleSerializerContainerSerializationContext.Default.StapleSerializerContainer);

        var deserialized = JsonSerializer.Deserialize(jsonText, StapleSerializerContainerSerializationContext.Default.StapleSerializerContainer);

        var newResult = StapleSerializer.DeserializeContainer(deserialized, StapleSerializationMode.Text);

        Assert.That(newResult, Is.Not.EqualTo(null));

        Assert.That(newResult, Is.TypeOf<SimpleAsset>());

        var newAsset = newResult as SimpleAsset;

        Assert.That(newAsset, Is.Not.EqualTo(null));

        Assert.That(newAsset.intValue, Is.EqualTo(asset.intValue));
        Assert.That(newAsset.stringValue, Is.EqualTo(asset.stringValue));
        Assert.That(newAsset.numbers, Is.EqualTo(asset.numbers));
        Assert.That(newAsset.pathAsset != null);
        Assert.That(newAsset.pathAsset.Guid.Guid, Is.EqualTo("valid path"));
        Assert.That(newAsset.enumValue, Is.EqualTo(asset.enumValue));
    }

    [Test]
    public void TestDeserializeJsonTypes()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new StapleTypesAsset()
        {
            asset = (SimplePathAsset)SimplePathAsset.Create("/abc/Cache/Staging/Windows/valid path"),
            b = 1,
            bo = true,
            c = Color.White,
            c32 = Color.White,
            d = 111,
            f = 123,
            i = 321,
            l = 123321,
            lm = new(123),
            ne = NewEnum.B,
            nfe = NewFlagEnum.B | NewFlagEnum.A,
            q = new(1, 2, 3, 4),
            r = new(1, 2, 3, 4),
            rf = new(1, 2, 3, 4),
            s = 123,
            sb = 123,
            ui = 123,
            ul = 123321,
            us = 123,
            v2 = new(1, 2),
            v2i = new(2, 3),
            v3 = new(1, 2, 3),
            v3i = new(4, 5, 6),
            v4 = new(1, 2, 3, 4),
            v4i = new(5, 6, 7, 8),
            str = "asdf",
        };

        var result = StapleSerializer.SerializeContainer(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.EqualTo(null));

        var jsonText = JsonSerializer.Serialize(result, StapleSerializerContainerSerializationContext.Default.StapleSerializerContainer);

        var deserialized = JsonSerializer.Deserialize(jsonText, StapleSerializerContainerSerializationContext.Default.StapleSerializerContainer);

        var newResult = StapleSerializer.DeserializeContainer(deserialized, StapleSerializationMode.Text);

        Assert.That(newResult, Is.Not.EqualTo(null));

        Assert.That(newResult, Is.TypeOf<StapleTypesAsset>());

        var newAsset = newResult as StapleTypesAsset;

        Assert.That(newAsset, Is.Not.EqualTo(null));

        Assert.That(newAsset.asset?.Guid.Guid, Is.EqualTo("valid path"));
        Assert.That(newAsset.b, Is.EqualTo((byte)1));
        Assert.That(newAsset.bo, Is.EqualTo(true));
        Assert.That(newAsset.c, Is.EqualTo(Color.White));
        Assert.That(newAsset.c32, Is.EqualTo(Color32.White));
        Assert.That(newAsset.d, Is.EqualTo(111.0));
        Assert.That(newAsset.f, Is.EqualTo(123.0f));
        Assert.That(newAsset.i, Is.EqualTo(321));
        Assert.That(newAsset.l, Is.EqualTo(123321));
        Assert.That(newAsset.lm, Is.EqualTo(new LayerMask(123)));
        Assert.That(newAsset.ne, Is.EqualTo(NewEnum.B));
        Assert.That(newAsset.nfe, Is.EqualTo(NewFlagEnum.A | NewFlagEnum.B));
        Assert.That(newAsset.q, Is.EqualTo(new Quaternion(1, 2, 3, 4)));
        Assert.That(newAsset.r, Is.EqualTo(new Rect(1, 2, 3, 4)));
        Assert.That(newAsset.rf, Is.EqualTo(new RectFloat(1, 2, 3, 4)));
        Assert.That(newAsset.s, Is.EqualTo((short)123));
        Assert.That(newAsset.sb, Is.EqualTo((sbyte)123));
        Assert.That(newAsset.ui, Is.EqualTo((uint)123));
        Assert.That(newAsset.ul, Is.EqualTo((ulong)123321));
        Assert.That(newAsset.us, Is.EqualTo((ushort)123));
        Assert.That(newAsset.v2, Is.EqualTo(new Vector2(1, 2)));
        Assert.That(newAsset.v2i, Is.EqualTo(new Vector2Int(2, 3)));
        Assert.That(newAsset.v3, Is.EqualTo(new Vector3(1, 2, 3)));
        Assert.That(newAsset.v3i, Is.EqualTo(new Vector3Int(4, 5, 6)));
        Assert.That(newAsset.v4, Is.EqualTo(new Vector4(1, 2, 3, 4)));
        Assert.That(newAsset.v4i, Is.EqualTo(new Vector4Int(5, 6, 7, 8)));
        Assert.That(newAsset.str, Is.EqualTo("asdf"));
    }

    [Test]
    public void TestDeserializeJsonToBinaryTypes()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new StapleTypesAsset()
        {
            asset = (SimplePathAsset)SimplePathAsset.Create("/abc/Cache/Staging/Windows/valid path"),
            b = 1,
            bo = true,
            c = Color.White,
            c32 = Color.White,
            d = 111,
            f = 123,
            i = 321,
            l = 123321,
            lm = new(123),
            ne = NewEnum.B,
            nfe = NewFlagEnum.B | NewFlagEnum.A,
            q = new(1, 2, 3, 4),
            r = new(1, 2, 3, 4),
            rf = new(1, 2, 3, 4),
            s = 123,
            sb = 123,
            ui = 123,
            ul = 123321,
            us = 123,
            v2 = new(1, 2),
            v2i = new(2, 3),
            v3 = new(1, 2, 3),
            v3i = new(4, 5, 6),
            v4 = new(1, 2, 3, 4),
            v4i = new(5, 6, 7, 8),
            str = "asdf",
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.EqualTo(null));

        var newResult = AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(newResult, Is.Not.EqualTo(null));

        Assert.That(newResult, Is.TypeOf<StapleTypesAsset>());

        var newAsset = newResult as StapleTypesAsset;

        Assert.That(newAsset, Is.Not.EqualTo(null));

        Assert.That(newAsset.asset?.Guid.Guid, Is.EqualTo("valid path"));
        Assert.That(newAsset.b, Is.EqualTo((byte)1));
        Assert.That(newAsset.bo, Is.EqualTo(true));
        Assert.That(newAsset.c, Is.EqualTo(Color.White));
        Assert.That(newAsset.c32, Is.EqualTo(Color32.White));
        Assert.That(newAsset.d, Is.EqualTo(111.0));
        Assert.That(newAsset.f, Is.EqualTo(123.0f));
        Assert.That(newAsset.i, Is.EqualTo(321));
        Assert.That(newAsset.l, Is.EqualTo(123321));
        Assert.That(newAsset.lm, Is.EqualTo(new LayerMask(123)));
        Assert.That(newAsset.ne, Is.EqualTo(NewEnum.B));
        Assert.That(newAsset.nfe, Is.EqualTo(NewFlagEnum.A | NewFlagEnum.B));
        Assert.That(newAsset.q, Is.EqualTo(new Quaternion(1, 2, 3, 4)));
        Assert.That(newAsset.r, Is.EqualTo(new Rect(1, 2, 3, 4)));
        Assert.That(newAsset.rf, Is.EqualTo(new RectFloat(1, 2, 3, 4)));
        Assert.That(newAsset.s, Is.EqualTo((short)123));
        Assert.That(newAsset.sb, Is.EqualTo((sbyte)123));
        Assert.That(newAsset.ui, Is.EqualTo((uint)123));
        Assert.That(newAsset.ul, Is.EqualTo((ulong)123321));
        Assert.That(newAsset.us, Is.EqualTo((ushort)123));
        Assert.That(newAsset.v2, Is.EqualTo(new Vector2(1, 2)));
        Assert.That(newAsset.v2i, Is.EqualTo(new Vector2Int(2, 3)));
        Assert.That(newAsset.v3, Is.EqualTo(new Vector3(1, 2, 3)));
        Assert.That(newAsset.v3i, Is.EqualTo(new Vector3Int(4, 5, 6)));
        Assert.That(newAsset.v4, Is.EqualTo(new Vector4(1, 2, 3, 4)));
        Assert.That(newAsset.v4i, Is.EqualTo(new Vector4Int(5, 6, 7, 8)));
        Assert.That(newAsset.str, Is.EqualTo("asdf"));
    }

    [Test]
    public void TestHexDebug()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new HexDebugAsset
        {
            values = [0xAB, 0xCD, 0xEF, 0x01]
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(HexDebugAsset).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(1));

        Assert.That(result.parameters[nameof(HexDebugAsset.values)].value, Is.EqualTo("ABCDEF01"));
    }

    [Test]
    public void TestOptimization()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var asset = new OptimizedSerializationTest
        {
            values = [default, new(1, 1, 1), new(1, 2, 3)],
            test = 123,
            str = "my text",
        };

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(OptimizedSerializationTest).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(3));

        Assert.That(result.parameters[nameof(OptimizedSerializationTest.str)].value, Is.EqualTo("my text"));

        var back = (OptimizedSerializationTest)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.values, Is.EqualTo(new Vector3[] { default, new(1, 1, 1), new(1, 2, 3) }));
        Assert.That(back.test, Is.EqualTo(123));
        Assert.That(back.str, Is.EqualTo("my text"));

        result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(OptimizedSerializationTest).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(3));

        Assert.That(result.parameters[nameof(OptimizedSerializationTest.str)].value, Is.EqualTo("my text"));

        back = (OptimizedSerializationTest)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.values, Is.EqualTo(new Vector3[] { default, new(1, 1, 1), new(1, 2, 3) }));
        Assert.That(back.test, Is.EqualTo(123));
        Assert.That(back.str, Is.EqualTo("my text"));
    }

    [Test]
    public void TestArraysLists()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        Vector3[] vectors = [default, new(1, 1, 1), new(1, 2, 3)];

        var asset = new ArraysListsTest
        {
            base64Vectors = vectors,
            compressedBase64Vectors = vectors,
            compressedVectors = vectors,
            intValues = [1, 2, 3],
            vectorValues = vectors,
        };

        asset.base64VectorsList.AddRange(vectors);
        asset.compressedBase64VectorsList.AddRange(vectors);
        asset.compressedVectorsList.AddRange(vectors);
        asset.intListValues.AddRange([1, 2, 3]);
        asset.vectorListValues.AddRange(vectors);

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(ArraysListsTest).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(10));

        var back = (ArraysListsTest)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.base64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedBase64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedVectors, Is.EqualTo(vectors));
        Assert.That(back.vectorValues, Is.EqualTo(vectors));
        Assert.That(back.intValues, Is.EqualTo([1, 2, 3]));

        Assert.That(back.base64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedBase64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedVectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.vectorListValues.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.intListValues.ToArray(), Is.EqualTo([1, 2, 3]));

        result = AssetSerialization.Serialize(asset, StapleSerializationMode.Binary);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(ArraysListsTest).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(10));

        back = (ArraysListsTest)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.base64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedBase64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedVectors, Is.EqualTo(vectors));
        Assert.That(back.vectorValues, Is.EqualTo(vectors));
        Assert.That(back.intValues, Is.EqualTo([1, 2, 3]));

        Assert.That(back.base64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedBase64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedVectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.vectorListValues.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.intListValues.ToArray(), Is.EqualTo([1, 2, 3]));

        var json = Staple.Tooling.Utilities.ToJson(result);

        var recreated = Staple.Tooling.Utilities.FromJson<SerializableStapleAsset>(json);

        Staple.Tooling.Utilities.ExpandSerializedAsset(recreated);

        back = (ArraysListsTest)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.base64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedBase64Vectors, Is.EqualTo(vectors));
        Assert.That(back.compressedVectors, Is.EqualTo(vectors));
        Assert.That(back.vectorValues, Is.EqualTo(vectors));
        Assert.That(back.intValues, Is.EqualTo([1, 2, 3]));

        Assert.That(back.base64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedBase64VectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.compressedVectorsList.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.vectorListValues.ToArray(), Is.EqualTo(vectors));
        Assert.That(back.intListValues.ToArray(), Is.EqualTo([1, 2, 3]));
    }

    [Test]
    public void TestCombinedMeshSerialization()
    {
        StapleCodeGeneration.TypeCacheRegistration.RegisterAll();

        var vertices = new Vector3[]
        {
            Vector3.Zero,
            new(0, 1, 0),
            new(1, 1, 0),
            new(1, 0, 0),
        };

        var normals = new Vector3[]
        {
            Vector3.Forward,
            Vector3.Forward,
            Vector3.Forward,
            Vector3.Forward,
        };

        var uvs = new Vector2[]
        {
            Vector2.Zero,
            new(0, 1),
            new(1, 1),
            new(1, 0),
        };

        var indices = new int[]
        {
            0, 1, 2, 2, 3, 0,
        };

        var asset = new CombinedMeshAsset();

        asset.entries.Add(new()
        {
            indices = indices,
            meshTopology = MeshTopology.TriangleStrip,
            materialGuid = "material-guid",
            normals = normals,
            vertices = vertices,
            uv = uvs,
        });

        asset.combinedBoundsCenter = Vector3.One * 0.5f;
        asset.combinedBoundsSize = Vector3.One;

        var result = AssetSerialization.Serialize(asset, StapleSerializationMode.Text);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(CombinedMeshAsset).FullName));

        Assert.That(result.parameters.Count, Is.EqualTo(3));

        var back = (CombinedMeshAsset)AssetSerialization.Deserialize(result, StapleSerializationMode.Text);

        Assert.That(back, Is.Not.Null);

        Assert.That(back.entries, Has.Count.EqualTo(1));

        var json = Staple.Tooling.Utilities.ToJson(result);

        result = Staple.Tooling.Utilities.FromJson<SerializableStapleAsset>(json);

        Staple.Tooling.Utilities.ExpandSerializedAsset(result);

        Assert.That(result, Is.Not.Null);

        Assert.That(result.typeName, Is.EqualTo(typeof(CombinedMeshAsset).FullName));

        back = (CombinedMeshAsset)AssetSerialization.Deserialize(result, StapleSerializationMode.Binary);

        Assert.That(back, Is.Not.Null);
    }

    [Test]
    public void TestTextureBlockSize()
    {
        foreach(var format in Enum.GetValues<TextureFormat>())
        {
            Assert.That(AssetSerialization.GetTextureBlockSize(format), Is.GreaterThan(0), $"{format}");
        }

        foreach (var format in Enum.GetValues<TextureMetadataFormat>())
        {
            Assert.That(AssetSerialization.GetTextureBlockSize(format), Is.GreaterThan(0), $"{format}");
        }
    }

    [Test]
    public void TestTextureElementSize()
    {
        foreach (var format in Enum.GetValues<TextureFormat>())
        {
            if(!AssetSerialization.TextureFormatHasElementSize(format))
            {
                continue;
            }

            Assert.That(AssetSerialization.GetTextureElementSize(format), Is.GreaterThan(0), $"{format}");
        }

        foreach (var format in Enum.GetValues<TextureMetadataFormat>())
        {
            if (!AssetSerialization.TextureFormatHasElementSize(format))
            {
                continue;
            }

            Assert.That(AssetSerialization.GetTextureElementSize(format), Is.GreaterThan(0), $"{format}");
        }
    }
}
