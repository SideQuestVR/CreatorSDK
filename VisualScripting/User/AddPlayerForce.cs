using Unity.VisualScripting;
using BS;
using UnityEngine;

namespace BS.VisualScripting
{
    [UnitTitle("Add Force To Player")]
    [UnitShortTitle("Add Player Force")]
    [UnitCategory("BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class AddPlayerForce : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput force;

        [DoNotSerialize]
        public ValueInput forceMode;

        static BSSceneSettings _warnedFor;

        static void ForceRefused()
        {
            var settings = BSScene.Instance().settings;
            if (_warnedFor == settings) return;
            _warnedFor = settings;
            Debug.LogWarning("[WorldSettings] Add Player Force did nothing: " + BSScene.NeedsAnyScript + ".");
        }

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                var _force = flow.GetValue<Vector3>(force);
                var _forceMode = flow.GetValue<ForceMode>(forceMode);
                var scene = BSScene.Instance();
                // altvr.app's "Scripts may change physics": pushes need Any script.
                if (scene.ScriptsMayChangePhysics) scene.events.OnAddPlayerForce?.Invoke(_force, _forceMode);
                else ForceRefused();

                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            force = ValueInput("Force", Vector3.zero);
            forceMode = ValueInput("Mode", ForceMode.Force);
        }
    }
}
