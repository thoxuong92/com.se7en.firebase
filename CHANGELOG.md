# Changelog

All notable changes to this package will be documented in this file.

## [1.2.0] - 2026-12-16
Needs `com.se7en.core` 1.2.0 (diagnostics commands).

### Added
- Diagnostics command `rc [key]`: prints every Remote Config key the game uses with its source and its full value (the "Firebase RemoteConfig" diagnostics section keeps only the first 120 characters and 100 keys), so a build can be checked before it goes to store review. Lines are `Cmd | #<id> value.<key> = <remote|default|static|cache> <part>/<parts> <text>|`; a value is split into parts of 250 characters because Unity on Android cuts a log call at about 1000 bytes, each part ends with `|`, and `\`, newline and carriage return are written as `\\`, `\n`, `\r`. Before them come `enabled`, `fetch_finished`, `last_fetch_succeeded` and `sdk_last_fetch`, and `keys = <count>` comes last. The Android Simulator viewer reads it with the "Đọc Remote Config" button.

## [1.1.0] - 2026-12-01
Needs `com.se7en.core` 1.1.0. The Firebase code paths were compiled against Firebase App, Analytics, Remote Config and Crashlytics DLLs but not run on a device with a Firebase project.

### Fixed
- `FetchRemoteConfig` called `FetchAsync(TimeSpan.Zero)` on every launch. A zero interval is meant for development; in production Firebase throttles such clients, the fetch fails and players run on old values. The interval is now `FirebaseManager.MinimumFetchInterval` (12 hours by default), and zero only in the Editor and in development builds (`AlwaysFetchInDevelopment`). `FetchRemoteConfig(TimeSpan, callback)` takes an explicit interval.
- `IsRemoteConfigInitialized` became `true` when dependencies were missing or the fetch failed, and `WaitForFirebaseRemoteConfig` returned no result, so a game could not tell a successful fetch from a fallback. New `FirebaseManager.LastFetchSucceeded` and `OnRemoteConfigFetchCompleted`; `WaitForFirebaseRemoteConfig` and `WaitForFirebaseInitialized` now return `Task<bool>`; `IsFirebaseUnavailable` reports a failed dependency check. The provider exposes them to `RemoteConfigService` (`LastFetchSucceeded`, `OnFetchCompleted`, `TryGetRemoteValue`).
- `FetchRemoteConfig` called before Firebase finished its dependency check touched the SDK too early, and a call during a running fetch started a second one. Such calls now wait for the running (or first) fetch and get its result.
- `FirebaseAnalyticsProvider` and `FirebaseTrackingProvider` called `FirebaseAnalytics.LogEvent` at once, without waiting for `CheckAndFixDependenciesAsync`, so the first events of a session (`scene_home`, the first `level_start`, an early `ad_impression`) could be lost or fail on a device without Play Services. Calls are now queued (500 at most) and sent in order when Firebase is ready; they are dropped if the dependency check fails.
- `GetValue` skipped the SDK when `internetReachability` was `NotReachable` and read the JSON cache instead, although the SDK keeps activated values offline. It now always reads the SDK once it is ready.
- The local cache `config_local` was loaded only when it had at least as many keys as the defaults (adding one default key discarded the cache), stored `AllValues` (defaults mixed with server values, so old defaults overrode the defaults of an app update) and was read by a hand-written parser that split on commas. The cache is now `remote_config_cache.json`, holds only keys whose source is `ValueSource.RemoteValue`, is always merged over the defaults, and is read and written with `FlatJson` from core. The old `config_local` file is deleted.
- Remote config numbers were parsed with the device culture, so `"1.5"` failed on devices that use a decimal comma. Parsing is now culture-invariant, `"5.0"` is accepted for `int`, and `"1"` / `"0"` for `bool`.
- `InitializeAnalytics` always called `SetAnalyticsCollectionEnabled(true)`, ignoring consent, and set the user property `sign_up_method` to "Google" / "Apple" although games have no sign-in. Collection now follows `AnalyticsService.Enabled` (also when it changes later), and `sign_up_method` is no longer set.
- `_tcsFirebase` / `_tcsRemoteConfig` and the other static state were not reset when domain reload is disabled, so the second Play returned the previous result at once. They are recreated at `SubsystemRegistration`.
- A faulted `CheckAndFixDependenciesAsync` task threw inside its continuation and left remote config waiting forever.

### Added
- Crashlytics, when `com.google.firebase.crashlytics` is installed (define `FIREBASE_CRASHLYTICS_ENABLED`, set by `Unity.Firebase.asmdef`; add it by hand for a `.unitypackage` install): `Crashlytics.ReportUncaughtExceptionsAsFatal` is set after init from `FirebaseManager.ReportUncaughtExceptionsAsFatal` (`true` by default), `AnalyticsService.SetUserId` also sets the Crashlytics user id, and `FirebaseCrashReporter` offers `SetUserId`, `SetCustomKey`, `Log` and `LogException`.
- `FirebaseManager.TryGetRemoteValue(key, out value)`: `true` only for a value that came from the server.
- Diagnostics (core `DiagnosticsMode`, launch argument `se7en_debug`): a `Firebase` section (which Firebase modules are in the build, SDK version, project ID, app ID, analytics instance ID, whether collection is on, calls still queued) and a `Firebase RemoteConfig` section (fetch result, fetch interval, and up to 100 keys with their value and whether it came from the server or the defaults), plus a line with the 8 parameters of every `ad_impression`.

### Changed
- Without the Firebase SDK (mock mode) `FetchRemoteConfig` now reports `false` instead of `true`, and `LastFetchSucceeded` is `false`: nothing was fetched.
- `core` 1.1.0's `AdsService` sends the `show_*_ads` events itself. The `OnShow*` helpers of `FirebaseAnalyticsProvider` stay for games that run their own ads code; a game that uses `AdsService` must not call them as well. Note that the helper for app open ads sends `show_app_open_ads`, while the Event tracking sheet and `AdsService` use `show_aoa_ads`.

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
