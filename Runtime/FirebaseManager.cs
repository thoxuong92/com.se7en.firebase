using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Core.Helpers;
using Unity.Core.Logging;
using Unity.Core.Services.Analytics;

#if FIREBASE_AVAILABLE || UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_APP_ENABLED
using Firebase;
using Firebase.Extensions;
#endif
// Analytics, Remote Config và Crashlytics là các package riêng: chỉ biên dịch phần dùng chúng khi package tương ứng
// đã cài (versionDefines trong Unity.Firebase.asmdef), để project chỉ có Firebase App vẫn biên dịch được.
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
using Firebase.Analytics;
#endif
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
using Firebase.RemoteConfig;
#endif
#if FIREBASE_CRASHLYTICS_ENABLED
using Firebase.Crashlytics;
#endif

namespace Unity.Firebase
{
    /// <summary>
    /// Quản lý vòng đời và cấu hình cốt lõi của Firebase (Firebase App, Analytics, Remote Config, Crashlytics).
    ///
    /// Remote Config lấy giá trị theo thứ tự: giá trị từ máy chủ (SDK giữ được cả khi offline) → bản lưu các giá trị
    /// máy chủ của lần tải trước (dùng lúc SDK chưa sẵn sàng hoặc máy thiếu Google Play Services) → giá trị mặc định
    /// trong Resources/RemoteConfig*.json → giá trị mặc định game truyền vào.
    /// </summary>
    public static class FirebaseManager
    {
        // File cache của bản 1.0.x: chứa lẫn giá trị mặc định với giá trị máy chủ nên không dùng lại được.
        private const string LegacyCacheFileName = "config_local";
        private const string CacheFileName = "remote_config_cache.json";

        /// <summary>
        /// Firebase đã sẵn sàng nhận lệnh (kiểm tra dependency xong và thành công). Ở chế độ giả lập (project chưa có
        /// Firebase SDK) luôn là true.
        /// </summary>
        public static bool IsFirebaseInitialized { get; private set; }

        /// <summary>Kiểm tra dependency thất bại (vd. máy thiếu Google Play Services): Firebase không dùng được trong phiên này.</summary>
        public static bool IsFirebaseUnavailable { get; private set; }

        /// <summary>
        /// Lần tải Remote Config đầu tiên đã KẾT THÚC và GetValue dùng được, dù thành công hay thất bại. Muốn biết có
        /// lấy được cấu hình từ máy chủ hay không thì xem <see cref="LastFetchSucceeded"/>.
        /// </summary>
        public static bool IsRemoteConfigInitialized { get; private set; }

        /// <summary>
        /// Lần tải Remote Config gần nhất đã lấy được cấu hình từ máy chủ và kích hoạt nó. false khi chưa tải xong, tải
        /// lỗi, bị Firebase giới hạn tần suất, thiếu dependency, hoặc đang chạy giả lập.
        /// </summary>
        public static bool LastFetchSucceeded { get; private set; }

        /// <summary>Một lần tải Remote Config vừa kết thúc; tham số là <see cref="LastFetchSucceeded"/>.</summary>
        public static event Action<bool> OnRemoteConfigFetchCompleted;

        public static bool IsEnableRemoteConfig { get; set; } = true;

        /// <summary>
        /// Khoảng cách tối thiểu giữa hai lần tải Remote Config từ máy chủ ở bản phát hành. Trong khoảng này Firebase
        /// trả về bản đã tải mà không gọi mạng. Mặc định 12 giờ (mức Firebase khuyên dùng): tải thường xuyên hơn dễ
        /// bị Firebase giới hạn tần suất, khi đó fetch lỗi và người chơi chạy bằng giá trị cũ.
        /// </summary>
        public static TimeSpan MinimumFetchInterval { get; set; } = TimeSpan.FromHours(12);

        /// <summary>
        /// Trong Editor và development build luôn tải mới từ máy chủ (khoảng cách 0), để đổi giá trị trên console là
        /// thấy ngay khi test. Tắt nếu muốn bản development dùng đúng <see cref="MinimumFetchInterval"/>.
        /// </summary>
        public static bool AlwaysFetchInDevelopment { get; set; } = true;

        /// <summary>
        /// Báo exception C# chưa được xử lý lên Crashlytics như một crash (fatal) thay vì non-fatal. Áp dụng lúc
        /// Firebase khởi tạo xong, khi project có com.google.firebase.crashlytics.
        /// </summary>
        public static bool ReportUncaughtExceptionsAsFatal { get; set; } = true;

