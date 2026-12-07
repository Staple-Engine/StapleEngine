using System.Text.Json.Serialization;

namespace Staple;

[JsonConverter(typeof(JsonStringEnumConverter<FogType>))]
public enum FogType
{
    None,
    Linear,
    Exponential,
    ExponentialSquare,
}
