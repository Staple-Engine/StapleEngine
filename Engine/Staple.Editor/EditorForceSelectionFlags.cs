using System;

namespace Staple.Editor;

[Flags]
public enum EditorForceSelectionFlags
{
    None = 0,
    HideGizmos = (1 << 0),
    HideTransformHandles = (1 << 1),
}
