using System.Collections.Generic;
using System.Linq;
using BS.Security;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    public sealed partial class AvatarCreatorView
    {
        void DriveChanged() => Later(Refresh);

        /// <summary>The Save step's test drive: the saved avatar on the real player in Play mode, and the network it is seen over.</summary>
        void TestDriveControls()
        {
            Heading("Test drive");
            Help("Play mode with this avatar on the real player: walk, run, jump, sit, grab, and in a headset your own hands. " +
                 "Beside you stands another player's copy, as they get it over the network.");
            var play = new Button(() => AvatarTestDrive.Start(SavedPrefab))
            {
                text = "▶ Play",
                tooltip = "In VR when a headset is connected (SteamVR, Link), else in 2D.",
                style = { height = 28, marginBottom = 6 },
            };
            Primary(play);
            page.Add(play);
            if (AvatarTestDrive.Driving)
                page.Add(new Button(AvatarTestDrive.Stop) { text = "■ Stop the test drive" });
            if (AvatarTestDrive.Problem != null)
                page.Add(new Label(AvatarTestDrive.Problem) { style = { color = Yellow, whiteSpace = WhiteSpace.Normal, marginBottom = 6 } });

            var net = AvatarTestDrive.Net;
            var others = new Toggle("Remote copy") { value = net.Others, tooltip = "Another player's view of you: it plays every move on the spot, 1.4 m to your right, so you can walk round it." };
            others.RegisterValueChangedCallback(e => { net.Others = e.newValue; AvatarTestDrive.NetChanged(); Refresh(); });
            page.Add(others);
            foreach (var note in AvatarTestDrive.OthersNotes) Text("• " + note);
        }
    }
}
