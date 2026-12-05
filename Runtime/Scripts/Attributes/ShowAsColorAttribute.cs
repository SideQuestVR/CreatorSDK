using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Draws a hex colour string ("#RRGGBB" or "#RRGGBBAA") as a colour picker in the Inspector. Inspector only: the
    /// field is still a string, and JS still sees the hex text.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class ShowAsColorAttribute : PropertyAttribute
    {
    }
}
