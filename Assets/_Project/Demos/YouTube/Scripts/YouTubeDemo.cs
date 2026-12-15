using System;
using System.Reflection;
using CardboardXR.Demos;
using CardboardXR.Hands;
using CardboardXR.UI;
using TMPro;
using TLab.WebView;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace CardboardXR.Demos.YouTube
{
    // YouTube runs in an Android WebView rendered into this world-space panel.
    // The existing hand tracker supplies the pointing ray and pinch; no second tracker is created.
    public class YouTubeDemo : Demo, IPinchHandler
    {
        const float k_Distance = 2f;
        const int k_TouchDown = 0;
        const int k_TouchUp = 1;
        const int k_TouchDrag = 2;
        const int k_ViewWidth = 1280;
        const int k_ViewHeight = 720;
        const int k_TextureWidth = 512;
        const int k_TextureHeight = 288;
        const int k_BrowserFps = 24;

        CoreServices m_Core;
        RectTransform m_Screen;
        RectTransform m_Controls;
        RectTransform m_Cursor;
        TMP_Text m_Status;
        RawImage m_WebImage;
        WebView m_Browser;
        bool m_Touching;
        bool m_GazeTouching;
        long m_DownTime;
        long m_GazeDownTime;
        Vector2 m_LastTouch;
        float m_NextFrame;

        public override void OnDemoEnter(CoreServices core)
        {
            m_Core = core;
            Build();
            PinchRouter.Handler = this;
            Debug.Log("[YouTube] Embedded browser starting");
        }

        public override void OnDemoExit(CoreServices core)
        {
            EndPinch();
            if (PinchRouter.Handler == this)
                PinchRouter.Handler = null;
            Debug.Log("[YouTube] Closed");
        }

        void Build()
        {
            m_Screen = WorldUi.Panel("YouTube Screen", transform, new Vector2(640f, 360f), k_Distance, Color.black);
            m_WebImage = CreateBrowserSurface(m_Screen);
            m_Status = M3.Text("Status", m_Screen, "Connecting to YouTube…", M3Theme.Type.LabelLarge,
                new Vector2(0f, -155f), new Vector2(420f, 24f), new Color(1f, 1f, 1f, 0.85f));

            // A small cursor shows where the existing tracked hand points on the browser surface.
            var cursorObject = new GameObject("Hand Cursor", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            cursorObject.transform.SetParent(m_WebImage.transform, false);
            m_Cursor = (RectTransform)cursorObject.transform;
            m_Cursor.anchorMin = m_Cursor.anchorMax = new Vector2(0.5f, 0.5f);
            m_Cursor.pivot = new Vector2(0.5f, 0.5f);
            m_Cursor.sizeDelta = new Vector2(14f, 14f);
            var cursorImage = cursorObject.GetComponent<Image>();
            cursorImage.color = new Color(0.1f, 0.85f, 1f, 0.95f);
            cursorImage.raycastTarget = false;
            cursorObject.SetActive(false);

            m_Controls = WorldUi.Panel("YouTube Controls", transform, new Vector2(360f, 88f), k_Distance);
            M3.IconButton("Back 10", m_Controls, "replay_10", M3Button.Variant.Tonal,
                new Vector2(-120f, 0f), () => Press("Back 10s"));
            M3.IconButton("Play", m_Controls, "play_arrow", M3Button.Variant.Tonal,
                new Vector2(-40f, 0f), () => Press("Play"));
            M3.IconButton("Pause", m_Controls, "pause", M3Button.Variant.Tonal,
                new Vector2(40f, 0f), () => Press("Pause"));
            M3.IconButton("Forward 10", m_Controls, "forward_10", M3Button.Variant.Tonal,
                new Vector2(120f, 0f), () => Press("Forward 10s"));

            WorldUi.PlaceInFront(m_Screen, m_Core.Head, k_Distance, 4f);
            WorldUi.PlaceInFront(m_Controls, m_Core.Head, k_Distance, -18f);
        }

        RawImage CreateBrowserSurface(RectTransform parent)
        {
            var surface = new GameObject("Embedded YouTube WebView",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            surface.transform.SetParent(parent, false);
            var rect = (RectTransform)surface.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;

            var image = surface.GetComponent<RawImage>();
            image.color = Color.white;
            image.raycastTarget = true;

            m_Browser = surface.AddComponent<WebView>();
            SetField(m_Browser, "m_rawImage", image);
            SetField(m_Browser, "m_viewSize", new Vector2Int(k_ViewWidth, k_ViewHeight));
            SetField(m_Browser, "m_texSize", new Vector2Int(k_TextureWidth, k_TextureHeight));
            SetField(m_Browser, "m_fps", k_BrowserFps);
            // ByteBuffer mode is the plugin's stable capture path across graphics APIs.
            SetField(m_Browser, "m_captureMode", 1);

            var gazeInput = surface.AddComponent<WebViewGazeInput>();
            gazeInput.Bind(this);

            // The plugin defers native cleanup until its Android fragment has been disposed.
            if (GetComponent<BrowserManager>() == null)
                gameObject.AddComponent<BrowserManager>();

            try
            {
                m_Browser.Init(new Vector2Int(k_ViewWidth, k_ViewHeight),
                    new Vector2Int(k_TextureWidth, k_TextureHeight),
                    "https://www.youtube.com", k_BrowserFps, default);
            }
            catch (Exception exception)
            {
                Debug.LogError("[YouTube] WebView initialization failed: " + exception);
                if (m_Status != null)
                    m_Status.text = "YouTube could not start. Check the build log.";
            }
            return image;
        }

        static void SetField(object target, string name, object value)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null)
                    continue;
                if (field.FieldType.IsEnum && value is int enumValue)
                    value = Enum.ToObject(field.FieldType, enumValue);
                field.SetValue(target, value);
                return;
            }
            Debug.LogError($"[YouTube] Could not configure WebView field {name}");
        }

        void Update()
        {
            if (m_Browser != null && m_Browser.state == FragmentCapture.State.Initialized &&
                Time.unscaledTime >= m_NextFrame)
            {
                m_Browser.UpdateFrame();
                m_NextFrame = Time.unscaledTime + 1f / k_BrowserFps;
                if (m_Status != null && m_Status.text.StartsWith("Connecting"))
                    m_Status.text = "YouTube ready";
            }

            var hasCursor = TryGetHandPoint(out var normalized);
            if (m_Cursor != null)
            {
                m_Cursor.gameObject.SetActive(hasCursor);
                if (hasCursor)
                {
                    var rect = m_WebImage.rectTransform.rect;
                    m_Cursor.anchoredPosition = new Vector2(
                        (normalized.x - 0.5f) * rect.width,
                        (normalized.y - 0.5f) * rect.height);
                }
            }

            if (!m_Touching)
                return;
            if (m_Core == null || m_Core.HandRig == null || !m_Core.HandRig.IsPinching)
            {
                EndPinch();
                return;
            }
            if (hasCursor && Vector2.Distance(normalized, m_LastTouch) > 0.002f)
            {
                SendTouch(normalized, k_TouchDrag);
                m_LastTouch = normalized;
            }
        }

        // A pinch is claimed only when the hand ray lands on this browser panel. The same tracked
        // hand therefore clicks and drags the WebView; no duplicate hand/camera tracker is started.
        public bool TryBeginPinch(GameObject gazeTarget, PinchSource source)
        {
            if (source != PinchSource.Hand || m_Browser == null ||
                m_Browser.state != FragmentCapture.State.Initialized ||
                !TryGetHandPoint(out var normalized))
                return false;

            m_LastTouch = normalized;
            m_DownTime = SendTouch(normalized, k_TouchDown);
            m_Touching = true;
            return true;
        }

        public void EndPinch()
        {
            if (!m_Touching)
                return;
            SendTouch(m_LastTouch, k_TouchUp);
            m_Touching = false;
        }

        long SendTouch(Vector2 normalized, int action)
        {
            return SendBrowserTouch(normalized, action, m_DownTime);
        }

        long SendBrowserTouch(Vector2 normalized, int action, long downTime)
        {
            var x = Mathf.Clamp(Mathf.RoundToInt(normalized.x * k_ViewWidth), 0, k_ViewWidth - 1);
            var y = Mathf.Clamp(Mathf.RoundToInt((1f - normalized.y) * k_ViewHeight), 0, k_ViewHeight - 1);
            return m_Browser.TouchEvent(x, y, action, downTime);
        }

        void BeginGazeTouch(Vector3 worldPosition)
        {
            if (m_Browser == null || m_Browser.state != FragmentCapture.State.Initialized ||
                !TryGetNormalized(worldPosition, out var normalized))
                return;
            m_GazeDownTime = SendBrowserTouch(normalized, k_TouchDown, 0);
            m_GazeTouching = true;
        }

        void EndGazeTouch(Vector3 worldPosition)
        {
            if (!m_GazeTouching)
                return;
            if (TryGetNormalized(worldPosition, out var normalized))
                SendBrowserTouch(normalized, k_TouchUp, m_GazeDownTime);
            m_GazeTouching = false;
        }

        bool TryGetNormalized(Vector3 worldPosition, out Vector2 normalized)
        {
            normalized = default;
            if (m_WebImage == null)
                return false;
            var rect = m_WebImage.rectTransform;
            var local = rect.InverseTransformPoint(worldPosition);
            if (!rect.rect.Contains(local))
                return false;
            normalized = new Vector2(
                Mathf.InverseLerp(rect.rect.xMin, rect.rect.xMax, local.x),
                Mathf.InverseLerp(rect.rect.yMin, rect.rect.yMax, local.y));
            return true;
        }

        bool TryGetHandPoint(out Vector2 normalized)
        {
            normalized = default;
            if (m_Core == null || m_WebImage == null || m_Core.HandTracker == null ||
                !m_Core.HandTracker.IsTracking)
                return false;

            var origin = m_Core.Head.position;
            var direction = m_Core.HandTracker.PinchPoint - origin;
            if (direction.sqrMagnitude < 0.0001f)
                return false;

            var rect = m_WebImage.rectTransform;
            var plane = new Plane(rect.forward, rect.position);
            if (!plane.Raycast(new Ray(origin, direction.normalized), out var distance))
                return false;
            return TryGetNormalized(origin + direction.normalized * distance, out normalized);
        }

        sealed class WebViewGazeInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
        {
            YouTubeDemo m_Owner;

            public void Bind(YouTubeDemo owner) => m_Owner = owner;

            public void OnPointerDown(PointerEventData eventData) =>
                m_Owner?.BeginGazeTouch(eventData.pointerCurrentRaycast.worldPosition);

            public void OnPointerUp(PointerEventData eventData) =>
                m_Owner?.EndGazeTouch(eventData.pointerCurrentRaycast.worldPosition);
        }

        void Press(string what)
        {
            if (m_Browser == null || m_Browser.state != FragmentCapture.State.Initialized)
            {
                if (m_Status != null)
                    m_Status.text = "YouTube is still loading";
                return;
            }

            var script = what switch
            {
                "Play" => "(()=>{const v=document.querySelector('video');if(v)v.play();})()",
                "Pause" => "(()=>{const v=document.querySelector('video');if(v)v.pause();})()",
                "Back 10s" => "(()=>{const v=document.querySelector('video');if(v)v.currentTime=Math.max(0,v.currentTime-10);})()",
                "Forward 10s" => "(()=>{const v=document.querySelector('video');if(v)v.currentTime+=10;})()",
                _ => ""
            };
            if (!string.IsNullOrEmpty(script))
                m_Browser.EvaluateJS(script);
            if (m_Status != null)
                m_Status.text = what + " requested";
            Debug.Log($"[YouTube] {what}");
        }
    }
}
