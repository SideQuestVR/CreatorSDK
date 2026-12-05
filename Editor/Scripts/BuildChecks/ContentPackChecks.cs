using System.Collections.Generic;
using System.Linq;

namespace BS.SDKEditor.BuildChecks
{
    /// <summary>A content pack needs a web address for each platform; its local build only works in SDK Play mode.</summary>
    sealed class ContentPackCheck : BuildCheck
    {
        public override string Id => "bs.content-pack";
        public override string Title => "Content packs";
        public override string Description =>
            "Every content pack has a web address for Windows and for Android, and its local build isn't older than its Source Prefab.";
        public override int Order => 312;

        public override void Run(BuildCheckContext context, List<BuildCheckIssue> issues)
        {
            var packs = context.Components<BSContentPack>().ToList();
            if (packs.Count == 0) return;

            var noWindows = packs.Where(p => !IsWebAddress(p.WindowsUrl)).ToList();
            var noAndroid = packs.Where(p => !IsWebAddress(p.AndroidUrl)).ToList();
            if (noWindows.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                        $"{noWindows.Count} content pack(s) have no Windows address",
                        "Players on Windows won't see these packs. Build them (Content packs > Build content packs), put the " +
                        "_windows.banter files on a web host and paste their web addresses into Windows Url.")
                    .WithTargets(context.TargetsOf(noWindows)));
            }
            if (noAndroid.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                        $"{noAndroid.Count} content pack(s) have no Android address",
                        "Players on Quest won't see these packs. Build them (Content packs > Build content packs), put the " +
                        "_android.banter files on a web host and paste their web addresses into Android Url.")
                    .WithTargets(context.TargetsOf(noAndroid)));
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

        static bool IsWebAddress(string url) => BSAssetKey.IsWebAddress(url?.Trim());
    }
}
