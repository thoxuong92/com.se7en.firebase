# Unity Firebase Service (UPM Package)

Package module quản lý và kết nối toàn diện hệ sinh thái **Google Firebase** (Firebase Analytics, Remote Config, Ad Revenue Attribution & Editor Sync Tooling) cho **Unity Core Framework**.

Được tích hợp sẵn với kiến trúc **Pluggable Service Bridge** (`Unity.Core`), cho phép gọi các dịch vụ phân tích, cấu hình từ xa và theo dõi doanh thu quảng cáo an toàn, không lo crash ngay cả khi chạy trên Editor hoặc mất kết nối mạng.

---

## 🚀 Các Tính Năng Nổi Bật

1. **Firebase Analytics**:
   - Tự động gắn kết với `Unity.Core.Services.Analytics.AnalyticsService`.
   - Cung cấp Fluent API `LogEventParameter` và bộ hàm chuẩn hóa theo dõi Ad Formats (App Open, Banner, Interstitial, Rewarded, MRec) và Gameplay.
   - Event gọi trước khi Firebase kiểm tra dependency xong được xếp hàng rồi gửi lại theo đúng thứ tự, nên event đầu phiên không bị mất.
   - Bật / tắt thu thập dữ liệu theo consent của game: `AnalyticsService.Enabled = false` thì Firebase Analytics ngừng thu thập.

2. **Firebase Remote Config & Local Fallback**:
   - Tự động gắn kết với `Unity.Core.Services.RemoteConfig.RemoteConfigService`.
   - Đọc cấu hình an toàn generic: `RemoteConfigService.GetValue<T>(key, defaultValue)`.
   - Tự động nạp default JSON từ thư mục `Resources/` (`RemoteConfig_Android.json`, `RemoteConfig_iOS.json`, `RemoteConfig.json`).
   - Thứ tự lấy giá trị: giá trị từ máy chủ (SDK giữ được cả khi offline) → bản lưu các giá trị máy chủ của lần tải trước (`Application.persistentDataPath/remote_config_cache.json`, dùng khi SDK chưa sẵn sàng) → giá trị mặc định trong `Resources/` → `defaultValue` game truyền vào.
   - Khoảng cách giữa hai lần tải: `FirebaseManager.MinimumFetchInterval`, mặc định 12 giờ; trong Editor và development build luôn tải mới. Xem mục **Remote Config: biết fetch thành công hay không**.

3. **Firebase Crashlytics** (khi project có `com.google.firebase.crashlytics`):
   - Exception C# chưa xử lý được báo là crash (`FirebaseManager.ReportUncaughtExceptionsAsFatal`, mặc định bật).
   - `AnalyticsService.SetUserId` gắn luôn user id cho Crashlytics; `FirebaseCrashReporter` có `SetCustomKey`, `Log`, `LogException`.

4. **Impression-Level Ad Revenue Tracking**:
   - Tự động gắn kết với `Unity.Core.Services.Tracking.TrackingService`.
   - Bắt sự kiện doanh thu `AdRevenueInfo` từ AppLovin MAX / AdMob và tự động bắn event chuẩn `ad_impression` lên Firebase Analytics.

5. **Unity Editor Sync Tool (OAuth2 Google REST API)**:
   - Menu: **`Unity Core > Firebase > Remote Config Sync Tool`**.
   - Tự động xác thực qua file Service Account Key `.json` và tải Template Remote Config trực tiếp từ Google Cloud về file `Resources/RemoteConfig.json`.

6. **Không bị loại khi build (managed stripping)**:
   - Assembly `Unity.Firebase` được đánh dấu `[assembly: AlwaysLinkAssembly]`, nên các provider vẫn tự đăng ký trên thiết bị dù không code nào của game tham chiếu tới nó (từ bản 1.0.4; các bản trước bị Unity loại khỏi bản build).
   - File `link.xml` trong package không được Unity dùng. Nếu build với Managed Stripping Level = High mà thiếu symbol của Firebase SDK, Google APIs hay JSON serializer, chép nội dung file đó vào một `link.xml` trong `Assets/`.

---

## 📦 Cài Đặt Vào Dự Án

