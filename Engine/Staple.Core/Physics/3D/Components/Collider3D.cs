using System.Numerics;

namespace Staple;

[AbstractComponent]
public partial class Collider3D : VersionableComponent
{
    /// <summary>
    /// The position of the collider in local space
    /// </summary>
    public partial Vector3 position { get; set; }

    /// <summary>
    /// The rotation of the collider in local space
    /// </summary>
    public partial Quaternion rotation { get; set; }

    public Collider3D()
    {
        rotation = Quaternion.Identity;
    }
}
