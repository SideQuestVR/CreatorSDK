using System.Runtime.CompilerServices;

// Anything in the SDK marked internal can't be seen by main project without this line
// Currently pointed at codegen variables to avoid requirement, but may need in future so keeping around.

// Main banter project is just using the generic assembly? TODO
// [assembly: InternalsVisibleTo("Assembly-CSharp")]

// The Builder writes the asset manifest the runtime reads.
[assembly: InternalsVisibleTo("BS.SDKEditor")]
// The Avatar Creator checks avatars with the Builder's own rules and safety limits.
[assembly: InternalsVisibleTo("BS.AvatarCreator.Editor")]
// Edit-mode tests set components' internal (serialized) fields directly.
[assembly: InternalsVisibleTo("BS.SDKEditor.Tests")]
// The typed page API reads which scene is the current world's.
[assembly: InternalsVisibleTo("BS.BridgeApi")]
// Bridge 2 session-lane tests drive BSLink/BSPipe's internal bridge seams.
[assembly: InternalsVisibleTo("BS.Bridge.Core.Tests")]

// The in-editor local multiplayer host (Runtime/LocalMultiplayer, Editor/LocalMultiplayer) and its tests
// drive the same internals the Greenfield client's bridges use.
[assembly: InternalsVisibleTo("BS.SDK.LocalMultiplayer")]
[assembly: InternalsVisibleTo("BS.SDK.LocalMultiplayer.Editor")]
[assembly: InternalsVisibleTo("BS.SDK.LocalMultiplayer.Tests")]

// The Greenfield client loads and places players' inventory objects, with the same checks worlds get.
[assembly: InternalsVisibleTo("Greenfield.Inventory")]
[assembly: InternalsVisibleTo("Greenfield.Avatar")]
// The wearer's own camera skips a custom avatar's head (FirstPersonHeadMesh).
[assembly: InternalsVisibleTo("Greenfield.AvatarUI")]
[assembly: InternalsVisibleTo("Greenfield.Tests.Inventory.Editor")]

// The URL video engine's play-mode tests drive VideoPlayback directly.
[assembly: InternalsVisibleTo("BS.SDK.Video.Tests")]

// The Gracia glue (only compiled with the Gracia SDK) registers itself as BSSplat's renderer.
[assembly: InternalsVisibleTo("BS.SDK.Gracia")]

// The scene editor's light baker takes its lightmap slots from the registry that places creators' own bakes.
[assembly: InternalsVisibleTo("ShanesEditor")]
