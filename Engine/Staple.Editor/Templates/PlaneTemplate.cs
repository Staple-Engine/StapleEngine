namespace Staple.Editor.Templates;

public class PlaneTemplate : IEntityTemplate
{
    public string Name { get; set; } = "Plane";

    public Entity Create()
    {
        return Entity.CreatePrimitive(Name, EntityPrimitiveType.Plane);
    }
}
