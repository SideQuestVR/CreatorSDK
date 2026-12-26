namespace BS
{
    // The numbers travel on the wire (APICommands.SHOW_GIZMO, GIZMO_DRAG): append only.

    /// <summary>What the handles of <see cref="BSScene.ShowGizmo"/> do.</summary>
    public enum GizmoMode
    {
        Move = 0,
        Rotate = 1,
        Scale = 2,
    }

    /// <summary>Which way the handles point: along the world's axes or the object's own. Scaling is always along its own.</summary>
    public enum GizmoSpace
    {
        World = 0,
        Local = 1,
    }

    /// <summary>Where the handles sit, and what the object turns and scales about.</summary>
    public enum GizmoPivot
    {
        /// <summary>The object's own origin.</summary>
        Pivot = 0,
        /// <summary>The middle of what is drawn of it and its children.</summary>
        Center = 1,
    }
}
