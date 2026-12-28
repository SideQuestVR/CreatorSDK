using System;
using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>
    /// Deprecated, and does nothing: it only passes the flow on. A player's size is one of the world's settings now
    /// (Player Scale on a BS Settings component), so that the world's owner can keep it on altvr.app like the others.
    /// Kept so that graphs which hold it still load.
    /// </summary>
    [UnitTitle("Set Player Height (deprecated)")]
    [UnitShortTitle("Set Player Height")]
    [UnitCategory("BS\\Player")]
    [Obsolete("Does nothing. Set Player Scale on a BS Settings component instead.")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetPlayerHeight : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput metres;

        static bool warned;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[SceneSettings] The Set Player Height node is deprecated and does nothing. Set Player Scale on a BS Settings component instead.");
                }
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            metres = ValueInput("Metres", 1.75f);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
