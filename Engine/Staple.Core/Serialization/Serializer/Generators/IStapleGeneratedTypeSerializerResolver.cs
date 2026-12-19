#nullable enable

namespace Staple.Internal;

public interface IStapleGeneratedTypeSerializerResolver
{
    IStapleGeneratedTypeSerializer<T>? GetSerializer<T>();
}
