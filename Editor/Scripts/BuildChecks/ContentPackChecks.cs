using System.Collections.Generic;
using System.Linq;

namespace BS.SDKEditor.BuildChecks
{
    /// <summary>A content pack needs a web address; its local build only works in SDK Play mode.</summary>
    sealed class ContentPackCheck : BuildCheck
    {
        public override string Id => "bs.content-pack";
        public override string Title => "Content packs";
        public override string Description =>
            "Every content pack has a web address, and its local build isn't older than its Source Prefab.";
        public override int Order => 312;

        public override void Run(BuildCheckContext context, List<BuildCheckIssue> issues)
        {
            var packs = context.Components<BSContentPack>().ToList();
            if (packs.Count == 0) return;

            var noUrl = packs.Where(p => !BSAssetKey.IsWebAddress(p.Url?.Trim())).ToList();
            if (noUrl.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                        $"{noUrl.Count} content pack(s) have no web address",
                        "Players won't see these packs. Build them (Content packs > Build content packs), put the .bee files " +
                        "on a web host and paste each address into its pack's Url.")
                    .WithTargets(context.TargetsOf(noUrl)));
            }

            var outOfDate = packs.Where(p => ContentPackBuilder.IsOutOfDate(ContentPackBuilder.PrefabPathOf(p))).ToList();
            if (outOfDate.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Info,
                        $"{outOfDate.Count} content pack(s) were built before their prefab file last changed",
                        "Build content packs again, then upload the new files. Players get what's at the pack's addresses, not " +
                        "what's in this project.")
                    .WithTargets(context.TargetsOf(outOfDate)));
            }
        }
    }
}
