# Changelog

All notable changes to this package will be documented in this file.

## [1.0.4] - 2026-12-01
### Fixed
- In a player build the whole `Unity.Firebase` assembly was removed by managed code stripping, so on a device the Firebase analytics, tracking and remote config providers never registered. Nothing references the assembly (the providers register themselves with `[RuntimeInitializeOnLoadMethod]`), and Unity does not read the `link.xml` shipped inside a package. The assembly is now marked `[assembly: AlwaysLinkAssembly]`.

## [1.0.3] - 2026-11-30
### Changed
- `author.name` is now `SE7EN` (was `joukyuu`), so Unity Package Manager lists the package under "Packages - SE7EN".

## [1.0.2] - 2026-11-30
### Fixed
- A project with Firebase App but without Firebase Analytics or Remote Config no longer fails to compile with `CS0234: The type or namespace name 'Analytics' / 'RemoteConfig' does not exist in the namespace 'Firebase'`. `FIREBASE_AVAILABLE` (set when `com.google.firebase.app` is installed) now enables only the Firebase App code. Analytics code needs `FIREBASE_ANALYTICS_ENABLED` and Remote Config code needs `FIREBASE_REMOTECONFIG_ENABLED`. `Unity.Firebase.asmdef` sets each of these when `com.google.firebase.analytics` or `com.google.firebase.remote-config` is installed.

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
