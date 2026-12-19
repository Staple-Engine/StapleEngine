#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace Staple.Internal;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
public interface IStapleGeneratedTypeSerializer
{
}

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
public interface IStapleGeneratedTypeSerializer<T> : IStapleGeneratedTypeSerializer
{
    void DeserializeField(Type type, Type fieldType, ref T value, StapleSerializerField fieldInfo, StapleSerializerSettings settings);

    void DeserializeJsonField(Type type, Type fieldType, ref T value, StapleSerializerField fieldInfo, JsonElement element, StapleSerializerSettings settings);

    object? SerializeField(object instance, Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializerSettings settings);

    object? SerializeJsonField(object instance, Type type, Type fieldType, StapleSerializerField fieldInfo, StapleSerializerSettings settings);
}
