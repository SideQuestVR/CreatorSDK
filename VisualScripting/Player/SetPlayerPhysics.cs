using Unity.VisualScripting;
using UnityEngine;
using BS;

namespace BS.VisualScripting
{
    /// <summary>
    /// Sets one setting on a BS Player Physics component, by its key (Settings > Every Setting in the docs): a number
    /// from Value, or a switch from On. The component's other settings stay as they are. It changes the local player
    /// while the component is enabled, in worlds whose settings let scripts change physics.
    /// </summary>
    [UnitTitle("Set Player Physics")]
    [UnitShortTitle("Set Player Physics")]
    [UnitCategory("BS\\Player\\Physics")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetPlayerPhysics : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;
        [DoNotSerialize] public ValueInput target;
        [DoNotSerialize] public ValueInput key;
        [DoNotSerialize] public ValueInput value;
        [DoNotSerialize] public ValueInput on;
        [DoNotSerialize] public ValueOutput taken;

        bool _taken;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                var physics = flow.GetValue<BSPlayerPhysics>(target);
                string name = flow.GetValue<string>(key);
                _taken = false;
                if (physics != null && BSPhysicsSetting.TryGet(name, out var setting))
                    _taken = physics.SetOne(name, setting.IsSwitch ? (object)flow.GetValue<bool>(on) : flow.GetValue<float>(value));
                else if (physics != null)
                    Debug.LogWarning($"[PlayerPhysics] Set Player Physics: \"{name}\" isn't a setting that can change in play.");
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            target = ValueInput<BSPlayerPhysics>("Player Physics", null).NullMeansSelf();
            key = ValueInput("Key", "physics_gravity");
            value = ValueInput("Value", 0f);
            on = ValueInput("On", true);
            taken = ValueOutput("Taken", _ => _taken);
            Succession(inputTrigger, outputTrigger);
            Requirement(target, inputTrigger);
        }
    }

    /// <summary>Takes one setting off a BS Player Physics component: the value under it is back.</summary>
    [UnitTitle("Clear Player Physics")]
    [UnitShortTitle("Clear Player Physics")]
    [UnitCategory("BS\\Player\\Physics")]
    [TypeIcon(typeof(BSObjectId))]
    public class ClearPlayerPhysics : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;
        [DoNotSerialize] public ValueInput target;
        [DoNotSerialize] public ValueInput key;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                var physics = flow.GetValue<BSPlayerPhysics>(target);
                if (physics != null) physics.ClearOne(flow.GetValue<string>(key));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            target = ValueInput<BSPlayerPhysics>("Player Physics", null).NullMeansSelf();
            key = ValueInput("Key", "physics_gravity");
            Succession(inputTrigger, outputTrigger);
            Requirement(target, inputTrigger);
        }
    }
}