        private static TaskCompletionSource<bool> _tcsFirebase = new TaskCompletionSource<bool>();
        private static TaskCompletionSource<bool> _tcsRemoteConfig = new TaskCompletionSource<bool>();

        // Giá trị mặc định từ Resources/RemoteConfig*.json.
        private static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>();

        // Các giá trị đến từ máy chủ ở lần tải thành công gần nhất (kể cả của phiên trước, đọc từ file cache).
        private static readonly Dictionary<string, string> RemoteCache = new Dictionary<string, string>();

        // Các callback đang chờ lần tải hiện tại (hoặc lần tải đầu tiên, nếu Firebase chưa khởi tạo xong).
        private static readonly List<Action<bool>> PendingFetchCallbacks = new List<Action<bool>>();
        // Chỉ được đọc khi có Remote Config SDK.
#pragma warning disable 0414
        private static bool _fetching;
#pragma warning restore 0414

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
        // SetDefaultsAsync đã xong: đọc giá trị qua SDK được.
        private static bool _remoteConfigSdkReady;
#endif

        private static string CachePath => Path.Combine(Application.persistentDataPath, CacheFileName);

        /// <summary>Khoảng cách tải đang áp dụng cho bản build này.</summary>
        public static TimeSpan EffectiveFetchInterval =>
            AlwaysFetchInDevelopment && (Application.isEditor || Debug.isDebugBuild) ? TimeSpan.Zero : MinimumFetchInterval;

        // Khi tắt domain reload, trạng thái của lần Play trước vẫn nằm trong biến static: các Task chờ sẽ trả ngay kết
        // quả cũ. Tạo lại tất cả cho lần Play này.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            _tcsFirebase = new TaskCompletionSource<bool>();
            _tcsRemoteConfig = new TaskCompletionSource<bool>();
            IsFirebaseInitialized = false;
            IsFirebaseUnavailable = false;
            IsRemoteConfigInitialized = false;
            LastFetchSucceeded = false;
            _fetching = false;
            Defaults.Clear();
            RemoteCache.Clear();
            PendingFetchCallbacks.Clear();
            FirebaseCallQueue.Clear();
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            _remoteConfigSdkReady = false;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void InitFirebaseManager()
        {
            DiagnosticsMode.RegisterSection(DiagnosticsSectionName, FillDiagnostics);
            DiagnosticsMode.RegisterSection(RemoteConfigSectionName, FillRemoteConfigDiagnostics);
            DiagnosticsMode.RegisterCommand("rc", "rc [key]: in đủ giá trị Remote Config game đang dùng. Mỗi dòng: value.<key> = <remote|default|static|cache> <phần>/<số phần> <nội dung>|; giá trị dài chia nhiều phần, \\ \\n \\r được thoát", RunRemoteConfigCommand);

            // Giá trị mặc định và bản lưu của lần tải trước dùng được ngay, không cần chờ Firebase.
            LoadLocalConfig();

#if FIREBASE_AVAILABLE || UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_APP_ENABLED
            try
            {
                FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(task =>
                {
                    if (task.IsFaulted || task.IsCanceled)
                    {
                        AppLogger.LogError($"[FirebaseManager] Kiểm tra Firebase dependencies lỗi: {task.Exception?.GetBaseException().Message}");
                        MarkFirebaseUnavailable();
                        return;
                    }

                    DependencyStatus dependencyStatus = task.Result;
                    if (dependencyStatus != DependencyStatus.Available)
                    {
                        AppLogger.LogError($"[FirebaseManager] Could not resolve Firebase dependencies: {dependencyStatus}");
                        MarkFirebaseUnavailable();
                        return;
                    }

                    AppLogger.Log("[FirebaseManager] Firebase Dependencies Available.");
                    InitializeAnalytics();
                    InitializeCrashlytics();
                    MarkFirebaseReady();
                    InitializeRemoteConfig();
                });
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Exception checking dependencies: {ex.Message}");
                MarkFirebaseUnavailable();
            }
#else
            AppLogger.Log("[FirebaseManager] Running in Mock/Local fallback mode (Firebase SDK not compiled).");
            MarkFirebaseReady();
            CompleteFetch(false);
#endif
        }

        private static void MarkFirebaseReady()
        {
            IsFirebaseInitialized = true;
            _tcsFirebase.TrySetResult(true);
            DiagnosticsMode.PrintSection(DiagnosticsSectionName);
            RequestAnalyticsInstanceId();

            // Gửi các event đã xếp hàng trong lúc chờ kiểm tra dependency, theo đúng thứ tự lúc gọi.
            FirebaseCallQueue.Flush();
        }

