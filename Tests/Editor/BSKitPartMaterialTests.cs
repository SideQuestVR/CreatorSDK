using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// A BSMaterial with a part: it goes on that part of the object's kit asset and nowhere else, several of them share
    /// an asset out, a part goes back to what it drew when its material leaves, and with no texture of its own the
    /// material keeps the part's. Also how a spawned asset is cut into parts (KitParts). Inactive objects, so Awake
    /// doesn't run; the spawned asset is put in place by hand, where a world's load would instantiate a prefab.
    /// </summary>
    public class BSKitPartMaterialTests
    {
        const string Scheme = "heldparttexture";

        sealed class HeldSource : IBSTextureSource
        {
            public readonly List<(string path, TaskCompletionSource<Texture2D> load)> Requests =
                new List<(string, TaskCompletionSource<Texture2D>)>();

            public string Scheme => BSKitPartMaterialTests.Scheme;

            public Task<Texture2D> Resolve(string path, bool linear, bool mipmaps, Action<Texture2D> preview)
            {
                var request = new TaskCompletionSource<Texture2D>();
                Requests.Add((path, request));
                return request.Task;
            }
        }

        static readonly FieldInfo ItemField = typeof(BSKitAsset).GetField("item", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo PartsField = typeof(BSKitAsset).GetField("parts", BindingFlags.Instance | BindingFlags.NonPublic);

        readonly List<Object> made = new List<Object>();
        HeldSource source;
        SynchronizationContext context;

        [SetUp]
        public void SetUp()
        {
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            source = new HeldSource();
            BSMaterial.RegisterTextureSource(source);
        }

        [TearDown]
        public void TearDown()
        {
            BSMaterial.UnregisterTextureSource(Scheme);
            SynchronizationContext.SetSynchronizationContext(context);
            foreach (var item in made) if (item != null) Object.DestroyImmediate(item);
            made.Clear();
        }

        // ------------------------------------------------------------------ building a kit asset by hand

        Texture2D Texture()
        {
            var texture = new Texture2D(1, 1);
            made.Add(texture);
            return texture;
        }

        /// <summary>A material as a kit piece has after its conversion: Unlit/Diffuse, its palette texture, a tint.</summary>
        Material KitMaterial(Texture2D texture = null, Color? colour = null)
        {
            var material = new Material(BSShaderResolver.Find("Unlit/Diffuse")) { name = "kit" };
            made.Add(material);
            material.SetTexture("_MainTex", texture ?? Texture());
            material.SetColor("_Color", colour ?? Color.white);
            return material;
        }

        static MeshRenderer Mesh(Transform parent, string name, params Material[] materials)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        /// <summary>An object with a kit asset component and no asset yet.</summary>
        BSKitAsset Node()
        {
            var node = new GameObject("node");
            node.SetActive(false);
            made.Add(node);
            return node.AddComponent<BSKitAsset>();
        }

        /// <summary>Puts <paramref name="asset"/> under the kit object as its spawned asset, as SpawnFrom does.</summary>
        static void Spawn(BSKitAsset kit, GameObject asset)
        {
            asset.transform.SetParent(kit.transform, false);
            ItemField.SetValue(kit, asset);
            PartsField.SetValue(kit, null);
            kit.ApplyPartMaterials();
        }

        GameObject Asset(string name = "Asset(Clone)")
        {
            var asset = new GameObject(name);
            made.Add(asset);
            return asset;
        }

        /// <summary>A part material on the kit object, set up once with every field, as a world's load does.</summary>
        BSMaterial Override(BSKitAsset kit, string part, Action<BSMaterial> set = null)
        {
            var material = kit.gameObject.AddComponent<BSMaterial>();
            material.part = part;
            // The material cache lasts as long as the domain: a look of its own for every test.
            material.cacheBust = Guid.NewGuid().ToString("N");
            set?.Invoke(material);
            material.ReSetup();
            return material;
        }

        static void Remove(BSMaterial material)
        {
            // An inactive object's components get no OnDestroy, so the part is given back by hand, as OnDestroy does.
            material.DestroyStuff();
            Object.DestroyImmediate(material);
        }

        static string[] Keys(IEnumerable<KitPart> parts) => parts.Select(p => p.Key).ToArray();

        // ------------------------------------------------------------------ the parts of an asset

        [Test]
        public void TheRootsMeshIsSlashAndAChildIsItsPath()
        {
            var asset = Asset();
            asset.AddComponent<MeshRenderer>().sharedMaterials = new[] { KitMaterial() };
            var door = new GameObject("Door");
            door.transform.SetParent(asset.transform, false);
            Mesh(door.transform, "Handle", KitMaterial());

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/", "/Door/Handle" }, Keys(parts));
            Assert.AreEqual("Asset", parts[0].Name, "the root's part is named after the asset, without (Clone)");
            Assert.AreEqual("Handle", parts[1].Name);
        }

        [Test]
        public void EachMaterialSlotIsAPart()
        {
            var asset = Asset();
            Mesh(asset.transform, "Car", KitMaterial(), KitMaterial(), KitMaterial());

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/Car", "/Car@1", "/Car@2" }, Keys(parts));
            Assert.AreEqual(new[] { 0, 1, 2 }, parts.Select(p => p.Slot).ToArray());
            Assert.IsTrue(parts.All(p => p.SlotCount == 3));
        }

        [Test]
        public void MeshesWithOneNameAreNumberedInOrder()
        {
            var asset = Asset();
            var first = Mesh(asset.transform, "Glass", KitMaterial());
            var second = Mesh(asset.transform, "Glass", KitMaterial(), KitMaterial());
            var third = Mesh(asset.transform, "Glass", KitMaterial());

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/Glass", "/Glass#2", "/Glass#2@1", "/Glass#3" }, Keys(parts));
            Assert.AreSame(first, parts[0].Renderers[0]);
            Assert.AreSame(second, parts[1].Renderers[0]);
            Assert.AreSame(third, parts[3].Renderers[0]);
        }

        [Test]
        public void TheLodLevelsOfAMeshAreOnePart()
        {
            var asset = Asset();
            var near = Mesh(asset.transform, "Tree_LOD0", KitMaterial(), KitMaterial());
            var far = Mesh(asset.transform, "Tree_LOD1", KitMaterial(), KitMaterial());
            var rock = Mesh(asset.transform, "Rock", KitMaterial());
            asset.AddComponent<LODGroup>().SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { near }),
                new LOD(0.1f, new Renderer[] { far }),
            });

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/Tree", "/Tree@1", "/Rock" }, Keys(parts));
            CollectionAssert.AreEqual(new Renderer[] { near, far }, parts[0].Renderers.ToArray());
            CollectionAssert.AreEqual(new Renderer[] { near, far }, parts[1].Renderers.ToArray());
            Assert.AreEqual("Tree", parts[0].Name);
        }

        [Test]
        public void TwoMeshesPerLodLevelPairUpInOrder()
        {
            var asset = Asset();
            var nearA = Mesh(asset.transform, "Leaf_LOD0", KitMaterial());
            var nearB = Mesh(asset.transform, "Leaf_LOD0", KitMaterial());
            var farA = Mesh(asset.transform, "Leaf_LOD1", KitMaterial());
            var farB = Mesh(asset.transform, "Leaf_LOD1", KitMaterial());
            asset.AddComponent<LODGroup>().SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { nearA, nearB }),
                new LOD(0.1f, new Renderer[] { farA, farB }),
            });

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/Leaf", "/Leaf#2" }, Keys(parts));
            CollectionAssert.AreEqual(new Renderer[] { nearA, farA }, parts[0].Renderers.ToArray());
            CollectionAssert.AreEqual(new Renderer[] { nearB, farB }, parts[1].Renderers.ToArray());
        }

        [Test]
        public void AnObjectThatIsOnlyTheLodLevelDropsOutOfThePath()
        {
            var asset = Asset();
            var level0 = new GameObject("LOD0");
            level0.transform.SetParent(asset.transform, false);
            var level1 = new GameObject("LOD1");
            level1.transform.SetParent(asset.transform, false);
            var near = Mesh(level0.transform, "Trunk", KitMaterial());
            var far = Mesh(level1.transform, "Trunk", KitMaterial());
            asset.AddComponent<LODGroup>().SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { near }),
                new LOD(0.1f, new Renderer[] { far }),
            });

            var parts = KitParts.Build(asset.transform);

            CollectionAssert.AreEqual(new[] { "/Trunk" }, Keys(parts));
            Assert.AreEqual(2, parts[0].Renderers.Count);
        }

        [TestCase("Tree_LOD0", "Tree")]
        [TestCase("Tree LOD12", "Tree")]
        [TestCase("Tree.lod2", "Tree")]
        [TestCase("Tree-Lod1", "Tree")]
        [TestCase("TreeLOD0", "Tree")]
        [TestCase("LOD0", "")]
        [TestCase("Explod3", "Explod3")]
        [TestCase("Tree_LOD", "Tree_LOD")]
        [TestCase("Tree_01", "Tree_01")]
        [TestCase("LOD0_Tree", "LOD0_Tree")]
        public void ANameLosesOnlyALodLevelAtItsEnd(string name, string expected)
        {
            Assert.AreEqual(expected, KitParts.WithoutLodSuffix(name));
        }

        [Test]
        public void AMeshOutsideAnyLodGroupKeepsItsName()
        {
            var asset = Asset();
            Mesh(asset.transform, "Pipe_LOD0", KitMaterial());

            CollectionAssert.AreEqual(new[] { "/Pipe_LOD0" }, Keys(KitParts.Build(asset.transform)));
        }

        [Test]
        public void OnlyMeshesAreParts()
        {
            var asset = Asset();
            Mesh(asset.transform, "Body", KitMaterial());
            var line = new GameObject("Trail");
            line.transform.SetParent(asset.transform, false);
            line.AddComponent<LineRenderer>().sharedMaterial = KitMaterial();
            var empty = new GameObject("NoSlots");
            empty.transform.SetParent(asset.transform, false);
            empty.AddComponent<MeshRenderer>().sharedMaterials = new Material[0];
            var skinned = new GameObject("Skin");
            skinned.transform.SetParent(asset.transform, false);
            skinned.AddComponent<SkinnedMeshRenderer>().sharedMaterials = new[] { KitMaterial() };

            CollectionAssert.AreEqual(new[] { "/Body", "/Skin" }, Keys(KitParts.Build(asset.transform)));
        }

        [Test]
        public void AKitAssetWithNothingSpawnedHasNoParts()
        {
            Assert.AreEqual(0, Node().Parts.Count);
        }

        // ------------------------------------------------------------------ a material on a part

        [Test]
        public void APartMaterialGoesOnItsPartAndNothingElse()
        {
            var kit = Node();
            var asset = Asset();
            var bodyOriginal = KitMaterial();
            var wheelOriginal = KitMaterial();
            var body = Mesh(asset.transform, "Body", bodyOriginal);
            var wheel = Mesh(asset.transform, "Wheel", wheelOriginal);
            Spawn(kit, asset);

            Override(kit, "/Wheel", m =>
            {
                m.shaderName = MobileShaders.Names[0];
                m.color = new Vector4(1f, 0f, 0f, 1f);
            });

            Assert.AreSame(bodyOriginal, body.sharedMaterial);
            Assert.AreNotSame(wheelOriginal, wheel.sharedMaterial);
            Assert.AreSame(MobileShaders.AppShader(MobileShaders.Names[0]), wheel.sharedMaterial.shader);
            Assert.IsNull(kit.GetComponent<MeshRenderer>(), "a part material makes the object no renderer of its own");
        }

        [Test]
        public void AMaterialOnASecondSlotLeavesTheFirst()
        {
            var kit = Node();
            var asset = Asset();
            var paint = KitMaterial();
            var glass = KitMaterial();
            var car = Mesh(asset.transform, "Car", paint, glass);
            Spawn(kit, asset);

            Override(kit, "/Car@1");

            Assert.AreSame(paint, car.sharedMaterials[0]);
            Assert.AreNotSame(glass, car.sharedMaterials[1]);
        }

        [Test]
        public void EachPartCanHaveItsOwnMaterial()
        {
            var kit = Node();
            var asset = Asset();
            var body = Mesh(asset.transform, "Body", KitMaterial());
            var car = Mesh(asset.transform, "Car", KitMaterial(), KitMaterial());
            Spawn(kit, asset);

            Override(kit, "/Body", m => m.color = new Vector4(1f, 0f, 0f, 1f));
            Override(kit, "/Car", m => m.color = new Vector4(0f, 1f, 0f, 1f));
            Override(kit, "/Car@1", m => m.color = new Vector4(0f, 0f, 1f, 1f));

            Assert.AreEqual(Color.red, body.sharedMaterial.GetColor("_Color"));
            Assert.AreEqual(Color.green, car.sharedMaterials[0].GetColor("_Color"));
            Assert.AreEqual(Color.blue, car.sharedMaterials[1].GetColor("_Color"));
        }

        [Test]
        public void AMaterialOnAPartCoversEveryLodLevel()
        {
            var kit = Node();
            var asset = Asset();
            var near = Mesh(asset.transform, "Tree_LOD0", KitMaterial());
            var far = Mesh(asset.transform, "Tree_LOD1", KitMaterial());
            asset.AddComponent<LODGroup>().SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { near }),
                new LOD(0.1f, new Renderer[] { far }),
            });
            Spawn(kit, asset);

            Override(kit, "/Tree", m => m.texture = BSMaterial.NoTexture);

            Assert.AreSame(near.sharedMaterial, far.sharedMaterial, "with nothing kept from either level, both draw one material");
            Assert.IsTrue(near.sharedMaterial.name != "kit");
        }

        [Test]
        public void StarCoversEveryPartAndANamedPartWinsWhicheverCameFirst()
        {
            var kit = Node();
            var asset = Asset();
            var body = Mesh(asset.transform, "Body", KitMaterial());
            var wheel = Mesh(asset.transform, "Wheel", KitMaterial());
            Spawn(kit, asset);

            var named = Override(kit, "/Wheel", m => m.color = new Vector4(0f, 1f, 0f, 1f));
            Override(kit, KitParts.All, m => m.color = new Vector4(1f, 0f, 0f, 1f));

            Assert.AreEqual(Color.red, body.sharedMaterial.GetColor("_Color"));
            Assert.AreEqual(Color.green, wheel.sharedMaterial.GetColor("_Color"), "the later * does not take a named part");

            Remove(named);
            Assert.AreEqual(Color.red, wheel.sharedMaterial.GetColor("_Color"), "with its own material gone the part falls to *");
        }

        [Test]
        public void OfTwoMaterialsOnOnePartTheLaterOneShows()
        {
            var kit = Node();
            var asset = Asset();
            var body = Mesh(asset.transform, "Body", KitMaterial());
            Spawn(kit, asset);

            Override(kit, "/Body", m => m.color = new Vector4(1f, 0f, 0f, 1f));
            var later = Override(kit, "/Body", m => m.color = new Vector4(0f, 0f, 1f, 1f));
            Assert.AreEqual(Color.blue, body.sharedMaterial.GetColor("_Color"));

            Remove(later);
            Assert.AreEqual(Color.red, body.sharedMaterial.GetColor("_Color"));
        }

        [Test]
        public void APartGoesBackToWhatItDrewWhenItsMaterialLeaves()
        {
            var kit = Node();
            var asset = Asset();
            var original = KitMaterial();
            var body = Mesh(asset.transform, "Body", original);
            Spawn(kit, asset);

            var material = Override(kit, "/Body");
            Assert.AreNotSame(original, body.sharedMaterial);

            Remove(material);

            Assert.AreSame(original, body.sharedMaterial);
            Assert.IsNotNull(body, "the part's renderer is the asset's and is never destroyed");
        }

        [Test]
        public void ChangingThePartMovesTheMaterial()
        {
            var kit = Node();
            var asset = Asset();
            var bodyOriginal = KitMaterial();
            var wheelOriginal = KitMaterial();
            var body = Mesh(asset.transform, "Body", bodyOriginal);
            var wheel = Mesh(asset.transform, "Wheel", wheelOriginal);
            Spawn(kit, asset);
            var material = Override(kit, "/Body");

            material.Part = "/Wheel";

            Assert.AreSame(bodyOriginal, body.sharedMaterial);
            Assert.AreNotSame(wheelOriginal, wheel.sharedMaterial);
        }

        [Test]
        public void APartThatIsNotThereIsNothing()
        {
            var kit = Node();
            var asset = Asset();
            var original = KitMaterial();
            var body = Mesh(asset.transform, "Body", original);
            Spawn(kit, asset);

            Override(kit, "/Bonnet");

            Assert.AreSame(original, body.sharedMaterial);
            Assert.IsNull(kit.GetComponent<MeshRenderer>());
        }

        [Test]
        public void AMaterialSetBeforeTheAssetSpawnsGoesOnWhenItDoes()
        {
            var kit = Node();
            Override(kit, "/Body", m => m.color = new Vector4(1f, 0f, 0f, 1f));

            var asset = Asset();
            var body = Mesh(asset.transform, "Body", KitMaterial());
            Spawn(kit, asset);

            Assert.AreEqual(Color.red, body.sharedMaterial.GetColor("_Color"));
        }

        [Test]
        public void ANewSpawnGetsTheMaterialsAgain()
        {
            var kit = Node();
            var first = Asset();
            Mesh(first.transform, "Body", KitMaterial());
            Spawn(kit, first);
            Override(kit, "/Body", m => m.color = new Vector4(1f, 0f, 0f, 1f));

            Object.DestroyImmediate(first);
            var second = Asset();
            var original = KitMaterial();
            var body = Mesh(second.transform, "Body", original);
            Spawn(kit, second);

            Assert.AreEqual(Color.red, body.sharedMaterial.GetColor("_Color"));
            Assert.AreSame(original, kit.Parts[0].Originals[0], "and the new asset's own material is what it would go back to");
        }

        [Test]
        public void WithNoKitAssetAPartMaterialGoesOnNothing()
        {
            var node = new GameObject("node");
            node.SetActive(false);
            made.Add(node);
            var material = node.AddComponent<BSMaterial>();
            material.part = "/Body";

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no kit asset"));
            material.ReSetup();

            Assert.IsNull(node.GetComponent<MeshRenderer>());
        }

        [Test]
        public void TakingThePartOffAMaterialGivesThePartBack()
        {
            var kit = Node();
            var asset = Asset();
            var original = KitMaterial();
            var body = Mesh(asset.transform, "Body", original);
            Spawn(kit, asset);
            var material = Override(kit, "/Body");

            material.Part = "";

            Assert.AreSame(original, body.sharedMaterial);
        }

        // ------------------------------------------------------------------ the part's own texture

        [Test]
        public void WithNoTextureOfItsOwnTheMaterialKeepsTheParts()
        {
            var kit = Node();
            var asset = Asset();
            var palette = Texture();
            var original = KitMaterial(palette);
            original.SetTextureScale("_MainTex", new Vector2(2f, 4f));
            original.SetTextureOffset("_MainTex", new Vector2(0.25f, 0.5f));
            var body = Mesh(asset.transform, "Body", original);
            Spawn(kit, asset);

            Override(kit, "/Body", m =>
            {
                m.shaderName = MobileShaders.Names[0];
                m.textureScale = 2f;
            });

            var drawn = body.sharedMaterial;
            Assert.AreSame(palette, drawn.GetTexture("_BaseMap"));
            Assert.AreEqual(new Vector2(4f, 8f), drawn.GetTextureScale("_BaseMap"), "the part's tiling, times the material's");
            Assert.AreEqual(new Vector2(0.25f, 0.5f), drawn.GetTextureOffset("_BaseMap"));
        }

        [Test]
        public void TheTextureNoneTakesThePartsTextureOff()
        {
            var kit = Node();
            var asset = Asset();
            var palette = Texture();
            var body = Mesh(asset.transform, "Body", KitMaterial(palette));
            Spawn(kit, asset);

            Override(kit, "/Body", m => m.texture = BSMaterial.NoTexture);

            Assert.AreNotSame(palette, body.sharedMaterial.GetTexture("_MainTex"));
            Assert.AreEqual(0, source.Requests.Count, "none is not an address to fetch");
        }

        [Test]
        public void ATextureOfItsOwnReplacesTheParts()
        {
            var kit = Node();
            var asset = Asset();
            var palette = Texture();
            var body = Mesh(asset.transform, "Body", KitMaterial(palette));
            Spawn(kit, asset);
            var picture = Texture();

            Override(kit, "/Body", m => m.texture = Scheme + ":bricks");
            source.Requests.Find(r => r.path == "bricks").load.SetResult(picture);

            Assert.AreSame(picture, body.sharedMaterial.GetTexture("_MainTex"));
        }

        [Test]
        public void PartsThatDrewOneMaterialShareTheirNewOne()
        {
            var kit = Node();
            var asset = Asset();
            var shared = KitMaterial();
            var other = KitMaterial();
            var a = Mesh(asset.transform, "A", shared);
            var b = Mesh(asset.transform, "B", shared);
            var c = Mesh(asset.transform, "C", other);
            Spawn(kit, asset);

            Override(kit, KitParts.All);

            Assert.AreSame(a.sharedMaterial, b.sharedMaterial);
            Assert.AreNotSame(a.sharedMaterial, c.sharedMaterial, "each keeps its own texture, so they cannot be one material");
            Assert.AreSame(shared.GetTexture("_MainTex"), a.sharedMaterial.GetTexture("_MainTex"));
            Assert.AreSame(other.GetTexture("_MainTex"), c.sharedMaterial.GetTexture("_MainTex"));
        }

        [Test]
        public void AMaterialWhoseTextureIsRefusedIsStillOneMaterialForThePartsOfAPass()
        {
            var kit = Node();
            var asset = Asset();
            var shared = KitMaterial();
            var a = Mesh(asset.transform, "A", shared);
            var b = Mesh(asset.transform, "B", shared);
            Spawn(kit, asset);

            // Not an address: the load is refused on the spot, and a material whose texture failed is not kept in the
            // cache. Asked once per renderer, the second part would get a material of its own.
            Override(kit, KitParts.All, m => m.texture = "not an address");

            Assert.AreNotSame(shared, a.sharedMaterial);
            Assert.AreSame(a.sharedMaterial, b.sharedMaterial);
        }

        [Test]
        public void ThePartlessWarningIsSaidOnce()
        {
            var node = new GameObject("node");
            node.SetActive(false);
            made.Add(node);
            var material = node.AddComponent<BSMaterial>();
            material.part = "/Body";

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no kit asset"));
            material.ReSetup();
            // A second warning would be an unexpected log, which fails the test.
            material.ReSetup();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void TwoAssetsWithTheSameMaterialOnTheSamePartDrawOneMaterial()
        {
            var palette = KitMaterial();
            var look = Guid.NewGuid().ToString("N");
            MeshRenderer Place()
            {
                var kit = Node();
                var asset = Asset();
                var body = Mesh(asset.transform, "Body", palette);
                Spawn(kit, asset);
                Override(kit, "/Body", m => m.cacheBust = look);
                return body;
            }

            Assert.AreSame(Place().sharedMaterial, Place().sharedMaterial);
        }

        [Test]
        public void AMaterialWithNoPartIsStillTheObjectsOwn()
        {
            var node = new GameObject("shape");
            node.SetActive(false);
            made.Add(node);
            var renderer = node.AddComponent<MeshRenderer>();
            var material = node.AddComponent<BSMaterial>();
            material.cacheBust = Guid.NewGuid().ToString("N");

            material.ReSetup();

            Assert.IsNotNull(renderer.sharedMaterial);
            Assert.AreEqual("Unlit/Diffuse", renderer.sharedMaterial.shader.name);
        }

        [Test]
        public void TheMainTextureOfAShaderWithNeitherUsualNameIsNotAsked()
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            made.Add(material);

            Assert.IsFalse(BSMaterial.TryGetMainTexture(material, out var texture, out _, out _));
            Assert.IsNull(texture);
            Assert.IsFalse(BSMaterial.TryGetMainTexture(null, out _, out _, out _));
        }
    }
}
