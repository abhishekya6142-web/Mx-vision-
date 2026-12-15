using System;
using System.Collections;
using CardboardXR.Demos;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace CardboardXR.Updates
{
    // Checks the public GitHub Releases feed and offers an Android package update.
    // Releases are published by build-apk.yml as build-N with an asset named Mx-vision.apk.
    public class GitHubReleaseUpdater : MonoBehaviour
    {
        const string k_ReleaseApi = "https://api.github.com/repos/abhishekya6142-web/Mx-vision-/releases/latest";
        const string k_ApkName = "Mx-vision.apk";
        const string k_MimeType = "application/vnd.android.package-archive";
        const string k_LastCheckKey = "mxvision.update.last_check_utc";
        const string k_ActiveDownloadKey = "mxvision.update.active_download_id";
        const int k_CheckIntervalHours = 6;

        [Serializable]
        class Release
        {
            public string tag_name;
            public string name;
            public ReleaseAsset[] assets;
        }

        [Serializable]
        class ReleaseAsset
        {
            public string name;
            public string browser_download_url;
        }

        RectTransform m_Panel;
        TMP_Text m_Status;
        M3Button m_UpdateButton;
        M3Button m_CloseButton;
        string m_DownloadUrl;
        bool m_Checking;
        bool m_Downloading;
        bool m_Watching;
        bool m_Started;
        Coroutine m_WatchCoroutine;
        long m_DownloadId;
        int m_LatestBuild;

        void Start()
        {
            BuildPanel();
            m_Started = true;
            RestoreActiveDownload();
            if (!m_Downloading)
                StartCoroutine(CheckForUpdate(false, true));
        }

        void OnApplicationFocus(bool focused)
        {
            if (!m_Started) return;
            if (!focused) { StopDownloadWatcher(); return; }
            if (m_Downloading) { ResumeDownloadWatcher(); return; }
            if (!m_Checking && ShouldCheck()) StartCoroutine(CheckForUpdate(false, false));
        }

        void OnApplicationPause(bool paused)
        {
            if (!m_Started) return;
            if (paused) StopDownloadWatcher();
            else if (m_Downloading) ResumeDownloadWatcher();
        }

        void RestoreActiveDownload()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var savedId = PlayerPrefs.GetString(k_ActiveDownloadKey, "");
            if (long.TryParse(savedId, out m_DownloadId) && m_DownloadId > 0)
            {
                m_Downloading = true;
                m_UpdateButton.Interactable = false;
                m_UpdateButton.Text = "Checking download…";
                m_Status.text = "Reconnecting to Android's existing download…";
                ShowPanel();
                ResumeDownloadWatcher();
            }
            else
            {
                m_DownloadId = 0;
                PlayerPrefs.DeleteKey(k_ActiveDownloadKey);
                PlayerPrefs.Save();
            }
#endif
        }

        void ResumeDownloadWatcher()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!m_Downloading || m_Watching || m_DownloadId <= 0) return;
            m_Watching = true;
            m_WatchCoroutine = StartCoroutine(WatchDownload());
#endif
        }

        void StopDownloadWatcher()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (m_WatchCoroutine != null) StopCoroutine(m_WatchCoroutine);
            m_WatchCoroutine = null;
            m_Watching = false;