        // Firebase không dùng được trong phiên này: bỏ các lệnh đang chờ, Remote Config chạy bằng cache và giá trị mặc định.
        private static void MarkFirebaseUnavailable()
        {
            IsFirebaseUnavailable = true;
            _tcsFirebase.TrySetResult(false);
            DiagnosticsMode.PrintSection(DiagnosticsSectionName);
            FirebaseCallQueue.Clear(true);
            CompleteFetch(false);
        }

        #region Remote Config: giá trị mặc định và bản lưu

        private static void LoadLocalConfig()
        {
            Defaults.Clear();
            RemoteCache.Clear();

            // 1. Giá trị mặc định từ Resources
            string platformSuffix = Application.platform == RuntimePlatform.Android ? "_Android" : (Application.platform == RuntimePlatform.IPhonePlayer ? "_iOS" : "");
            TextAsset data = Resources.Load<TextAsset>($"RemoteConfig{platformSuffix}") ?? Resources.Load<TextAsset>("RemoteConfig");

            if (data != null && !string.IsNullOrEmpty(data.text))
            {
                try
                {
                    foreach (var kvp in FlatJson.Parse(data.text))
                    {
                        Defaults[kvp.Key] = kvp.Value;
                    }
                    AppLogger.Log($"[FirebaseManager] Đã tải {Defaults.Count} key mặc định từ Resources.");
                }
                catch (Exception ex)
                {
                    AppLogger.LogError($"[FirebaseManager] Lỗi đọc JSON Resources: {ex.Message}");
                }
            }

            if (!IsEnableRemoteConfig) return;

            // 2. Các giá trị máy chủ của lần tải thành công trước. Luôn được gộp lên trên giá trị mặc định, dù file
            // có ít hay nhiều key hơn bản mặc định: thêm một key mặc định mới không làm mất cache cũ.
            try
            {
                string legacyPath = Path.Combine(Application.persistentDataPath, LegacyCacheFileName);
                if (File.Exists(legacyPath)) File.Delete(legacyPath);

                if (File.Exists(CachePath))
                {
                    foreach (var kvp in FlatJson.Parse(File.ReadAllText(CachePath)))
                    {
                        RemoteCache[kvp.Key] = kvp.Value;
                    }
                    AppLogger.Log($"[FirebaseManager] Đã nạp {RemoteCache.Count} key Remote Config từ cache local.");
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi xử lý cache local: {ex.Message}");
            }
        }

        private static void SaveRemoteCache()
        {
            if (!IsEnableRemoteConfig) return;

            try
            {
                File.WriteAllText(CachePath, FlatJson.Serialize(RemoteCache));
                AppLogger.Log($"[FirebaseManager] Đã lưu {RemoteCache.Count} key Remote Config từ máy chủ vào cache local.");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi ghi file local: {ex.Message}");
            }
        }

        #endregion

        #region Remote Config: tải từ máy chủ

        private static void InitializeRemoteConfig()
        {
            if (!IsEnableRemoteConfig)
            {
                AppLogger.LogWarning("[FirebaseManager] Remote Config bị vô hiệu hóa bởi cấu hình.");
                CompleteFetch(false);
                return;
            }

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            try
            {
                // Chỉ đưa giá trị mặc định của game vào SDK. Bản lưu của lần tải trước không cần đưa vào: SDK tự giữ
                // các giá trị máy chủ đã kích hoạt.
                var defaults = new Dictionary<string, object>(Defaults.Count);
                foreach (var kvp in Defaults) defaults[kvp.Key] = kvp.Value;

                FirebaseRemoteConfig.DefaultInstance.SetDefaultsAsync(defaults)
                    .ContinueWithOnMainThread(task =>
                    {
                        if (task.IsFaulted) AppLogger.LogWarning($"[FirebaseManager] SetDefaultsAsync lỗi: {task.Exception?.GetBaseException().Message}");
                        _remoteConfigSdkReady = true;
                        AppLogger.Log("[FirebaseManager] Remote Config Defaults đã áp dụng. Bắt đầu Fetch...");
                        StartFetch(EffectiveFetchInterval);
                    });
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi khởi tạo Remote Config: {ex.Message}");
                CompleteFetch(false);
            }
#else
            CompleteFetch(false);
#endif
        }

        /// <summary>
        /// Tải Remote Config từ máy chủ, cách lần tải trước ít nhất <see cref="EffectiveFetchInterval"/> (trong khoảng đó
        /// Firebase trả về bản đã tải mà không gọi mạng). <paramref name="onComplete"/> nhận true khi lấy được cấu hình từ
        /// máy chủ và đã kích hoạt nó.
        /// Gọi lúc Firebase chưa khởi tạo xong, hoặc khi đang có một lần tải dở, thì không tải thêm: callback được gọi
        /// khi lần tải đó kết thúc.
        /// </summary>
        public static void FetchRemoteConfig(Action<bool> onComplete = null)
        {
            FetchRemoteConfig(EffectiveFetchInterval, onComplete);
        }

        /// <summary>
        /// Như <see cref="FetchRemoteConfig(Action{bool})"/> nhưng tự chọn khoảng cách tối thiểu so với lần tải trước
        /// (<see cref="TimeSpan.Zero"/> = luôn tải mới; dùng ở bản phát hành dễ bị Firebase giới hạn tần suất).
        /// </summary>
        public static void FetchRemoteConfig(TimeSpan minimumFetchInterval, Action<bool> onComplete = null)
        {
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            if (IsFirebaseUnavailable || !IsEnableRemoteConfig)
            {
                onComplete?.Invoke(false);
                return;
            }

            if (onComplete != null) PendingFetchCallbacks.Add(onComplete);

            // Firebase chưa sẵn sàng: lần tải đầu tiên sẽ tự chạy sau khi khởi tạo xong và gọi các callback đang chờ.
            if (!_remoteConfigSdkReady || _fetching) return;

            StartFetch(minimumFetchInterval);
#else
            AppLogger.Log("[FirebaseManager] Chưa có Firebase Remote Config SDK: FetchRemoteConfig trả về false, GetValue dùng giá trị mặc định.");
            onComplete?.Invoke(false);
#endif
        }

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
        private static void StartFetch(TimeSpan minimumFetchInterval)
        {
            if (_fetching) return;
            _fetching = true;

            try
            {
                FirebaseRemoteConfig.DefaultInstance.FetchAsync(minimumFetchInterval).ContinueWithOnMainThread(fetchTask =>
                {
                    if (fetchTask.IsFaulted || fetchTask.IsCanceled)
                    {
                        AppLogger.LogWarning($"[FirebaseManager] Fetch Remote Config lỗi: {fetchTask.Exception?.GetBaseException().Message}");
                        CompleteFetch(false);
                        return;
                    }

                    var info = FirebaseRemoteConfig.DefaultInstance.Info;
                    if (info.LastFetchStatus != LastFetchStatus.Success)
                    {
                        AppLogger.LogWarning($"[FirebaseManager] Fetch Remote Config không thành công: {info.LastFetchStatus} ({info.LastFetchFailureReason}). Dùng giá trị đã có.");
                        CompleteFetch(false);
                        return;
                    }

                    FirebaseRemoteConfig.DefaultInstance.ActivateAsync().ContinueWithOnMainThread(activateTask =>
                    {
                        if (activateTask.IsFaulted || activateTask.IsCanceled)
                        {
                            AppLogger.LogWarning($"[FirebaseManager] Activate Remote Config lỗi: {activateTask.Exception?.GetBaseException().Message}");
                            CompleteFetch(false);
                            return;
                        }

                        AppLogger.Log("[FirebaseManager] Remote Config Fetch & Activate thành công.");
                        CaptureRemoteValues();
                        CompleteFetch(true);
                    });
                });
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi FetchAsync: {ex.Message}");
                CompleteFetch(false);
            }
        }

        // Lưu lại CHỈ các key có giá trị đến từ máy chủ. Lưu cả giá trị mặc định thì lần sau không còn phân biệt được
        // đâu là giá trị máy chủ, và giá trị mặc định cũ sẽ đè lên giá trị mặc định mới của bản cập nhật.
        private static void CaptureRemoteValues()
        {
            try
            {
                RemoteCache.Clear();
                foreach (var item in FirebaseRemoteConfig.DefaultInstance.AllValues)
                {
                    if (item.Value.Source == ValueSource.RemoteValue) RemoteCache[item.Key] = item.Value.StringValue;
                }
                SaveRemoteCache();
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi đọc giá trị Remote Config sau khi kích hoạt: {ex.Message}");
            }
        }
#endif

        // Một lần tải vừa kết thúc (hoặc xác định là không tải được).
        private static void CompleteFetch(bool success)
        {
            _fetching = false;
            LastFetchSucceeded = success;
            IsRemoteConfigInitialized = true;
            _tcsRemoteConfig.TrySetResult(success);
            DiagnosticsMode.PrintSection(RemoteConfigSectionName);

            if (PendingFetchCallbacks.Count > 0)
            {
                var callbacks = PendingFetchCallbacks.ToArray();
                PendingFetchCallbacks.Clear();
                foreach (var callback in callbacks)
                {
                    try
                    {
                        callback(success);
                    }
                    catch (Exception ex)
                    {
                        AppLogger.LogError($"[FirebaseManager] Lỗi trong callback FetchRemoteConfig: {ex.Message}");
                    }
                }
            }

            OnRemoteConfigFetchCompleted?.Invoke(success);
        }

        #endregion

        #region Analytics & Crashlytics

        private static void InitializeAnalytics()
        {
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            try
            {
                // Bật / tắt theo consent của game (AnalyticsService.Enabled), không ép bật. Đổi consent sau đó thì
                // FirebaseAnalyticsProvider cập nhật lại.
                bool enabled = AnalyticsService.Enabled;
                FirebaseAnalytics.SetAnalyticsCollectionEnabled(enabled);
                FirebaseAnalytics.SetSessionTimeoutDuration(new TimeSpan(0, 30, 0));
                AppLogger.Log($"[FirebaseManager] Firebase Analytics đã khởi tạo (thu thập dữ liệu: {(enabled ? "bật" : "tắt")}).");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi khởi tạo Analytics: {ex.Message}");
            }
#endif
        }

        private static void InitializeCrashlytics()
        {
#if FIREBASE_CRASHLYTICS_ENABLED
            try
            {
                Crashlytics.ReportUncaughtExceptionsAsFatal = ReportUncaughtExceptionsAsFatal;
                AppLogger.Log($"[FirebaseManager] Firebase Crashlytics đã khởi tạo (exception chưa xử lý báo là {(ReportUncaughtExceptionsAsFatal ? "fatal" : "non-fatal")}).");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[FirebaseManager] Lỗi khởi tạo Crashlytics: {ex.Message}");
            }
#endif
        }

        #endregion

        #region Chẩn đoán

        private const string DiagnosticsSectionName = "Firebase";
        private const string RemoteConfigSectionName = "Firebase RemoteConfig";
        private const int MaxDiagnosticsKeys = 100;

        // Chỉ được đọc khi có Firebase Analytics SDK.
#pragma warning disable 0414
        private static string _analyticsInstanceId = "(đang lấy)";
#pragma warning restore 0414

        // Mục "Firebase" của báo cáo chẩn đoán: SDK nào có trong bản build, phiên bản, app / project đang nối tới.
        private static void FillDiagnostics(DiagnosticsSection s)
        {
            var modules = new List<string>();
#if FIREBASE_AVAILABLE || UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_APP_ENABLED
            modules.Add("App");
#endif
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            modules.Add("Analytics");
#endif
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            modules.Add("RemoteConfig");
#endif
#if FIREBASE_CRASHLYTICS_ENABLED
            modules.Add("Crashlytics");
#endif
            s.Add("sdk_in_build", modules.Count == 0 ? "KHÔNG CÓ (chạy giả lập: event chỉ được in log, không gửi đi)" : string.Join(", ", modules))
                .Add("initialized", IsFirebaseInitialized)
                .Add("unavailable", IsFirebaseUnavailable ? "CÓ (kiểm tra dependency thất bại, vd. thiếu Google Play Services)" : "không")
                .Add("analytics_collection", AnalyticsService.Enabled ? "bật" : "TẮT (AnalyticsService.Enabled = false)")
                .Add("calls_waiting_for_init", FirebaseCallQueue.Count);

#if FIREBASE_AVAILABLE || UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_APP_ENABLED
            s.Add("firebase_sdk_version", GetFirebaseSdkVersion());
            if (IsFirebaseInitialized)
            {
                try
                {
                    var options = FirebaseApp.DefaultInstance.Options;
                    s.Add("project_id", options.ProjectId)
                        .Add("app_id", options.AppId)
                        .Add("package_name", options.PackageName);
                }
                catch (Exception ex)
                {
                    s.Add("app_options", "không đọc được: " + ex.Message);
                }
            }
#endif
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            s.Add("analytics_instance_id", _analyticsInstanceId);
#endif
#if FIREBASE_CRASHLYTICS_ENABLED
            s.Add("crashlytics_uncaught_as_fatal", ReportUncaughtExceptionsAsFatal);
#endif
        }

        // Mục "Firebase RemoteConfig": trạng thái tải và từng key kèm nguồn của giá trị (máy chủ hay mặc định).
        private static void FillRemoteConfigDiagnostics(DiagnosticsSection s)
        {
            s.Add("enabled", IsEnableRemoteConfig)
                .Add("fetch_finished", IsRemoteConfigInitialized)
                .Add("last_fetch_succeeded", LastFetchSucceeded ? "CÓ (giá trị từ máy chủ)" : "KHÔNG (đang dùng cache / giá trị mặc định)")
                .Add("fetch_interval", EffectiveFetchInterval == TimeSpan.Zero ? "0 (luôn tải mới: Editor / development build)" : EffectiveFetchInterval.ToString())
                .Add("default_keys", Defaults.Count)
                .Add("cached_remote_keys", RemoteCache.Count);

            int printed = 0;
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            if (_remoteConfigSdkReady)
            {
                try
                {
                    var info = FirebaseRemoteConfig.DefaultInstance.Info;
                    s.Add("sdk_last_fetch", $"{info.LastFetchStatus} lúc {info.FetchTime:yyyy-MM-dd HH:mm:ss} (lý do lỗi: {info.LastFetchFailureReason})");
                    foreach (var item in FirebaseRemoteConfig.DefaultInstance.AllValues)
                    {
                        if (printed++ >= MaxDiagnosticsKeys) break;
                        s.Add("key." + item.Key, Shorten(item.Value.StringValue) + (item.Value.Source == ValueSource.RemoteValue ? "  [máy chủ]" : "  [mặc định]"));
                    }
                    return;
                }
                catch (Exception ex)
                {
                    s.Add("sdk_values", "không đọc được: " + ex.Message);
                }
            }
#endif
            foreach (var kvp in RemoteCache)
            {
                if (printed++ >= MaxDiagnosticsKeys) break;
                s.Add("key." + kvp.Key, Shorten(kvp.Value) + "  [máy chủ, bản lưu]");
            }
            foreach (var kvp in Defaults)
            {
                if (RemoteCache.ContainsKey(kvp.Key)) continue;
                if (printed++ >= MaxDiagnosticsKeys) break;
                s.Add("key." + kvp.Key, Shorten(kvp.Value) + "  [mặc định]");
            }
        }

        // Unity trên Android cắt một lệnh log ở khoảng 1000 byte; một ký tự UTF-8 tới 3 byte, nên mỗi phần 250 ký tự.
        private const int CommandChunkChars = 250;

        // Lệnh "rc": từng key với nguồn và giá trị ĐỦ (mục chẩn đoán chỉ in 120 ký tự đầu), để soát cấu hình trước khi
        // đẩy bản build lên store. Nguồn: remote (máy chủ), default (Resources/RemoteConfig*.json), static (không có
        // ở cả hai, SDK trả giá trị rỗng), cache (máy chủ, bản lưu của phiên trước, khi SDK chưa sẵn sàng).
        // Mỗi phần của giá trị kết thúc bằng "|" để khoảng trắng cuối phần không bị bên đọc log cắt mất.
        private static void RunRemoteConfigCommand(DiagnosticsCommand c)
        {
            string only = c.Arg(0);
            var values = new List<KeyValuePair<string, KeyValuePair<string, string>>>();
            c.Reply("enabled", IsEnableRemoteConfig);
            c.Reply("fetch_finished", IsRemoteConfigInitialized);
            c.Reply("last_fetch_succeeded", LastFetchSucceeded);

            bool fromSdk = false;
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            if (_remoteConfigSdkReady)
            {
                try
                {
                    var info = FirebaseRemoteConfig.DefaultInstance.Info;
                    c.Reply("sdk_last_fetch", $"{info.LastFetchStatus} {info.FetchTime:yyyy-MM-dd HH:mm:ss} {info.LastFetchFailureReason}");
                    foreach (var item in FirebaseRemoteConfig.DefaultInstance.AllValues)
                    {
                        string source = item.Value.Source == ValueSource.RemoteValue ? "remote"
                            : item.Value.Source == ValueSource.DefaultValue ? "default" : "static";
                        values.Add(new KeyValuePair<string, KeyValuePair<string, string>>(item.Key, new KeyValuePair<string, string>(source, item.Value.StringValue)));
                    }
                    fromSdk = true;
                }
                catch (Exception ex)
                {
                    c.Reply("sdk_values", "không đọc được: " + ex.Message);
                    values.Clear();
                }
            }
#endif
            if (!fromSdk)
            {
                foreach (var kvp in RemoteCache)
                {
                    values.Add(new KeyValuePair<string, KeyValuePair<string, string>>(kvp.Key, new KeyValuePair<string, string>("cache", kvp.Value)));
                }
                foreach (var kvp in Defaults)
                {
                    if (RemoteCache.ContainsKey(kvp.Key)) continue;
                    values.Add(new KeyValuePair<string, KeyValuePair<string, string>>(kvp.Key, new KeyValuePair<string, string>("default", kvp.Value)));
                }
            }

            int shown = 0;
            foreach (var item in values)
            {
                if (only != null && item.Key != only) continue;
                shown++;
                var parts = SplitForLog(EscapeForLog(item.Value.Value));
                for (int i = 0; i < parts.Count; i++)
                {
                    c.Reply("value." + item.Key, item.Value.Key + " " + (i + 1) + "/" + parts.Count + " " + parts[i] + "|");
                }
            }
            c.Reply("keys", shown);
        }

        // Chia thành các phần CommandChunkChars ký tự, không cắt đôi một cặp surrogate (emoji...). Chuỗi rỗng là một phần rỗng.
        private static List<string> SplitForLog(string text)
        {
            var parts = new List<string>();
            int at = 0;
            do
            {
                int length = Math.Min(CommandChunkChars, text.Length - at);
                if (at + length < text.Length && char.IsHighSurrogate(text[at + length - 1])) length--;
                parts.Add(text.Substring(at, length));
                at += length;
            } while (at < text.Length);
            return parts;
        }

        private static string EscapeForLog(string value)
        {
            if (value == null) return "";
            return value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        private static string Shorten(string value)
        {
            if (value == null) return "(null)";
            return value.Length <= 120 ? value : value.Substring(0, 120) + "… (" + value.Length + " ký tự)";
        }

#if FIREBASE_AVAILABLE || UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_APP_ENABLED
        // Firebase không công khai phiên bản SDK cho C#: đọc lớp nội bộ Firebase.VersionInfo bằng reflection.
        private static string GetFirebaseSdkVersion()
        {
            try
            {
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                Type type = typeof(FirebaseApp).Assembly.GetType("Firebase.VersionInfo");
                if (type == null) return "(không rõ)";

                object value = type.GetProperty("SdkVersion", flags)?.GetValue(null) ?? type.GetField("SdkVersion", flags)?.GetValue(null);
                return value as string ?? "(không rõ)";
            }
            catch (Exception)
            {
                return "(không rõ)";
            }
        }
#endif

        private static void RequestAnalyticsInstanceId()
        {
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            if (!DiagnosticsMode.Enabled) return;
            try
            {
                FirebaseAnalytics.GetAnalyticsInstanceIdAsync().ContinueWithOnMainThread(task =>
                {
                    _analyticsInstanceId = task.IsFaulted || task.IsCanceled || string.IsNullOrEmpty(task.Result) ? "(không lấy được)" : task.Result;
                    DiagnosticsMode.Log(DiagnosticsSectionName, "analytics_instance_id = " + _analyticsInstanceId);
                });
            }
            catch (Exception ex)
            {
                _analyticsInstanceId = "(lỗi: " + ex.Message + ")";
            }
#endif
        }

        #endregion

        #region Remote Config: đọc giá trị

        /// <summary>
        /// Lấy giá trị của key từ máy chủ, bản lưu của lần tải trước hoặc giá trị mặc định trong Resources.
        /// false nếu key không có ở cả ba nơi (hoặc không đổi được sang kiểu T).
        /// </summary>
        public static bool TryGetValue<T>(string key, out T value)
        {
            if (TryGetRemoteValue(key, out value)) return true;
            return Defaults.TryGetValue(key, out var text) && TryConvert(text, out value);
        }

        /// <summary>
        /// Lấy giá trị của key CHỈ KHI nó đến từ máy chủ (kể cả bản đã lưu từ lần tải trước). false khi key không có
        /// trên máy chủ hoặc chưa tải được lần nào: game tự dùng giá trị mặc định của mình.
        /// </summary>
        public static bool TryGetRemoteValue<T>(string key, out T value)
        {
            value = default;
            if (string.IsNullOrEmpty(key)) return false;

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
            // Đã có SDK thì luôn hỏi SDK, kể cả khi mất mạng: SDK giữ các giá trị máy chủ đã kích hoạt trên thiết bị.
            if (_remoteConfigSdkReady)
            {
                try
                {
                    var configValue = FirebaseRemoteConfig.DefaultInstance.GetValue(key);
                    if (configValue.Source == ValueSource.RemoteValue) return TryConvertSdkValue(configValue, out value);
                }
                catch (Exception ex)
                {
                    AppLogger.LogWarning($"[FirebaseManager] Lỗi lấy key '{key}' từ SDK: {ex.Message}");
                }
            }
#endif
            return RemoteCache.TryGetValue(key, out var text) && TryConvert(text, out value);
        }

        public static T GetValue<T>(string key, T defaultValue = default)
        {
            return TryGetValue(key, out T value) ? value : defaultValue;
        }

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_REMOTECONFIG_ENABLED
        private static bool TryConvertSdkValue<T>(ConfigValue configValue, out T value)
        {
            try
            {
                if (typeof(T) == typeof(string)) { value = (T)(object)configValue.StringValue; return true; }
                if (typeof(T) == typeof(int)) { value = (T)(object)(int)configValue.LongValue; return true; }
                if (typeof(T) == typeof(long)) { value = (T)(object)configValue.LongValue; return true; }
                if (typeof(T) == typeof(float)) { value = (T)(object)(float)configValue.DoubleValue; return true; }
                if (typeof(T) == typeof(double)) { value = (T)(object)configValue.DoubleValue; return true; }
                if (typeof(T) == typeof(bool)) { value = (T)(object)configValue.BooleanValue; return true; }
            }
            catch (Exception)
            {
                // Giá trị trên máy chủ không đúng kiểu game đang hỏi (vd. hỏi int mà giá trị là chữ).
                value = default;
                return false;
            }

            return TryConvert(configValue.StringValue, out value);
        }
#endif

        // Đổi chuỗi sang kiểu T theo định dạng số quốc tế (dấu chấm thập phân), không phụ thuộc ngôn ngữ của máy.
        private static bool TryConvert<T>(string text, out T value)
        {
            value = default;
            if (text == null) return false;

            try
            {
                Type type = typeof(T);
                if (type == typeof(string))
                {
                    value = (T)(object)text;
                    return true;
                }

                string trimmed = text.Trim();
                if (type == typeof(bool))
                {
                    if (trimmed == "1" || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)) { value = (T)(object)true; return true; }
                    if (trimmed == "0" || string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase)) { value = (T)(object)false; return true; }
                    return false;
                }

                if (type == typeof(int) || type == typeof(long))
                {
                    // Chấp nhận cả "5.0": console Firebase hay trả số dạng thập phân.
                    if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
                    value = type == typeof(int) ? (T)(object)(int)number : (T)(object)(long)number;
                    return true;
                }

                value = (T)Convert.ChangeType(trimmed, type, CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception)
            {
                value = default;
                return false;
            }
        }

        #endregion

        /// <summary>
        /// Chờ Firebase khởi tạo xong. Kết quả true khi Firebase dùng được, false khi kiểm tra dependency thất bại.
        /// </summary>
        public static Task<bool> WaitForFirebaseInitialized(CancellationToken cancellationToken = default)
        {
            return WaitFor(_tcsFirebase, cancellationToken);
        }

        /// <summary>
        /// Chờ lần tải Remote Config đầu tiên kết thúc. Kết quả true khi đã lấy được cấu hình từ máy chủ, false khi
        /// đang chạy bằng cache hoặc giá trị mặc định (tải lỗi, mất mạng, thiếu dependency).
        /// </summary>
        public static Task<bool> WaitForFirebaseRemoteConfig(CancellationToken cancellationToken = default)
        {
            return WaitFor(_tcsRemoteConfig, cancellationToken);
        }

        // Huỷ token chỉ huỷ lượt chờ của người gọi, không huỷ Task dùng chung của mọi người khác.
        private static Task<bool> WaitFor(TaskCompletionSource<bool> source, CancellationToken cancellationToken)
        {
            if (source.Task.IsCompleted || !cancellationToken.CanBeCanceled) return source.Task;

            var waiter = new TaskCompletionSource<bool>();
            var registration = cancellationToken.Register(() => waiter.TrySetCanceled());
            source.Task.ContinueWith(task =>
            {
                registration.Dispose();
                waiter.TrySetResult(task.Status == TaskStatus.RanToCompletion && task.Result);
            }, TaskScheduler.Default);
            return waiter.Task;
        }
    }
}
