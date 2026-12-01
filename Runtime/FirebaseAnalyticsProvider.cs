using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Core.Logging;
using Unity.Core.Services.Analytics;

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
using Firebase.Analytics;
#endif

namespace Unity.Firebase
{
    /// <summary>
    /// Adapter tích hợp Firebase Analytics với hệ thống AnalyticsService của Unity Core Framework.
    /// Cung cấp bộ hàm tracking chuẩn hóa cho Ad Formats (App Open, Banner, Interstitial, Rewarded, MRec) và Gameplay.
    ///
    /// Mọi lệnh gọi trước khi Firebase kiểm tra dependency xong được xếp hàng rồi gửi lại theo đúng thứ tự
    /// (<see cref="FirebaseCallQueue"/>), nên event đầu phiên không bị mất.
    /// </summary>
    public class FirebaseAnalyticsProvider : IAnalyticsProvider, IAnalyticsCollectionControl
    {
        public string ProviderName => "FirebaseAnalytics";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoRegister()
        {
            AnalyticsService.AddProvider(new FirebaseAnalyticsProvider());
        }

        public void Initialize()
        {
            AppLogger.Log("[FirebaseAnalyticsProvider] Khởi tạo Firebase Analytics Adapter...");
        }

        public void Shutdown()
        {
            AppLogger.Log("[FirebaseAnalyticsProvider] Đóng Firebase Analytics Adapter.");
        }

        /// <summary>
        /// Bật / tắt thu thập dữ liệu của Firebase Analytics theo consent. AnalyticsService gọi hàm này mỗi khi
        /// <see cref="AnalyticsService.Enabled"/> đổi.
        /// </summary>
        public void SetCollectionEnabled(bool enabled)
        {
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            FirebaseCallQueue.Run(() => FirebaseAnalytics.SetAnalyticsCollectionEnabled(enabled), "SetAnalyticsCollectionEnabled");
#else
            AppLogger.Log($"[FirebaseAnalytics:Mock] SetAnalyticsCollectionEnabled: {enabled}");
#endif
        }

        public void LogEvent(string eventName, Dictionary<string, object> parameters = null)
        {
            if (string.IsNullOrEmpty(eventName)) return;

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            // Đổi tham số ngay lúc gọi: nơi gọi có thể dùng lại dictionary này trước khi hàng chờ được gửi.
            Parameter[] firebaseParams = ToFirebaseParameters(parameters);
            FirebaseCallQueue.Run(() =>
            {
                if (firebaseParams == null) FirebaseAnalytics.LogEvent(eventName);
                else FirebaseAnalytics.LogEvent(eventName, firebaseParams);
            }, $"gửi event '{eventName}'");
#else
            AppLogger.Log($"[FirebaseAnalytics:Mock] LogEvent: {eventName}");
#endif
        }

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
        private static Parameter[] ToFirebaseParameters(Dictionary<string, object> parameters)
        {
            if (parameters == null || parameters.Count == 0) return null;

            var paramList = new List<Parameter>(parameters.Count);
            foreach (var kvp in parameters)
            {
                if (kvp.Value == null) continue;

                switch (kvp.Value)
                {
                    case int i:
                        paramList.Add(new Parameter(kvp.Key, i));
                        break;
                    case long l:
                        paramList.Add(new Parameter(kvp.Key, l));
                        break;
                    case float f:
                        paramList.Add(new Parameter(kvp.Key, f));
                        break;
                    case double d:
                        paramList.Add(new Parameter(kvp.Key, d));
                        break;
                    default:
                        paramList.Add(new Parameter(kvp.Key, kvp.Value.ToString()));
                        break;
                }
            }

            return paramList.Count == 0 ? null : paramList.ToArray();
        }
#endif

        public void Log(LogEventParameter parameter)
        {
            if (parameter != null)
            {
                LogEvent(parameter.Name, parameter.Params);
            }
        }

        public void SetUserProperty(string propertyName, string propertyValue)
        {
            if (string.IsNullOrEmpty(propertyName)) return;

#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            FirebaseCallQueue.Run(() => FirebaseAnalytics.SetUserProperty(propertyName, propertyValue), $"SetUserProperty '{propertyName}'");
#else
            AppLogger.Log($"[FirebaseAnalytics:Mock] SetUserProperty: {propertyName} = {propertyValue}");
#endif
        }

        public void SetUserId(string userId)
        {
#if UNITY_FIREBASE_ENABLED || CORE_FIREBASE_ENABLED || FIREBASE_ANALYTICS_ENABLED
            FirebaseCallQueue.Run(() => FirebaseAnalytics.SetUserId(userId), "SetUserId");
#else
            AppLogger.Log($"[FirebaseAnalytics:Mock] SetUserId: {userId}");
#endif
            // Cùng một user id cho báo cáo crash, để tra được crash của một người chơi cụ thể.
            FirebaseCrashReporter.SetUserId(userId);
        }

        #region Standard Ads Tracking Events (Tương thích GitLab Service-Firebase)
        // Từ com.se7en.core 1.1.0, AdsService tự gửi các event show_*_ads / _success / _click của interstitial,
        // rewarded và app open (tên theo sheet Event tracking, xem AdEventNames). Các hàm dưới đây giữ lại cho game
        // tự quản lý quảng cáo bằng code riêng; game dùng AdsService thì không gọi chúng nữa, nếu không event bị gửi
        // hai lần.
        public void OnShowAppOpen(string placement)
        {
            Log(new LogEventParameter("show_app_open_ads").AddParam("placement", placement));
        }

        public void OnAppOpenClick(string placement)
        {
            Log(new LogEventParameter("show_app_open_ads_click").AddParam("placement", placement));
        }

        public void OnShowAppOpenSuccess(string placement)
        {
            Log(new LogEventParameter("show_app_open_ads_success").AddParam("placement", placement));
        }

        public void OnShowBanner()
        {
            LogEvent("show_banner_ads");
        }

        public void OnBannerClick()
        {
            LogEvent("show_banner_click");
        }

        public void OnMRecClick(string placement)
        {
            Log(new LogEventParameter("show_mrec_click").AddParam("placement", placement));
        }

        public void OnShowInterstitial(bool hasAds, string placement)
        {
            Log(new LogEventParameter("show_interstitial_ads")
                .AddParam("has_ads", hasAds.ToString())
                .AddParam("placement", placement));
        }

        public void OnInterstitialClick(string placement)
        {
            Log(new LogEventParameter("show_interstitial_ads_click").AddParam("placement", placement));
        }

        public void OnShowInterstitialSuccess(string placement)
        {
            Log(new LogEventParameter("show_interstitial_ads_success").AddParam("placement", placement));
        }

        public void OnInterstitialNumReach(int numReach)
        {
            Log(new LogEventParameter("impdau_inter_passed").AddParam("ImpdauPassed", numReach));
        }

        public void OnShowRewarded(bool hasAds, string placement)
        {
            Log(new LogEventParameter("show_rewarded_ads")
                .AddParam("has_ads", hasAds.ToString())
                .AddParam("placement", placement));
        }

        public void OnRewardedClick(string placement)
        {
            Log(new LogEventParameter("show_rewarded_ads_click").AddParam("placement", placement));
        }

        public void OnShowRewardedSuccess(string placement)
        {
            Log(new LogEventParameter("show_rewarded_ads_success").AddParam("placement", placement));
        }

        public void OnRewardedNumReach(int numReach)
        {
            Log(new LogEventParameter("impdau_rewarded_passed").AddParam("ImpdauPassed", numReach));
        }
        #endregion
    }
}
