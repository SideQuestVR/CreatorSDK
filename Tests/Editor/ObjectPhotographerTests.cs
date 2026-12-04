using System.Linq;
using BS.SDKEditor.Objects;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS.SDKEditor.Tests
{
    /// <summary>The Inventory Builder's pictures: the object is in them, the right way up, and the open scene is as it was.</summary>
    public class ObjectPhotographerTests
    {
        GameObject _subject;
        Material _red;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (GraphicsSettings.currentRenderPipeline == null || shader == null) Assert.Ignore("Needs the Universal Render Pipeline.");
            _red = new Material(shader);
            _red.SetColor("_BaseColor", Color.red);
            _subject = new GameObject("Subject");
            _subject.SetActive(false);
        }

        [TearDown]
        public void TearDown()
        {
            if (_subject != null) Object.DestroyImmediate(_subject);
            if (_red != null) Object.DestroyImmediate(_red);
        }

        void AddCube(Vector3 position, Vector3 scale)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(_subject.transform, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            cube.GetComponent<Renderer>().sharedMaterial = _red;
        }

        static bool IsRed(Color color) => color.r > color.g + 0.3f && color.r > color.b + 0.3f;

        static int RedIn(Texture2D texture, int fromY, int toY)
        {
            var pixels = texture.GetPixels(0, fromY, texture.width, toY - fromY);
            return pixels.Count(IsRed);
        }

        [Test]
        public void Take_PhotographsFromEveryView_AndLeavesTheSceneAlone()
        {
            AddCube(new Vector3(100f, 3f, -20f), Vector3.one * 0.01f);
            var ambient = RenderSettings.ambientSkyColor;
            var fog = RenderSettings.fog;
            var scenes = EditorSceneManager.previewSceneCount;
            var async = ShaderUtil.allowAsyncCompilation;

            var pictures = ObjectPhotographer.Take(_subject, ObjectView.Hero(ObjectView.HeroYaw), ObjectView.Front, ObjectView.Side, ObjectView.Back);

            try
            {
                CollectionAssert.AreEqual(new[] { "Main", "Front", "Side", "Back" }, pictures.Select(picture => picture.Name).ToArray());
                foreach (var picture in pictures)
                {
                    Assert.IsFalse(picture.Blank, picture.Name);
                    Assert.AreEqual(ObjectPhotographer.PictureSize, picture.Texture.width);
                    Assert.IsTrue(IsRed(picture.Texture.GetPixel(256, 256)), picture.Name + ": a tiny object far from the origin fills the middle");
                    Assert.IsFalse(IsRed(picture.Texture.GetPixel(4, 4)), picture.Name + ": and not the corners");
                    Assert.Greater(picture.Png.Length, 1000);
                }
            }
            finally
            {
                foreach (var picture in pictures) picture.Dispose();
            }
            Assert.AreEqual(ambient, RenderSettings.ambientSkyColor);
            Assert.AreEqual(fog, RenderSettings.fog);
            Assert.AreEqual(scenes, EditorSceneManager.previewSceneCount);
            Assert.AreEqual(async, ShaderUtil.allowAsyncCompilation);
            Assert.IsFalse(_subject.activeSelf, "the prefab itself is never switched on");
        }

        [Test]
        public void Take_IsTheRightWayUp()
        {
            // Wide at the foot, thin above.
            AddCube(new Vector3(0f, 0.15f, 0f), new Vector3(1f, 0.3f, 1f));
            AddCube(new Vector3(0f, 0.65f, 0f), new Vector3(0.1f, 0.7f, 0.1f));

            var picture = ObjectPhotographer.Take(_subject, ObjectView.Front)[0];

            var lower = RedIn(picture.Texture, 0, 256);
            var upper = RedIn(picture.Texture, 256, 512);
            picture.Dispose();
            Assert.Greater(lower, upper * 2);
        }

        [Test]
        public void Take_WithNothingToSee_SaysSo()
        {
            _subject.AddComponent<BoxCollider>();

            var picture = ObjectPhotographer.Take(_subject, ObjectView.Front)[0];

            Assert.IsTrue(picture.Blank);
            picture.Dispose();
        }
    }
}
