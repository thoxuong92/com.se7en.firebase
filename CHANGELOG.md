# Changelog

All notable changes to this package will be documented in this file.

## [1.0.1] - 2026-11-30
### Changed
- Package renamed from `com.unity.firebase` to `com.se7en.firebase` and now depends on `com.se7en.core`. The GitHub repository was renamed to `thoxuong92/com.se7en.firebase`. First published under the new name as 1.0.0 on 2026-11-30.
- Published to the SE7EN UPM registry `https://upm.se7engames.com`. The `Publish UPM` workflow publishes every new version pushed to `main`.

### Fixed
- Added the missing `LICENSE.meta`; Unity ignored the file when the package was installed.

## [1.0.0] - 2026-08-25
### Added
- Standardized package structure for Unity Package Manager (UPM).
- Integrated `FirebaseAnalyticsProvider` implementing `IAnalyticsProvider` with standard ad events.
- Integrated `FirebaseRemoteConfigProvider` implementing `IRemoteConfigProvider` with fallback support.
- Integrated `FirebaseTrackingProvider` implementing `ITrackingProvider` for impression-level ad revenue.
- Added `FirebaseRemoteConfigSyncWindow` Editor tool with OAuth2 REST API support.
- Added `link.xml` for IL2CPP stripping safety.
