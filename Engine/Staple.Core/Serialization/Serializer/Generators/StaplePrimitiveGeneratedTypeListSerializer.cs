#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Staple.Internal;

public class StaplePrimitiveGeneratedTypeListSerializer<T> : IStapleGeneratedTypeSerializer<List<T>?> where T : unmanaged
{
    private readonly int TypeSize = TypeCache.SizeOf(typeof(T).FullName);
    private readonly string TypeName = typeof(T).FullName;

    public void DeserializeField(Type type, Type fieldType, ref List<T>? value, StapleSerializerField fieldInfo, StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if (fieldInfo.value is null)
        {
            value = null;

            return;
        }

        if (fieldInfo.encoded)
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

            if (value is not List<T> container)
            {
                value = container = [with(elementCount)];
            }
            else
            {
                var previous = container.Count;

                CollectionsMarshal.SetCount(container, elementCount);

                if(previous > elementCount)
                {
                    CollectionsMarshal.AsSpan(container).Slice(previous).Clear();
                }
            }

            unsafe
            {
                fixed (byte* ptr = data)
                {
                    var fromSpan = new Span<T>(ptr, elementCount);

                    fromSpan.CopyTo(CollectionsMarshal.AsSpan(container));
                }
            }
        }

        //TODO
    }

    public void DeserializeJsonField(Type type, Type fieldType, ref List<T>? value, StapleSerializerField fieldInfo, JsonElement element,
        StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            value = null;

            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            var serializer = settings.resolver.GetSerializer<T>() ?? throw new InvalidOperationException(
                $"{TypeName} list could not be deserialized: failed to get serializer for {typeof(T).FullName}");

            var elementCount = element.GetArrayLength();

            if (value is not List<T> container)
            {
                value = container = [with(elementCount)];
            }
            else
            {
                var previous = container.Count;

                CollectionsMarshal.SetCount(container, elementCount);

                if (previous > elementCount)
                {
                    CollectionsMarshal.AsSpan(container).Slice(previous).Clear();
                }
            }

            var containerSpan = CollectionsMarshal.AsSpan(container);

            for (var i = 0; i < containerSpan.Length; i++)
            {
                var item = element[i];

                serializer.DeserializeJsonField(fieldType, typeof(T), ref containerSpan[i], fieldInfo, item, settings);
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            if (!fieldInfo.encoded)
            {
                throw new InvalidOperationException($"{TypeName} list could not be deserialized: string value found in non-encoded field");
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

                throw new InvalidOperationException($"{TypeName} list could not deserialized: {error}");
            }

            var elementCount = data.Length / TypeSize;

            if (value is not List<T> container)
            {
                value = container = [with(elementCount)];
            }
            else
            {
                var previous = container.Count;

                CollectionsMarshal.SetCount(container, elementCount);

                if (previous > elementCount)
                {
                    CollectionsMarshal.AsSpan(container).Slice(previous).Clear();
                }
            }

            unsafe
            {
                fixed (byte* ptr = data)
                {
                    var fromSpan = new Span<T>(ptr, elementCount);

                    fromSpan.CopyTo(CollectionsMarshal.AsSpan(container));
                }
            }
        }
        else
        {
            throw new InvalidOperationException($"{TypeName} list could not be deserialized: Unexpected Json Element type {element.ValueKind}");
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

        if (instance is not List<T>[] list)
        {
            throw new InvalidOperationException($"{TypeName} list could not be serialized: {instance.GetType().FullName} is not a valid type!");
        }

        if (fieldInfo.encoded)
        {
            var data = StapleSerializer.SerializeUnmanagedList(list, typeof(T));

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

        return list;
    }

    public object? SerializeJsonField(object instance, Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializerSettings settings)
    {
        if (TypeSize <= 0)
        {
            throw new InvalidOperationException($"{TypeName} has an invalid size {TypeSize}");
        }

        if (instance is null)
        {
            return null;
        }

        if (instance is not List<T> list)
        {
            throw new InvalidOperationException($"{TypeName} list could not be serialized: {instance.GetType().FullName} is not a valid type!");
        }

        if (fieldInfo.encoded)
        {
            var data = StapleSerializer.SerializeUnmanagedList(list, typeof(T));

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

        return list;
    }
}
