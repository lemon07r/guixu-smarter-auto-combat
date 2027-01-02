using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GuixuWorkshopUploader;

internal static class SteamUgcClient
{
    public const uint AppId = 5264930u;

    private static string? _explicitLibPath;
    private static bool _resolverRegistered;

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct ParamStringArray
    {
        public nint Strings;
        public int Count;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct CreateItemResultWin
    {
        public int Result;
        public ulong PublishedFileId;
        [MarshalAs(UnmanagedType.I1)]
        public bool UserNeedsToAcceptWorkshopLegalAgreement;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct CreateItemResultUnix
    {
        public int Result;
        public ulong PublishedFileId;
        [MarshalAs(UnmanagedType.I1)]
        public bool UserNeedsToAcceptWorkshopLegalAgreement;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct SubmitItemUpdateResult
    {
        public int Result;
        [MarshalAs(UnmanagedType.I1)]
        public bool UserNeedsToAcceptWorkshopLegalAgreement;
        public ulong PublishedFileId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct AddDependencyResultWin
    {
        public int Result;
        public ulong PublishedFileId;
        public ulong ChildPublishedFileId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct AddDependencyResultUnix
    {
        public int Result;
        public ulong PublishedFileId;
        public ulong ChildPublishedFileId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct UgcDetailsWin
    {
        public ulong PublishedFileId;
        public int Result;
        public int FileType;
        public uint CreatorAppId;
        public uint ConsumerAppId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 129)] public byte[] Title;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8000)] public byte[] Description;
        public ulong SteamIdOwner;
        public uint TimeCreated;
        public uint TimeUpdated;
        public uint TimeAddedToUserList;
        public int Visibility;
        [MarshalAs(UnmanagedType.I1)] public bool Banned;
        [MarshalAs(UnmanagedType.I1)] public bool AcceptedForUse;
        [MarshalAs(UnmanagedType.I1)] public bool TagsTruncated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1025)] public byte[] Tags;
        public ulong File;
        public ulong PreviewFile;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)] public byte[] FileName;
        public int FileSize;
        public int PreviewFileSize;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public byte[] Url;
        public uint VotesUp;
        public uint VotesDown;
        public float Score;
        public uint NumChildren;
        public ulong TotalFilesSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct UgcDetailsUnix
    {
        public ulong PublishedFileId;
        public int Result;
        public int FileType;
        public uint CreatorAppId;
        public uint ConsumerAppId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 129)] public byte[] Title;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8000)] public byte[] Description;
        public ulong SteamIdOwner;
        public uint TimeCreated;
        public uint TimeUpdated;
        public uint TimeAddedToUserList;
        public int Visibility;
        [MarshalAs(UnmanagedType.I1)] public bool Banned;
        [MarshalAs(UnmanagedType.I1)] public bool AcceptedForUse;
        [MarshalAs(UnmanagedType.I1)] public bool TagsTruncated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 1025)] public byte[] Tags;
        public ulong File;
        public ulong PreviewFile;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)] public byte[] FileName;
        public int FileSize;
        public int PreviewFileSize;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public byte[] Url;
        public uint VotesUp;
        public uint VotesDown;
        public float Score;
        public uint NumChildren;
        public ulong TotalFilesSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct UgcQueryCompleted
    {
        public ulong Handle;
        public int Result;
        public uint NumResultsReturned;
        public uint TotalMatchingResults;
        [MarshalAs(UnmanagedType.I1)]
        public bool CachedData;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public byte[] NextCursor;
    }

    public static void ConfigureLibraryResolver(string? explicitLibPath)
    {
        _explicitLibPath = explicitLibPath;
        if (_resolverRegistered)
        {
            return;
        }
        NativeLibrary.SetDllImportResolver(typeof(SteamUgcClient).Assembly, ResolveSteamLib);
        _resolverRegistered = true;
    }

    private static nint ResolveSteamLib(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(name, "steam_api", StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }
        foreach (string cand in LibraryCandidates())
        {
            if (File.Exists(cand) && NativeLibrary.TryLoad(cand, out nint handle))
            {
                return handle;
            }
        }
        return IntPtr.Zero;
    }

    public static string? FindLibraryPath()
    {
        foreach (string cand in LibraryCandidates())
        {
            if (File.Exists(cand))
            {
                return cand;
            }
        }
        return null;
    }

    private static IEnumerable<string> LibraryCandidates()
    {
        if (!string.IsNullOrWhiteSpace(_explicitLibPath))
        {
            yield return Path.GetFullPath(_explicitLibPath);
        }
        string? envLib = Environment.GetEnvironmentVariable("GUIXU_STEAM_API_LIB");
        if (!string.IsNullOrWhiteSpace(envLib))
        {
            yield return Path.GetFullPath(envLib);
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsLinux())
        {
            yield return Path.Combine(AppContext.BaseDirectory, "libsteam_api.so");
            yield return Path.Combine(Directory.GetCurrentDirectory(), "libsteam_api.so");
            yield return Path.Combine(home, ".local/share/Steam/steamapps/common/GuixuMortalRealm/libsteam_api.so");
            yield return Path.Combine(home, ".local/share/Steam/linux64/steamclient.so");
        }
        else if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(AppContext.BaseDirectory, "steam_api64.dll");
            yield return Path.Combine(Directory.GetCurrentDirectory(), "steam_api64.dll");
            yield return Path.Combine(home, ".local/share/Steam/steamapps/common/GuixuMortalRealm/data_Xgame_windows_x86_64/steam_api64.dll");
        }
    }

    public static (bool Ok, string Error, ulong SteamId, string PersonaName) Connect()
    {
        Environment.SetEnvironmentVariable("SteamAppId", AppId.ToString());
        Environment.SetEnvironmentVariable("SteamGameId", AppId.ToString());

        string appIdFile = Path.Combine(Directory.GetCurrentDirectory(), "steam_appid.txt");
        bool createdAppIdFile = false;
        if (!File.Exists(appIdFile))
        {
            File.WriteAllText(appIdFile, AppId.ToString());
            createdAppIdFile = true;
        }

        byte[] errBuf = new byte[1024];
        int initRes = SteamAPI_InitFlat(errBuf);
        if (createdAppIdFile)
        {
            try { File.Delete(appIdFile); } catch { }
        }
        if (initRes != 0)
        {
            string msg = DecodeUtf8(errBuf);
            return (false, $"SteamAPI_InitFlat failed (code {initRes}): {msg}", 0, "");
        }

        nint user = SteamUser();
        nint friends = SteamFriends();
        nint ugc = SteamUgc();
        nint utils = GetSteamUtils();
        if (user == IntPtr.Zero || ugc == IntPtr.Zero || utils == IntPtr.Zero)
        {
            SteamAPI_Shutdown();
            return (false, "Steam interfaces unavailable (ensure Steam client is running and logged in).", 0, "");
        }

        ulong steamId = GetSteamId(user);
        string name = friends != IntPtr.Zero ? PtrToUtf8(GetPersonaName(friends)) : "";
        return (true, "", steamId, name);
    }

    public static void Disconnect() => SteamAPI_Shutdown();

    public static (bool Ok, string Title, uint Subscriptions, int Visibility, string Error) QueryItem(ulong publishedFileId)
    {
        nint ugc = SteamUgc();
        nint utils = GetSteamUtils();
        ulong handle = CreateQueryUgcDetailsRequest(ugc, new[] { publishedFileId }, 1u);
        if (handle == ulong.MaxValue)
        {
            return (false, "", 0, 0, "CreateQueryUgcDetailsRequest failed.");
        }
        try
        {
            ulong call = SendQueryUgcRequest(ugc, handle);
            var completed = AwaitCall<UgcQueryCompleted>(utils, call, 3401);
            if (!completed.HasValue || completed.Value.Result != 1 || completed.Value.NumResultsReturned == 0)
            {
                return (false, "", 0, 0, $"Query failed (result={completed?.Result ?? -1}).");
            }
            if (!TryGetQueryUgcDetails(ugc, handle, 0, out int detailsResult, out string title, out int visibility))
            {
                return (false, "", 0, 0, $"GetQueryUgcResult failed (result={detailsResult}).");
            }
            GetQueryUgcStatistic(ugc, handle, 0, 3, out ulong subs);
            return (true, title, (uint)subs, visibility, "");
        }
        finally
        {
            ReleaseQueryUgcRequest(ugc, handle);
        }
    }

    public static (bool Ok, ulong PublishedFileId, bool NeedsLegalAgreement, string Error) Publish(
        ulong? existingId,
        string title,
        string description,
        string language,
        int visibility,
        IReadOnlyList<string> tags,
        string contentFolder,
        string previewFile,
        IReadOnlyList<(string Key, string Value)> keyValues,
        string changeNote,
        IReadOnlyList<ulong> dependencies)
    {
        nint ugc = SteamUgc();
        nint utils = GetSteamUtils();
        ulong id = existingId.GetValueOrDefault();

        if (id == 0)
        {
            ulong createCall = CreateItem(ugc, AppId, 0);
            var created = AwaitCreateItem(utils, createCall);
            if (!created.HasValue)
            {
                return (false, 0, false, "Timed out waiting for Steam CreateItem.");
            }
            if (created.Value.Result != 1)
            {
                return (false, 0, created.Value.NeedsLegal,
                    $"Steam CreateItem failed (result={created.Value.Result}).");
            }
            id = created.Value.PublishedFileId;
            if (id == 0)
            {
                return (false, 0, created.Value.NeedsLegal,
                    "Steam CreateItem succeeded but returned PublishedFileId=0.");
            }
        }

        ulong update = StartItemUpdate(ugc, AppId, id);
        SetItemTitle(ugc, update, title);
        SetItemDescription(ugc, update, description);
        SetItemUpdateLanguage(ugc, update, language);
        if (visibility >= 0)
        {
            SetItemVisibility(ugc, update, visibility);
        }
        SetTags(ugc, update, tags);
        string fullContent = Path.GetFullPath(contentFolder);
        if (!SetItemContent(ugc, update, fullContent))
        {
            return (false, id, false, $"Steam SetItemContent failed for '{fullContent}'.");
        }
        if (File.Exists(previewFile))
        {
            string fullPreview = Path.GetFullPath(previewFile);
            if (!SetItemPreview(ugc, update, fullPreview))
            {
                return (false, id, false, $"Steam SetItemPreview failed for '{fullPreview}'.");
            }
        }
        foreach (var (k, v) in keyValues)
        {
            RemoveItemKeyValueTags(ugc, update, k);
            AddItemKeyValueTag(ugc, update, k, v);
        }

        ulong submitCall = SubmitItemUpdate(ugc, update, string.IsNullOrWhiteSpace(changeNote) ? null : changeNote);
        var submitted = AwaitCall<SubmitItemUpdateResult>(utils, submitCall, 3404, timeoutMs: 300_000);
        if (!submitted.HasValue)
        {
            return (false, id, false, "Timed out waiting for Steam SubmitItemUpdate.");
        }
        if (submitted.Value.Result != 1)
        {
            return (false, id, submitted.Value.UserNeedsToAcceptWorkshopLegalAgreement,
                $"Steam SubmitItemUpdate failed (result={submitted.Value.Result}).");
        }

        foreach (ulong dep in dependencies)
        {
            ulong depCall = AddDependency(ugc, id, dep);
            AwaitAddDependency(utils, depCall);
        }

        return (true, id, submitted.Value.UserNeedsToAcceptWorkshopLegalAgreement, "");
    }

    public static (bool Ok, string Error) UpdateDescription(ulong id, string description, string language)
    {
        nint ugc = SteamUgc();
        ulong update = StartItemUpdate(ugc, AppId, id);
        if (!SetItemUpdateLanguage(ugc, update, language) || !SetItemDescription(ugc, update, description))
        {
            return (false, "Steam rejected the description.");
        }
        var submitted = AwaitCall<SubmitItemUpdateResult>(GetSteamUtils(), SubmitItemUpdate(ugc, update, null), 3404, timeoutMs: 300_000);
        return submitted?.Result == 1 ? (true, "") : (false, $"Steam SubmitItemUpdate failed (result={submitted?.Result ?? -1}).");
    }

    private static (int Result, ulong PublishedFileId, bool NeedsLegal)? AwaitCreateItem(nint utils, ulong call)
    {
        if (OperatingSystem.IsWindows())
        {
            var r = AwaitCall<CreateItemResultWin>(utils, call, 3403);
            return r.HasValue ? (r.Value.Result, r.Value.PublishedFileId, r.Value.UserNeedsToAcceptWorkshopLegalAgreement) : null;
        }
        var u = AwaitCall<CreateItemResultUnix>(utils, call, 3403);
        return u.HasValue ? (u.Value.Result, u.Value.PublishedFileId, u.Value.UserNeedsToAcceptWorkshopLegalAgreement) : null;
    }

    private static void AwaitAddDependency(nint utils, ulong call)
    {
        if (OperatingSystem.IsWindows())
        {
            AwaitCall<AddDependencyResultWin>(utils, call, 3412, timeoutMs: 30_000);
        }
        else
        {
            AwaitCall<AddDependencyResultUnix>(utils, call, 3412, timeoutMs: 30_000);
        }
    }

    private static bool TryGetQueryUgcDetails(nint ugc, ulong handle, uint index, out int result, out string title, out int visibility)
    {
        if (OperatingSystem.IsWindows())
        {
            bool ok = GetQueryUgcResultWin(ugc, handle, index, out var d);
            result = d.Result;
            title = DecodeUtf8(d.Title);
            visibility = d.Visibility;
            return ok && d.Result == 1;
        }
        else
        {
            bool ok = GetQueryUgcResultUnix(ugc, handle, index, out var d);
            result = d.Result;
            title = DecodeUtf8(d.Title);
            visibility = d.Visibility;
            return ok && d.Result == 1;
        }
    }

    private static T? AwaitCall<T>(nint utils, ulong call, int callbackId, int timeoutMs = 60_000) where T : struct
    {
        if (call == 0)
        {
            return null;
        }
        int waited = 0;
        while (waited < timeoutMs)
        {
            SteamAPI_RunCallbacks();
            if (IsApiCallCompleted(utils, call, out bool failed))
            {
                if (failed)
                {
                    return null;
                }
                int size = Marshal.SizeOf<T>();
                nint buf = Marshal.AllocHGlobal(size);
                try
                {
                    if (GetApiCallResult(utils, call, buf, size, callbackId, out bool callFailed) && !callFailed)
                    {
                        return Marshal.PtrToStructure<T>(buf);
                    }
                    return null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            Thread.Sleep(50);
            waited += 50;
        }
        return null;
    }

    private static void SetTags(nint ugc, ulong update, IReadOnlyList<string> tags)
    {
        nint[] ptrs = tags.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        nint arrPtr = Marshal.AllocCoTaskMem(IntPtr.Size * Math.Max(1, ptrs.Length));
        try
        {
            if (ptrs.Length > 0)
            {
                Marshal.Copy(ptrs, 0, arrPtr, ptrs.Length);
            }
            var param = new ParamStringArray { Strings = arrPtr, Count = ptrs.Length };
            SetItemTags(ugc, update, ref param, allowAdminTags: false);
        }
        finally
        {
            foreach (nint p in ptrs) Marshal.FreeCoTaskMem(p);
            Marshal.FreeCoTaskMem(arrPtr);
        }
    }

    private static string DecodeUtf8(byte[]? buf)
    {
        if (buf == null) return "";
        int nul = Array.IndexOf(buf, (byte)0);
        return Encoding.UTF8.GetString(buf, 0, nul < 0 ? buf.Length : nul).Trim();
    }

    private static string PtrToUtf8(nint ptr) => ptr == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(ptr) ?? "";

    [DllImport("steam_api", EntryPoint = "SteamAPI_InitFlat", ExactSpelling = true)]
    private static extern int SteamAPI_InitFlat(byte[] outError);

    [DllImport("steam_api", EntryPoint = "SteamAPI_Shutdown", ExactSpelling = true)]
    private static extern void SteamAPI_Shutdown();

    [DllImport("steam_api", EntryPoint = "SteamAPI_RunCallbacks", ExactSpelling = true)]
    private static extern void SteamAPI_RunCallbacks();

    [DllImport("steam_api", EntryPoint = "SteamAPI_SteamUser_v023", ExactSpelling = true)]
    private static extern nint SteamUser();

    [DllImport("steam_api", EntryPoint = "SteamAPI_SteamFriends_v018", ExactSpelling = true)]
    private static extern nint SteamFriends();

    private static nint GetSteamUtils()
    {
        try { return SteamUtilsV010(); }
        catch (EntryPointNotFoundException) { return SteamUtilsV011(); }
    }

    [DllImport("steam_api", EntryPoint = "SteamAPI_SteamUtils_v010", ExactSpelling = true)]
    private static extern nint SteamUtilsV010();

    [DllImport("steam_api", EntryPoint = "SteamAPI_SteamUtils_v011", ExactSpelling = true)]
    private static extern nint SteamUtilsV011();

    [DllImport("steam_api", EntryPoint = "SteamAPI_SteamUGC_v021", ExactSpelling = true)]
    private static extern nint SteamUgc();

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUser_GetSteamID", ExactSpelling = true)]
    private static extern ulong GetSteamId(nint self);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamFriends_GetPersonaName", ExactSpelling = true)]
    private static extern nint GetPersonaName(nint self);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUtils_IsAPICallCompleted", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool IsApiCallCompleted(nint self, ulong call, [MarshalAs(UnmanagedType.I1)] out bool failed);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUtils_GetAPICallResult", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool GetApiCallResult(nint self, ulong call, nint callback, int size, int expected, [MarshalAs(UnmanagedType.I1)] out bool failed);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest", ExactSpelling = true)]
    private static extern ulong CreateQueryUgcDetailsRequest(nint self, ulong[] ids, uint count);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SendQueryUGCRequest", ExactSpelling = true)]
    private static extern ulong SendQueryUgcRequest(nint self, ulong handle);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_GetQueryUGCResult", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool GetQueryUgcResultWin(nint self, ulong handle, uint index, out UgcDetailsWin details);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_GetQueryUGCResult", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool GetQueryUgcResultUnix(nint self, ulong handle, uint index, out UgcDetailsUnix details);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_GetQueryUGCStatistic", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool GetQueryUgcStatistic(nint self, ulong handle, uint index, int statistic, out ulong value);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_ReleaseQueryUGCRequest", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ReleaseQueryUgcRequest(nint self, ulong handle);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_CreateItem", ExactSpelling = true)]
    private static extern ulong CreateItem(nint self, uint consumerAppId, int fileType);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_StartItemUpdate", ExactSpelling = true)]
    private static extern ulong StartItemUpdate(nint self, uint consumerAppId, ulong id);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemTitle", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemTitle(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemDescription", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemDescription(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string description);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemUpdateLanguage", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemUpdateLanguage(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string language);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemVisibility", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemVisibility(nint self, ulong handle, int visibility);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemTags", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemTags(nint self, ulong handle, ref ParamStringArray tags, [MarshalAs(UnmanagedType.I1)] bool allowAdminTags);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemContent", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemContent(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string folder);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SetItemPreview", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetItemPreview(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string file);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_RemoveItemKeyValueTags", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RemoveItemKeyValueTags(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_AddItemKeyValueTag", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AddItemKeyValueTag(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_SubmitItemUpdate", ExactSpelling = true)]
    private static extern ulong SubmitItemUpdate(nint self, ulong handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string? changeNote);

    [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUGC_AddDependency", ExactSpelling = true)]
    private static extern ulong AddDependency(nint self, ulong parent, ulong child);
}
