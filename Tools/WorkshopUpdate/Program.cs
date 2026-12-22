using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Steamworks;

const string project = "dbf60043-847a-4cc7-98e9-672d4acf389b";
const uint app = 1133870;
if (args.Length != 1 && (args.Length != 3 || args[1] is not ("--submit" or "--description")))
    throw new ArgumentException("Expected a release ZIP and optionally --submit ITEM_ID or --description ITEM_ID");
var archive = Path.GetFullPath(args[0]);
using (var file = File.OpenRead(archive))
    if (Convert.ToHexString(SHA256.HashData(file)) != File.ReadAllText(archive+".sha256").Split(' ')[0])
        throw new InvalidDataException("Release checksum mismatch");
var staging = Directory.CreateTempSubdirectory("SentryWorkshop-");
try {
    ZipFile.ExtractToDirectory(archive, staging.FullName);
    string PathInMod(string path) => Path.Combine(staging.FullName,path);
    var expected = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Payload.txt")).ToHashSet(StringComparer.Ordinal);
    var actual = staging.EnumerateFiles("*",SearchOption.AllDirectories)
        .Select(f=>Path.GetRelativePath(staging.FullName,f.FullName).Replace(Path.DirectorySeparatorChar,'/'));
    if(!expected.SetEquals(actual))throw new InvalidDataException("Unexpected Workshop file set");
    using var data = JsonDocument.Parse(File.ReadAllBytes(PathInMod("Sentry's Hose Conveyer.vrgproj")));
    var mod = data.RootElement.GetProperty("$Value");
    if (mod.GetProperty("ProjectID").GetProperty("Guid").GetString() != project ||
        mod.GetProperty("Name").GetString() != "Sentry's Hose Conveyer" ||
        mod.GetProperty("Type").GetString() != "Mod" ||
        !File.Exists(PathInMod("Content/definitionsets.vrb")) ||
        !File.Exists(PathInMod("Scripts/Simulation/HoseSystem.cs")) ||
        !File.Exists(PathInMod("Scripts/Simulation/Bridge.cs")) ||
        File.Exists(PathInMod("Scripts/Simulation/Cargo.cs")) ||
        staging.EnumerateFiles("*",SearchOption.AllDirectories).Any(f => f.Extension is ".dll" or ".exe"))
        throw new InvalidDataException("Invalid Sentry's Hose Conveyer payload");
    Console.WriteLine("Verified Sentry's Hose Conveyer content and simulation scripts.");
    if (args.Length == 1) {
        Console.WriteLine("Offline check only. No Steam request made.");
        return;
    }
    var id = new PublishedFileId_t(ulong.Parse(args[2]));
    Environment.SetEnvironmentVariable("SteamAppId",app.ToString());
    if (!SteamAPI.Init()) throw new InvalidOperationException("Steam is unavailable");
    try {
        if (SteamUtils.GetAppID().m_AppId != app) throw new InvalidOperationException("Wrong Steam application");
        var query = SteamUGC.CreateQueryUGCDetailsRequest(new[]{id},1);
        try {
            SteamUGC.SetReturnKeyValueTags(query,true);
            var result = Wait<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query),60);
            if (result.m_eResult != EResult.k_EResultOK || result.m_unNumResultsReturned != 1 ||
                !SteamUGC.GetQueryUGCResult(query,0,out var item) || item.m_eResult != EResult.k_EResultOK ||
                item.m_nConsumerAppID.m_AppId != app || item.m_nPublishedFileId != id ||
                item.m_ulSteamIDOwner != SteamUser.GetSteamID().m_SteamID)
                throw new InvalidOperationException("Could not verify the item and its owner");
            bool matches=false;
            for (uint j=0;j<SteamUGC.GetQueryUGCNumKeyValueTags(query,0);j++)
                if (SteamUGC.GetQueryUGCKeyValueTag(query,0,j,out var key,256,out var value,256) &&
                    key=="VRageProjectID" && value.Replace('_','-')==project) matches=true;
            if (!matches) throw new InvalidOperationException("Steam item has a different project ID");
        } finally { SteamUGC.ReleaseQueryUGCRequest(query); }
        // Change only the selected field, preserving visibility and Mod Hub metadata.
        var update=SteamUGC.StartItemUpdate(new AppId_t(app),id);
        bool descriptionOnly = args[1] == "--description";
        if (descriptionOnly) {
            var description = File.ReadAllText("workshop/description.bbcode.txt");
            if (!description.Contains("-loadScripts") || !description.Contains("Only run scripts from sources you trust."))
                throw new InvalidDataException("Missing script warning");
            if (!SteamUGC.SetItemDescription(update,description)) throw new IOException("Steam rejected the description");
        } else if (!SteamUGC.SetItemContent(update,staging.FullName)) {
            throw new IOException("Steam rejected the staging folder");
        }
        var note = descriptionOnly ? "Updated Workshop description." : "Scripted hose update. Requires -loadScripts.";
        var submitted=Wait<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(update,note),1800);
        if (submitted.m_eResult != EResult.k_EResultOK) throw new IOException(submitted.m_eResult.ToString());
        Console.WriteLine("Steam accepted "+args[1]+" for "+id);
        if (submitted.m_bUserNeedsToAcceptWorkshopLegalAgreement) Console.WriteLine("Steam requires agreement review.");
    } finally { SteamAPI.Shutdown(); }
} finally { staging.Delete(true); }

static T Wait<T>(SteamAPICall_t call,int seconds) where T:struct {
    T? value=null;
    bool failed=false;
    using var callback=CallResult<T>.Create((result,error)=>{value=result;failed=error;});
    callback.Set(call);
    var deadline=DateTime.UtcNow.AddSeconds(seconds);
    while (!value.HasValue && DateTime.UtcNow<deadline) { SteamAPI.RunCallbacks(); Thread.Sleep(100); }
    if (!value.HasValue || failed) throw new IOException("Steam request failed or timed out. Check item status before retrying.");
    return value.Value;
}
