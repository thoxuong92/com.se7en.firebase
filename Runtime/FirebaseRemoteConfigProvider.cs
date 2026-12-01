using System;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Core.Logging;
using Unity.Core.Services.RemoteConfig;

namespace Unity.Firebase
{
    /// <summary>
    /// Adapter tích hợp Firebase Remote Config với hệ thống RemoteConfigService của Unity Core Framework.
    /// Tự động trả về cấu hình an toàn khi mất mạng hoặc chưa fetch xong.
    /// </summary>
    public class FirebaseRemoteConfigProvider : IRemoteConfigProvider, IRemoteConfigFetchStatus
    {
        /// <summary>
        /// Lần tải đầu tiên đã kết thúc (dù thành công hay thất bại) và GetValue dùng được.
        /// Có lấy được cấu hình từ máy chủ hay không: xem <see cref="LastFetchSucceeded"/>.
        /// </summary>
        public bool IsFetched => FirebaseManager.IsRemoteConfigInitialized;

        public bool LastFetchSucceeded => FirebaseManager.LastFetchSucceeded;

        public event Action<bool> FetchCompleted;

        private bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoRegister()
        {
            RemoteConfigService.Register(new FirebaseRemoteConfigProvider());
        }

        public void Initialize()
        {
            if (_subscribed) return;
            _subscribed = true;
            FirebaseManager.OnRemoteConfigFetchCompleted += HandleFetchCompleted;
            AppLogger.Log("[FirebaseRemoteConfigProvider] Khởi tạo Remote Config Adapter...");
        }

        public void Shutdown()
        {
            if (_subscribed)
            {
                _subscribed = false;
                FirebaseManager.OnRemoteConfigFetchCompleted -= HandleFetchCompleted;
            }
            AppLogger.Log("[FirebaseRemoteConfigProvider] Đóng Remote Config Adapter.");
        }

        private void HandleFetchCompleted(bool success)
        {
            FetchCompleted?.Invoke(success);
        }

        public T GetValue<T>(string key, T defaultValue = default)
        {
            return FirebaseManager.GetValue(key, defaultValue);
        }

        public bool TryGetValue<T>(string key, out T value)
        {
            return FirebaseManager.TryGetValue(key, out value);
        }

        public bool TryGetRemoteValue<T>(string key, out T value)
        {
            return FirebaseManager.TryGetRemoteValue(key, out value);
        }

        public void FetchAsync(Action<bool> onComplete = null)
        {
            FirebaseManager.FetchRemoteConfig(onComplete);
        }

        /// <summary>
        /// Chờ lần tải đầu tiên kết thúc; kết quả true khi đã lấy được cấu hình từ máy chủ.
        /// </summary>
        public Task<bool> WaitForFetchAsync()
        {
            return FirebaseManager.WaitForFirebaseRemoteConfig();
        }
    }
}
