using System;
using System.Numerics;

namespace Staple;

public partial class HeightMapCollider3D : Collider3D
{
    [StapleNonSerialized]
    public partial float[] heights { get; set; }
    public partial Vector3 offset { get; set; }
    public partial Vector3 scale { get; set; }

    public HeightMapCollider3D()
    {
        scale = Vector3.One;
    }
}
