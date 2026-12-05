namespace Staple;

/// <summary>
/// Represents a 3D mesh collider
/// </summary>
public partial class MeshCollider3D : Collider3D
{
    /// <summary>
    /// The mesh for the collider.
    /// </summary>
    /// <remarks>Must be readable and be a triangle mesh</remarks>
    public partial Mesh mesh { get; set; }
}