#endif
        }

        void ClearSavedDownload()
        {
            PlayerPrefs.DeleteKey(k_ActiveDownloadKey);
            PlayerPrefs.Save();
            m_DownloadId = 0;
            m_Downloading = false;
            m_Watching = false;
            m_WatchCoroutine = null;
        }

        public void CheckNow()
        {
            if (m_Checking || m_Downloading)
                return;
            StartCoroutine(CheckForUpdate(true, true));
        }

        void BuildPanel()
        {
            const float distance = 1.25f;
            // Not a child of the head, or the panel would turn with it and the gaze could never reach a button.
            var anchor = new GameObject("MX Vision Update Anchor").transform;
            m_Panel = WorldUi.Panel("MX Vision Update", anchor, new Vector2(440f, 216f), distance);
            M3.Text("Title", m_Panel, "MX Vision Update", M3Theme.Type.HeadlineSmall,
                new Vector2(0f, 70f), new Vector2(392f, 36f));
            m_Status = M3.Text("Status", m_Panel, "Checking for updates…", M3Theme.Type.BodyMedium,
                new Vector2(0f, 22f), new Vector2(392f, 54f), M3Theme.OnSurfaceVariant);
            m_UpdateButton = M3.Button("Update", m_Panel, "Download & Install", M3Button.Variant.Filled,
                new Vector2(-92f, -66f), UpdatePressed, "cloud_download", 184f);
            m_CloseButton = M3.Button("Close", m_Panel, "Later", M3Button.Variant.Tonal,
                new Vector2(112f, -66f), ClosePanel, width: 112f);
            WorldUi.PlaceInFront(m_Panel, transform, distance, -8f);
            m_Panel.gameObject.SetActive(false);
        }

        // Coming back to the app looks again only after a while, so it doesn't pop up all the time.
        bool ShouldCheck()
        {
            var previous = PlayerPrefs.GetString(k_LastCheckKey, "");
            if (!DateTime.TryParse(previous, null, System.Globalization.DateTimeStyles.RoundtripKind, out var last))
                return true;
            return DateTime.UtcNow - last.ToUniversalTime() >= TimeSpan.FromHours(k_CheckIntervalHours);
        }

        IEnumerator CheckForUpdate(bool showResult, bool ignoreInterval)
        {
            if (m_Checking || (!ignoreInterval && !ShouldCheck()))
                yield break;

            m_Checking = true;
            m_DownloadUrl = null;
            using (var request = UnityWebRequest.Get(k_ReleaseApi))
            {
                request.timeout = 25;
                request.SetRequestHeader("User-Agent", "MX-Vision-InAppUpdater");
                request.SetRequestHeader("Accept", "application/vnd.github+json");
                request.SetRequestHeader("X-GitHub-Api-Version", "2022-11-28");
                yield return request.SendWebRequest();

                PlayerPrefs.SetString(k_LastCheckKey, DateTime.UtcNow.ToString("o"));
                PlayerPrefs.Save();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    m_Checking = false;
                    Debug.LogWarning($"[Updater] GitHub release check failed: {request.error}");
                    if (showResult)
                        ShowMessage("Couldn't check for updates. Check your internet connection and try again.", true);
                    yield break;
                }

                Release release = null;
                try
                {
                    release = JsonUtility.FromJson<Release>(request.downloadHandler.text);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[Updater] Invalid release response: {exception.Message}");
                }

                if (release == null || !TryGetBuildNumber(release.tag_name, out var latestBuild))
                {
                    m_Checking = false;
                    Debug.LogWarning("[Updater] Latest GitHub release did not use the expected build-N tag.");
                    if (showResult)
                        ShowMessage("The latest release information could not be read.", true);
                    yield break;
                }

                var apk = release.assets == null ? null :
                    Array.Find(release.assets, asset => asset != null &&
                        string.Equals(asset.name, k_ApkName, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(asset.browser_download_url));

                if (apk == null)
                {
                    m_Checking = false;
                    Debug.LogWarning("[Updater] Latest release does not contain Mx-vision.apk.");
                    if (showResult)
                        ShowMessage("The latest release doesn't contain the APK file.", true);
                    yield break;
                }

                var currentBuild = CurrentBuildNumber();
                m_Checking = false;

                if (latestBuild > currentBuild)
                {
                    m_DownloadUrl = apk.browser_download_url;
                    m_LatestBuild = latestBuild;
                    ShowMessage($"Version 0.1.{latestBuild} is available. Current version: {Application.version}.", false);
                    m_UpdateButton.Text = "Download & Install";
                    m_UpdateButton.Icon = "cloud_download";
                    m_UpdateButton.Interactable = true;
                    m_CloseButton.Text = "Later";
                    ShowPanel();
                }
                else if (showResult)
                {
                    ShowMessage($"You're up to date. Installed version: {Application.version}.", false);
                    m_UpdateButton.Text = "Up to date";
                    m_UpdateButton.Interactable = false;
                    m_CloseButton.Text = "Close";
                }
            }
        }

        static bool TryGetBuildNumber(string tag, out int build)
        {
            build = 0;
            const string prefix = "build-";
            return !string.IsNullOrWhiteSpace(tag) &&
                   tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                   int.TryParse(tag.Substring(prefix.Length), out build);
        }

        static int CurrentBuildNumber()
        {
            var parts = (Application.version ?? "").Split('.');
            return parts.Length >= 3 && int.TryParse(parts[parts.Length - 1], out var build) ? build : 0;
        }

        void ShowMessage(string message, bool retry)
        {
            m_Status.text = message;
            m_UpdateButton.Text = retry ? "Try Again" : "Up to date";
            m_UpdateButton.Icon = retry ? "refresh" : "check";
            m_UpdateButton.Interactable = retry;
            m_CloseButton.Text = "Close";
            ShowPanel();
        }

        void ShowPanel()
        {
            WorldUi.PlaceInFront(m_Panel, transform, 1.25f, -8f);
            if (!m_Panel.gameObject.activeSelf)
                m_Panel.gameObject.SetActive(true);
        }

        void ClosePanel()
        {
            if (m_Panel != null)
                m_Panel.gameObject.SetActive(false);
        }

        void UpdatePressed()
        {
            if (string.IsNullOrWhiteSpace(m_DownloadUrl))
            {
                CheckNow();
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            StartAndroidDownload();
#else
            Application.OpenURL(m_DownloadUrl);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        void StartAndroidDownload()
        {
            if (m_Downloading)
                return;

            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var packageManager = activity.Call<AndroidJavaObject>("getPackageManager");

                if (!packageManager.Call<bool>("canRequestPackageInstalls"))
                {
                    using var intent = new AndroidJavaObject("android.content.Intent",
                        "android.settings.MANAGE_UNKNOWN_APP_SOURCES");
                    using var uriClass = new AndroidJavaClass("android.net.Uri");
                    using var packageUri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + Application.identifier);
                    intent.Call<AndroidJavaObject>("setData", packageUri);
                    activity.Call("startActivity", intent);
                    m_Status.text = "Allow MX Vision to install unknown apps in Android Settings, then return and tap Update.";
                    return;
                }

                using var manager = activity.Call<AndroidJavaObject>("getSystemService", "download");
                using var uriType = new AndroidJavaClass("android.net.Uri");
                using var downloadUri = uriType.CallStatic<AndroidJavaObject>("parse", m_DownloadUrl);
                using var request = new AndroidJavaObject("android.app.DownloadManager$Request", downloadUri);
                request.Call<AndroidJavaObject>("setTitle", "MX Vision update");
                request.Call<AndroidJavaObject>("setDescription", "Downloading the latest MX Vision APK");
                request.Call<AndroidJavaObject>("setMimeType", k_MimeType);
                request.Call<AndroidJavaObject>("setNotificationVisibility", 1);
                DeleteOldDownloads(activity);
                // A new name each build: DownloadManager refuses to write over a file that already exists.
                request.Call<AndroidJavaObject>("setDestinationInExternalFilesDir", activity, "Download",
                    "MxVision-update-" + m_LatestBuild + ".apk");

                m_DownloadId = manager.Call<long>("enqueue", request);
                if (m_DownloadId <= 0)
                    throw new InvalidOperationException("Android did not create a download request.");
                PlayerPrefs.SetString(k_ActiveDownloadKey, m_DownloadId.ToString());
                PlayerPrefs.Save();
                m_Downloading = true;
                m_UpdateButton.Interactable = false;
                m_UpdateButton.Text = "Downloading…";
                m_Status.text = "Download queued. Android will continue it in the background.";
                ResumeDownloadWatcher();
            }
            catch (Exception exception)
            {
                HandoffFailed(exception);
            }
        }

        // Clears the APKs of earlier updates, so they don't pile up in the app's storage.
        static void DeleteOldDownloads(AndroidJavaObject activity)
        {
            try
            {
                using var folder = activity.Call<AndroidJavaObject>("getExternalFilesDir", "Download");
                if (folder == null)
                    return;
                var path = folder.Call<string>("getAbsolutePath");
                foreach (var file in System.IO.Directory.GetFiles(path, "MxVision-update*.apk"))
                    System.IO.File.Delete(file);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Updater] Couldn't clear old update files: {exception.Message}");
            }
        }

        // If the in-app download or installer can't start, the browser takes the same link instead:
        // Chrome downloads the APK and Android offers to install it from there.
        void HandoffFailed(Exception exception)
        {
            ClearSavedDownload();
            m_UpdateButton.Interactable = true;
            m_UpdateButton.Text = "Try Again";
            Debug.LogError($"[Updater] Download/install handoff failed: {exception}");
            if (string.IsNullOrWhiteSpace(m_DownloadUrl))
            {
                m_Status.text = "The update could not be started. Please try again.";
                return;
            }
            m_Status.text = "Opening the download in your browser instead. Install the APK from there.";
            Application.OpenURL(m_DownloadUrl);
        }

        IEnumerator WatchDownload()
        {
            while (m_Downloading && m_DownloadId > 0)
            {
                yield return new WaitForSecondsRealtime(1f);
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var manager = activity.Call<AndroidJavaObject>("getSystemService", "download");
                    using var query = new AndroidJavaObject("android.app.DownloadManager$Query");
                    query.Call<AndroidJavaObject>("setFilterById", new long[] { m_DownloadId });
                    using var cursor = manager.Call<AndroidJavaObject>("query", query);
                    if (cursor == null || !cursor.Call<bool>("moveToFirst"))
                    {
                        m_Status.text = "Checking the existing Android download…";
                        continue;
                    }

                    var statusColumn = cursor.Call<int>("getColumnIndex", "status");
                    var status = cursor.Call<int>("getInt", statusColumn);
                    if (status == 8)
                    {
                        using var downloadedUri = manager.Call<AndroidJavaObject>("getUriForDownloadedFile", m_DownloadId);
                        if (downloadedUri == null)
                            throw new InvalidOperationException("Android did not return the downloaded APK URI.");
                        using var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW");
                        intent.Call<AndroidJavaObject>("setDataAndType", downloadedUri, k_MimeType);
                        intent.Call<AndroidJavaObject>("addFlags", 0x00000001 | 0x10000000);
                        activity.Call("startActivity", intent);
                        ClearSavedDownload();
                        m_UpdateButton.Interactable = true;
                        m_UpdateButton.Text = "Open installer";
                        m_Status.text = "Download complete. Confirm installation in Android.";
                        yield break;
                    }

                    if (status == 16)
                    {
                        var reasonColumn = cursor.Call<int>("getColumnIndex", "reason");
                        var reason = cursor.Call<int>("getInt", reasonColumn);
                        throw new InvalidOperationException("Android DownloadManager failed with reason " + reason + ".");
                    }

                    if (status == 4)
                    {
                        var reasonColumn = cursor.Call<int>("getColumnIndex", "reason");
                        var reason = cursor.Call<int>("getInt", reasonColumn);
                        m_Status.text = "Download paused by Android (reason " + reason + "). Waiting to resume…";
                    }
                    else
                    {
                        var downloadedColumn = cursor.Call<int>("getColumnIndex", "bytes_so_far");
                        var totalColumn = cursor.Call<int>("getColumnIndex", "total_size");
                        var downloaded = cursor.Call<long>("getLong", downloadedColumn);
                        var total = cursor.Call<long>("getLong", totalColumn);
                        if (total > 0)
                        {
                            var percent = Mathf.Clamp(Mathf.RoundToInt((float)downloaded * 100f / total), 0, 100);
                            m_Status.text = "Downloading update… " + percent + "% (" +
                                (downloaded / 1048576f).ToString("0.0") + "/" + (total / 1048576f).ToString("0.0") + " MB)";
                        }
                        else
                        {
                            m_Status.text = status == 1 ? "Download queued. Waiting for Android…" : "Downloading update…";
                        }
                    }
                }
                catch (Exception exception)
                {
                    HandoffFailed(exception);
                    yield break;
                }
            }

            m_Watching = false;
            m_WatchCoroutine = null;
        }
#endif
    }
}
