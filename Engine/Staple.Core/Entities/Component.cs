using System;
using System.Diagnostics.CodeAnalysis;

namespace Staple;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[AbstractComponent]
public class Component
{
    public bool Enabled
    {
        get;

        set
        {
            field = value;

            World.Current?.ReportChangedComponent(this);
        }
    }

    [StapleNonSerialized]
    public Entity Entity { get; internal set; }

    [StapleNonSerialized]
    public Transform Transform { get; internal set; }
}
