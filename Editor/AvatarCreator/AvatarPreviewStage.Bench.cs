using UnityEditor;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>What the test bench needs: fixed time steps, pictures without a window, and the parts it measures.</summary>
    internal sealed partial class AvatarPreviewStage
    {
        /// <summary>Jiggle stays off (the bench measures FlexaBody alone).</summary>
        internal bool NoJiggle;
        /// <summary>When set, the camera looks at this point from <see cref="FocusDistance"/>.</summary>
        internal Vector3? FocusPoint;
        internal float FocusDistance = 0.5f;

        internal GameObject Instance => instance;
        internal Animator Animator => animator;
        internal FlexaPreview Flexa => flexa;
        internal HandGesturePoses HandPosesOf => handPoses;

        /// <summary>One frame of <paramref name="dt"/> seconds, as the editor's update would run it.</summary>
        internal void Step(float dt)
        {
            lastTick = EditorApplication.timeSinceStartup - dt;
            Tick();
        }

        /// <summary>The view as a picture, <paramref name="width"/> × <paramref name="height"/> pixels.</summary>
        internal Texture2D Capture(int width, int height)
        {
            if (instance == null) return null;
            Aim();
            utility.BeginStaticPreview(new Rect(0, 0, width, height));
            DrawHighlight();
            utility.Render(true);
            return utility.EndStaticPreview();
        }
    }
}
