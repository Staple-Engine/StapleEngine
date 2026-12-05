namespace Staple;

public class VersionableComponent : Component
{
    [StapleNonSerialized]
    public ulong Version
    {
        get;

        set
        {
            field = value;

            World.Current?.ReportChangedComponent(this);
        }
    }
}
