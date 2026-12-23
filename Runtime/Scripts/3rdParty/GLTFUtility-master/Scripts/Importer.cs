using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Siccity.GLTFUtility {
	/// <summary> API used for importing .gltf and .glb files </summary>
	public static class Importer {
		public static GameObject LoadFromFile(string filepath, Format format = Format.AUTO) {
			AnimationClip[] animations;
			return LoadFromFile(filepath, new ImportSettings(), out animations, format);
		}

		public static GameObject LoadFromFile(string filepath, ImportSettings importSettings, Format format = Format.AUTO) {
			AnimationClip[] animations;
			return LoadFromFile(filepath, importSettings, out animations, format);
		}

		public static GameObject LoadFromFile(string filepath, ImportSettings importSettings, out AnimationClip[] animations, Format format = Format.AUTO) {
			if (format == Format.GLB) {
				return ImportGLB(filepath, importSettings, out animations);
			} else if (format == Format.GLTF) {
				return ImportGLTF(filepath, importSettings, out animations);
			} else {
				string extension = Path.GetExtension(filepath).ToLower();
				if (extension == ".glb") return ImportGLB(filepath, importSettings, out animations);
				else if (extension == ".gltf") return ImportGLTF(filepath, importSettings, out animations);
				else {
					Debug.Log("Extension '" + extension + "' not recognized in " + filepath);
					animations = null;
					return null;
				}
			}
		}

		/// <param name="bytes">GLB file is supported</param>
		public static GameObject LoadFromBytes(byte[] bytes, ImportSettings importSettings = null) {
			AnimationClip[] animations;
			if (importSettings == null) importSettings = new ImportSettings();
			return ImportGLB(bytes, importSettings, out animations);
		}

		/// <param name="bytes">GLB file is supported</param>
		public static GameObject LoadFromBytes(byte[] bytes, ImportSettings importSettings, out AnimationClip[] animations) {
			return ImportGLB(bytes, importSettings, out animations);
		}

		public static void LoadFromFileAsync(string filepath, ImportSettings importSettings, Action<GameObject, AnimationClip[]> onFinished, Action<float> onProgress = null) {
			string extension = Path.GetExtension(filepath).ToLower();
			if (extension == ".glb") ImportGLBAsync(filepath, importSettings, onFinished, onProgress);
			else if (extension == ".gltf") ImportGLTFAsync(filepath, importSettings, onFinished, onProgress);
			else {
				Debug.Log("Extension '" + extension + "' not recognized in " + filepath);
				onFinished(null, null);
			}
		}

#region GLB
		private static GameObject ImportGLB(string filepath, ImportSettings importSettings, out AnimationClip[] animations) {
			FileStream stream = File.OpenRead(filepath);
			long binChunkStart;
			string json = GetGLBJson(stream, out binChunkStart);
			GLTFObject gltfObject = JsonConvert.DeserializeObject<GLTFObject>(json);
			return gltfObject.LoadInternal(filepath, null, binChunkStart, importSettings, out animations);
		}

		private static GameObject ImportGLB(byte[] bytes, ImportSettings importSettings, out AnimationClip[] animations) {
			Stream stream = new MemoryStream(bytes);
			long binChunkStart;
			string json = GetGLBJson(stream, out binChunkStart);
			GLTFObject gltfObject = JsonConvert.DeserializeObject<GLTFObject>(json);
			return gltfObject.LoadInternal(null, bytes, binChunkStart, importSettings, out animations);
		}

		public static void ImportGLBAsync(string filepath, ImportSettings importSettings, Action<GameObject, AnimationClip[]> onFinished, Action<float> onProgress = null) {
			FileStream stream = File.OpenRead(filepath);
			long binChunkStart;
			string json = GetGLBJson(stream, out binChunkStart);
			LoadAsync(json, filepath, null, binChunkStart, importSettings, onFinished, onProgress).RunCoroutine();
		}

		public static void ImportGLBAsync(byte[] bytes, ImportSettings importSettings, Action<GameObject, AnimationClip[]> onFinished, Action<float> onProgress = null) {
			Stream stream = new MemoryStream(bytes);
			long binChunkStart;
			string json = GetGLBJson(stream, out binChunkStart);
			LoadAsync(json, null, bytes, binChunkStart, importSettings, onFinished, onProgress).RunCoroutine();
		}

		private static string GetGLBJson(Stream stream, out long binChunkStart) {
			byte[] buffer = new byte[12];
			stream.Read(buffer, 0, 12);
			// 12 byte header
			// 0-4  - magic = "glTF"
			// 4-8  - version = 2
			// 8-12 - length = total length of glb, including Header and all Chunks, in bytes.
			string magic = Encoding.Default.GetString(buffer, 0, 4);
			if (magic != "glTF") {
				Debug.LogWarning("Input does not look like a .glb file");
				binChunkStart = 0;
				return null;
			}
			uint version = System.BitConverter.ToUInt32(buffer, 4);
			if (version != 2) {
				Debug.LogWarning("Importer does not support gltf version " + version);
				binChunkStart = 0;
				return null;
			}
			// What do we even need the length for.
			//uint length = System.BitConverter.ToUInt32(bytes, 8);

			// Chunk 0 (json)
			// 0-4  - chunkLength = total length of the chunkData
			// 4-8  - chunkType = "JSON"
			// 8-[chunkLength+8] - chunkData = json data.
			stream.Read(buffer, 0, 8);
			uint chunkLength = System.BitConverter.ToUInt32(buffer, 0);
			// BS: a damaged file can claim any length, and the buffers below are made that long before anything is read.
			if (chunkLength > stream.Length - stream.Position) {
				Debug.LogWarning("GLTFUtility: the .glb is damaged: its header says it is longer than the file");
				binChunkStart = 0;
				stream.Close();
				return null;
			}
			TextReader reader = new StreamReader(stream);
			char[] jsonChars = new char[chunkLength];
			reader.Read(jsonChars, 0, (int) chunkLength);
			string json = new string(jsonChars);

			// Chunk
			binChunkStart = chunkLength + 20;
			stream.Close();

			// Return json
			return json;
		}
#endregion

		private static GameObject ImportGLTF(string filepath, ImportSettings importSettings, out AnimationClip[] animations) {
			string json = File.ReadAllText(filepath);

			// Parse json
			GLTFObject gltfObject = JsonConvert.DeserializeObject<GLTFObject>(json);
			return gltfObject.LoadInternal(filepath, null, 0, importSettings, out animations);
		}

		public static void ImportGLTFAsync(string filepath, ImportSettings importSettings, Action<GameObject, AnimationClip[]> onFinished, Action<float> onProgress = null) {
			string json = File.ReadAllText(filepath);

			// Parse json
			LoadAsync(json, filepath, null, 0, importSettings, onFinished, onProgress).RunCoroutine();
		}

		public abstract class ImportTask<TReturn> : ImportTask {
			public TReturn Result;

			/// <summary> Constructor. Sets waitFor which ensures ImportTasks are completed before running. </summary>
			public ImportTask(params ImportTask[] waitFor) : base(waitFor) { }

			/// <summary> Runs task followed by OnCompleted </summary>
			public TReturn RunSynchronously() {
				if(task != null)
				{
					task.RunSynchronously();
				}
				IEnumerator en = OnCoroutine();
				while (en.MoveNext()) { };
				return Result;
			}
		}

		public abstract class ImportTask {
			public Task task;
			public readonly ImportTask[] waitFor;
			public bool IsReady { get { return waitFor.All(x => x.IsCompleted); } }
			public bool IsCompleted { get; protected set; }
			/// <summary> What stopped this task (BS): it never completes then, and the import ends without a model. </summary>
			public Exception Failure;

			/// <summary> Constructor. Sets waitFor which ensures ImportTasks are completed before running. </summary>
			public ImportTask(params ImportTask[] waitFor) {
				IsCompleted = false;
				this.waitFor = waitFor;
			}

			public virtual IEnumerator OnCoroutine(Action<float> onProgress = null) {
				IsCompleted = true;
				yield break;
			}
		}

#region Sync
		private static GameObject LoadInternal(this GLTFObject gltfObject, string filepath, byte[] bytefile, long binChunkStart, ImportSettings importSettings, out AnimationClip[] animations) {
			CheckExtensions(gltfObject);

			// directory root is sometimes used for loading buffers from containing file, or local images
			string directoryRoot = filepath != null ? Directory.GetParent(filepath).ToString() + "/" : null;

			importSettings.shaderOverrides.CacheDefaultShaders();

			// Import tasks synchronously
			GLTFBuffer.ImportTask bufferTask = new GLTFBuffer.ImportTask(gltfObject.buffers, filepath, bytefile, binChunkStart);
			bufferTask.RunSynchronously();
			GLTFBufferView.ImportTask bufferViewTask = new GLTFBufferView.ImportTask(gltfObject.bufferViews, bufferTask);
			bufferViewTask.RunSynchronously();
			GLTFAccessor.ImportTask accessorTask = new GLTFAccessor.ImportTask(gltfObject.accessors, bufferViewTask);
			accessorTask.RunSynchronously();
			GLTFImage.ImportTask imageTask = new GLTFImage.ImportTask(gltfObject.images, directoryRoot, bufferViewTask);
			imageTask.RunSynchronously();
			GLTFTexture.ImportTask textureTask = new GLTFTexture.ImportTask(gltfObject.textures, imageTask);
			textureTask.RunSynchronously();
			GLTFMaterial.ImportTask materialTask = new GLTFMaterial.ImportTask(gltfObject.materials, textureTask, importSettings);
			materialTask.RunSynchronously();
			GLTFMesh.ImportTask meshTask = new GLTFMesh.ImportTask(gltfObject.meshes, accessorTask, bufferViewTask, materialTask, importSettings);
			meshTask.RunSynchronously();
			GLTFSkin.ImportTask skinTask = new GLTFSkin.ImportTask(gltfObject.skins, accessorTask);
			skinTask.RunSynchronously();
			GLTFNode.ImportTask nodeTask = new GLTFNode.ImportTask(gltfObject.nodes, meshTask, skinTask, gltfObject.cameras);
			nodeTask.RunSynchronously();
			GLTFAnimation.ImportResult[] animationResult = gltfObject.animations.Import(accessorTask.Result, nodeTask.Result, importSettings);
			if (animationResult != null) animations = animationResult.Select(x => x.clip).ToArray();
			else animations = new AnimationClip[0];

			foreach (var item in bufferTask.Result) {
				item.Dispose();
			}

			GameObject gameObject = nodeTask.Result.GetRoot();
			if (importSettings.extrasProcessor != null)
			{
				if(gltfObject.extras == null)
				{
					gltfObject.extras = new JObject();
				}

				if(gltfObject.materials != null)
				{
					JArray materialExtras = new JArray();
					bool hasMaterialExtraData = false;
					foreach (GLTFMaterial material in gltfObject.materials)
					{
						if (material.extras != null)
						{
							materialExtras.Add(material.extras);
							hasMaterialExtraData = true;
						}
						else
						{
							materialExtras.Add(new JObject());
						}
					}
					if (hasMaterialExtraData)
					{
						gltfObject.extras.Add("material", materialExtras);
					}
				}

				if (gltfObject.animations != null)
				{
					JArray animationExtras = new JArray();
					bool hasAnimationExtraData = false;
					foreach (GLTFAnimation animation in gltfObject.animations)
					{
						if (animation.extras != null)
						{
							hasAnimationExtraData = true;
							animationExtras.Add(animation.extras);
						}
						else
						{
							animationExtras.Add(new JObject());
						}
					}
					if (hasAnimationExtraData)
					{
						gltfObject.extras.Add("animation", animationExtras);
					}
				}

				importSettings.extrasProcessor.ProcessExtras(gameObject, animations, gltfObject.extras);
			}
			return gameObject;
		}
#endregion

#region Async
		private static IEnumerator LoadAsync(string json, string filepath, byte[] bytefile, long binChunkStart, ImportSettings importSettings, Action<GameObject, AnimationClip[]> onFinished, Action<float> onProgress = null) {
			// Threaded deserialization
			Task<GLTFObject> deserializeTask = new Task<GLTFObject>(() => JsonConvert.DeserializeObject<GLTFObject>(json));
			deserializeTask.Start();
			while (!deserializeTask.IsCompleted) yield return null;
			if (deserializeTask.IsFaulted || deserializeTask.Result == null) {
				ImportFailed(deserializeTask.Exception, null, null, onFinished);
				yield break;
			}
			GLTFObject gltfObject = deserializeTask.Result;
			CheckExtensions(gltfObject);

			// directory root is sometimes used for loading buffers from containing file, or local images
			string directoryRoot = filepath != null ? Directory.GetParent(filepath).ToString() + "/" : null;

			importSettings.shaderOverrides.CacheDefaultShaders();

			// Setup import tasks
			List<ImportTask> importTasks = new List<ImportTask>();

			GLTFBuffer.ImportTask bufferTask = new GLTFBuffer.ImportTask(gltfObject.buffers, filepath, bytefile, binChunkStart);
			importTasks.Add(bufferTask);
			GLTFBufferView.ImportTask bufferViewTask = new GLTFBufferView.ImportTask(gltfObject.bufferViews, bufferTask);
			importTasks.Add(bufferViewTask);
			GLTFAccessor.ImportTask accessorTask = new GLTFAccessor.ImportTask(gltfObject.accessors, bufferViewTask);
			importTasks.Add(accessorTask);
			GLTFImage.ImportTask imageTask = new GLTFImage.ImportTask(gltfObject.images, directoryRoot, bufferViewTask);
			importTasks.Add(imageTask);
			GLTFTexture.ImportTask textureTask = new GLTFTexture.ImportTask(gltfObject.textures, imageTask);
			importTasks.Add(textureTask);
			GLTFMaterial.ImportTask materialTask = new GLTFMaterial.ImportTask(gltfObject.materials, textureTask, importSettings);
			importTasks.Add(materialTask);
			GLTFMesh.ImportTask meshTask = new GLTFMesh.ImportTask(gltfObject.meshes, accessorTask, bufferViewTask, materialTask, importSettings);
			importTasks.Add(meshTask);
			GLTFSkin.ImportTask skinTask = new GLTFSkin.ImportTask(gltfObject.skins, accessorTask);
			importTasks.Add(skinTask);
			GLTFNode.ImportTask nodeTask = new GLTFNode.ImportTask(gltfObject.nodes, meshTask, skinTask, gltfObject.cameras);
			importTasks.Add(nodeTask);

			// Ignite
			for (int i = 0; i < importTasks.Count; i++) {
				TaskSupervisor(importTasks[i], importTasks, onProgress).RunCoroutine();
			}

			// Wait for all tasks to finish, or for one to fail (BS: that waited for ever, holding the file)
			while (!importTasks.All(x => x.IsCompleted)) {
				ImportTask failed = importTasks.Find(x => x.Failure != null);
				if (failed != null) {
					ImportFailed(failed.Failure, nodeTask.Result, bufferTask.Result, onFinished);
					yield break;
				}
				yield return null;
			}

			// Fire onFinished when all tasks have completed
			// BS: the nodes are in the scene already, active and under no parent. An exception from here to onFinished left the
			// model standing there, owned by nobody, through every world until one with a Unity scene was loaded. Animations
			// that can't be read cost only the animations; without a root the nodes go.
			AnimationClip[] animations = new AnimationClip[0];
			try {
				GLTFAnimation.ImportResult[] animationResult = gltfObject.animations.Import(accessorTask.Result, nodeTask.Result, importSettings);
				if (animationResult != null) animations = animationResult.Select(x => x.clip).ToArray();
			} catch (Exception e) {
				Debug.LogWarning("GLTFUtility: the model's animations couldn't be imported, so it has none: " + e);
			}
			GameObject root = null;
			Exception rootFailure = null;
			try {
				root = nodeTask.Result.GetRoot();
			} catch (Exception e) {
				rootFailure = e;
			}
			if (root == null) {
				ImportFailed(rootFailure, nodeTask.Result, bufferTask.Result, onFinished);
				yield break;
			}
			if (onFinished != null) onFinished(root, animations);

			// Close file streams
			foreach (var item in bufferTask.Result) {
				item.Dispose();
			}
		}

		/// <summary> BS: ends an import that can't finish: what it put in the scene goes, and onFinished gets no model. </summary>
		private static void ImportFailed(Exception failure, GLTFNode.ImportResult[] nodes, GLTFBuffer.ImportResult[] buffers, Action<GameObject, AnimationClip[]> onFinished) {
			Debug.LogWarning("GLTFUtility: the model couldn't be imported: " + failure);
			if (nodes != null) {
				foreach (GLTFNode.ImportResult node in nodes) {
					// A child may have gone with its parent already.
					if (node != null && node.transform != null) UnityEngine.Object.Destroy(node.transform.gameObject);
				}
			}
			if (buffers != null) {
				foreach (GLTFBuffer.ImportResult buffer in buffers) {
					if (buffer != null) buffer.Dispose();
				}
			}
			if (onFinished != null) onFinished(null, null);
		}

		/// <summary> BS: runs a task's main thread part, and records an exception on the task instead of losing it. </summary>
		private static IEnumerator RunCatching(ImportTask importTask, Action<float> onProgress) {
			IEnumerator steps = importTask.OnCoroutine(onProgress);
			while (true) {
				try {
					if (!steps.MoveNext()) yield break;
				} catch (Exception e) {
					importTask.Failure = e;
					yield break;
				}
				yield return steps.Current;
			}
		}

		/// <summary> Keeps track of which threads to start when </summary>
		private static IEnumerator TaskSupervisor(ImportTask importTask, List<ImportTask> all, Action<float> onProgress = null) {
			// Wait for required results to complete before starting
			while (!importTask.IsReady) {
				if (all.Exists(x => x.Failure != null)) yield break;
				yield return null;
			}
			// Prevent asynchronous data disorder
			yield return null;
			if(importTask.task != null)
			{
				// Start threaded task
				importTask.task.Start();
				// Wait for task to complete
				while (!importTask.task.IsCompleted) yield return null;
				// BS: said, but not the end: a model whose textures can't be read still shows, without them.
				if (importTask.task.IsFaulted) Debug.LogWarning("GLTFUtility: " + importTask.GetType().DeclaringType?.Name + " couldn't be read: " + importTask.task.Exception);
				// Prevent asynchronous data disorder
				yield return new WaitForSeconds(0.1f);
			}
			// Run additional unity code on main thread
			RunCatching(importTask, onProgress).RunCoroutine();
			//Wait for additional coroutines to complete
			while (!importTask.IsCompleted) {
				if (importTask.Failure != null) yield break;
				yield return null;
			}
			// Prevent asynchronous data disorder
			yield return new WaitForSeconds(0.1f);
		}
#endregion

		private static void CheckExtensions(GLTFObject gLTFObject) {
			if (gLTFObject.extensionsRequired != null) {
				for (int i = 0; i < gLTFObject.extensionsRequired.Count; i++) {
					switch (gLTFObject.extensionsRequired[i]) {
						case "KHR_materials_pbrSpecularGlossiness":
							break;
						case "KHR_draco_mesh_compression":
							break;
						default:
							Debug.LogWarning($"GLTFUtility: Required extension '{gLTFObject.extensionsRequired[i]}' not supported. Import process will proceed but results may vary.");
							break;
					}
				}
			}
		}
	}
}
