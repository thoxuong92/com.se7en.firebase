using System;
using Unity.Core.Logging;

#if FIREBASE_CRASHLYTICS_ENABLED
using Firebase.Crashlytics;
#endif

namespace Unity.Firebase
{
    /// <summary>
    /// Các lệnh Firebase Crashlytics dùng chung cho mọi game: gắn user id, custom key, ghi log và báo exception đã bắt.
    /// Gọi được ở bất cứ lúc nào: lệnh gọi trước khi Firebase khởi tạo xong được xếp hàng rồi chạy lại.
    ///
    /// Chỉ hoạt động khi project có com.google.firebase.crashlytics (Unity.Firebase.asmdef tự bật define
    /// FIREBASE_CRASHLYTICS_ENABLED; cài Firebase bằng .unitypackage thì thêm define này vào Scripting Define
    /// Symbols). Thiếu Crashlytics thì mọi hàm ở đây không làm gì.
    ///
    /// Exception C# chưa được xử lý tự được Crashlytics ghi lại; <see cref="FirebaseManager.ReportUncaughtExceptionsAsFatal"/>
    /// quyết định chúng được báo là crash hay non-fatal.
    /// </summary>
    public static class FirebaseCrashReporter
    {
        /// <summary>true khi package được biên dịch cùng Firebase Crashlytics.</summary>
        public static bool IsAvailable
        {
            get
            {
#if FIREBASE_CRASHLYTICS_ENABLED
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Gắn định danh người chơi vào các báo cáo crash sau đó.</summary>
        public static void SetUserId(string userId)
        {
#if FIREBASE_CRASHLYTICS_ENABLED
            FirebaseCallQueue.Run(() => Crashlytics.SetUserId(userId ?? ""), "Crashlytics.SetUserId");
#endif
        }

        /// <summary>Gắn một cặp khoá / giá trị (vd. màn chơi hiện tại) vào các báo cáo crash sau đó.</summary>
        public static void SetCustomKey(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
#if FIREBASE_CRASHLYTICS_ENABLED
            FirebaseCallQueue.Run(() => Crashlytics.SetCustomKey(key, value ?? ""), "Crashlytics.SetCustomKey");
#endif
        }

        /// <summary>Ghi một dòng log đi kèm báo cáo crash kế tiếp.</summary>
        public static void Log(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
#if FIREBASE_CRASHLYTICS_ENABLED
            FirebaseCallQueue.Run(() => Crashlytics.Log(message), "Crashlytics.Log");
#endif
        }

        /// <summary>Báo một exception đã được game bắt (non-fatal).</summary>
        public static void LogException(Exception exception)
        {
            if (exception == null) return;
#if FIREBASE_CRASHLYTICS_ENABLED
            FirebaseCallQueue.Run(() => Crashlytics.LogException(exception), "Crashlytics.LogException");
#else
            AppLogger.LogWarning($"[FirebaseCrashReporter] Chưa có Firebase Crashlytics, exception không được báo: {exception.Message}");
#endif
        }
    }
}
