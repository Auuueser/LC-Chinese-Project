using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;

namespace V81TestChn;

public enum SpeechPackAction
{
    [Description("无操作")]
    None,
    [Description("下载并安装语音包（需重启游戏）")]
    Install,
    [Description("卸载本地语音包")]
    Uninstall
}

internal enum SpeechPackOperationState
{
    Idle,
    Downloading,
    Extracting,
    CompletedNeedsRestart,
    Uninstalling,
    Uninstalled,
    Failed
}

internal readonly struct SpeechPackProgressSnapshot
{
    public SpeechPackProgressSnapshot(
        SpeechPackOperationState state,
        float progress,
        long downloadedBytes,
        long totalBytes,
        string statusText,
        string? errorMessage)
    {
        State = state;
        Progress = progress;
        DownloadedBytes = downloadedBytes;
        TotalBytes = totalBytes;
        StatusText = statusText ?? string.Empty;
        ErrorMessage = errorMessage;
    }

    public SpeechPackOperationState State { get; }
    public float Progress { get; }
    public long DownloadedBytes { get; }
    public long TotalBytes { get; }
    public string StatusText { get; }
    public string? ErrorMessage { get; }
}

internal static class SpeechPackManagerService
{
    internal const string SpeechCacheVersionDir = "speech-v1";

    internal const string UpstreamRuntimeUrl =
        "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.13.8/org.k2fsa.sherpa.onnx.runtime.win-x64.1.13.8.nupkg";

    internal const string UpstreamRuntimeArchiveSha256 =
        "2257C06893D1D90792EA3157606DE33A51122D935B6913BED5442D2FFB9E9BD7";

    internal const string UpstreamModelUrl =
        "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-paraformer-zh-small-2024-03-09.tar.bz2";

    internal const string UpstreamModelArchiveSha256 =
        "DA92B3DB5218C5BE53AAD53E57D1B6E63E7FC98A0E054FBDD6DBE18E9C6B1450";

    private const string InventoryFileName = "files.json";

    internal readonly struct TrustedSpeechFileSpec
    {
        public TrustedSpeechFileSpec(string relativePath, long expectedBytes, string expectedSha256)
        {
            RelativePath = relativePath;
            ExpectedBytes = expectedBytes;
            ExpectedSha256 = expectedSha256;
        }

        public string RelativePath { get; }
        public long ExpectedBytes { get; }
        public string ExpectedSha256 { get; }
    }

    internal static readonly TrustedSpeechFileSpec[] TrustedRequiredFiles =
    {
        new("V81SpeechWorker.exe", 146432L, "C4C7FF971F22984681518E6187252B6AA91011AD164DB3F3C75325D94ED808A5"),
        new("onnxruntime.dll", 17799168L, "7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25"),
        new("sherpa-onnx-c-api.dll", 4605952L, "2729A0DA3FBD20FB4E14E157F7CC0E00AF848B55F04121319D445C138AEBA214"),
        new("models/model.int8.onnx", 81828675L, "3EF6C19369B912F7CAF3CEF8E545C5CCD1A33D9D7EC792A46668DC41C4B229EC"),
        new("models/tokens.txt", 75352L, "4B2D964E18B9CF139B473003B6698FB2ED9A2A5EC55B93DAA677B28F578897AA")
    };

    internal static readonly TrustedSpeechFileSpec[] TrustedSupplementaryFiles =
    {
        new("licenses/onnxruntime-MIT.txt", 1073L, "2F07C72751AED99790B8A4869CF2311DF85A860B22DED05FA22803587A48922C"),
        new("licenses/onnxruntime-THIRD-PARTY-NOTICES.txt", 325054L, "0E07B95F3A8D6230037707C5C4A2B554D12C4CB67369669AC255635528FFCEE2"),
        new("licenses/Paraformer-MODEL-LICENSE.txt", 11358L, "CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30"),
        new("licenses/Paraformer-README.md", 152L, "D6AE99AC487417428A0685F518A52395580D3D204DA76B566A5EB20744D14A8D"),
        new("licenses/sherpa-onnx-Apache-2.0.txt", 11358L, "CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30"),
        new("source-manifest.json", 3070L, "A97105E58BFBAA5628BB59F42266ECC9D68B16FCAAEF6C36A471EE549B2D6C0E"),
        new("worker-source.json", 775L, "C76C59EE0E844C87BEFAB1AF9C3E3FFC1B8873083219A92A08C253E4C2287940")
    };

    private static readonly Dictionary<string, TrustedSpeechFileSpec> TrustedPayloadSpecs = BuildTrustedPayloadSpecs();
    private static readonly HashSet<string> AllowedPayloadRelativeFiles = BuildAllowedPayloadRelativeFiles();

    private const int DownloadBufferSize = 81920;
    private const long ProgressReportByteStep = 131072;
    private const double ProgressReportMinIntervalSeconds = 0.10;
    private const int MaxDownloadRedirects = 5;
    private const int MaxZipEntryCount = 1024;
    private const long MaxInventoryFileBytes = 4L * 1024L * 1024L;
    private const long MaxArchiveDownloadBytes = 1024L * 1024L * 1024L;
    private const long MaxRuntimeUncompressedBytes = 128L * 1024L * 1024L;
    private const long MaxModelUncompressedBytes = 256L * 1024L * 1024L;
    private const string TempRuntimeDownloadFileName = ".speech-runtime-download.tmp";
    private const string TempModelDownloadFileName = ".speech-model-download.tmp";
    private const string LegacyTempDownloadFileName = ".speech-pack-download.tmp";
    private const string StagingDirectoryName = ".speech-pack-staging";
    private const string BackupDirectoryName = ".speech-pack-backup";
    private const string SpeechDirectoryName = "speech";
    private const string CacheCompanyDirectoryName = "LC_Chinese_Project";
    private const string SpeechCacheVersionPrefix = "speech-v";

