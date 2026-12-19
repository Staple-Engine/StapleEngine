using MessagePack;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace Staple.Internal;

internal static class StapleSerializer
{
    private static readonly IStapleTypeSerializer[] TypeSerializers = [

        new StapleBaseTypeSerializer(),
        new StapleTypesSerializer(),
    ];

    private static readonly string LogTag = "Serialization";

    public static bool IsSerializableAsUnmanagedArray(Type type)
    {
        if (type.IsPrimitive)
        {
            return true;
        }

        if (type.IsValueType && !type.IsEnum)
        {
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            foreach (var field in fields)
            {
                if (!IsSerializableAsUnmanagedArray(field.FieldType))
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether this is a parameter that can be directly serialized
    /// </summary>
    /// <param name="type">The type to check</param>
    /// <returns>Whether the type can be directly serialized</returns>
    public static bool IsDirectParameter(Type type)
    {
        if (IsSerializableAsUnmanagedArray(type) || type == typeof(string) || type.IsEnum)
        {
            if (type == typeof(IntPtr) || type == typeof(UIntPtr))
            {
                return false;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether a type is valid for serialization
    /// </summary>
    /// <param name="type">The type to check</param>
    /// <returns>Whether it can be serialized</returns>
    public static bool IsValidType([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type type)
    {
        if (type == null)
        {
            return false;
        }

        if (type.GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor)
        {
            return false;
        }

        if (IsDirectParameter(type))
        {
            return true;
        }

        if (type.GetInterface(typeof(IGuidAsset).FullName) != null || type == typeof(IGuidAsset))
        {
            return true;
        }

        if (type.IsAssignableTo(typeof(Component)))
        {
            return true;
        }

        if (type == typeof(Entity))
        {
            return true;
        }

        if (type == typeof(Sprite))
        {
            return true;
        }

        if (type.GetCustomAttribute<MessagePackObjectAttribute>() != null)
        {
            return true;
        }

        if (type.GetCustomAttribute<SerializableAttribute>() != null)
        {
            return true;
        }

        if (type.IsArray && IsValidType(type.GetElementType()))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            if (type.GetGenericTypeDefinition() == typeof(List<>))
            {
                var listType = type.GetGenericArguments()[0];

                if (listType != null)
                {
                    return IsValidType(listType);
                }
            }
        }

        return type switch
        {
            Type t when t == typeof(Vector2) => true,
            Type t when t == typeof(Vector3) => true,
            Type t when t == typeof(Vector4) => true,
            Type t when t == typeof(Quaternion) => true,
            _ => false,
        };
    }

    /// <summary>
    /// Serializes a primitive array
    /// </summary>
    /// <param name="array">The array to serialize</param>
    /// <param name="containedType">The contained type of the array</param>
    /// <returns>The serialized bytes</returns>
    public static byte[] SerializeUnmanagedArray(Array array)
    {
        if (array.GetType().GetElementType() == typeof(bool))
        {
            bool[] boolArray = (bool[])array;

            return boolArray.Select(x => (byte)(x ? 1 : 0)).ToArray();
        }

        if (!TypeCache.TryGetUnmanagedArraySerializer(array.GetType().GetElementType(), out var serializer))
        {
            return null;
        }

        return serializer.SerializeArray(array);
    }

    /// <summary>
    /// Deserializes a buffer of bytes into a primitive array
    /// </summary>
    /// <param name="buffer">The buffer</param>
    /// <param name="target">The target array</param>
    public static void DeserializeUnmanagedArray(byte[] buffer, Array target)
    {
        if (target.GetType().GetElementType() == typeof(bool))
        {
            if (buffer.Length != target.Length)
            {
                return;
            }

            for (var i = 0; i < buffer.Length; i++)
            {
                target.SetValue(buffer[i] == 1, i);
            }

            return;
        }

        if (!TypeCache.TryGetUnmanagedArraySerializer(target.GetType().GetElementType(), out var serializer))
        {
            return;
        }

        serializer.DeserializeArray(buffer, target);
    }

    /// <summary>
    /// Serializes a primitive enumerable
    /// </summary>
    /// <param name="list">The array to serialize</param>
    /// <param name="elementType">The element type</param>
    /// <returns>The serialized bytes</returns>
    public static byte[] SerializeUnmanagedList(IList list, Type elementType)
    {
        if (elementType == typeof(bool))
        {
            var boolArray = new List<byte>();

            foreach (bool value in list)
            {
                boolArray.Add((byte)(value ? 1 : 0));
            }

            return [.. boolArray];
        }

        if (!TypeCache.TryGetUnmanagedArraySerializer(elementType, out var serializer))
        {
            return null;
        }

        return serializer.SerializeList(list);
    }

    private static bool HandleTypeSerializersSerialization(object value, StapleSerializerFieldContext field, StapleSerializationMode mode)
    {
        foreach (var s in TypeSerializers)
        {
            if (s.HandlesType(field.FieldType))
            {
                var o = mode != StapleSerializationMode.Binary ? s.SerializeJsonField(value, field.instance.GetType(), field.FieldType, mode) :
                    s.SerializeField(value, field.instance.GetType(), field.FieldType, mode);

                if (o != null)
                {
                    field.SetValue(value.GetType().ToString(), o, false, default);

                    return true;
                }
            }
        }

        return false;
    }

    private static bool HandleArraySerialization(object value, StapleSerializerFieldContext field, StapleSerializationMode mode)
    {
        if (!field.FieldType.IsArray || !IsValidType(field.FieldType.GetElementType()))
        {
            return false;
        }

        var array = (Array)value;

        var elementType = field.FieldType.GetElementType();

        if (elementType.GetInterface(typeof(IGuidAsset).FullName) != null ||
            elementType == typeof(IGuidAsset))
        {
            var assetList = new List<string>();

            foreach (var item in array)
            {
                if (item is IGuidAsset asset)
                {
                    //Normalize the asset path in case the guid is actually a path
                    assetList.Add(AssetSerialization.GetAssetPathFromCache(asset.Guid.Guid));
                }
                else
                {
                    assetList.Add(null);
                }
            }

            field.SetValue(field.FieldType.ToString(), assetList.ToArray(), false, default);
        }
        else if (elementType == typeof(string))
        {
            field.SetValue(field.FieldType.ToString(), array, false, default);
        }
        else if (IsSerializableAsUnmanagedArray(elementType))
        {
            if (field.GetCustomAttribute<SerializeOptimizedAttribute>() is SerializeOptimizedAttribute optimization)
            {
                var buffer = SerializeUnmanagedArray(array);

                if (buffer != null)
                {
                    var encoded = EncodeOptimizedSerialization(buffer, optimization.flags);

                    field.SetValue(field.FieldType.ToString(), encoded, true, optimization.flags);
                }
            }
            else if (elementType.IsPrimitive)
            {
                field.SetValue(field.FieldType.ToString(), value, false, default);
            }
            else
            {
                try
                {
                    var newList = new List<object>();

                    foreach (var item in array)
                    {
                        try
                        {
                            var container = SerializeContainer(item, mode);

                            newList.Add(container);
                        }
                        catch (Exception e)
                        {
                            Log.Debug($"[{LogTag}] Failed to serialize a {elementType.ToString()} element: {e}");
                        }
                    }

                    field.SetValue(field.FieldType.ToString(), newList, false, default);
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to serialize a {elementType} array: {e}");
                }
            }
        }
        else if (elementType.GetCustomAttribute<SerializableAttribute>() != null)
        {
            try
            {
                var newList = new List<object>();

                foreach (var item in array)
                {
                    try
                    {
                        var container = SerializeContainer(item, mode);

                        newList.Add(container);
                    }
                    catch (Exception e)
                    {
                        Log.Debug($"[{LogTag}] Failed to serialize a {elementType.ToString()} element: {e}");
                    }
                }

                field.SetValue(field.FieldType.ToString(), newList, false, default);
            }
            catch (Exception e)
            {
                Log.Debug($"[{LogTag}] Failed to serialize a {elementType} list: {e}");
            }
        }
        else if (elementType.IsEnum)
        {
            if (elementType.GetCustomAttribute<FlagsAttribute>() != null)
            {
                var newList = new List<long>();

                foreach (var item in array)
                {
                    newList.Add((long)item);
                }

                field.SetValue(field.FieldType.ToString(), newList, false, default);
            }
            else
            {
                var newList = new List<string>();

                foreach (var item in array)
                {
                    newList.Add(item.ToString());
                }

                field.SetValue(field.FieldType.ToString(), newList, false, default);
            }
        }
        else
        {
            foreach (var s in TypeSerializers)
            {
                if (s.HandlesType(elementType))
                {
                    var newList = new List<object>();

                    foreach (var item in array)
                    {
                        var o = mode != StapleSerializationMode.Binary ? s.SerializeJsonField(item, field.instance.GetType(), elementType, mode) :
                            s.SerializeField(item, field.instance.GetType(), elementType, mode);

                        if (o != null)
                        {
                            newList.Add(o);
                        }
                    }

                    field.SetValue(field.FieldType.ToString(), newList, false, default);

                    break;
                }
            }
        }

        return true;
    }

    private static bool HandleGenericSerialization(object value, StapleSerializerFieldContext field, StapleSerializationMode mode)
    {
        if (!field.FieldType.IsGenericType)
        {
            return false;
        }

        if (field.FieldType.GetGenericTypeDefinition() == typeof(List<>))
        {
            var listType = field.FieldType.GetGenericArguments()[0];

            if(listType is null)
            {
                return false;
            }

            if (listType.GetInterface(typeof(IGuidAsset).FullName) != null ||
                listType == typeof(IGuidAsset))
            {
                var newList = new List<string>();

                var inList = (IList)value;

                foreach (var item in inList)
                {
                    if (item is IGuidAsset g)
                    {
                        //Normalize the asset path in case the guid is actually a path
                        newList.Add(AssetSerialization.GetAssetPathFromCache(g.Guid.Guid));
                    }
                    else
                    {
                        newList.Add(null);
                    }
                }

                field.SetValue(field.FieldType.ToString(), newList, false, default);
            }
            else if (listType == typeof(string))
            {
                field.SetValue(field.FieldType.ToString(), value, false, default);
            }
            else if (IsSerializableAsUnmanagedArray(listType))
            {
                if (field.GetCustomAttribute<SerializeOptimizedAttribute>() is SerializeOptimizedAttribute optimization)
                {
                    var list = (IList)value;

                    var buffer = SerializeUnmanagedList(list, listType);

                    if (buffer != null)
                    {
                        var encoded = EncodeOptimizedSerialization(buffer, optimization.flags);

                        field.SetValue(field.FieldType.ToString(), encoded, true, optimization.flags);
                    }
                }
                else
                {
                    field.SetValue(field.FieldType.ToString(), value, false, default);
                }
            }
            else if (listType.GetCustomAttribute<SerializableAttribute>() != null)
            {
                try
                {
                    var newList = new List<object>();

                    var inList = (IList)value;

                    foreach (var item in inList)
                    {
                        try
                        {
                            var container = SerializeContainer(item, mode);

                            if (container != null)
                            {
                                if (mode == StapleSerializationMode.Scene)
                                {
                                    newList.Add(container.ToRawContainer());
                                }
                                else
                                {
                                    newList.Add(container);
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            Log.Debug($"[{LogTag}] Failed to deserialize a {listType.ToString()} list element: {e}");
                        }
                    }

                    field.SetValue(field.FieldType.ToString(), newList, false, default);
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to deserialize a {listType.ToString()} list: {e}");
                }
            }
            else if (listType.IsEnum)
            {
                if (listType.GetCustomAttribute<FlagsAttribute>() != null)
                {
                    var newList = new List<long>();

                    var inList = (IList)value;

                    foreach (var item in inList)
                    {
                        newList.Add((long)item);
                    }

                    field.SetValue(field.FieldType.ToString(), newList, false, default);
                }
                else
                {
                    var newList = new List<string>();

                    var inList = (IList)value;

                    foreach (var item in inList)
                    {
                        newList.Add(item.ToString());
                    }

                    field.SetValue(field.FieldType.ToString(), newList, false, default);
                }
            }

            return true;
        }

        return false;
    }

    private static bool HandleSerializableSerialization(object value, StapleSerializerFieldContext field, StapleSerializationMode mode)
    {
        if(IsDirectParameter(value.GetType()) ||
            field.FieldType.GetCustomAttribute<SerializableAttribute>() == null)
        {
            return false;
        }

        //Need to describe the item
        try
        {
            var innerContainer = SerializeContainer(value, mode);

            if (innerContainer == null)
            {
                return false;
            }

            if (mode == StapleSerializationMode.Scene)
            {
                field.SetValue(field.FieldType.ToString(), innerContainer.ToRawContainer(), false, default);
            }
            else
            {
                field.SetValue(field.FieldType.ToString(), innerContainer, false, default);
            }

            return true;
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to deserialize a {field.FieldType.ToString()} container: {e}");
        }

        return false;
    }

    private static void SerializeGeneric(StapleSerializerFieldContext field, StapleSerializationMode mode)
    {
        if(!field.IsValid)
        {
            return;
        }

        var value = field.GetValue();

        if(value is null)
        {
            return;
        }

        if(HandleTypeSerializersSerialization(value, field, mode))
        {
            return;
        }

        if(HandleArraySerialization(value, field, mode))
        {
            return;
        }

        if(HandleGenericSerialization(value, field, mode))
        {
            return;
        }

        if(HandleSerializableSerialization(value, field, mode))
        {
            return;
        }

        field.SetValue(value.GetType().ToString(), value, false, default);
    }

    private static bool TryDeserializeGuidAsset(Type valueType, Type fieldType, StapleSerializerField fieldInfo, out object asset)
    {
        if (valueType.GetInterface(typeof(IGuidAsset).FullName) == null &&
            valueType != typeof(IGuidAsset))
        {
            asset = default;

            return false;
        }

        string v = null;

        if (fieldInfo.value is string str)
        {
            v = str;
        }
        else if (fieldInfo.value is JsonElement element && element.ValueKind == JsonValueKind.String)
        {
            v = element.GetString();
        }

        if (v is string guid)
        {
            asset = AssetSerialization.GetGuidAsset(valueType, guid);

            if (asset is null || (asset.GetType() != fieldType && asset.GetType().GetInterface(fieldType.FullName) == null))
            {
                return false;
            }

            return true;
        }

        asset = default;

        return false;
    }

    private static bool TryDeserializeJsonObject(Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializationMode mode,
        out object result)
    {
        if (fieldInfo.value is not JsonElement jsonElement ||
            GetJsonValue(type, fieldType, jsonElement, mode) is not object jsonObject ||
            (fieldType != jsonObject.GetType() ||
            !jsonObject.GetType().IsAssignableTo(fieldType)))
        {
            result = default;

            return false;
        }

        result = jsonObject;

        return true;
    }

    private static bool TryDeserializePrimitive(Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializationMode mode,
        out object result)
    {
        if (!fieldType.IsPrimitive)
        {
            result = default;

            return false;
        }

        if (fieldInfo.value is JsonElement element)
        {
            var o = GetJsonValue(type, fieldType, element, mode);

            result = o;

            return result is not null;
        }

        result = Convert.ChangeType(fieldInfo.value, fieldType);

        return result is not null;
    }

    private static bool TryDeserializeTypeSerializers(Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializationMode mode,
        out object result)
    {
        foreach (var s in TypeSerializers)
        {
            if (!s.HandlesType(fieldType))
            {
                continue;
            }

            result = fieldInfo.value is JsonElement element ? s.DeserializeJsonField(type, fieldType, fieldInfo, element, mode) :
                s.DeserializeField(type, fieldType, fieldInfo, mode);

            return result is not null;
        }

        result = default;

        return false;
    }

    private static bool TryDeserializeSerializable(Type fieldType, StapleSerializerField fieldInfo, StapleSerializationMode mode, out object result)
    {
        if (IsDirectParameter(fieldType.GetType()) ||
            fieldType.GetCustomAttribute<SerializableAttribute>() == null)
        {
            result = default;

            return false;
        }

        {
            if (fieldInfo.value is Dictionary<object, object> pairs &&
                pairs.TryGetValue(nameof(SerializableStapleAssetContainer.typeName), out var t) &&
                t is string typeName &&
                pairs.TryGetValue(nameof(SerializableStapleAssetContainer.fields), out var p) &&
                p is Dictionary<object, object> fields)
            {
                try
                {
                    var decodedContainer = DecodeContainer(typeName, fields);

                    var value = DeserializeContainer(decodedContainer, mode);

                    result = value;

                    return result is not null;
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to deserialize a container of type {typeName}: {e}");

                    result = default;

                    return false;
                }
            }
        }

        {
            if (fieldInfo.value is JsonElement element &&
                element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty(nameof(SerializableStapleAssetContainer.typeName), out var typeNameProperty) &&
                typeNameProperty.ValueKind == JsonValueKind.String &&
                typeNameProperty.GetString() is string typeName &&
                element.TryGetProperty(nameof(SerializableStapleAssetContainer.fields), out var fieldsProperty) &&
                fieldsProperty.ValueKind == JsonValueKind.Object)
            {
                //TODO

                result = default;

                return false;
            }
        }

        result = default;

        return false;
    }

    internal static bool TryDeserializeOptimizedByteArray(Type fieldType, Type elementType, object sourceValue, StapleSerializerFieldContext field,
        out object result)
    {
        if(field.GetCustomAttribute<SerializeOptimizedAttribute>() is not SerializeOptimizedAttribute opts)
        {
            result = default;

            return false;
        }

        byte[] bytes = null;
        
        if (sourceValue is byte[] encoded)
        {
            try
            {
                bytes = DecodeOptimizedSerialization(encoded, opts.flags);
            }
            catch (Exception e)
            {
                Log.Debug($"[{LogTag}] Failed to deserialize {field.Name}: {e}");
            }
        }
        else if (sourceValue is string hexString)
        {
            try
            {
                bytes = DecodeOptimizedSerialization(hexString, opts.flags);
            }
            catch (Exception e)
            {
                Log.Debug($"[{LogTag}] Failed to deserialize {field.Name}: {e}");
            }
        }

        if(bytes is null)
        {
            result = default;

            return false;
        }

        Array newValue;

        if (IsSerializableAsUnmanagedArray(elementType) && elementType != typeof(bool))
        {
            var size = TypeCache.SizeOf(elementType.ToString());

            newValue = TypeCache.CreateArray(elementType.ToString(), bytes.Length / size);
        }
        else
        {
            newValue = TypeCache.CreateArray(elementType.ToString(), bytes.Length);
        }

        if (newValue is null)
        {
            result = default;

            return false;
        }

        DeserializeUnmanagedArray(bytes, newValue);

        result = newValue;

        return true;
    }

    internal static bool TryDeserializeRawArray(Type fieldType, Type elementType, object sourceValue, StapleSerializerFieldContext field, 
        StapleSerializationMode mode, out object result)
    {
        if(sourceValue is not Array array)
        {
            result = default;

            return false;
        }

        try
        {
            Array newValue;

            if (sourceValue is not string[] &&
                fieldType.GetElementType().IsPrimitive &&
                fieldType.GetElementType() != typeof(bool))
            {
                var size = TypeCache.SizeOf(elementType.ToString());

                newValue = TypeCache.CreateArray(elementType.ToString(), array.Length / size);
            }
            else
            {
                newValue = TypeCache.CreateArray(elementType.ToString(), array.Length);
            }

            if (newValue is null)
            {
                result = default;

                return false;
            }

            void DecodeArrayData(object[] arrayData)
            {
                for (var i = 0; i < arrayData.Length; i++)
                {
                    if (arrayData[i] is Dictionary<object, object> content)
                    {
                        if (content.TryGetValue(nameof(SerializableStapleAssetContainer.typeName), out var atn) &&
                            atn is string arrayTypeName &&
                            content.TryGetValue(nameof(SerializableStapleAssetContainer.fields), out var ap) &&
                            ap is Dictionary<object, object> arrayParameters)
                        {
                            try
                            {
                                var c = DecodeContainer(arrayTypeName, arrayParameters);

                                var itemValue = DeserializeContainer(c, mode);

                                if (itemValue != null)
                                {
                                    newValue.SetValue(itemValue, i);
                                }
                            }
                            catch (Exception e)
                            {
                                Log.Debug($"[{LogTag}] Failed to deserialize an item of type {arrayTypeName}: {e}");
                            }
                        }
                    }
                    else if (arrayData[i] is StapleSerializerContainer container)
                    {
                        try
                        {
                            var itemValue = DeserializeContainer(container, mode);

                            if (itemValue != null)
                            {
                                newValue.SetValue(itemValue, i);
                            }
                        }
                        catch (Exception e)
                        {
                            Log.Debug($"[{LogTag}] Failed to deserialize an item of type {container.typeName}: {e}");
                        }
                    }
                }
            }

            if (elementType.GetInterface(typeof(IGuidAsset).FullName) != null ||
                elementType == typeof(IGuidAsset))
            {
                for (var i = 0; i < array.Length; i++)
                {
                    if (array.GetValue(i) is string guid)
                    {
                        var asset = AssetSerialization.GetGuidAsset(elementType, guid);

                        newValue.SetValue(asset, i);
                    }
                }
            }
            else if (elementType == typeof(string))
            {
                for (var i = 0; i < array.Length; i++)
                {
                    newValue.SetValue(array.GetValue(i), i);
                }
            }
            else if (IsSerializableAsUnmanagedArray(elementType))
            {
                if (array is byte[] buffer)
                {
                    DeserializeUnmanagedArray(buffer, newValue);
                }
                else if (array is object[] arrayData)
                {
                    DecodeArrayData(arrayData);
                }
            }
            else if (elementType.GetCustomAttribute<SerializableAttribute>() != null &&
                array is object[] arrayData)
            {
                newValue = TypeCache.CreateArray(elementType.ToString(), arrayData.Length);

                if (newValue is not null)
                {
                    DecodeArrayData(arrayData);
                }
            }

            result = newValue;

            return true;
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to deserialize {field.Name}: {e}");
        }

        result = default;

        return false;
    }

    internal static bool TryDeserializeSerializableArray(Type fieldType, Type elementType, object sourceValue,
        StapleSerializerFieldContext field, StapleSerializerField fieldInfo, StapleSerializationMode mode, out object result)
    {
        if (fieldType.GetElementType().GetCustomAttribute<SerializableAttribute>() == null ||
            fieldInfo.value is not List<SerializableStapleAssetContainer> containers)
        {
            result = default;

            return false;
        }

        try
        {
            var newValue = TypeCache.CreateArray(fieldType.GetElementType().ToString(), containers.Count);

            if (newValue is null)
            {
                result = default;

                return false;
            }

            for (var i = 0; i < containers.Count; i++)
            {
                try
                {
                    var itemValue = DeserializeContainer(containers[i].ToSerializerContainer(), mode);

                    if (itemValue != null)
                    {
                        newValue.SetValue(itemValue, i);
                    }
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to decode an item for {fieldType.GetElementType().ToString()}: {e}");
                }
            }

            result = newValue;

            return true;
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to deserialize {field.Name}: {e}");
        }

        result = default;

        return false;
    }

    internal static bool TryDeserializeArray(Type type, Type fieldType, StapleSerializerFieldContext field,
        StapleSerializerField fieldInfo, StapleSerializationMode mode, out object result)
    {
        if (!fieldType.IsArray || !IsValidType(fieldType.GetElementType()))
        {
            result = default;

            return false;
        }

        var elementType = fieldType.GetElementType();

        var sourceValue = GetArrayValue(fieldInfo, type, (t) => field.GetCustomAttribute(t) != null, mode);

        if(sourceValue is null)
        {
            result = default;

            return false;
        }

        if(TryDeserializeOptimizedByteArray(fieldType, elementType, sourceValue, field, out var optimized))
        {
            result = optimized;

            return true;
        }

        if(TryDeserializeRawArray(fieldType, elementType, sourceValue, field, mode, out var rawArray))
        {
            result = rawArray;

            return true;
        }

        if(TryDeserializeSerializableArray(fieldType, elementType, sourceValue, field, fieldInfo, mode, out var serializable))
        {
            result = serializable;

            return true;
        }

        result = default;

        return false;
    }

    internal static bool DeserializeObjectList(object sourceValue, IList list, Type elementType, StapleSerializationMode mode)
    {
        if(sourceValue is not object[] array)
        {
            return false;
        }

        var isGuidAsset = elementType.GetInterface(typeof(IGuidAsset).FullName) != null;
        var isSerializable = elementType.GetCustomAttribute<SerializableAttribute>() != null;

        foreach (var item in array)
        {
            if (item == null)
            {
                list.Add(null);
            }
            else if (item.GetType().IsAssignableTo(elementType) ||
                IsSerializableAsUnmanagedArray(elementType))
            {
                list.Add(item);
            }
            else if (isGuidAsset)
            {
                if (item is string guid)
                {
                    var v = AssetSerialization.GetGuidAsset(elementType, guid);

                    if (v != null)
                    {
                        list.Add(v);
                    }
                }
                else
                {
                    list.Add(null);
                }
            }
            else if (isSerializable)
            {
                try
                {
                    string innerTypeName = null;
                    Dictionary<object, object> parameters = null;

                    if (mode == StapleSerializationMode.Scene)
                    {
                        if (item is Dictionary<object, object> contents)
                        {
                            innerTypeName = elementType.ToString();

                            parameters = [];

                            foreach (var pair in contents)
                            {
                                if (pair.Key is string key)
                                {
                                    var elementField = elementType.GetField(key, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                                    if (elementField == null)
                                    {
                                        continue;
                                    }

                                    parameters.Add(key,
                                        new Dictionary<object, object>()
                                        {
                                            { nameof(StapleSerializerContainer.typeName), elementField.FieldType.ToString() },
                                            { nameof(StapleSerializerField.value), pair.Value },
                                        });
                                }
                            }
                        }
                    }
                    else if (item is Dictionary<object, object> itemData &&
                        itemData.Count == 2 &&
                        itemData.ContainsKey(nameof(StapleSerializerContainer.typeName)) &&
                        itemData.ContainsKey(nameof(StapleSerializerContainer.fields)) &&
                        itemData[nameof(StapleSerializerContainer.typeName)] is string typeName &&
                        itemData[nameof(StapleSerializerContainer.fields)] is Dictionary<object, object> fields)
                    {
                        innerTypeName = typeName;
                        parameters = fields;
                    }
                    else if(item is StapleSerializerContainer container)
                    {
                        var itemInstance = DeserializeContainer(container, mode);

                        if (itemInstance != null)
                        {
                            list.Add(itemInstance);
                        }

                        continue;
                    }

                    if (innerTypeName != null && parameters != null)
                    {
                        var itemContainer = new SerializableStapleAssetContainer()
                        {
                            typeName = innerTypeName,
                        };

                        var containerParameters = new Dictionary<string, SerializableStapleAssetParameter>();

                        foreach (var containerPair in parameters)
                        {
                            string containerKey = null;
                            string parameterTypeName = null;
                            object parameterValue = null;
                            var encoded = false;
                            var compress = false;
                            var useBase64 = false;

                            if (containerPair.Key is string key &&
                                containerPair.Value is Dictionary<object, object> containerData &&
                                containerData.TryGetValue(nameof(StapleSerializerContainer.typeName), out var t) &&
                                t is string typeName &&
                                containerData.TryGetValue(nameof(StapleSerializerField.value), out var value))
                            {
                                containerKey = key;
                                parameterTypeName = typeName;

                                if (value is byte[] &&
                                    containerData.TryGetValue(nameof(StapleSerializerField.encoded), out var encodedObject) &&
                                    containerData.TryGetValue(nameof(StapleSerializerField.compress), out var compressObject) &&
                                    containerData.TryGetValue(nameof(StapleSerializerField.useBase64), out var useBase64Object) &&
                                    encodedObject is bool encodedValue &&
                                    compressObject is bool compressValue &&
                                    useBase64Object is bool useBase64Value)
                                {
                                    parameterValue = value;
                                    encoded = encodedValue;
                                    compress = compressValue;
                                    useBase64 = useBase64Value;
                                }
                                else
                                {
                                    parameterValue = value;
                                }
                            }

                            if (containerKey != null &&
                                parameterTypeName != null &&
                                parameterValue != null)
                            {
                                var tempParameter = new SerializableStapleAssetParameter()
                                {
                                    typeName = parameterTypeName,
                                    value = parameterValue,
                                    encoded = encoded,
                                    compress = compress,
                                    useBase64 = useBase64,
                                };

                                containerParameters.Add(containerKey, tempParameter);
                            }
                        }

                        itemContainer.fields = containerParameters;

                        var itemInstance = DeserializeContainer(itemContainer.ToSerializerContainer(), mode);

                        if (itemInstance != null)
                        {
                            list.Add(itemInstance);
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to deserialize a {elementType}: {e}");

                    return false;
                }
            }
            else
            {
                try
                {
                    var value = Convert.ChangeType(item, elementType.GenericTypeArguments[0]);

                    list.Add(value);
                }
                catch (Exception e)
                {
                    Log.Debug($"[{LogTag}] Failed to deserialize a {elementType.GenericTypeArguments[0]}: {e}");

                    return false;
                }
            }
        }

        return true;
    }

    internal static bool TryDeserializeGeneric(Type type, Type fieldType, StapleSerializerFieldContext field,
        StapleSerializerField fieldInfo, StapleSerializationMode mode, out object result)
    {
        if (!fieldType.IsGenericType)
        {
            result = default;

            return false;
        }

        if (fieldType.GetGenericTypeDefinition() == typeof(List<>))
        {
            var elementType = fieldType.GenericTypeArguments[0];

            if (!IsValidType(elementType))
            {
                result = default;

                return false;
            }

            IList list = (IList)ObjectCreation.CreateObject(fieldType);

            if (list == null)
            {
                result = default;

                return false;
            }

            var sourceValue = GetArrayValue(fieldInfo, type, (t) => field.GetCustomAttribute(t) != null, mode);

            if(DeserializeObjectList(sourceValue, list, elementType, mode))
            {
                result = list;

                return true;
            }

            if(TryDeserializeOptimizedByteArray(fieldType, elementType, sourceValue, field, out var byteArray) &&
                byteArray is Array localArray)
            {
                foreach(var element in localArray)
                {
                    list.Add(element);
                }

                result = list;

                return true;
            }

            result = default;

            return false;
        }

        result = default;

        return false;
    }

    private static object DeserializeGeneric(StapleSerializerFieldContext field, StapleSerializerField fieldInfo, StapleSerializationMode mode)
    {
        var type = field.instance.GetType();

        try
        {
            var valueType = TypeCache.GetType(fieldInfo.typeName);
            var fieldType = field.FieldType;

            if (valueType == null ||
                field == null ||
                fieldInfo.value == null ||
                ((field.GetCustomAttribute<SerializeInEditorAttribute>() != null ||
                fieldType.GetCustomAttribute<SerializeInEditorAttribute>() != null) && !Platform.IsEditor) ||
                (fieldType.ToString() != fieldInfo.typeName && valueType.GetInterface(fieldType.FullName) == null))
            {
                return null;
            }

            if (fieldInfo.value.GetType().IsAssignableTo(fieldType))
            {
                return fieldInfo.value;
            }
            
            if (TryDeserializeGuidAsset(valueType, fieldType, fieldInfo, out var asset))
            {
                return asset;
            }

            if(TryDeserializeJsonObject(type, fieldType, fieldInfo, mode, out var jsonObject))
            {
                return jsonObject;
            }

            if(TryDeserializePrimitive(type, fieldType, fieldInfo, mode, out var primitive))
            {
                return primitive;
            }

            if(TryDeserializeTypeSerializers(type, fieldType, fieldInfo, mode, out var typeSerialized))
            {
                return typeSerialized;
            }

            if(TryDeserializeSerializable(fieldType, fieldInfo, mode, out var serializable))
            {
                return serializable;
            }

            if(TryDeserializeArray(type, fieldType, field, fieldInfo, mode, out var array))
            {
                return array;
            }

            if(TryDeserializeGeneric(type, fieldType, field, fieldInfo, mode, out var generic))
            {
                return generic;
            }

            if (fieldType == typeof(SerializableStapleAssetContainer) &&
                field.GetValue(fieldInfo.value) is SerializableStapleAssetContainer innerContainer)
            {
                var value = DeserializeContainer(innerContainer.ToSerializerContainer(), mode);

                return value;
            }

            var v = fieldInfo.value is JsonElement element ? GetJsonValue(type, fieldType, element, mode) : fieldInfo.value;

            if (fieldType.IsEnum && v is string str)
            {
                if (Enum.TryParse(fieldType, str, true, out var enumValue))
                {
                    return enumValue;
                }

                return null;
            }

            return v;
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to deserialize field {field.Name} for {type}: {e}");

            return null;
        }
    }

    /// <summary>
    /// Serializes an object into an asset container
    /// </summary>
    /// <param name="instance">The object instance we're handling</param>
    /// <param name="mode">The serialization mode we want to use</param>
    /// <returns>The container, or null</returns>
    public static StapleSerializerContainer SerializeContainer(object instance, StapleSerializationMode mode)
    {
        if (instance == null || instance.GetType().IsNestedFamORAssem ||
            (instance.GetType().GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor))
        {
            return null;
        }

        var outValue = new StapleSerializerContainer()
        {
            typeName = instance.GetType().ToString(),
        };

        var context = new StapleSerializerContext(() => instance,
            (field, typeName, value, encoded, flags) => outValue.fields.Add(field.Name, new()
            {
                typeName = typeName,
                value = value,
                encoded = encoded,
                compress = flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.Compress),
                useBase64 = flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.UseBase64),
            }),
            (field, typeName, value, encoded, flags) => outValue.fields.Add(field.Name, new()
            {
                typeName = typeName,
                value = value,
                encoded = encoded,
                compress = flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.Compress),
                useBase64 = flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.UseBase64),
            }));

        var fields = instance.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        foreach (var field in fields)
        {
            if (field.IsFamilyOrAssembly ||
                field.FieldType.IsNestedFamORAssem ||
                field.FieldType.IsNestedAssembly)
            {
                continue;
            }

            SerializeGeneric(new(instance, field, context), mode);
        }

        var properties = instance.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        foreach (var property in properties)
        {
            if (property.PropertyType.IsNestedFamORAssem ||
                property.PropertyType.IsNestedAssembly)
            {
                continue;
            }

            SerializeGeneric(new(instance, property, context), mode);
        }

        return outValue;
    }

    private static object GetArrayValue(StapleSerializerField fieldInfo, Type type, Func<Type, bool> hasAttribute, StapleSerializationMode mode)
    {
        var condensed = fieldInfo.value is JsonElement jsonElement ?
            GetJsonArray(type, TypeCache.GetType(fieldInfo.typeName), jsonElement, mode) : fieldInfo.value;

        var optimized = hasAttribute(typeof(SerializeOptimizedAttribute));

        object sourceValue = optimized && condensed is string s ? s :
            optimized && condensed is byte[] b ? b :
            condensed is object[] a ? a : condensed is List<string> l ? l : null;

        if (sourceValue is List<string> stringList)
        {
            var sourceArray = new object[stringList.Count];

            for (var i = 0; i < stringList.Count; i++)
            {
                sourceArray[i] = stringList[i];
            }

            return sourceArray;
        }

        if(sourceValue == null)
        {
            if (condensed is IList condensedList)
            {
                var sourceArray = new object[condensedList.Count];

                for (var i = 0; i < condensedList.Count; i++)
                {
                    sourceArray[i] = condensedList[i];
                }

                return sourceArray;
            }
            else if(condensed is Array array)
            {
                return array;
            }
        }

        return sourceValue;
    }

    private static object[] GetJsonArray(Type type, Type fieldType, JsonElement element, StapleSerializationMode mode)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var elementType = fieldType.IsArray ? fieldType.GetElementType() :
            fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>) ? fieldType.GetGenericArguments()[0] : null;

        if (elementType == null)
        {
            return null;
        }

        var array = new object[element.GetArrayLength()];

        for (var i = 0; i < element.GetArrayLength(); i++)
        {
            var o = GetJsonValue(type, elementType, element[i], mode);

            if (o != null)
            {
                array.SetValue(o, i);
            }
        }

        return array;
    }

    private static object GetJsonValue(Type type, Type fieldType, JsonElement element, StapleSerializationMode mode)
    {
        foreach (var s in TypeSerializers)
        {
            if (s.HandlesType(fieldType))
            {
                return s.DeserializeJsonField(type, fieldType, null, element, mode);
            }
        }

        if (!IsDirectParameter(fieldType) &&
            fieldType.GetCustomAttribute<SerializableAttribute>() != null &&
            element.ValueKind == JsonValueKind.Object)
        {
            var container = new StapleSerializerContainer()
            {
                typeName = fieldType.ToString(),
            };

            var fields = new Dictionary<string, StapleSerializerField>();

            foreach (var p in element.EnumerateObject())
            {
                var localField = fieldType.GetField(p.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (localField == null)
                {
                    continue;
                }

                fields.Add(p.Name, new()
                {
                    typeName = localField.FieldType.ToString(),
                    value = p.Value,
                });
            }

            container.fields = fields;

            return DeserializeContainer(container, mode);
        }

        return null;
    }

    /// <summary>
    /// Deserializes a container into an object instance
    /// </summary>
    /// <param name="container">The container to deserialize</param>
    /// <param name="mode">The serialization mode we want to use</param>
    /// <param name="instance">The existing object instance, if any</param>
    /// <returns>the object instance, or null</returns>
    public static object DeserializeContainer(StapleSerializerContainer container, StapleSerializationMode mode, object instance = null)
    {
        var type = TypeCache.GetType(container.typeName);

        if (type == null ||
            (type.GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor))
        {
            return null;
        }

        try
        {
            instance ??= ObjectCreation.CreateObject(type);

            if (instance is null)
            {
                return null;
            }

            foreach (var pair in container.fields)
            {
                bool TryDeserializeField()
                {
                    try
                    {
                        var field = type.GetField(pair.Key, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                        if (field is null)
                        {
                            return false;
                        }

                        var value = DeserializeGeneric(new(instance, field, null), pair.Value, mode);

                        if (field.FieldType == typeof(Entity) && value is int i)
                        {
                            var localEntity = Scene.FindEntity(i);

                            if (localEntity.IsValid)
                            {
                                field.SetValue(instance, localEntity);
                            }

                            return true;
                        }

                        if (value is null || !value.GetType().IsAssignableTo(field.FieldType))
                        {
                            return false;
                        }

                        field.SetValue(instance, value);

                        return true;
                    }
                    catch (Exception e)
                    {
                        Log.Debug($"[{LogTag}] Failed to deserialize field {pair.Key} for {container.typeName}: {e}");

                        return false;
                    }
                }

                if (!TryDeserializeField())
                {
                    try
                    {
                        var property = type.GetProperty(pair.Key, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                        if (property is null)
                        {
                            continue;
                        }

                        var value = DeserializeGeneric(new(instance, property, null), pair.Value, mode);

                        if (property.PropertyType == typeof(Entity) && value is int i)
                        {
                            var localEntity = Scene.FindEntity(i);

                            if (localEntity.IsValid)
                            {
                                property.SetValue(instance, localEntity);
                            }

                            continue;
                        }

                        if (value is null || !value.GetType().IsAssignableTo(property.PropertyType))
                        {
                            continue;
                        }

                        property.SetValue(instance, value);
                    }
                    catch (Exception e)
                    {
                        Log.Debug($"[{LogTag}] Failed to deserialize field {pair.Key} for {container.typeName}: {e}");
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to deserialize instance for {type.ToString()}: {e}");

            return null;
        }

        return instance;
    }

    public static StapleSerializerContainer DecodeContainer(string typeName, Dictionary<object, object> parameters)
    {
        var decodedContainer = new StapleSerializerContainer()
        {
            typeName = typeName,
        };

        foreach (var paramPair in parameters)
        {
            if (paramPair.Key is string parameterName && paramPair.Value is Dictionary<object, object> v &&
                v.TryGetValue(nameof(SerializableStapleAssetContainer.typeName), out var t) &&
                t is string tName)
            {
                var localType = TypeCache.GetType(tName);

                if (localType == null ||
                    (localType.GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor))
                {
                    continue;
                }

                if (v.TryGetValue(nameof(SerializableStapleAssetContainer.fields), out var p) &&
                    p is Dictionary<object, object> pDictionary)
                {
                    var container = DecodeContainer(tName, pDictionary);

                    if (container != null)
                    {
                        decodedContainer.fields.Add(parameterName, new()
                        {
                            typeName = tName,
                            value = container,
                        });
                    }
                }
                else if (v.TryGetValue(nameof(SerializableStapleAssetParameter.value), out var value))
                {
                    decodedContainer.fields.Add(parameterName, new()
                    {
                        typeName = tName,
                        value = value,
                    });
                }
            }
        }

        return decodedContainer;
    }

    /// <summary>
    /// Attempts to serialize an object into a SerializableStapleAsset
    /// </summary>
    /// <param name="instance">The object's instance</param>
    /// <param name="mode">The serialization mode we want to use</param>
    /// <returns>The SerializableStapleAsset, or null</returns>
    public static SerializableStapleAsset SerializeAssetObject(object instance, StapleSerializationMode mode)
    {
        if (instance == null)
        {
            return default;
        }

        try
        {
            var container = SerializeContainer(instance, mode)?.ToSerializableContainer(mode);

            if (container == null)
            {
                return default;
            }

            var outValue = new SerializableStapleAsset()
            {
                typeName = instance.GetType().ToString(),
                parameters = container.fields,
            };

            return outValue;
        }
        catch (Exception e)
        {
            Log.Debug($"[{LogTag}] Failed to serialize {instance.GetType().ToString()}: {e}");

            return default;
        }
    }

    /// <summary>
    /// Deserializes an asset into an object instance
    /// </summary>
    /// <param name="asset">The asset data</param>
    /// <param name="mode">The serialization mode we want to use</param>
    /// <returns>The instance, or null</returns>
    public static object DeserializeAssetObject(SerializableStapleAsset asset, StapleSerializationMode mode)
    {
        if (asset == null)
        {
            return null;
        }

        var innerContainer = asset.ToSerializerContainer(out var guid);

        var instance = DeserializeContainer(innerContainer, mode);

        if (instance is IGuidAsset guidAsset)
        {
            guidAsset.Guid.Guid = guid;
        }

        return instance;
    }

    /// <summary>
    /// Encodes a buffer with the options from <see cref="SerializeOptimizedAttribute"/>
    /// </summary>
    /// <param name="buffer">The buffer to handle</param>
    /// <param name="flags">The optimization flags</param>
    /// <returns>The encoded string</returns>
    internal static string EncodeOptimizedSerialization(byte[] buffer, SerializeOptimizedAttribute.OptionFlags flags)
    {
        if (flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.Compress))
        {
            buffer = CompressBuffer(buffer);
        }

        if (flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.UseBase64))
        {
            return Convert.ToBase64String(buffer);
        }

        return Convert.ToHexString(buffer);
    }

    /// <summary>
    /// Compresses a buffer with <see cref="ZstandardEncoder"/>
    /// </summary>
    /// <param name="buffer">The buffer</param>
    /// <returns>The compressed buffer</returns>
    internal static byte[] CompressBuffer(byte[] buffer)
    {
        var maxSize = ZstandardEncoder.GetMaxCompressedLength(buffer.Length);

        var temp = new byte[maxSize];

        if (ZstandardEncoder.TryCompress(buffer.AsSpan(), temp.AsSpan(), out var written))
        {
            buffer = new byte[written];

            temp.AsSpan(0, written).CopyTo(buffer.AsSpan());
        }

        return buffer;
    }

    /// <summary>
    /// Decodes a buffer with the options from <see cref="SerializeOptimizedAttribute"/>
    /// </summary>
    /// <param name="hexString">The encoded string</param>
    /// <param name="flags">The optimization flags</param>
    /// <returns>The decoded buffer</returns>
    internal static byte[] DecodeOptimizedSerialization(string hexString, SerializeOptimizedAttribute.OptionFlags flags)
    {
        byte[] bytes;

        if (flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.UseBase64))
        {
            bytes = Convert.FromBase64String(hexString);
        }
        else
        {
            try
            {
                bytes = Convert.FromHexString(hexString);
            }
            catch(Exception)
            {
                try
                {
                    bytes = Convert.FromBase64String(hexString);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        if (bytes != null)
        {
            return DecodeOptimizedSerialization(bytes, flags);
        }

        return bytes;
    }

    /// <summary>
    /// Decodes a buffer with the options from <see cref="SerializeOptimizedAttribute"/>
    /// </summary>
    /// <param name="encoded">The encoded bytes</param>
    /// <param name="flags">The optimization flags</param>
    /// <returns>The decoded buffer</returns>
    internal static byte[] DecodeOptimizedSerialization(byte[] encoded, SerializeOptimizedAttribute.OptionFlags flags)
    {
        if (flags.HasFlag(SerializeOptimizedAttribute.OptionFlags.Compress))
        {
            if (ZstandardDecoder.TryGetMaxDecompressedLength(encoded.AsSpan(), out var read))
            {
                var temp = new byte[read];

                if (ZstandardDecoder.TryDecompress(encoded.AsSpan(), temp.AsSpan(), out var written))
                {
                    encoded = new byte[written];

                    temp.AsSpan(0, written).CopyTo(encoded.AsSpan());
                }
            }
        }

        return encoded;
    }
}
