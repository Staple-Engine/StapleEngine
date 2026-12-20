#nullable enable

using System;
using System.Text.Json;

namespace Staple.Internal;

public class StaplePrimitiveGeneratedTypeArraySerializer<T> : IStapleGeneratedTypeSerializer<T[]?> where T: unmanaged
{
    private readonly int TypeSize = TypeCache.SizeOf(typeof(T).FullName);
    private readonly string TypeName = typeof(T).FullName;

    public void DeserializeField(Type type, Type fieldType, ref T[]? value, StapleSerializerField fieldInfo, StapleSerializerSettings settings)
    {
        if(TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if(fieldInfo.value is null)
        {
            value = null;

            return;
        }

        if(fieldInfo.encoded)
        {
            byte[]? data = null;

            var flags = SerializeOptimizedAttribute.OptionFlags.None;

            if (fieldInfo.compress && settings.serializationMode != StapleSerializationMode.Binary)
            {
                flags |= SerializeOptimizedAttribute.OptionFlags.Compress;
            }

            if (fieldInfo.value is string s)
            {
                if (fieldInfo.useBase64)
                {
                    flags |= SerializeOptimizedAttribute.OptionFlags.UseBase64;
                }

                data = StapleSerializer.DecodeOptimizedSerialization(s, flags);
            }
            else if (fieldInfo.value is byte[] b)
            {
                data = StapleSerializer.DecodeOptimizedSerialization(b, flags);
            }

            if (data is null || data.Length % TypeSize != 0)
            {
                var error = data is null ? "failed to decode" : "data does not match type byte size";

                throw new InvalidOperationException($"{TypeName} array could not deserialized: {error}");
            }

            var elementCount = data.Length / TypeSize;

            if(value is not T[] array)
            {
                value = array = new T[elementCount];
            }

            if(array.Length != elementCount)
            {
                Array.Resize(ref array, elementCount);
            }

            unsafe
            {
                fixed (byte* ptr = data)
                {
                    var fromSpan = new Span<T>(ptr, elementCount);

                    fromSpan.CopyTo(array);

                    value = array;
                }
            }
        }
    }

    public void DeserializeJsonField(Type type, Type fieldType, ref T[]? value, StapleSerializerField fieldInfo, JsonElement element, 
        StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if(element.ValueKind == JsonValueKind.Null)
        {
            value = null;

            return;
        }

        if(element.ValueKind == JsonValueKind.Array)
        {
            var serializer = settings.resolver.GetSerializer<T>() ?? throw new InvalidOperationException(
                $"{TypeName} array could not be deserialized: failed to get serializer for {typeof(T).FullName}");

            value = new T[element.GetArrayLength()];

            for(var i = 0; i < value.Length; i++)
            {
                var item = element[i];

                serializer.DeserializeJsonField(fieldType, fieldType.GetElementType(), ref value[i], fieldInfo, item, settings);
            }
        }
        else if(element.ValueKind == JsonValueKind.String)
        {
            if(!fieldInfo.encoded)
            {
                throw new InvalidOperationException($"{TypeName} array could not be deserialized: string value found in non-encoded field");
            }

            byte[]? data = null;

            var flags = SerializeOptimizedAttribute.OptionFlags.None;

            if (fieldInfo.useBase64)
            {
                flags |= SerializeOptimizedAttribute.OptionFlags.UseBase64;
            }

            if (fieldInfo.compress && settings.serializationMode != StapleSerializationMode.Binary)
            {
                flags |= SerializeOptimizedAttribute.OptionFlags.Compress;
            }

            data = StapleSerializer.DecodeOptimizedSerialization(element.GetString(), flags);

            if (data is null || data.Length % TypeSize != 0)
            {
                var error = data is null ? "failed to decode" : "data does not match type byte size";

                throw new InvalidOperationException($"{TypeName} array could not deserialized: {error}");
            }

            unsafe
            {
                fixed (byte* ptr = data)
                {
                    var fromSpan = new Span<T>(ptr, data.Length / TypeSize);

                    value = new T[fromSpan.Length];

                    fromSpan.CopyTo(value);
                }
            }
        }
        else
        {
            throw new InvalidOperationException($"{TypeName} array could not be deserialized: Unexpected Json Element type {element.ValueKind}");
        }
    }

    public object? SerializeField(object instance, Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if (instance is null)
        {
            return null;
        }

        if (instance is not T[] array)
        {
            throw new InvalidOperationException($"{TypeName} array could not be serialized: {instance.GetType().FullName} is not a valid type!");
        }

        if (fieldInfo.encoded)
        {
            var data = StapleSerializer.SerializeUnmanagedArray(array);

            if (data is null)
            {
                return null;
            }

            var flags = SerializeOptimizedAttribute.OptionFlags.None;

            if (settings.serializationMode != StapleSerializationMode.Binary)
            {
                if (fieldInfo.compress)
                {
                    flags |= SerializeOptimizedAttribute.OptionFlags.Compress;
                }

                if (fieldInfo.useBase64)
                {
                    flags |= SerializeOptimizedAttribute.OptionFlags.UseBase64;
                }

                var result = StapleSerializer.EncodeOptimizedSerialization(data, flags);

                return result;
            }

            if (fieldInfo.compress)
            {
                data = StapleSerializer.CompressBuffer(data);
            }

            return data;
        }

        return array;
    }

    public object? SerializeJsonField(object instance, Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if(instance is null)
        {
            return null;
        }

        if (instance is not T[] array)
        {
            throw new InvalidOperationException($"{TypeName} array could not be serialized: {instance.GetType().FullName} is not a valid type!");
        }

        if(fieldInfo.encoded)
        {
            var data = StapleSerializer.SerializeUnmanagedArray(array);

            if (data is null)
            {
                return null;
            }

            var flags = SerializeOptimizedAttribute.OptionFlags.None;

            if (fieldInfo.compress)
            {
                flags |= SerializeOptimizedAttribute.OptionFlags.Compress;
            }

            if (fieldInfo.useBase64)
            {
                flags |= SerializeOptimizedAttribute.OptionFlags.UseBase64;
            }

            var result = StapleSerializer.EncodeOptimizedSerialization(data, flags);

            return result;
        }

        return array;
    }
}
