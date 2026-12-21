namespace Preloader
{
    /// <summary>
    /// Where the auto-updater looks for new versions: the "deploy" branch of your GitHub repo.
    /// It needs a file called "hashmap" (lines of "file:sha256") and the files in a "files" folder.
    /// installer/deploy.ps1 (Windows) or installer/deploy.sh (Linux) make and push that branch for you.
    /// Leave OWNER/REPO in to turn auto-update off.
    ///
    /// Channels: a file called update-channel.txt in the KarlsonMP folder picks the branch.
    /// "beta" downloads from "deploy-beta" (deploy.sh --beta), anything else (or no file) from "deploy".
    /// </summary>
    public static class UpdateConfig
    {
        public const string RepoBase = "https://raw.githubusercontent.com/disasterpiece-dev/BetterKarlsonMP/refs/heads/";
        public const string Endpoint = RepoBase + "deploy";

        public static bool Configured => !RepoBase.Contains("/OWNER/REPO/");

        /// <summary>"stable" or "beta", from update-channel.txt.</summary>
        public static string Channel(string kmpDir)
        {
            try
            {
                string f = System.IO.Path.Combine(kmpDir, "update-channel.txt");
                if (System.IO.File.Exists(f) && System.IO.File.ReadAllText(f).Trim().ToLowerInvariant() == "beta") return "beta";
            }
            catch { }
            return "stable";
        }

        public static string EndpointFor(string kmpDir) => Channel(kmpDir) == "beta" ? RepoBase + "deploy-beta" : Endpoint;
    }
}
