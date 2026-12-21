using System.Runtime.CompilerServices;

// Edit-mode tests reach the builder's internal checks (the build checklist, SceneCreatorBuildCheck).
[assembly: InternalsVisibleTo("BS.SDKEditor.Tests")]
// The Avatar Creator is the Make page of the Builder's Avatars tab.
[assembly: InternalsVisibleTo("BS.AvatarCreator.Editor")]
