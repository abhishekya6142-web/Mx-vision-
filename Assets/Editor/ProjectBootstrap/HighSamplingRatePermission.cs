using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace ProjectBootstrap
{
    // Declares HIGH_SAMPLING_RATE_SENSORS, without which Android 12+ caps the head tracker's native
    // sensor reader (CardboardXRImu.cpp) at 200 Hz. It's a normal permission, granted at install
    // without a prompt. Also declares what the in-app updater and the media player need: installing
    // APKs, and reading the phone's videos (asked for when the player opens).
    class HighSamplingRatePermission : IPostGenerateGradleAndroidProject
    {
        const string k_AndroidNamespace = "http://schemas.android.com/apk/res/android";
        const string k_Permission = "android.permission.HIGH_SAMPLING_RATE_SENSORS";
        const string k_InstallPermission = "android.permission.REQUEST_INSTALL_PACKAGES";
        const string k_ReadVideoPermission = "android.permission.READ_MEDIA_VIDEO";
        const string k_ReadStoragePermission = "android.permission.READ_EXTERNAL_STORAGE";

        public int callbackOrder => 0;

        // path is the generated unityLibrary module.
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var document = new XmlDocument();
            document.Load(manifestPath);
            var manifest = document.DocumentElement;
            EnsurePermission(document, manifest, k_Permission);
            EnsurePermission(document, manifest, k_InstallPermission);
            EnsurePermission(document, manifest, k_ReadVideoPermission);
            // Before Android 13 it is the one permission for all files; from 13 on it does nothing.
            EnsurePermission(document, manifest, k_ReadStoragePermission, "32");
            document.Save(manifestPath);
        }

        static void EnsurePermission(XmlDocument document, XmlElement manifest, string permissionName, string maxSdk = null)
        {
            foreach (XmlElement permission in manifest.GetElementsByTagName("uses-permission"))
            {
                if (permission.GetAttribute("name", k_AndroidNamespace) == permissionName)
                    return;
            }

            var element = document.CreateElement("uses-permission");
            element.SetAttribute("name", k_AndroidNamespace, permissionName);
            if (maxSdk != null)
                element.SetAttribute("maxSdkVersion", k_AndroidNamespace, maxSdk);
            manifest.PrependChild(element);
        }
    }
}
