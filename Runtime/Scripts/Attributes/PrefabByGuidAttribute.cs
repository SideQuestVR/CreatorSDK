using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Draws a string field as a prefab picker and stores the prefab's asset GUID. The scene then holds no reference
    /// to the prefab, so a world build doesn't pull it in. Inspector only.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class PrefabByGuidAttribute : PropertyAttribute
    {
    }
}
