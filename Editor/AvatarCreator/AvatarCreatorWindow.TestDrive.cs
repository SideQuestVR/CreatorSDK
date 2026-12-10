using System.Collections.Generic;
using System.Linq;
using BS.Security;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    public sealed partial class AvatarCreatorWindow
    {
        void DriveChanged() => rootVisualElement.schedule.Execute(Refresh);

        /// <summary>The Save step's test drive: the saved avatar on the real player in Play mode, and the network it is seen over.</summary>
        void TestDriveControls()
        {
            Heading("Test drive");
            Text("Play mode with this avatar on the real player: walk, run, jump, sit, grab, and in a headset your own hands. " +
                 "Beside you stands another player's copy, as they get it over the network.");
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 6 } };
            var desktop = new Button(() => AvatarTestDrive.Start(SavedPrefab, vr: false)) { text = "▶ Play in 2D", style = { flexGrow = 1 } };
            var vr = new Button(() => AvatarTestDrive.Start(SavedPrefab, vr: true)) { text = "▶ Play in VR", style = { flexGrow = 1 } };
            Primary(desktop);
            Primary(vr);
            buttons.Add(desktop);
            buttons.Add(vr);
            page.Add(buttons);
            if (AvatarTestDrive.Driving)
                page.Add(new Button(AvatarTestDrive.Stop) { text = "■ Stop the test drive" });
            if (AvatarTestDrive.Problem != null)
                page.Add(new Label(AvatarTestDrive.Problem) { style = { color = Yellow, whiteSpace = WhiteSpace.Normal, marginBottom = 6 } });

            var net = AvatarTestDrive.Net;
            var others = new Toggle("Another player's copy") { value = net.Others };
            others.RegisterValueChangedCallback(e => { net.Others = e.newValue; AvatarTestDrive.NetChanged(); Refresh(); });
            page.Add(others);
            if (!net.Others) return;
            var levels = new List<SafetyLevel> { SafetyLevel.FullTrust, SafetyLevel.Balanced, SafetyLevel.Safe };
            var labels = levels.Select(l => ObjectNames.NicifyVariableName(l.ToString())).ToList();
            var level = new PopupField<string>("Their level", labels, Mathf.Max(0, levels.IndexOf(net.Level)));
            level.RegisterValueChangedCallback(e => { net.Level = levels[labels.IndexOf(e.newValue)]; AvatarTestDrive.NetChanged(); Refresh(); });
            page.Add(level);
            page.Add(Slider("Latency (ms)", 0, 500, net.LatencyMs, v => net.LatencyMs = v));
            page.Add(Slider("Jitter (ms)", 0, 200, net.JitterMs, v => net.JitterMs = v));
            page.Add(Slider("Packet loss (%)", 0, 50, Mathf.RoundToInt(net.LossPercent), v => net.LossPercent = v));
            page.Add(Slider("Sends a second", 5, 60, net.SendRate, v => net.SendRate = v));
            foreach (var note in AvatarTestDrive.OthersNotes) Text("• " + note);
            Text($"They get {AppOnlyPreview.SyncedBones.Length} body and finger bones per send and show them " +
                 $"{AppOnlyPreview.RemoteDelay * 1000f:0} ms behind what has arrived. The copy stands 1.4 m to your right.");
        }

        static SliderInt Slider(string label, int low, int high, int value, System.Action<int> set)
        {
            var slider = new SliderInt(label, low, high) { value = value, showInputField = true };
            slider.RegisterValueChangedCallback(e => { set(e.newValue); AvatarTestDrive.NetChanged(); });
            return slider;
        }
    }
}