    private static readonly Dictionary<string, string> RuntimeNupkgAllowlist =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["runtimes/win-x64/native/sherpa-onnx-c-api.dll"] = "sherpa-onnx-c-api.dll",
            ["runtimes/win-x64/native/onnxruntime.dll"] = "onnxruntime.dll"
        };

    private static readonly Dictionary<string, string> ModelTarBz2Allowlist =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["model.int8.onnx"] = "models/model.int8.onnx",
            ["tokens.txt"] = "models/tokens.txt"
        };

    private static readonly string[] PluginDownloadedRuntimeFiles =
    {
        "onnxruntime.dll",
        "sherpa-onnx-c-api.dll",
        "models/model.int8.onnx",
        "models/tokens.txt"
    };

    private static readonly string[] RequiredRelativeFiles =
    {
        "V81SpeechWorker.exe",
        "onnxruntime.dll",
        "sherpa-onnx-c-api.dll",
        "models/model.int8.onnx",
        "models/tokens.txt"
    };

    private static readonly object SyncRoot = new();
    private static ConfigEntry<bool>? _promptOnStartupEntry;
    private static ConfigEntry<SpeechPackAction>? _actionEntry;
    private static string _pluginDirectory = string.Empty;
    private static string? _runtimeUrlOverride;
    private static string? _modelUrlOverride;
    private static string? _runtimeArchiveSha256Override;
    private static string? _modelArchiveSha256Override;
    private static string? _cacheRootOverride;
    private static bool _initialized;
    private static volatile bool _isInstalled;
    private static volatile bool _promptOnStartupCache = true;
    private static volatile bool _pendingRestartAfterInstall;
    private static volatile bool _isBusy;
    private static int _pendingAction;
    private static int _pendingManualPrompt;
    private static int _suppressActionCallback;
    private static long _operationGeneration;
    private static long _progressSequence;
    private static long _lastNotifiedSequence;
    private static CancellationTokenSource? _activeCts;
    private static SpeechPackProgressSnapshot _snapshot = new(
        SpeechPackOperationState.Idle, 0f, 0L, 0L, string.Empty, null);

    internal static bool IsInstalled => _isInstalled;
    internal static bool PromptOnStartupEnabled => _promptOnStartupCache;
    internal static bool ShouldPromptOnStartup =>
        _initialized && !_isInstalled && !_pendingRestartAfterInstall && _promptOnStartupCache;
    internal static bool PendingRestartAfterInstall => _pendingRestartAfterInstall;
    internal static bool IsBusy => _isBusy;
    internal static bool HasOutdatedCachedSpeechPack
    {
        get
        {
            if (_isInstalled) return false;
            var cacheRoot = ResolveCacheRoot();
            if (string.IsNullOrWhiteSpace(cacheRoot) || !Directory.Exists(cacheRoot) || IsReparsePoint(cacheRoot))
            {
                return false;
            }

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(cacheRoot))
                {
                    var name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name) ||
                        !name.StartsWith(SpeechCacheVersionPrefix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, SpeechCacheVersionDir, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        if (!IsReparsePoint(dir))
                        {
                            return true;
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }

            return false;
        }
    }

    internal static event Action<SpeechPackProgressSnapshot>? ProgressChanged;
    internal static event Action? ManualPromptRequested;

    internal static void SetUpstreamUrlsForTesting(string? runtimeUrl, string? modelUrl)
    {
        lock (SyncRoot)
        {
            _runtimeUrlOverride = string.IsNullOrWhiteSpace(runtimeUrl) ? null : runtimeUrl.Trim();
            _modelUrlOverride = string.IsNullOrWhiteSpace(modelUrl) ? null : modelUrl.Trim();
        }
    }

    internal static void SetUpstreamArchiveHashesForTesting(string? runtimeSha256, string? modelSha256)
    {
        lock (SyncRoot)
        {
            _runtimeArchiveSha256Override = runtimeSha256 == null ? null : runtimeSha256.Trim();
            _modelArchiveSha256Override = modelSha256 == null ? null : modelSha256.Trim();
        }
    }

    internal static void SetCacheRootForTesting(string? cacheRoot)
    {
        lock (SyncRoot)
        {
            _cacheRootOverride = string.IsNullOrWhiteSpace(cacheRoot)
                ? null
                : Path.GetFullPath(cacheRoot);
        }

        RefreshInstalledState();
    }

    internal static string ResolveCacheRoot()
    {
        string? overrideRoot;
        lock (SyncRoot)
        {
            overrideRoot = _cacheRootOverride;
        }

        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            return overrideRoot!;
        }

        string? bepInExRoot = null;
        try { bepInExRoot = BepInEx.Paths.BepInExRootPath; }
        catch (Exception) { }

        if (!string.IsNullOrWhiteSpace(bepInExRoot))
        {
            return Path.Combine(Path.GetFullPath(bepInExRoot), "cache", CacheCompanyDirectoryName);
        }

        var pluginDir = _pluginDirectory;
        if (!string.IsNullOrWhiteSpace(pluginDir))
        {
            try
            {
                var current = new DirectoryInfo(pluginDir);
                while (current != null)
                {
                    if (string.Equals(current.Name, "BepInEx", StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.Combine(current.FullName, "cache", CacheCompanyDirectoryName);
                    }

                    current = current.Parent;
                }
            }
            catch (Exception) { }

            return Path.Combine(Path.GetFullPath(pluginDir), ".speech-cache", CacheCompanyDirectoryName);
        }

        return string.Empty;
    }

    internal static string GetSpeechCacheDirectory()
    {
        var cacheRoot = ResolveCacheRoot();
        return string.IsNullOrWhiteSpace(cacheRoot)
            ? string.Empty
            : Path.Combine(cacheRoot, SpeechCacheVersionDir);
    }

    internal static void Initialize(string pluginDirectory, ConfigFile config)
    {
        if (string.IsNullOrWhiteSpace(pluginDirectory))
            throw new ArgumentException("Plugin directory is required.", nameof(pluginDirectory));
        if (config == null)
            throw new ArgumentNullException(nameof(config));

        if (_initialized)
        {
            Shutdown();
        }

        _pluginDirectory = Path.GetFullPath(pluginDirectory);
        try
        {
            var cacheRoot = ResolveCacheRoot();
            if (!string.IsNullOrWhiteSpace(cacheRoot))
            {
                RecoverInterruptedSwap(
                    GetValidatedCacheTargetDirectory(cacheRoot),
                    Path.Combine(cacheRoot, BackupDirectoryName));
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning(
                $"SpeechPackManagerService cache startup recovery skipped (will retry on next install/uninstall): {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            RecoverInterruptedSwap(
                GetValidatedSpeechTargetDirectory(_pluginDirectory),
                Path.Combine(_pluginDirectory, BackupDirectoryName));
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning(
                $"SpeechPackManagerService startup recovery skipped (will retry on next install/uninstall): {ex.GetType().Name}: {ex.Message}");
        }

        _promptOnStartupEntry = config.Bind(
            ConfigSections.SpeechInput,
            "PromptSpeechPackInstall",
            true,
            "未安装离线语音转文字包时，在主菜单弹窗询问是否安装。勾选弹窗内的“不再询问”或关闭此项后将不再自动弹出。");

        _actionEntry = config.Bind(
            ConfigSections.SpeechInput,
            "SpeechPackAction",
            SpeechPackAction.None,
            "语音包管理操作：选择“下载并安装语音包”从官方组件源（NuGet / sherpa-onnx）下载并自动校验安装（完成后需重启游戏）；选择“卸载本地语音包”清理离线语音文件以释放空间。执行后会自动复位为“无操作”。");

        _promptOnStartupCache = _promptOnStartupEntry.Value;
        _promptOnStartupEntry.SettingChanged += OnPromptOnStartupSettingChanged;
        _actionEntry.SettingChanged += OnActionSettingChanged;

        try
        {
            LiveConfigRegistration.RegisterBool(_promptOnStartupEntry);
            LiveConfigRegistration.RegisterEnum(_actionEntry);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"SpeechPackManagerService LiveConfig registration skipped: {ex.GetType().Name}: {ex.Message}");
        }

        var initialAction = _actionEntry.Value;
        if (Enum.IsDefined(typeof(SpeechPackAction), initialAction) && initialAction != SpeechPackAction.None)
        {
            Interlocked.Exchange(ref _pendingAction, (int)initialAction);
            ResetActionEntryToNone();
        }
        else
        {
            Interlocked.Exchange(ref _pendingAction, (int)SpeechPackAction.None);
        }

        Interlocked.Exchange(ref _pendingManualPrompt, 0);

        lock (SyncRoot)
        {
            _operationGeneration++;
            _pendingRestartAfterInstall = false;
            _isBusy = false;
            _snapshot = new SpeechPackProgressSnapshot(
                SpeechPackOperationState.Idle, 0f, 0L, 0L, string.Empty, null);
            _progressSequence = 0;
            _lastNotifiedSequence = 0;
            _initialized = true;
        }

        RefreshInstalledState();
    }

    internal static SpeechPackProgressSnapshot GetProgressSnapshot()
    {
        lock (SyncRoot)
        {
            return _snapshot;
        }
    }

    internal static void SetPromptOnStartup(bool enabled)
    {
        _promptOnStartupCache = enabled;
        var entry = _promptOnStartupEntry;
        if (entry != null && entry.Value != enabled)
        {
            entry.Value = enabled;
        }
    }

    internal static bool StartInstallAsync()
    {
        string pluginDir;
        string cacheRoot;
        Uri runtimeUri;
        Uri modelUri;
        string? runtimeArchiveShaOverride;
        string? modelArchiveShaOverride;
        CancellationTokenSource cts;
        long generation;

        lock (SyncRoot)
        {
            if (!_initialized || string.IsNullOrEmpty(_pluginDirectory))
            {
                SetSnapshotLocked(
                    SpeechPackOperationState.Failed, 0f, 0L, 0L,
                    "离线语音包安装失败", "语音包管理器尚未初始化。");
                return false;
            }

            if (_isBusy)
            {
                return false;
            }

            var runtimeUrl = _runtimeUrlOverride ?? UpstreamRuntimeUrl;
            if (!TryValidateDownloadUrl(runtimeUrl, out runtimeUri!, out var runtimeUrlError))
            {
                SetSnapshotLocked(
                    SpeechPackOperationState.Failed, 0f, 0L, 0L,
                    "下载地址无效", runtimeUrlError);
                Plugin.Log?.LogWarning("Speech runtime download rejected: " + runtimeUrlError);
                return false;
            }

            var modelUrl = _modelUrlOverride ?? UpstreamModelUrl;
            if (!TryValidateDownloadUrl(modelUrl, out modelUri!, out var modelUrlError))
            {
                SetSnapshotLocked(
                    SpeechPackOperationState.Failed, 0f, 0L, 0L,
                    "下载地址无效", modelUrlError);
                Plugin.Log?.LogWarning("Speech model download rejected: " + modelUrlError);
                return false;
            }

            cacheRoot = ResolveCacheRoot();
            if (string.IsNullOrWhiteSpace(cacheRoot))
            {
                SetSnapshotLocked(
                    SpeechPackOperationState.Failed, 0f, 0L, 0L,
                    "离线语音包安装失败", "无法确定语音包缓存目录。");
                return false;
            }

            pluginDir = _pluginDirectory;
            runtimeArchiveShaOverride = _runtimeArchiveSha256Override;
            modelArchiveShaOverride = _modelArchiveSha256Override;
            cts = new CancellationTokenSource();
            _activeCts = cts;
            _isBusy = true;
            generation = ++_operationGeneration;
            SetSnapshotLocked(
                SpeechPackOperationState.Downloading, 0f, 0L, 0L,
                "正在连接官方组件源…", null);
        }

        var task = Task.Run(() => RunInstallAsync(
            pluginDir,
            cacheRoot,
            runtimeUri,
            modelUri,
            runtimeArchiveShaOverride,
            modelArchiveShaOverride,
            cts,
            generation));
        SpeechWorkerClient.Forget(task);
        return true;
    }

    internal static void CancelInstall()
    {
        CancellationTokenSource? cts;
        lock (SyncRoot)
        {
            cts = _activeCts;
        }

        if (cts == null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    internal static bool StartUninstallAsync()
    {
        string pluginDir;
        long generation;

        lock (SyncRoot)
        {
            if (!_initialized || string.IsNullOrEmpty(_pluginDirectory))
            {
                SetSnapshotLocked(
                    SpeechPackOperationState.Failed, 0f, 0L, 0L,
                    "卸载语音包失败", "语音包管理器尚未初始化。");
                return false;
            }

            if (_isBusy)
            {
                return false;
            }

            pluginDir = _pluginDirectory;
            _isBusy = true;
            generation = ++_operationGeneration;
            SetSnapshotLocked(
                SpeechPackOperationState.Uninstalling, 0f, 0L, 0L,
                "正在卸载本地离线语音包…", null);
        }

        var task = Task.Run(() => RunUninstallAsync(pluginDir, generation));
        SpeechWorkerClient.Forget(task);
        return true;
    }

    internal static bool ConsumePendingManualPrompt()
        => Interlocked.Exchange(ref _pendingManualPrompt, 0) != 0;

    internal static void PumpMainThread()
    {
        if (!_initialized || Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        var pending = (SpeechPackAction)Interlocked.Exchange(ref _pendingAction, (int)SpeechPackAction.None);
        if (pending != SpeechPackAction.None)
        {
            ResetActionEntryToNone();
            if (pending == SpeechPackAction.Install)
            {
                StartInstallAsync();
                TryInvokeManualPromptRequested();
            }
            else if (pending == SpeechPackAction.Uninstall)
            {
                StartUninstallAsync();
                TryInvokeManualPromptRequested();
            }
        }

        SpeechPackProgressSnapshot snapshotToEmit;
        bool shouldEmit;
        lock (SyncRoot)
        {
            shouldEmit = _progressSequence != _lastNotifiedSequence;
            snapshotToEmit = _snapshot;
            if (shouldEmit)
            {
                _lastNotifiedSequence = _progressSequence;
            }
        }

        if (shouldEmit)
        {
            TryInvokeProgressChanged(snapshotToEmit);
        }
    }

    internal static void Shutdown()
    {
        CancellationTokenSource? cts;
        lock (SyncRoot)
        {
            _initialized = false;
            _operationGeneration++;
            _isBusy = false;
            cts = _activeCts;
            _activeCts = null;
        }

        if (cts != null)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        if (_promptOnStartupEntry != null)
        {
            _promptOnStartupEntry.SettingChanged -= OnPromptOnStartupSettingChanged;
            _promptOnStartupEntry = null;
        }

        if (_actionEntry != null)
        {
            _actionEntry.SettingChanged -= OnActionSettingChanged;
            _actionEntry = null;
        }

        Interlocked.Exchange(ref _pendingAction, (int)SpeechPackAction.None);
        Interlocked.Exchange(ref _pendingManualPrompt, 0);
        ProgressChanged = null;
        ManualPromptRequested = null;
    }

    internal static bool HasAllRequiredFiles(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        for (var i = 0; i < RequiredRelativeFiles.Length; i++)
        {
            var fullPath = Path.Combine(directory, RequiredRelativeFiles[i].Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath)) return false;
        }
        return true;
    }

    internal static void RefreshInstalledState()
    {
        var cacheDir = GetSpeechCacheDirectory();
        if (!string.IsNullOrEmpty(cacheDir) && HasAllRequiredFiles(cacheDir))
        {
            _isInstalled = true;
            return;
        }

        var pluginDir = _pluginDirectory;
        if (!string.IsNullOrEmpty(pluginDir) && HasAllRequiredFiles(Path.Combine(pluginDir, SpeechDirectoryName)))
        {
            _isInstalled = true;
            return;
        }

        foreach (var legacyDir in GetLegacySpeechDirectories())
        {
            if (HasAllRequiredFiles(legacyDir))
            {
                _isInstalled = true;
                return;
            }
        }

        _isInstalled = false;
    }

    private static IEnumerable<string> GetLegacySpeechDirectories()
    {
        string? bepInExRoot = null;
        try { bepInExRoot = BepInEx.Paths.BepInExRootPath; }
        catch (Exception) { }

        if (string.IsNullOrEmpty(bepInExRoot)) yield break;
        yield return Path.Combine(bepInExRoot, "monomod", "Aueser-LC_Chinese_Project", "V81SpeechWorker");
        yield return Path.Combine(bepInExRoot, "monomod", "V81SpeechWorker");
    }

    private static void OnPromptOnStartupSettingChanged(object? sender, EventArgs args)
    {
        if (_promptOnStartupEntry != null)
        {
            _promptOnStartupCache = _promptOnStartupEntry.Value;
        }
    }

    private static void OnActionSettingChanged(object? sender, EventArgs args)
    {
        if (Volatile.Read(ref _suppressActionCallback) != 0 || _actionEntry == null)
        {
            return;
        }

        var action = _actionEntry.Value;
        if (!Enum.IsDefined(typeof(SpeechPackAction), action) || action == SpeechPackAction.None)
        {
            return;
        }

        Interlocked.Exchange(ref _pendingAction, (int)action);
    }

    private static void ResetActionEntryToNone()
    {
        var entry = _actionEntry;
        if (entry == null || entry.Value == SpeechPackAction.None)
        {
            return;
        }

        if (Interlocked.Exchange(ref _suppressActionCallback, 1) != 0)
        {
            return;
        }

        try
        {
            entry.Value = SpeechPackAction.None;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"Failed to reset SpeechPackAction config entry: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _suppressActionCallback, 0);
        }
    }

    private static async Task RunInstallAsync(
        string pluginDir,
        string cacheRoot,
        Uri runtimeUri,
        Uri modelUri,
        string? runtimeArchiveShaOverride,
        string? modelArchiveShaOverride,
        CancellationTokenSource cts,
        long generation)
    {
        var token = cts.Token;
        var tempRuntimePath = Path.Combine(cacheRoot, TempRuntimeDownloadFileName);
        var tempModelPath = Path.Combine(cacheRoot, TempModelDownloadFileName);
        var stagingDir = Path.Combine(cacheRoot, StagingDirectoryName);
        var backupDir = Path.Combine(cacheRoot, BackupDirectoryName);

        long totalDownloadedBytes = 0L;
        long totalExpectedBytes = 0L;

        try
        {
            // Step 1: Verify bundled V81SpeechWorker.exe BEFORE downloading anything.
            token.ThrowIfCancellationRequested();
            var bundledWorkerPath = VerifyBundledSpeechWorker(pluginDir, token);

            var targetDir = GetValidatedCacheTargetDirectory(cacheRoot);
            Directory.CreateDirectory(cacheRoot);
            if (IsReparsePoint(cacheRoot))
            {
                throw new IOException("语音包缓存目录为符号链接/挂载点，已拒绝安装。");
            }

            SafeDeleteFile(tempRuntimePath);
            SafeDeleteFile(tempModelPath);
            SafeDeleteDirectory(stagingDir);

            // Step 2: Download official runtime .nupkg (0%..15%) and verify SHA-256.
            var (runtimeDownloaded, runtimeTotal) = await DownloadArchiveAsync(
                runtimeUri,
                tempRuntimePath,
                generation,
                0.00f,
                0.15f,
                "正在下载官方推理引擎 (1/2)...",
                token).ConfigureAwait(false);
            totalDownloadedBytes = runtimeDownloaded;
            totalExpectedBytes = runtimeTotal;

            token.ThrowIfCancellationRequested();
            var expectedRuntimeArchiveSha = ResolveExpectedArchiveSha256(
                runtimeUri, UpstreamRuntimeUrl, UpstreamRuntimeArchiveSha256, runtimeArchiveShaOverride);
            if (!string.IsNullOrEmpty(expectedRuntimeArchiveSha))
            {
                var actualRuntimeArchiveSha = ComputeFileSha256Hex(tempRuntimePath, token);
                if (!string.Equals(actualRuntimeArchiveSha, expectedRuntimeArchiveSha, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("官方推理引擎压缩包 SHA256 校验失败，已取消安装。");
                }
            }

            // Step 3: Download official ASR model .tar.bz2 (15%..85%) and verify SHA-256.
            var (modelDownloaded, modelTotal) = await DownloadArchiveAsync(
                modelUri,
                tempModelPath,
                generation,
                0.15f,
                0.85f,
                "正在下载官方语音模型 (2/2)...",
                token).ConfigureAwait(false);
            totalDownloadedBytes = runtimeDownloaded + modelDownloaded;
            totalExpectedBytes = runtimeTotal > 0 && modelTotal > 0
                ? runtimeTotal + modelTotal
                : totalDownloadedBytes;

            token.ThrowIfCancellationRequested();
            var expectedModelArchiveSha = ResolveExpectedArchiveSha256(
                modelUri, UpstreamModelUrl, UpstreamModelArchiveSha256, modelArchiveShaOverride);
            if (!string.IsNullOrEmpty(expectedModelArchiveSha))
            {
                var actualModelArchiveSha = ComputeFileSha256Hex(tempModelPath, token);
                if (!string.Equals(actualModelArchiveSha, expectedModelArchiveSha, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("官方语音模型压缩包 SHA256 校验失败，已取消安装。");
                }
            }

            // Step 4: Extract allowlisted components into staging dir (85%..100%) and verify all 5 files.
            PublishProgress(
                generation,
                SpeechPackOperationState.Extracting,
                0.85f,
                totalDownloadedBytes,
                totalExpectedBytes,
                "正在校验并解压官方语音组件...",
                null);

            ExtractAndVerifyUpstreamComponents(
                tempRuntimePath,
                tempModelPath,
                bundledWorkerPath,
                stagingDir,
                totalDownloadedBytes,
                totalExpectedBytes,
                generation,
                token);

            token.ThrowIfCancellationRequested();

            // Step 5: Atomically swap staging dir into BepInEx/cache/LC_Chinese_Project/speech-v1/.
            PublishProgress(
                generation,
                SpeechPackOperationState.Extracting,
                0.98f,
                totalDownloadedBytes,
                totalExpectedBytes,
                "正在部署离线语音包文件…",
                null);

            var pluginSpeechDir = Path.Combine(pluginDir, SpeechDirectoryName);
            if (Directory.Exists(pluginSpeechDir))
            {
                WaitForSpeechWorkerExit(pluginSpeechDir, TimeSpan.FromSeconds(2));
            }

            SwapSpeechDirectoryAtomically(stagingDir, targetDir, backupDir, token);

            SafeDeleteDirectory(backupDir);
            SafeDeleteDirectory(stagingDir);
            SafeDeleteFile(tempRuntimePath);
            SafeDeleteFile(tempModelPath);

            // Step 6: Clean any obsolete speech-v* sibling cache directories (skipping reparse points).
            CleanupObsoleteSpeechCacheDirectories(cacheRoot);

            _pendingRestartAfterInstall = true;
            RefreshInstalledState();
            SpeechInputService.QueueInstalledPayloadRefresh();

            PublishProgress(
                generation,
                SpeechPackOperationState.CompletedNeedsRestart,
                1f,
                totalDownloadedBytes,
                totalExpectedBytes > 0 ? totalExpectedBytes : totalDownloadedBytes,
                "离线语音包安装完成，请重启游戏以启用语音转文字。",
                null);

            Plugin.Log?.LogInfo(
                $"Offline speech pack installed successfully to '{targetDir}'. Please restart the game to enable speech-to-text.");
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            SafeDeleteDirectory(stagingDir);
            SafeDeleteFile(tempRuntimePath);
            SafeDeleteFile(tempModelPath);

            PublishProgress(
                generation,
                SpeechPackOperationState.Idle,
                0f,
                0L,
                0L,
                "已取消离线语音包下载。",
                null);

            Plugin.Log?.LogInfo("Offline speech pack download cancelled.");
        }
        catch (Exception ex)
        {
            SafeDeleteDirectory(stagingDir);
            SafeDeleteFile(tempRuntimePath);
            SafeDeleteFile(tempModelPath);
            RefreshInstalledState();

            var friendlyError = FormatUserError(ex, isUninstall: false);
            PublishProgress(
                generation,
                SpeechPackOperationState.Failed,
                0f,
                totalDownloadedBytes,
                totalExpectedBytes,
                "离线语音包安装失败",
                friendlyError);

            Plugin.Log?.LogWarning($"Offline speech pack install failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            lock (SyncRoot)
            {
                if (ReferenceEquals(_activeCts, cts))
                {
                    _activeCts = null;
                }

                if (_operationGeneration == generation)
                {
                    _isBusy = false;
                }
            }

            cts.Dispose();
        }
    }

    private static async Task<(long DownloadedBytes, long TotalBytes)> DownloadArchiveAsync(
        Uri downloadUri,
        string tempArchivePath,
        long generation,
        float progressStart,
        float progressEnd,
        string statusText,
        CancellationToken token)
    {
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }
        catch (Exception) { }

        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };
        using var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"LC-Chinese-Project/{Plugin.PluginVersion}");

        using var clientCancelReg = token.Register(() =>
        {
            try { client.CancelPendingRequests(); }
            catch (Exception) { }
        });

        HttpResponseMessage? response = null;
        try
        {
            var currentUri = downloadUri;
            for (var redirectCount = 0; ; redirectCount++)
            {
                token.ThrowIfCancellationRequested();
                var candidateResponse = await client.GetAsync(
                    currentUri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);

                if (IsRedirectStatusCode(candidateResponse.StatusCode))
                {
                    var location = candidateResponse.Headers.Location;
                    candidateResponse.Dispose();

                    if (redirectCount >= MaxDownloadRedirects)
                    {
                        throw new HttpRequestException($"下载重定向次数过多（超过 {MaxDownloadRedirects} 次）。");
                    }

                    if (location == null)
                    {
                        throw new HttpRequestException("下载服务器返回了缺少目标地址的重定向响应。");
                    }

                    Uri? nextUri;
                    if (location.IsAbsoluteUri)
                    {
                        nextUri = location;
                    }
                    else if (!Uri.TryCreate(currentUri, location, out nextUri))
                    {
                        throw new InvalidOperationException("下载服务器返回了无效的重定向地址。");
                    }

                    if (!TryValidateRedirectTarget(currentUri, nextUri, out var redirectError))
                    {
                        throw new InvalidOperationException(redirectError);
                    }

                    currentUri = nextUri;
                    continue;
                }

                response = candidateResponse;
                break;
            }

            var activeResponse = response!;
            using var responseCancelReg = token.Register(() =>
            {
                try { activeResponse.Dispose(); }
                catch (Exception) { }
            });

            if (!activeResponse.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"服务器返回 HTTP {(int)activeResponse.StatusCode} ({activeResponse.ReasonPhrase ?? "Error"})");
            }

            var finalUri = activeResponse.RequestMessage?.RequestUri ?? currentUri;
            if (!TryValidateDownloadUrl(finalUri.AbsoluteUri, out _, out var finalUrlError))
            {
                throw new InvalidOperationException($"不支持的最终下载地址：{finalUrlError}");
            }

            var totalBytes = activeResponse.Content.Headers.ContentLength ?? -1L;
            if (totalBytes < 0) totalBytes = -1L;
            if (totalBytes > MaxArchiveDownloadBytes)
            {
                throw new InvalidDataException("语音包压缩包体积超出安全上限（1 GB）。");
            }

            long downloadedBytes = 0L;
            long lastReportedBytes = 0L;
            var minIntervalTicks = (long)(Stopwatch.Frequency * ProgressReportMinIntervalSeconds);
            var lastReportTicks = Stopwatch.GetTimestamp();

            PublishProgress(
                generation,
                SpeechPackOperationState.Downloading,
                progressStart,
                0L,
                totalBytes,
                statusText,
                null);

            using (var sourceStream = await activeResponse.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var targetStream = new FileStream(
                tempArchivePath, FileMode.Create, FileAccess.Write, FileShare.None, DownloadBufferSize, useAsync: true))
            {
                var buffer = new byte[DownloadBufferSize];
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var read = await sourceStream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                    if (read <= 0) break;

                    downloadedBytes += read;
                    if (downloadedBytes > MaxArchiveDownloadBytes)
                    {
                        throw new InvalidDataException("语音包下载体积超出安全上限（1 GB）。");
                    }

                    await targetStream.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);

                    var nowTicks = Stopwatch.GetTimestamp();
                    if (downloadedBytes - lastReportedBytes >= ProgressReportByteStep
                        || nowTicks - lastReportTicks >= minIntervalTicks)
                    {
                        lastReportedBytes = downloadedBytes;
                        lastReportTicks = nowTicks;

                        var fileProgress = totalBytes > 0
                            ? Math.Min(1f, (float)downloadedBytes / totalBytes)
                            : 0f;
                        var overallProgress = progressStart + (progressEnd - progressStart) * fileProgress;

                        PublishProgress(
                            generation,
                            SpeechPackOperationState.Downloading,
                            overallProgress,
                            downloadedBytes,
                            totalBytes,
                            statusText,
                            null);
                    }
                }

                await targetStream.FlushAsync(token).ConfigureAwait(false);
            }

            if (downloadedBytes <= 0)
            {
                throw new InvalidDataException("下载到的语音包文件为空。");
            }

            if (totalBytes > 0 && downloadedBytes != totalBytes)
            {
                throw new IOException($"语音包下载不完整（已下载 {downloadedBytes} 字节，预期 {totalBytes} 字节）。");
            }

            PublishProgress(
                generation,
                SpeechPackOperationState.Downloading,
                progressEnd,
                downloadedBytes,
                totalBytes > 0 ? totalBytes : downloadedBytes,
                statusText,
                null);

            return (downloadedBytes, totalBytes > 0 ? totalBytes : downloadedBytes);
        }
        finally
        {
            response?.Dispose();
        }
    }

    private static string VerifyBundledSpeechWorker(string pluginDir, CancellationToken token)
    {
        var pluginSpeechDir = GetValidatedSpeechTargetDirectory(pluginDir);
        if (!Directory.Exists(pluginSpeechDir) || IsReparsePoint(pluginSpeechDir))
        {
            throw new InvalidDataException("未找到内置语音工作进程（speech/V81SpeechWorker.exe），请重新安装汉化模组后再试。");
        }

        var workerSpec = TrustedRequiredFiles[0];
        if (!string.Equals(workerSpec.RelativePath, "V81SpeechWorker.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("内置语音工作进程校验元数据异常。");
        }

        if (HasReparsePointInRelativePath(pluginSpeechDir, workerSpec.RelativePath))
        {
            throw new InvalidDataException("内置语音工作进程路径为符号链接，已拒绝安装。");
        }

        var workerPath = ResolveChildPathInsideDirectory(pluginSpeechDir, workerSpec.RelativePath);
        var info = new FileInfo(workerPath);
        if (!info.Exists)
        {
            throw new InvalidDataException("未找到内置语音工作进程（speech/V81SpeechWorker.exe），请重新安装汉化模组后再试。");
        }

        if (info.Length != workerSpec.ExpectedBytes)
        {
            throw new InvalidDataException("内置语音工作进程（speech/V81SpeechWorker.exe）文件大小不匹配，请重新安装汉化模组后再试。");
        }

        var actualHash = ComputeFileSha256Hex(workerPath, token);
        if (!string.Equals(actualHash, workerSpec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("内置语音工作进程（speech/V81SpeechWorker.exe）SHA256 校验失败，请重新安装汉化模组后再试。");
        }

        return workerPath;
    }

    private static string? ResolveExpectedArchiveSha256(
        Uri downloadUri,
        string canonicalUrl,
        string canonicalSha256,
        string? overrideSha256)
    {
        if (overrideSha256 != null)
        {
            return overrideSha256.Length == 0 ? null : overrideSha256;
        }

        if (string.Equals(downloadUri.AbsoluteUri, canonicalUrl, StringComparison.OrdinalIgnoreCase)
            || !downloadUri.IsLoopback)
        {
            return canonicalSha256;
        }

        return null;
    }

    private static void ExtractAndVerifyUpstreamComponents(
        string runtimeArchivePath,
        string modelArchivePath,
        string bundledWorkerPath,
        string stagingDir,
        long downloadedBytes,
        long totalBytes,
        long generation,
        CancellationToken token)
    {
        Directory.CreateDirectory(stagingDir);

        ExtractAllowlistedRuntimeNupkg(runtimeArchivePath, stagingDir, token);

        PublishProgress(
            generation,
            SpeechPackOperationState.Extracting,
            0.88f,
            downloadedBytes,
            totalBytes,
            "正在校验并解压官方语音组件...",
            null);

        var minIntervalTicks = (long)(Stopwatch.Frequency * ProgressReportMinIntervalSeconds);
        var lastReportTicks = Stopwatch.GetTimestamp();
        UpstreamArchiveExtractor.ExtractAllowlistedTarBz2(
            modelArchivePath,
            stagingDir,
            ModelTarBz2Allowlist,
            MaxModelUncompressedBytes,
            token,
            progress =>
            {
                var clamped = float.IsNaN(progress) || float.IsInfinity(progress)
                    ? 0f
                    : Math.Max(0f, Math.Min(1f, progress));
                var nowTicks = Stopwatch.GetTimestamp();
                if (clamped < 0.999f && nowTicks - lastReportTicks < minIntervalTicks)
                {
                    return;
                }

                lastReportTicks = nowTicks;
                PublishProgress(
                    generation,
                    SpeechPackOperationState.Extracting,
                    0.88f + clamped * 0.08f,
                    downloadedBytes,
                    totalBytes,
                    "正在校验并解压官方语音组件...",
                    null);
            });

        token.ThrowIfCancellationRequested();

        var stagedWorkerPath = ResolveChildPathInsideDirectory(stagingDir, "V81SpeechWorker.exe");
        File.Copy(bundledWorkerPath, stagedWorkerPath, overwrite: true);
        WriteRuntimeInventoryFile(stagingDir);

        PublishProgress(
            generation,
            SpeechPackOperationState.Extracting,
            0.97f,
            downloadedBytes,
            totalBytes,
            "正在校验语音包文件 SHA256 哈希…",
            null);

        VerifyExtractedPayloadHashes(stagingDir, token);
    }

    private static void ExtractAllowlistedRuntimeNupkg(
        string runtimeArchivePath,
        string stagingDir,
        CancellationToken token)
    {
        using var archive = ZipFile.OpenRead(runtimeArchivePath);
        if (archive.Entries.Count == 0)
        {
            throw new InvalidDataException("官方推理引擎压缩包为空。");
        }

        if (archive.Entries.Count > MaxZipEntryCount)
        {
            throw new InvalidDataException($"官方推理引擎压缩包条目数超出限制（{archive.Entries.Count}）。");
        }

        var extractedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long actualTotalWritten = 0L;
        var buffer = new byte[DownloadBufferSize];

        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var rawName = entry.FullName;
            if (string.IsNullOrWhiteSpace(rawName)
                || rawName.EndsWith("/", StringComparison.Ordinal)
                || rawName.EndsWith("\\", StringComparison.Ordinal))
            {
                continue;
            }

            if (rawName.IndexOf('\0') >= 0 || rawName.IndexOf(':') >= 0)
            {
                continue;
            }

            var candidate = rawName.Replace('\\', '/');
            while (candidate.StartsWith("./", StringComparison.Ordinal))
            {
                candidate = candidate.Substring(2);
            }

            if (!RuntimeNupkgAllowlist.TryGetValue(candidate, out var targetRelative))
            {
                continue;
            }

            _ = ValidateAndNormalizeZipEntryPath(candidate);
            if (!extractedTargets.Add(targetRelative))
            {
                throw new InvalidDataException($"官方推理引擎压缩包包含重复条目：{targetRelative}");
            }

            if (entry.Length < 0 || entry.Length > MaxRuntimeUncompressedBytes)
            {
                throw new InvalidDataException($"官方推理引擎压缩包条目大小无效：{rawName}");
            }

            var destinationPath = ResolveChildPathInsideDirectory(stagingDir, targetRelative);
            var parentDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            using var entryStream = entry.Open();
            using var outStream = new FileStream(
                destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, DownloadBufferSize);
            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                actualTotalWritten += read;
                if (actualTotalWritten > MaxRuntimeUncompressedBytes)
                {
                    throw new InvalidDataException("官方推理引擎解压体积超出安全上限。");
                }

                outStream.Write(buffer, 0, read);
            }
        }

        var missing = new List<string>();
        foreach (var expectedTarget in RuntimeNupkgAllowlist.Values)
        {
            if (!extractedTargets.Contains(expectedTarget))
            {
                missing.Add(expectedTarget);
            }
        }

        if (missing.Count > 0)
        {
            throw new InvalidDataException("官方推理引擎压缩包缺少必要组件文件：" + string.Join(", ", missing));
        }
    }

    private static void WriteRuntimeInventoryFile(string stagingDir)
    {
        var array = new JArray();
        for (var i = 0; i < TrustedRequiredFiles.Length; i++)
        {
            var spec = TrustedRequiredFiles[i];
            array.Add(new JObject
            {
                ["path"] = spec.RelativePath,
                ["size"] = spec.ExpectedBytes,
                ["sha256"] = spec.ExpectedSha256
            });
        }

        var inventoryPath = ResolveChildPathInsideDirectory(stagingDir, InventoryFileName);
        File.WriteAllText(inventoryPath, array.ToString(Newtonsoft.Json.Formatting.Indented));
    }

    internal static void CleanupObsoleteSpeechCacheDirectories(string cacheRoot)
    {
        if (string.IsNullOrWhiteSpace(cacheRoot) || !Directory.Exists(cacheRoot) || IsReparsePoint(cacheRoot))
        {
            return;
        }

        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(cacheRoot);
        }
        catch (Exception)
        {
            return;
        }

        foreach (var child in children)
        {
            var name = Path.GetFileName(child);
            if (string.IsNullOrEmpty(name)
                || !name.StartsWith(SpeechCacheVersionPrefix, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, SpeechCacheVersionDir, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                if (IsReparsePoint(child))
                {
                    Plugin.Log?.LogWarning($"Skipping reparse point obsolete speech cache directory: '{child}'");
                    continue;
                }

                CleanupObsoleteSpeechCacheDirectoryByManifest(child);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning(
                    $"Failed to clean obsolete speech cache directory '{child}': {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private static void CleanupObsoleteSpeechCacheDirectoryByManifest(string obsoleteDir)
    {
        if (!Directory.Exists(obsoleteDir) || IsReparsePoint(obsoleteDir))
        {
            return;
        }

        if (!TryReadSpeechInventory(obsoleteDir, out var entries, out var inventoryError) || entries.Count == 0)
        {
            Plugin.Log?.LogWarning(
                $"Skipping obsolete speech cache directory '{obsoleteDir}': invalid or missing {InventoryFileName} ({inventoryError}).");
            return;
        }

        var removedCount = 0;
        var preservedModifiedCount = 0;
        var skippedReparseCount = 0;
        var failedDeleteCount = 0;

        for (var i = 0; i < entries.Count; i++)
        {
            var spec = entries[i];
            if (!TryNormalizeSafeRelativePath(spec.RelativePath, out var safeRelative))
            {
                Plugin.Log?.LogWarning(
                    $"Skipping obsolete speech cache directory '{obsoleteDir}': unsafe inventory path '{spec.RelativePath}'.");
                return;
            }

            string filePath;
            try
            {
                filePath = ResolveChildPathInsideDirectory(obsoleteDir, safeRelative);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning(
                    $"Skipping obsolete speech cache directory '{obsoleteDir}': path validation failed for '{safeRelative}': {ex.Message}");
                return;
            }

            try
            {
                if (HasReparsePointInRelativePath(obsoleteDir, safeRelative))
                {
                    skippedReparseCount++;
                    Plugin.Log?.LogWarning(
                        $"Skipping reparse point path during obsolete speech cache cleanup: '{safeRelative}' in '{obsoleteDir}'");
                    continue;
                }

                if (Directory.Exists(filePath))
                {
                    preservedModifiedCount++;
                    Plugin.Log?.LogWarning(
                        $"Preserving directory at official file path during obsolete speech cache cleanup: '{safeRelative}' in '{obsoleteDir}'");
                    continue;
                }

                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    continue;
                }

                if (info.Length == spec.ExpectedBytes
                    && string.Equals(ComputeFileSha256Hex(filePath), spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    if (HasReparsePointInRelativePath(obsoleteDir, safeRelative))
                    {
                        skippedReparseCount++;
                        Plugin.Log?.LogWarning(
                            $"Skipping reparse point path during obsolete speech cache cleanup: '{safeRelative}' in '{obsoleteDir}'");
                        continue;
                    }

                    DeleteFileWithRetry(filePath);
                    removedCount++;
                }
                else
                {
                    preservedModifiedCount++;
                    Plugin.Log?.LogWarning(
                        $"Preserving modified speech file during obsolete speech cache cleanup: '{safeRelative}' in '{obsoleteDir}'");
                }
            }
            catch (Exception ex)
            {
                failedDeleteCount++;
                Plugin.Log?.LogWarning(
                    $"Failed to clean obsolete speech file '{safeRelative}' in '{obsoleteDir}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        if (preservedModifiedCount == 0 && skippedReparseCount == 0 && failedDeleteCount == 0)
        {
            var inventoryPath = ResolveChildPathInsideDirectory(obsoleteDir, InventoryFileName);
            if (File.Exists(inventoryPath) && !HasReparsePointInRelativePath(obsoleteDir, InventoryFileName))
            {
                try
                {
                    DeleteFileWithRetry(inventoryPath);
                    removedCount++;
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogWarning(
                        $"Failed to delete {InventoryFileName} in obsolete speech cache directory '{obsoleteDir}': {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        RemoveEmptyDirectoriesBottomUp(obsoleteDir);

        if (!Directory.Exists(obsoleteDir))
        {
            Plugin.Log?.LogInfo(
                $"Removed obsolete speech cache directory '{obsoleteDir}' (removed={removedCount}).");
        }
        else
        {
            Plugin.Log?.LogInfo(
                $"Cleaned obsolete speech cache directory '{obsoleteDir}' (removed={removedCount}, preservedModified={preservedModifiedCount}, skippedReparse={skippedReparseCount}, failed={failedDeleteCount}); kept non-empty directory.");
        }
    }

    internal static void VerifyExtractedPayloadHashes(string payloadDir, CancellationToken token = default)
    {
        var discoveredFiles = EnumeratePayloadFilesStrict(payloadDir, token);
        for (var i = 0; i < discoveredFiles.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var relativePath = discoveredFiles[i];
            if (!AllowedPayloadRelativeFiles.Contains(relativePath))
            {
                throw new InvalidDataException(
                    $"语音包安全校验失败：检测到未授权的额外文件 {relativePath}，已取消安装。");
            }
        }

        for (var i = 0; i < TrustedRequiredFiles.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var spec = TrustedRequiredFiles[i];
            var filePath = ResolveChildPathInsideDirectory(payloadDir, spec.RelativePath);
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length != spec.ExpectedBytes)
            {
                throw new InvalidDataException(
                    $"语音包安全校验失败：{spec.RelativePath} 大小不匹配，已取消安装。");
            }

            var actualHash = ComputeFileSha256Hex(filePath, token);
            if (!string.Equals(actualHash, spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"语音包安全校验失败：{spec.RelativePath} 哈希不匹配，已取消安装。");
            }
        }

        if (!TryReadSpeechInventory(payloadDir, out var entries, out var inventoryError))
        {
            throw new InvalidDataException($"语音包清单校验失败：{inventoryError}");
        }

        var verifiedInventoryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = entries[i];
            if (!TrustedPayloadSpecs.TryGetValue(entry.RelativePath, out var trustedSpec))
            {
                throw new InvalidDataException(
                    $"语音包清单校验失败：清单包含未授权文件 {entry.RelativePath}，已取消安装。");
            }

            if (entry.ExpectedBytes != trustedSpec.ExpectedBytes ||
                !string.Equals(entry.ExpectedSha256, trustedSpec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"语音包清单校验失败：{entry.RelativePath} 清单元数据与受信任哈希不匹配，已取消安装。");
            }

            verifiedInventoryPaths.Add(entry.RelativePath);
            if (IsTrustedRequiredFile(entry.RelativePath))
            {
                continue;
            }

            var filePath = ResolveChildPathInsideDirectory(payloadDir, entry.RelativePath);
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length != trustedSpec.ExpectedBytes)
            {
                throw new InvalidDataException(
                    $"语音包清单校验失败：{entry.RelativePath} 缺失或大小不匹配，已取消安装。");
            }

            var actualHash = ComputeFileSha256Hex(filePath, token);
            if (!string.Equals(actualHash, trustedSpec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"语音包清单校验失败：{entry.RelativePath} 哈希不匹配，已取消安装。");
            }
        }

        for (var i = 0; i < discoveredFiles.Count; i++)
        {
            var relativePath = discoveredFiles[i];
            if (string.Equals(relativePath, InventoryFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!verifiedInventoryPaths.Contains(relativePath))
            {
                throw new InvalidDataException(
                    $"语音包清单校验失败：文件 {relativePath} 未在 {InventoryFileName} 中声明，已取消安装。");
            }
        }
    }

    private static void SwapSpeechDirectoryAtomically(
        string payloadSourceDir,
        string targetDir,
        string backupDir,
        CancellationToken token)
    {
        RecoverInterruptedSwap(targetDir, backupDir);
        if (Directory.Exists(backupDir))
        {
            // Both generations exist after an interrupted cleanup. Keep the previous
            // generation intact, including files left here by older installers.
            MoveDirectoryWithRetry(backupDir, backupDir + "-recovered-" + Guid.NewGuid().ToString("N"));
        }

        token.ThrowIfCancellationRequested();
        SpeechInputService.ShutdownWorkerForUninstall();
        WaitForSpeechWorkerExit(targetDir, TimeSpan.FromSeconds(5));

        var movedExistingToBackup = false;
        try
        {
            if (Directory.Exists(targetDir))
            {
                MoveDirectoryWithRetry(targetDir, backupDir);
                movedExistingToBackup = true;
                var oldFiles = GetInstalledInventory(backupDir);
                PreserveLocalFiles(backupDir, payloadSourceDir, backupDir, oldFiles, token);
            }

            token.ThrowIfCancellationRequested();
            MoveDirectoryWithRetry(payloadSourceDir, targetDir);
        }
        catch
        {
            if (movedExistingToBackup && !Directory.Exists(targetDir) && Directory.Exists(backupDir))
            {
                try
                {
                    MoveDirectoryWithRetry(backupDir, targetDir);
                }
                catch (Exception restoreEx)
                {
                    Plugin.Log?.LogError(
                        $"Failed to restore speech pack backup: {restoreEx.GetType().Name}: {restoreEx.Message}");
                }
            }

            SpeechInputService.QueueInstalledPayloadRefresh();
            throw;
        }
    }

    private static void RecoverInterruptedSwap(string targetDir, string backupDir)
    {
        if (!Directory.Exists(targetDir) && Directory.Exists(backupDir))
        {
            MoveDirectoryWithRetry(backupDir, targetDir);
        }
    }

    private static void PreserveLocalFiles(string source, string staged, string root,
        Dictionary<string, TrustedSpeechFileSpec> oldFiles, CancellationToken token)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"无法迁移链接目录：{source}");

        Directory.CreateDirectory(staged);
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
        {
            token.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"无法迁移链接文件或目录：{path}");

            var name = Path.GetFileName(path);
            var destination = Path.Combine(staged, name);
            if ((attributes & FileAttributes.Directory) != 0)
            {
                if (File.Exists(destination)) destination = LocalBackupPath(staged, source, name);
                PreserveLocalFiles(path, destination, root, oldFiles, token);
                continue;
            }

            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            var length = new FileInfo(path).Length;
            if (oldFiles.TryGetValue(relative, out var spec) && length == spec.ExpectedBytes &&
                string.Equals(ComputeFileSha256Hex(path, token), spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                continue;

            if (File.Exists(destination) || Directory.Exists(destination))
            {
                if (File.Exists(destination) && new FileInfo(destination).Length == length &&
                    ComputeFileSha256Hex(destination, token) == ComputeFileSha256Hex(path, token))
                    continue;

                // Keep the verified package at its required path and the player's
                // edited original alongside it. Reserve existing player backup names.
                destination = LocalBackupPath(staged, source, name);
            }
            File.Copy(path, destination);
        }
    }

    private static string LocalBackupPath(string staged, string source, string name)
    {
        for (int suffix = 0; ; suffix++)
        {
            var backupName = name + (suffix == 0 ? ".bak" : "." + suffix + ".bak");
            var destination = Path.Combine(staged, backupName);
            var previous = Path.Combine(source, backupName);
            if (!File.Exists(destination) && !Directory.Exists(destination) &&
                !File.Exists(previous) && !Directory.Exists(previous)) return destination;
        }
    }

    private static void RunUninstallAsync(string pluginDir, long generation)
    {
        try
        {
            SpeechInputService.ShutdownWorkerForUninstall();

            var removedCount = 0;
            var preservedModifiedCount = 0;
            var preservedExtraCount = 0;

            var cacheRoot = ResolveCacheRoot();
            var cacheTargetDir = string.Empty;
            if (!string.IsNullOrWhiteSpace(cacheRoot))
            {
                cacheTargetDir = GetValidatedCacheTargetDirectory(cacheRoot);
                RecoverInterruptedSwap(cacheTargetDir, Path.Combine(cacheRoot, BackupDirectoryName));
                WaitForSpeechWorkerExit(cacheTargetDir, TimeSpan.FromSeconds(5));

                if (Directory.Exists(cacheTargetDir))
                {
                    if (IsReparsePoint(cacheTargetDir))
                    {
                        throw new IOException("语音包缓存目录为符号链接/挂载点，已拒绝清理。");
                    }

                    UninstallSpeechDirectoryByManifest(
                        cacheTargetDir,
                        out var cacheRemoved,
                        out var cachePreservedModified,
                        out var cachePreservedExtra);
                    removedCount += cacheRemoved;
                    preservedModifiedCount += cachePreservedModified;
                    preservedExtraCount += cachePreservedExtra;
                }

                SafeDeleteFile(Path.Combine(cacheRoot, TempRuntimeDownloadFileName));
                SafeDeleteFile(Path.Combine(cacheRoot, TempModelDownloadFileName));
                SafeDeleteDirectory(Path.Combine(cacheRoot, StagingDirectoryName));
            }

            var pluginSpeechDir = GetValidatedSpeechTargetDirectory(pluginDir);
            RecoverInterruptedSwap(pluginSpeechDir, Path.Combine(pluginDir, BackupDirectoryName));
            WaitForSpeechWorkerExit(pluginSpeechDir, TimeSpan.FromSeconds(5));

            if (Directory.Exists(pluginSpeechDir))
            {
                UninstallPluginSpeechRuntimeFiles(
                    pluginSpeechDir,
                    out var pluginRemoved,
                    out var pluginPreservedModified);
                removedCount += pluginRemoved;
                preservedModifiedCount += pluginPreservedModified;
            }

            SafeDeleteFile(Path.Combine(pluginDir, LegacyTempDownloadFileName));
            SafeDeleteDirectory(Path.Combine(pluginDir, StagingDirectoryName));

            var legacyInstalled = false;
            foreach (var legacyDir in GetLegacySpeechDirectories())
            {
                if (HasAllRequiredFiles(legacyDir))
                {
                    legacyInstalled = true;
                    Plugin.Log?.LogInfo(
                        $"Detected legacy speech worker directory at '{legacyDir}'. Left untouched during uninstall.");
                }
            }

            _pendingRestartAfterInstall = false;
            RefreshInstalledState();

            var preservedTotal = preservedModifiedCount + preservedExtraCount;
            var uninstallStatus = $"已清理 {removedCount} 个官方语音包文件。";
            if (preservedTotal > 0)
                uninstallStatus += $"已保留 {preservedTotal} 个自定义或已修改文件。";
            if (legacyInstalled)
                uninstallStatus += "旧版语音包仍在 monomod 目录中，可手动移除。";

            PublishProgress(
                generation,
                SpeechPackOperationState.Uninstalled,
                1f,
                0L,
                0L,
                uninstallStatus,
                null);

            Plugin.Log?.LogInfo(
                $"Offline speech pack uninstall finished (cache='{cacheTargetDir}', plugin='{pluginSpeechDir}'): removed={removedCount}, preservedModified={preservedModifiedCount}, preservedExtra={preservedExtraCount}.");
        }
        catch (Exception ex)
        {
            RefreshInstalledState();
            var friendlyError = FormatUserError(ex, isUninstall: true);
            PublishProgress(
                generation,
                SpeechPackOperationState.Failed,
                0f,
                0L,
                0L,
                "卸载语音包失败",
                friendlyError);

            Plugin.Log?.LogWarning($"Offline speech pack uninstall failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            SpeechInputService.QueueInstalledPayloadRefresh();
            lock (SyncRoot)
            {
                if (_operationGeneration == generation)
                {
                    _isBusy = false;
                }
            }
        }
    }

    internal static void UninstallPluginSpeechRuntimeFiles(
        string pluginSpeechDir,
        out int removedCount,
        out int preservedModifiedCount)
    {
        removedCount = 0;
        preservedModifiedCount = 0;

        if (string.IsNullOrWhiteSpace(pluginSpeechDir) || !Directory.Exists(pluginSpeechDir))
        {
            return;
        }

        if (IsReparsePoint(pluginSpeechDir))
        {
            throw new IOException("插件语音目录为符号链接/挂载点，已拒绝清理。");
        }

        var inventory = GetInstalledInventory(pluginSpeechDir);
        var skippedReparseCount = 0;
        var foundAnyRuntimeFile = false;

        for (var i = 0; i < PluginDownloadedRuntimeFiles.Length; i++)
        {
            var relative = PluginDownloadedRuntimeFiles[i];
            if (!TryNormalizeSafeRelativePath(relative, out var safeRelative))
            {
                continue;
            }

            if (HasReparsePointInRelativePath(pluginSpeechDir, safeRelative))
            {
                skippedReparseCount++;
                Plugin.Log?.LogWarning($"Skipping reparse point path during plugin speech cleanup: {safeRelative}");
                continue;
            }

            var filePath = ResolveChildPathInsideDirectory(pluginSpeechDir, safeRelative);
            var info = new FileInfo(filePath);
            if (!info.Exists)
            {
                continue;
            }

            foundAnyRuntimeFile = true;
            if (inventory.TryGetValue(safeRelative, out var spec)
                && info.Length == spec.ExpectedBytes
                && string.Equals(ComputeFileSha256Hex(filePath), spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                DeleteFileWithRetry(filePath);
                removedCount++;
            }
            else
            {
                preservedModifiedCount++;
                Plugin.Log?.LogWarning($"Preserving modified plugin speech runtime file during uninstall: {safeRelative}");
            }
        }

        var inventoryPath = Path.Combine(pluginSpeechDir, InventoryFileName);
        if (foundAnyRuntimeFile
            && File.Exists(inventoryPath)
            && preservedModifiedCount == 0
            && skippedReparseCount == 0
            && !HasReparsePointInRelativePath(pluginSpeechDir, InventoryFileName))
        {
            DeleteFileWithRetry(inventoryPath);
            removedCount++;
        }

        var modelsDir = Path.Combine(pluginSpeechDir, "models");
        if (Directory.Exists(modelsDir) && !IsReparsePoint(modelsDir))
        {
            RemoveEmptyDirectoriesBottomUp(modelsDir);
        }
    }

    internal static void UninstallSpeechDirectoryByManifest(
        string targetDir,
        out int removedCount,
        out int preservedModifiedCount,
        out int preservedExtraCount)
    {
        removedCount = 0;
        preservedModifiedCount = 0;
        preservedExtraCount = 0;

        if (!Directory.Exists(targetDir))
        {
            return;
        }

        if (IsReparsePoint(targetDir))
        {
            throw new IOException("语音包目录为符号链接/挂载点，已拒绝清理。");
        }

        var skippedReparseCount = 0;
        var preservedModifiedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in GetInstalledInventory(targetDir).Values)
        {
            if (!TryNormalizeSafeRelativePath(spec.RelativePath, out var safeRelative))
            {
                continue;
            }

            var filePath = ResolveChildPathInsideDirectory(targetDir, safeRelative);
            if (HasReparsePointInRelativePath(targetDir, safeRelative))
            {
                skippedReparseCount++;
                Plugin.Log?.LogWarning($"Skipping reparse point path during uninstall: {safeRelative}");
                continue;
            }

            var info = new FileInfo(filePath);
            if (!info.Exists)
            {
                continue;
            }

            if (info.Length == spec.ExpectedBytes &&
                string.Equals(ComputeFileSha256Hex(filePath), spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                DeleteFileWithRetry(filePath);
                removedCount++;
            }
            else
            {
                preservedModifiedCount++;
                preservedModifiedPaths.Add(Path.GetFullPath(filePath));
                Plugin.Log?.LogWarning($"Preserving modified speech file during uninstall: {safeRelative}");
            }
        }

        var inventoryPath = Path.Combine(targetDir, InventoryFileName);
        if (File.Exists(inventoryPath)
            && preservedModifiedCount == 0
            && skippedReparseCount == 0
            && !HasReparsePointInRelativePath(targetDir, InventoryFileName))
        {
            DeleteFileWithRetry(inventoryPath);
            removedCount++;
        }

        RemoveEmptyDirectoriesBottomUp(targetDir);

        if (Directory.Exists(targetDir))
        {
            foreach (var remaining in EnumerateFilesWithoutReparsePoints(targetDir))
            {
                var fullRemaining = Path.GetFullPath(remaining);
                if (!preservedModifiedPaths.Contains(fullRemaining))
                {
                    preservedExtraCount++;
                }
            }
        }
    }

    private static Dictionary<string, TrustedSpeechFileSpec> GetInstalledInventory(string directory)
    {
        var files = new Dictionary<string, TrustedSpeechFileSpec>(StringComparer.OrdinalIgnoreCase);
        if (TryReadSpeechInventory(directory, out var entries, out _))
            foreach (var entry in entries)
                files.Add(entry.RelativePath, entry);
        foreach (var required in TrustedRequiredFiles)
            files[required.RelativePath] = required;
        return files;
    }

    private static bool IsTrustedRequiredFile(string relativePath)
    {
        for (var i = 0; i < TrustedRequiredFiles.Length; i++)
        {
            if (string.Equals(TrustedRequiredFiles[i].RelativePath, relativePath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryReadSpeechInventory(
        string baseDirectory,
        out List<TrustedSpeechFileSpec> entries,
        out string error)
    {
        entries = new List<TrustedSpeechFileSpec>();
        error = string.Empty;

        var inventoryPath = Path.Combine(baseDirectory, InventoryFileName);
        if (!File.Exists(inventoryPath))
        {
            error = "缺少 files.json 清单。";
            return false;
        }

        if (HasReparsePointInRelativePath(baseDirectory, InventoryFileName))
        {
            error = "files.json 为符号链接/挂载点，已拒绝读取。";
            return false;
        }

        try
        {
            var inventoryInfo = new FileInfo(inventoryPath);
            if (!inventoryInfo.Exists || inventoryInfo.Length <= 0 || inventoryInfo.Length > MaxInventoryFileBytes)
            {
                error = "files.json 大小无效。";
                return false;
            }

            var rawJson = File.ReadAllText(inventoryPath);
            var array = JArray.Parse(rawJson);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in array)
            {
                if (token is not JObject obj)
                {
                    error = "files.json 条目格式无效。";
                    return false;
                }

                var pathToken = obj["path"];
                var shaToken = obj["sha256"];
                var sizeToken = obj["size"];
                if (pathToken?.Type != JTokenType.String ||
                    shaToken?.Type != JTokenType.String ||
                    sizeToken?.Type != JTokenType.Integer)
                {
                    error = "files.json 条目字段类型无效。";
                    return false;
                }

                var rawPath = pathToken.Value<string>();
                var sha = shaToken.Value<string>()?.Trim();
                if (string.IsNullOrWhiteSpace(rawPath) ||
                    string.IsNullOrWhiteSpace(sha) ||
                    !TryNormalizeSafeRelativePath(rawPath, out var normalizedPath) ||
                    string.Equals(normalizedPath, InventoryFileName, StringComparison.OrdinalIgnoreCase) ||
                    !IsValidSha256Hex(sha))
                {
                    error = $"files.json 包含非法条目：{rawPath ?? "<null>"}";
                    return false;
                }

                var size = sizeToken.Value<long>();
                if (size < 0)
                {
                    error = $"files.json 文件大小非法：{normalizedPath}";
                    return false;
                }

                if (!seen.Add(normalizedPath))
                {
                    error = $"files.json 包含重复条目：{normalizedPath}";
                    return false;
                }

                // Validate child path stays strictly inside baseDirectory.
                _ = ResolveChildPathInsideDirectory(baseDirectory, normalizedPath);
                entries.Add(new TrustedSpeechFileSpec(normalizedPath, size, sha.ToUpperInvariant()));
            }

            if (entries.Count == 0)
            {
                error = "files.json 清单为空。";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryNormalizeSafeRelativePath(string rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath) || rawPath.IndexOf('\0') >= 0)
        {
            return false;
        }

        var slashed = rawPath.Replace('\\', '/');
        if (slashed.StartsWith("/", StringComparison.Ordinal) ||
            slashed.Contains(":") ||
            Path.IsPathRooted(rawPath))
        {
            return false;
        }

        var segments = slashed.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var seg = segments[i];
            if (string.IsNullOrEmpty(seg)
                || seg != seg.Trim()
                || seg.EndsWith(".", StringComparison.Ordinal)
                || seg == "."
                || seg == "..")
            {
                return false;
            }
        }

        normalized = string.Join("/", segments);
        return true;
    }

    private static string ResolveChildPathInsideDirectory(string baseDirectory, string relativePath)
    {
        if (!TryNormalizeSafeRelativePath(relativePath, out var safeRelative))
        {
            throw new InvalidDataException($"非法相对路径：{relativePath}");
        }

        var fullBase = Path.GetFullPath(baseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var fullChild = Path.GetFullPath(Path.Combine(fullBase, safeRelative.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullChild.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"检测到越界路径：{relativePath}");
        }

        return fullChild;
    }

    private static bool IsValidSha256Hex(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            var isHex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    private static string ComputeFileSha256Hex(string filePath, CancellationToken token = default)
    {
        using var sha = SHA256.Create();
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, DownloadBufferSize);
        var buffer = new byte[DownloadBufferSize];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            sha.TransformBlock(buffer, 0, read, null, 0);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return BitConverter.ToString(sha.Hash!).Replace("-", string.Empty);
    }

    private static void DeleteFileWithRetry(string filePath)
    {
        const int maxAttempts = 6;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                File.Delete(filePath);
                return;
            }
            catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < maxAttempts)
            {
                Thread.Sleep(attempt * 150);
            }
        }
    }

    private static void RemoveEmptyDirectoriesBottomUp(string rootDir)
    {
        if (!Directory.Exists(rootDir) || IsReparsePoint(rootDir))
        {
            return;
        }

        var subDirs = new List<string>();
        var pending = new Stack<string>();
        pending.Push(rootDir);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateDirectories(current);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var child in children)
            {
                try
                {
                    if (IsReparsePoint(child))
                    {
                        continue;
                    }

                    subDirs.Add(child);
                    pending.Push(child);
                }
                catch (Exception)
                {
                    // Skip inaccessible or transiently locked subdirectories.
                }
            }
        }

        subDirs.Sort((a, b) => b.Length.CompareTo(a.Length));
        for (var i = 0; i < subDirs.Count; i++)
        {
            var dir = subDirs[i];
            try
            {
                if (Directory.Exists(dir) &&
                    !IsReparsePoint(dir) &&
                    IsDirectoryEmpty(dir))
                {
                    Directory.Delete(dir, recursive: false);
                }
            }
            catch (Exception)
            {
                // Ignore non-empty or transiently locked subdirectories.
            }
        }

        try
        {
            if (Directory.Exists(rootDir) &&
                !IsReparsePoint(rootDir) &&
                IsDirectoryEmpty(rootDir))
            {
                Directory.Delete(rootDir, recursive: false);
            }
        }
        catch (Exception)
        {
            // Keep directory if custom/modified files remain.
        }
    }

    private static Dictionary<string, TrustedSpeechFileSpec> BuildTrustedPayloadSpecs()
    {
        var map = new Dictionary<string, TrustedSpeechFileSpec>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < TrustedRequiredFiles.Length; i++)
        {
            map[TrustedRequiredFiles[i].RelativePath] = TrustedRequiredFiles[i];
        }

        for (var i = 0; i < TrustedSupplementaryFiles.Length; i++)
        {
            map[TrustedSupplementaryFiles[i].RelativePath] = TrustedSupplementaryFiles[i];
        }

        return map;
    }

    private static HashSet<string> BuildAllowedPayloadRelativeFiles()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            InventoryFileName
        };
        foreach (var path in TrustedPayloadSpecs.Keys)
        {
            set.Add(path);
        }

        return set;
    }

    private static List<string> EnumeratePayloadFilesStrict(string payloadDir, CancellationToken token)
    {
        var fullRoot = Path.GetFullPath(payloadDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(fullRoot))
        {
            throw new InvalidDataException("语音包解压目录不存在，已取消安装。");
        }

        if (IsReparsePoint(fullRoot))
        {
            throw new InvalidDataException("语音包解压目录为符号链接/挂载点，已取消安装。");
        }

        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(fullRoot);

        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var current = pending.Pop();

            foreach (var entryPath in Directory.EnumerateFileSystemEntries(current))
            {
                token.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(entryPath);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    var relLink = Path.GetRelativePath(fullRoot, entryPath).Replace('\\', '/');
                    throw new InvalidDataException($"语音包安全校验失败：检测到符号链接或挂载点 {relLink}，已取消安装。");
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(entryPath);
                    continue;
                }

                var relative = Path.GetRelativePath(fullRoot, entryPath).Replace('\\', '/');
                if (!TryNormalizeSafeRelativePath(relative, out var normalizedRelative))
                {
                    throw new InvalidDataException($"语音包安全校验失败：检测到非法文件路径 {relative}，已取消安装。");
                }

                files.Add(normalizedRelative);
            }
        }

        return files;
    }

    private static IEnumerable<string> EnumerateFilesWithoutReparsePoints(string rootDir)
    {
        if (!Directory.Exists(rootDir) || IsReparsePoint(rootDir))
        {
            yield break;
        }

        var pending = new Stack<string>();
        pending.Push(rootDir);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(current);
            }
            catch (Exception)
            {
                files = Array.Empty<string>();
            }

            foreach (var file in files)
            {
                yield return file;
            }

            IEnumerable<string> dirs;
            try
            {
                dirs = Directory.EnumerateDirectories(current);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var dir in dirs)
            {
                bool skip;
                try
                {
                    skip = IsReparsePoint(dir);
                }
                catch (Exception)
                {
                    skip = true;
                }

                if (!skip)
                {
                    pending.Push(dir);
                }
            }
        }
    }

    private static bool HasReparsePointInRelativePath(string baseDirectory, string safeRelativePath)
    {
        var fullBase = Path.GetFullPath(baseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (TryGetAttributes(fullBase, out var rootAttrs) && (rootAttrs & FileAttributes.ReparsePoint) != 0)
        {
            return true;
        }

        var segments = safeRelativePath.Split('/');
        var current = fullBase;
        for (var i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            if (!TryGetAttributes(current, out var attrs))
            {
                return false;
            }

            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (i < segments.Length - 1 && (attrs & FileAttributes.Directory) == 0)
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsReparsePoint(string path)
        => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
        {
            attributes = default;
            return false;
        }
    }

    private static bool IsDirectoryEmpty(string dir)
    {
        using var enumerator = Directory.EnumerateFileSystemEntries(dir).GetEnumerator();
        return !enumerator.MoveNext();
    }

    private static string GetValidatedSpeechTargetDirectory(string pluginDir)
    {
        var fullPluginDir = Path.GetFullPath(pluginDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var targetDir = Path.GetFullPath(Path.Combine(fullPluginDir, SpeechDirectoryName))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parentDir = Path.GetDirectoryName(targetDir)?
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (!string.Equals(parentDir, fullPluginDir, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(targetDir), SpeechDirectoryName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("语音包目标路径校验失败。");
        }

        return targetDir;
    }

    private static string GetValidatedCacheTargetDirectory(string cacheRoot)
    {
        var fullCacheRoot = Path.GetFullPath(cacheRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var targetDir = Path.GetFullPath(Path.Combine(fullCacheRoot, SpeechCacheVersionDir))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parentDir = Path.GetDirectoryName(targetDir)?
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (!string.Equals(parentDir, fullCacheRoot, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(targetDir), SpeechCacheVersionDir, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("语音包缓存目标路径校验失败。");
        }

        return targetDir;
    }

    internal static bool TryValidateDownloadUrl(string? url, out Uri? uri, out string error)
    {
        uri = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            error = "语音包下载地址为空。";
            return false;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed))
        {
            error = "语音包下载地址格式无效。";
            return false;
        }

        var isHttps = string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var isHttp = string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
        if (!isHttps && !isHttp)
        {
            error = "语音包下载地址仅支持 https:// 协议（或本机回环 http:// 地址）。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.Host))
        {
            error = "语音包下载地址缺少有效主机名。";
            return false;
        }

        if (isHttp && !parsed.IsLoopback)
        {
            error = "出于安全限制，非本机地址仅支持 https:// 协议（仅本机回环地址允许 http://）。";
            return false;
        }

        uri = parsed;
        return true;
    }

    internal static bool TryValidateRedirectTarget(Uri currentUri, Uri nextUri, out string error)
    {
        error = string.Empty;
        if (currentUri == null || nextUri == null || !nextUri.IsAbsoluteUri)
        {
            error = "下载重定向目标地址无效。";
            return false;
        }

        if (string.Equals(currentUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && string.Equals(nextUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !nextUri.IsLoopback)
        {
            error = "已拒绝从 https:// 降级重定向至非本机 http:// 地址。";
            return false;
        }

        if (!TryValidateDownloadUrl(nextUri.AbsoluteUri, out _, out var urlError))
        {
            error = $"重定向目标无效：{urlError}";
            return false;
        }

        return true;
    }

    private static bool IsRedirectStatusCode(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
    }

    private static string ValidateAndNormalizeZipEntryPath(string rawEntryName)
    {
        if (string.IsNullOrWhiteSpace(rawEntryName))
        {
            throw new InvalidDataException("压缩包内包含空路径条目。");
        }

        if (rawEntryName.IndexOf('\0') >= 0 || rawEntryName.IndexOf(':') >= 0)
        {
            throw new InvalidDataException($"压缩包内包含非法路径字符：{rawEntryName}");
        }

        if (rawEntryName.StartsWith("/", StringComparison.Ordinal)
            || rawEntryName.StartsWith("\\", StringComparison.Ordinal)
            || Path.IsPathRooted(rawEntryName))
        {
            throw new InvalidDataException($"压缩包内包含绝对路径：{rawEntryName}");
        }

        var normalized = rawEntryName.Replace('\\', '/');
        var isDirectory = normalized.EndsWith("/", StringComparison.Ordinal);
        var trimmed = normalized.TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var segments = trimmed.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0 || segment == "." || segment == "..")
            {
                throw new InvalidDataException($"压缩包内包含不安全的路径条目：{rawEntryName}");
            }
        }

        return isDirectory ? trimmed + "/" : trimmed;
    }

    private static void WaitForSpeechWorkerExit(string targetDir, TimeSpan timeout)
    {
        var normalizedTarget = Path.GetFullPath(targetDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);

        try
        {
            var processes = Process.GetProcessesByName("V81SpeechWorker");
            foreach (var process in processes)
            {
                try
                {
                    string? exePath = null;
                    try { exePath = process.MainModule?.FileName; }
                    catch (Exception) { }

                    if (string.IsNullOrEmpty(exePath)) continue;
                    var fullExePath = Path.GetFullPath(exePath);
                    if (!fullExePath.StartsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase)) continue;

                    var remainingMs = (int)Math.Max(0,
                        (deadline - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency);
                    if (!process.HasExited)
                    {
                        try { process.Kill(); } catch (Exception) { }
                        if (remainingMs > 0)
                        {
                            process.WaitForExit(remainingMs);
                        }
                    }
                }
                catch (Exception) { }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception) { }
    }

    private static void MoveDirectoryWithRetry(string sourceDir, string destinationDir)
    {
        const int maxAttempts = 6;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(sourceDir, destinationDir);
                return;
            }
            catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < maxAttempts)
            {
                Thread.Sleep(attempt * 150);
            }
        }
    }

    private static void SafeDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception) { }
    }

    private static void SafeDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception) { }
    }

    private static void PublishProgress(
        long generation,
        SpeechPackOperationState state,
        float progress,
        long downloadedBytes,
        long totalBytes,
        string statusText,
        string? errorMessage)
    {
        lock (SyncRoot)
        {
            if (_operationGeneration != generation)
            {
                return;
            }

            SetSnapshotLocked(state, progress, downloadedBytes, totalBytes, statusText, errorMessage);
        }
    }

    private static void SetSnapshotLocked(
        SpeechPackOperationState state,
        float progress,
        long downloadedBytes,
        long totalBytes,
        string statusText,
        string? errorMessage)
    {
        if (float.IsNaN(progress) || float.IsInfinity(progress)) progress = 0f;
        if (progress < 0f) progress = 0f;
        else if (progress > 1f) progress = 1f;

        _snapshot = new SpeechPackProgressSnapshot(
            state, progress, Math.Max(0L, downloadedBytes), totalBytes < 0 ? -1L : totalBytes, statusText, errorMessage);
        _progressSequence++;
    }

    private static void TryInvokeProgressChanged(SpeechPackProgressSnapshot snapshot)
    {
        var handler = ProgressChanged;
        if (handler == null) return;
        try
        {
            handler.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"SpeechPackManagerService ProgressChanged listener error: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void TryInvokeManualPromptRequested()
    {
        var handler = ManualPromptRequested;
        if (handler == null)
        {
            Interlocked.Exchange(ref _pendingManualPrompt, 1);
            return;
        }

        Interlocked.Exchange(ref _pendingManualPrompt, 0);
        try
        {
            handler.Invoke();
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"SpeechPackManagerService ManualPromptRequested listener error: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string FormatUserError(Exception ex, bool isUninstall)
    {
        if (isUninstall)
        {
            if (ex is UnauthorizedAccessException || ex is IOException)
            {
                return $"卸载失败（文件可能仍被占用或无权限）：{ex.Message}";
            }

            return $"卸载失败：{ex.GetType().Name}: {ex.Message}";
        }

        if (ex is TaskCanceledException)
        {
            return "网络下载超时，请检查网络连接后重试。";
        }

        if (ex is HttpRequestException)
        {
            return $"网络请求失败：{ex.Message}";
        }

        if (ex is InvalidDataException)
        {
            return $"语音包校验失败：{ex.Message}";
        }

        if (ex is UnauthorizedAccessException || ex is IOException)
        {
            return $"文件读写失败（请检查磁盘空间或文件占用）：{ex.Message}";
        }

        return $"{ex.GetType().Name}: {ex.Message}";
    }
}
