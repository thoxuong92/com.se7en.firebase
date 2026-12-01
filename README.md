# Unity Firebase Service (UPM Package)

Package module quản lý và kết nối toàn diện hệ sinh thái **Google Firebase** (Firebase Analytics, Remote Config, Ad Revenue Attribution & Editor Sync Tooling) cho **Unity Core Framework**.

Được tích hợp sẵn với kiến trúc **Pluggable Service Bridge** (`Unity.Core`), cho phép gọi các dịch vụ phân tích, cấu hình từ xa và theo dõi doanh thu quảng cáo an toàn, không lo crash ngay cả khi chạy trên Editor hoặc mất kết nối mạng.

---

## 🚀 Các Tính Năng Nổi Bật

1. **Firebase Analytics**:
   - Tự động gắn kết với `Unity.Core.Services.Analytics.AnalyticsService`.
   - Cung cấp Fluent API `LogEventParameter` và bộ hàm chuẩn hóa theo dõi Ad Formats (App Open, Banner, Interstitial, Rewarded, MRec) và Gameplay.
   - Thiết lập User Property (phương thức đăng nhập tự động Google/Apple, User ID).

2. **Firebase Remote Config & Local Fallback**:
   - Tự động gắn kết với `Unity.Core.Services.RemoteConfig.RemoteConfigService`.
   - Đọc cấu hình an toàn generic: `RemoteConfigService.GetValue<T>(key, defaultValue)`.
   - Tự động nạp default JSON từ thư mục `Resources/` (`RemoteConfig_Android.json`, `RemoteConfig_iOS.json`, `RemoteConfig.json`).
   - Tự động cache mã hóa cấu hình mới nhất vào `Application.persistentDataPath/config_local`.

3. **Impression-Level Ad Revenue Tracking**:
   - Tự động gắn kết với `Unity.Core.Services.Tracking.TrackingService`.
   - Bắt sự kiện doanh thu `AdRevenueInfo` từ AppLovin MAX / AdMob và tự động bắn event chuẩn `ad_impression` lên Firebase Analytics.

4. **Unity Editor Sync Tool (OAuth2 Google REST API)**:
   - Menu: **`Unity Core > Firebase > Remote Config Sync Tool`**.
   - Tự động xác thực qua file Service Account Key `.json` và tải Template Remote Config trực tiếp từ Google Cloud về file `Resources/RemoteConfig.json`.

5. **Không bị loại khi build (managed stripping)**:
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
    "com.se7en.core": "1.0.4",
    "com.se7en.firebase": "1.0.1"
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

## 🛠️ Yêu Cầu Phụ Thuộc (Dependencies)

- **Unity**: 2021.3 trở lên
- **com.se7en.core**: `1.0.0`
- **Firebase SDK for Unity**: (Analytics, Remote Config) tuỳ chọn khi build device. Cài trong tab **Plugins** của Package Manager Hub (registry SE7EN, Unity 2022.1 trở lên).
  - Mỗi SDK bật phần code của nó khi package tương ứng có trong project (`versionDefines` trong `Unity.Firebase.asmdef`):

    | Package | Define | Phần được bật |
    |---|---|---|
    | `com.google.firebase.app` | `FIREBASE_AVAILABLE` | Khởi tạo Firebase |
    | `com.google.firebase.analytics` | `FIREBASE_ANALYTICS_ENABLED` | Analytics, tracking |
    | `com.google.firebase.remote-config` | `FIREBASE_REMOTECONFIG_ENABLED` | Remote Config (thiếu thì dùng config mặc định trong Resources) |

    Thiếu SDK nào thì phần đó chạy bằng bản giả lập, project vẫn biên dịch được. Muốn bật hết bằng tay thì thêm `UNITY_FIREBASE_ENABLED` vào Scripting Define Symbols.

---

## 👨‍💻 Tác Giả & Bản Quyền
- **Tác giả**: **joukyuu**
- **Repository**: [thoxuong92/com.se7en.firebase](https://github.com/thoxuong92/com.se7en.firebase.git)
