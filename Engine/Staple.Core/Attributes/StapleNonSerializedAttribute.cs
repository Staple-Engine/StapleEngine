using System;

namespace Staple;

/// <summary>
/// Similar to <see cref="System.NonSerializedAttribute"/>, but applies to fields and properties
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public class StapleNonSerializedAttribute : Attribute
{
}