Package được phát hành lên registry UPM riêng của SE7EN: `https://upm.se7engames.com` (cần đăng nhập). Cách đăng nhập registry (`npm login` + `.upmconfig.toml`) xem ở README của [com.se7en.core](https://github.com/thoxuong92/com.se7en.core).

### Cách 1: Qua Package Manager Hub (Khuyên Dùng)
Cài `com.se7en.core` trước, mở **`Unity Core > Package Manager Hub`** rồi bấm **Install** ở module này. Hub tự thêm scoped registry và cài bản mới nhất.

### Cách 2: Qua file `Packages/manifest.json`
```json
{
  "scopedRegistries": [
    {
      "name": "SE7EN",
      "url": "https://upm.se7engames.com",
      "scopes": ["com.se7en"]
    }
  ],
  "dependencies": {
    "com.se7en.core": "1.1.0",
    "com.se7en.firebase": "1.1.0"
  }
}
```

### Cách 3: Qua Git URL (dự phòng, không cần đăng nhập registry)
```json
{
  "dependencies": {
    "com.se7en.core": "https://github.com/thoxuong92/com.se7en.core.git",
    "com.se7en.firebase": "https://github.com/thoxuong92/com.se7en.firebase.git"
  }
}
```

### Phát hành phiên bản mới
Tăng `version` trong `package.json`, ghi `CHANGELOG.md`, rồi push lên `main`. Workflow `Publish UPM` tự publish lên registry (cần secret `UPM_TOKEN`). Quy tắc `.meta`, thư mục `~` và xử lý sự cố: xem mục **Phát Hành Phiên Bản Mới** trong README của [com.se7en.core](https://github.com/thoxuong92/com.se7en.core).

---

## 🔄 Remote Config: biết fetch thành công hay không

`RemoteConfigService.IsFetched` chỉ cho biết lần tải đã **kết thúc** (để màn loading thôi chờ), kể cả khi tải lỗi. Muốn biết có lấy được cấu hình từ máy chủ hay không:

```csharp
using Unity.Core.Services.RemoteConfig;
using Unity.Firebase;

// Chờ lần tải đầu tiên; true = đã lấy được cấu hình từ máy chủ.
bool fromServer = await FirebaseManager.WaitForFirebaseRemoteConfig();

// Hoặc đọc trạng thái / nghe sự kiện.
if (!RemoteConfigService.LastFetchSucceeded) { /* đang chạy bằng cache hoặc giá trị mặc định */ }
RemoteConfigService.OnFetchCompleted += success => { };

// Chỉ lấy giá trị khi nó thật sự đến từ máy chủ; không có thì game tự quyết giá trị mặc định.
if (!RemoteConfigService.TryGetRemoteValue("inter_interval", out int interval)) interval = 45;
```

Đổi khoảng cách tải (đặt trước khi game chạy, vd. trong một hàm `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]`):

```csharp
FirebaseManager.MinimumFetchInterval = System.TimeSpan.FromHours(6);
```

Đừng đặt 0 cho bản phát hành: Firebase giới hạn tần suất, fetch lỗi và người chơi chạy bằng giá trị cũ.

Xem giá trị game đang dùng trên máy test (dùng được cả với bản release, cần `com.se7en.core` 1.2.0): bật chế độ chẩn đoán rồi mở lại game, sau đó gửi lệnh `rc` (hoặc `rc <key>` cho một key). Trên Android Simulator chỉ cần bấm "Đọc Remote Config" ở tab Công cụ.

```bash
adb shell setprop debug.se7en_debug 1        # rồi mở lại game
adb shell setprop debug.se7en_cmd "'1 rc'"
adb logcat -d -v raw -s Unity | grep "Cmd | #1 "
```

Mỗi key một hoặc nhiều dòng `value.<key> = <nguồn> <phần>/<số phần> <nội dung>|`: nguồn `remote` là từ máy chủ, `default` là từ `Resources/RemoteConfig*.json`, `static` là không có ở cả hai, `cache` là bản lưu của phiên trước (SDK chưa sẵn sàng). Giá trị dài hơn 250 ký tự được chia thành nhiều phần; xuống dòng được ghi thành `\n`.

---

## 🛠️ Yêu Cầu Phụ Thuộc (Dependencies)
- **Unity**: 2021.3 trở lên
- **com.se7en.core**: `1.1.0`
- **Firebase SDK for Unity**: (Analytics, Remote Config) tuỳ chọn khi build device. Cài trong tab **Plugins** của Package Manager Hub (registry SE7EN, Unity 2022.1 trở lên).
  - Mỗi SDK bật phần code của nó khi package tương ứng có trong project (`versionDefines` trong `Unity.Firebase.asmdef`):

    | Package | Define | Phần được bật |
    |---|---|---|
    | `com.google.firebase.app` | `FIREBASE_AVAILABLE` | Khởi tạo Firebase |
    | `com.google.firebase.analytics` | `FIREBASE_ANALYTICS_ENABLED` | Analytics, tracking |
    | `com.google.firebase.remote-config` | `FIREBASE_REMOTECONFIG_ENABLED` | Remote Config (thiếu thì dùng config mặc định trong Resources) |
    | `com.google.firebase.crashlytics` | `FIREBASE_CRASHLYTICS_ENABLED` | Crashlytics |

    Thiếu SDK nào thì phần đó chạy bằng bản giả lập, project vẫn biên dịch được. Muốn bật App, Analytics và Remote Config bằng tay (Firebase cài bằng `.unitypackage`) thì thêm `UNITY_FIREBASE_ENABLED` vào Scripting Define Symbols; Crashlytics cần thêm `FIREBASE_CRASHLYTICS_ENABLED`.

---

## 👨‍💻 Tác Giả & Bản Quyền
- **Tác giả**: **joukyuu**
- **Repository**: [thoxuong92/com.se7en.firebase](https://github.com/thoxuong92/com.se7en.firebase.git)
