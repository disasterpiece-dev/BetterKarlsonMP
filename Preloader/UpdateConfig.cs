namespace Preloader
{
    /// <summary>
    /// Where the auto-updater looks for new versions: the "deploy" branch of your GitHub repo.
    /// It needs a file called "hashmap" (lines of "file:sha256") and the files in a "files" folder.
    /// installer/deploy.ps1 (Windows) or installer/deploy.sh (Linux) make and push that branch for you.
    /// Leave OWNER/REPO in to turn auto-update off.
    /// </summary>
    public static class UpdateConfig
    {
        public const string Endpoint = "https://raw.githubusercontent.com/disasterpiece-dev/BetterKarlsonMP/refs/heads/deploy";

        public static bool Configured => !Endpoint.Contains("/OWNER/REPO/");
    }
}
