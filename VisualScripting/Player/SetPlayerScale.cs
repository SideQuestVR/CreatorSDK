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
    [UnitTitle("Set Player Scale (deprecated)")]
    [UnitShortTitle("Set Player Scale")]
    [UnitCategory("BS\\Player")]
    [Obsolete("Does nothing. Set Player Scale on a BS Settings component instead.")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetPlayerScale : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput scale;

        static bool warned;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[SceneSettings] The Set Player Scale node is deprecated and does nothing. Set Player Scale on a BS Settings component instead.");
                }
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            scale = ValueInput("Scale", 1f);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
