using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.SDKEditor.BuildChecks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>Which meshes and textures the Builder says cost a world memory it could save.</summary>
    public class MeshAndTextureMemoryChecksTests
    {
        const string Folder = "Assets/__MemoryChecksTests";
        Scene _scene;

        [SetUp]
        public void SetUp()
        {
            Directory.CreateDirectory(Folder);
            _scene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_scene);
            AssetDatabase.DeleteAsset(Folder);
        }

        // 13.7 MB of 12-byte vertices and 4-byte indices.
        Mesh SavedMesh(string name, int vertexCount = 900_000)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = new Vector3[vertexCount];
            mesh.triangles = Enumerable.Range(0, (14_400_000 - vertexCount * 12) / 4 / 3 * 3).Select(i => i % vertexCount).ToArray();
            AssetDatabase.CreateAsset(mesh, $"{Folder}/{name}.asset");
            return mesh;
        }

        GameObject Show(Mesh mesh)
        {
            var go = new GameObject(mesh.name);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        List<BuildCheckIssue> Run(BuildCheck check, BuildTarget target = BuildTarget.Android)
        {
            var issues = new List<BuildCheckIssue>();
            using (var context = BuildCheckContext.ForScene(_scene, new[] { target }, $"{Folder}/Test.unity"))
                check.Run(context, issues);
            return issues;
        }

        [Test]
        public void ReadableMesh_IsNamedWithItsSize_AndTheFixTurnsItOff()
        {
            var mesh = SavedMesh("Rock");
            Show(mesh);
            var issue = Run(new ReadableMeshesCheck()).Single();
            StringAssert.Contains("13.7 MB", issue.Title);
            StringAssert.StartsWith("Rock, 13.7 MB", issue.Targets.Single().Label);
            Assert.AreEqual(0, Run(new ReadableMeshesCheck(), BuildTarget.StandaloneWindows).Count, "PC has the memory");

            Assert.IsTrue(ReadableMeshesCheck.TurnOff(new[] { mesh }));
            AssetDatabase.ImportAsset($"{Folder}/Rock.asset", ImportAssetOptions.ForceUpdate);
            StringAssert.Contains("m_IsReadable: 0", File.ReadAllText($"{Folder}/Rock.asset"));
            Assert.AreEqual(0, Run(new ReadableMeshesCheck()).Count);
        }

        [Test]
        public void MeshesSomethingMayRead_AreLeftOut()
        {
            LogAssert.ignoreFailingMessages = true; // PhysX can't cook these empty shapes
            Show(SavedMesh("Floor")).AddComponent<MeshCollider>();
            var other = SavedMesh("ColliderOnly");
            var collider = new GameObject("collider");
            SceneManager.MoveGameObjectToScene(collider, _scene);
            collider.AddComponent<MeshCollider>().sharedMesh = other;
            var particles = new GameObject("particles");
            SceneManager.MoveGameObjectToScene(particles, _scene);
            var shape = particles.AddComponent<ParticleSystem>().shape;
            shape.shapeType = ParticleSystemShapeType.Mesh;
            shape.mesh = SavedMesh("Emitter");
            Show(SavedMesh("Scripted")).AddComponent<UnityEngine.EventSystems.EventTrigger>();
            Assert.AreEqual(0, Run(new ReadableMeshesCheck()).Count);
        }

        [Test]
        public void MeshShownOnlyByStaticObjects_IsLeftOut()
        {
            var mesh = SavedMesh("Wall", 60_000);
            GameObjectUtility.SetStaticEditorFlags(Show(mesh), StaticEditorFlags.BatchingStatic);
            Assert.AreEqual(0, Run(new ReadableMeshesCheck()).Count, "it ships inside the combined mesh");
            Show(mesh);
            Assert.AreEqual(1, Run(new ReadableMeshesCheck()).Count, "one copy that moves ships it too");
        }

        [Test]
        public void TextureSavedAsAnAsset_IsFoundWithItsSize()
        {
            var texture = new Texture2D(1122, 2048, TextureFormat.RGBAHalf, false) { name = "Rig" };
            AssetDatabase.CreateAsset(texture, $"{Folder}/Rig.asset");
            var material = new Material(Shader.Find("Unlit/Texture")) { mainTexture = texture };
            AssetDatabase.CreateAsset(material, $"{Folder}/Rig.mat");
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            var issue = Run(new AndroidTexturesCheck()).Single();
            StringAssert.Contains("17.5 MB", issue.Title);
            StringAssert.EndsWith("Rig.asset", issue.Targets.Single().Label);
        }
    }
}
