using System;
using System.Collections.Generic;
using Unity.Core.Logging;

namespace Unity.Firebase
{
    /// <summary>
    /// Giữ các lệnh gọi Firebase (LogEvent, SetUserProperty, ad_impression, Crashlytics...) cho tới khi Firebase kiểm
    /// tra dependency xong, rồi chạy lại theo đúng thứ tự lúc gọi. Gọi Firebase trước thời điểm đó thì event đầu phiên
    /// có thể bị mất, hoặc lỗi trên máy thiếu Google Play Services.
    /// </summary>
    internal static class FirebaseCallQueue
    {
        private const int MaxPending = 500;

        private static readonly List<Action> Pending = new List<Action>();
        private static bool _overflowWarned;

        /// <summary>Số lệnh đang chờ Firebase khởi tạo.</summary>
        public static int Count => Pending.Count;

        /// <summary>
        /// Chạy <paramref name="call"/> ngay nếu Firebase đã sẵn sàng; chưa thì xếp hàng. Bỏ qua nếu Firebase không
        /// dùng được trong phiên này. <paramref name="description"/> chỉ dùng để ghi log khi lệnh lỗi.
        /// </summary>
        public static void Run(Action call, string description)
        {
            if (call == null || FirebaseManager.IsFirebaseUnavailable) return;

            if (FirebaseManager.IsFirebaseInitialized)
            {
                Invoke(call, description);
                return;
            }

            if (Pending.Count >= MaxPending)
            {
                Pending.RemoveAt(0);
                if (!_overflowWarned)
                {
                    _overflowWarned = true;
                    AppLogger.LogWarning($"[FirebaseCallQueue] Hàng chờ đầy ({MaxPending} lệnh) trong lúc Firebase chưa khởi tạo xong: bỏ bớt lệnh cũ nhất.");
                }
            }

            Pending.Add(() => Invoke(call, description));
        }

        /// <summary>Firebase vừa sẵn sàng: chạy mọi lệnh đang chờ theo thứ tự.</summary>
        public static void Flush()
        {
            if (Pending.Count == 0) return;

            var calls = Pending.ToArray();
            Pending.Clear();
            AppLogger.Log($"[FirebaseCallQueue] Firebase đã sẵn sàng: gửi {calls.Length} lệnh đã xếp hàng.");
            DiagnosticsMode.Log("Firebase", $"đã sẵn sàng: gửi {calls.Length} lệnh đã xếp hàng trong lúc chờ khởi tạo");
            foreach (var call in calls) call();
        }

        /// <summary>
        /// Bỏ mọi lệnh đang chờ. <paramref name="firebaseFailed"/> = true khi lý do là Firebase không khởi tạo được
        /// (ghi cảnh báo số lệnh bị bỏ); false khi chỉ dọn trạng thái cho một lần Play mới.
        /// </summary>
        public static void Clear(bool firebaseFailed = false)
        {
            if (firebaseFailed && Pending.Count > 0)
            {
                AppLogger.LogWarning($"[FirebaseCallQueue] Bỏ {Pending.Count} lệnh đang chờ vì Firebase không khởi tạo được.");
                DiagnosticsMode.Log("Firebase", $"BỎ {Pending.Count} lệnh đang chờ vì Firebase không khởi tạo được");
            }
            Pending.Clear();
            _overflowWarned = false;
        }

        private static void Invoke(Action call, string description)
        {
            try
            {
                call();
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[Firebase] Lỗi {description}: {ex.Message}");
            }
        }
    }
}
