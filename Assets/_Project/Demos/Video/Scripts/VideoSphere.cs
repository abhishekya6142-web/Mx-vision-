using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CardboardXR.Demos.Video
{
    // The surface a 360 or 180 video is drawn on: a large sphere, or its front half, around the
    // viewer, textured from the inside. A 3D video gets one per eye, each on a layer only that eye's
    // camera draws (StereoRig.LeftEyeOnlyLayer and RightEyeOnlyLayer) and showing that eye's part
    // of the frame. It stays centered on the head, turning with nothing, so moving the phone never
    // shows the video as a ball around you: only turning looks around. While a video shows, the
    // whole sphere is clickable (Clicked), for toggling the controls with a tap anywhere.
    public class VideoSphere : MonoBehaviour
    {
        const int k_Rings = 48;
        const int k_Segments = 96;

        [Tooltip("An unlit material whose main texture the video is drawn into. Copied for each eye.")]
        [SerializeField] Material m_Material;
        [Tooltip("Meters. Beyond anything else drawn in the demo, such as its panels, and within the gaze's reach " +
                 "(GazePointer's max distance, 20 m) so a tap on it registers.")]
        [SerializeField] float m_Radius = 15f;

        readonly MeshRenderer[] m_Eyes = new MeshRenderer[2];
        readonly Material[] m_Materials = new Material[2];
        Mesh m_Full;
        Mesh m_Half;
        Quaternion m_TheatreRotation = Quaternion.identity;
        GameObject m_ClickSurface;

        // A tap or pinch with the gaze on the video, rather than on a panel.
        public event Action Clicked;

        void Awake()
        {
            // The former 360 sphere is now a large, flat cinema screen in a dark theatre.
            m_Full = BuildMesh(Projection.Full360, m_Radius);
            m_Half = BuildMesh(Projection.Half180, m_Radius);
            for (var eye = 0; eye < 2; eye++)
            {
                var eyeObject = new GameObject(eye == 0 ? "Left Eye" : "Right Eye");
                eyeObject.transform.SetParent(transform, false);
                eyeObject.AddComponent<MeshFilter>();
                m_Eyes[eye] = eyeObject.AddComponent<MeshRenderer>();
                m_Eyes[eye].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Eyes[eye].receiveShadows = false;
                m_Materials[eye] = new Material(m_Material) { name = $"Video {eyeObject.name}" };
                m_Eyes[eye].sharedMaterial = m_Materials[eye];
                eyeObject.SetActive(false);
            }

            // Always the whole sphere, so a tap anywhere counts, even outside a 180 video. It faces
            // inward, which is the side the gaze's ray meets.
            m_ClickSurface = new GameObject("Click Surface");
            m_ClickSurface.transform.SetParent(transform, false);
            m_ClickSurface.AddComponent<MeshCollider>().sharedMesh = m_Full;
            m_ClickSurface.AddComponent<ClickRelay>().Clicked += () => Clicked?.Invoke();
            m_ClickSurface.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var material in m_Materials)
                Destroy(material);
            Destroy(m_Full);
            Destroy(m_Half);
        }

        void LateUpdate()
        {
            var core = CoreServices.Instance;
            if (core != null)
                transform.SetPositionAndRotation(core.Head.position, m_TheatreRotation);
        }

        // Align the cinema room to the direction the viewer faces when the app opens.
        public void SetTheatreOrientation(Transform head)
        {
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude > 1e-4f)
                m_TheatreRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            transform.rotation = m_TheatreRotation;
        }

        // Shows the texture on the cinema screen, or hides it for null.
        public void Show(Texture texture, VideoFormat format)
        {
            m_ClickSurface.SetActive(texture != null);
            for (var eye = 0; eye < 2; eye++)
            {
                var shown = texture != null && (eye == 0 || format.IsStereo);
                m_Eyes[eye].gameObject.SetActive(shown);
                if (!shown)
                    continue;
                // A 2D video is on the ordinary layer, for both eyes; a 3D one gives each eye its own.
                m_Eyes[eye].gameObject.layer = !format.IsStereo ? 0
                    : eye == 0 ? Stereo.StereoRig.LeftEyeOnlyLayer : Stereo.StereoRig.RightEyeOnlyLayer;
                m_Eyes[eye].GetComponent<MeshFilter>().sharedMesh = format.Projection == Projection.Full360 ? m_Full : m_Half;
                // A 2D video keeps its own shape on the screen, inside the 16:9 frame: a vertical phone
                // video isn't stretched wide. A 3D one stays 16:9, since side by side and top/bottom
                // frames are usually squeezed and meant to be stretched back.
                m_Eyes[eye].transform.localScale = FitScale(texture, format);
                var rect = format.EyeRect(eye);
                m_Materials[eye].mainTexture = texture;
                m_Materials[eye].mainTextureScale = rect.size;
                m_Materials[eye].mainTextureOffset = rect.position;
            }
        }

        // How much to shrink the 16:9 screen so a 2D video of another shape fits inside it unstretched.
        static Vector3 FitScale(Texture texture, VideoFormat format)
        {
            if (format.IsStereo || texture == null || texture.width <= 0 || texture.height <= 0)
                return Vector3.one;
            const float screenAspect = 16f / 9f;
            var aspect = (float)texture.width / texture.height;
            return aspect >= screenAspect
                ? new Vector3(1f, screenAspect / aspect, 1f)
                : new Vector3(aspect / screenAspect, 1f, 1f);
        }

        // The texture coordinate for a direction given as longitude (0 ahead, positive to the right)
        // and latitude (positive up), in radians. Equirectangular: across is longitude and up is
        // latitude, with straight ahead in the middle of the frame. A 180 video spans only the
        // front half.
        public static Vector2 Uv(float longitude, float latitude, Projection projection)
        {
            var span = projection == Projection.Full360 ? 2f * Mathf.PI : Mathf.PI;
            return new Vector2(0.5f + longitude / span, 0.5f + latitude / Mathf.PI);
        }

        public static Vector3 Direction(float longitude, float latitude) =>
            new(Mathf.Cos(latitude) * Mathf.Sin(longitude), Mathf.Sin(latitude), Mathf.Cos(latitude) * Mathf.Cos(longitude));

        // A sphere or its front half, facing inward. The seam repeats its column of vertices so the
        // texture doesn't wrap backwards across one strip.
        public static Mesh BuildMesh(Projection projection, float radius)
        {
            // A 16:9 screen at the front of the theatre. Keep separate meshes for the two
            // projection modes so existing scene references and format switching remain safe.
            var width = radius * 1.8f;
            var height = width * 9f / 16f;
            var z = radius;
            var vertices = new[]
            {
                new Vector3(-width / 2f, -height / 2f, z),
                new Vector3(-width / 2f,  height / 2f, z),
                new Vector3( width / 2f,  height / 2f, z),
                new Vector3( width / 2f, -height / 2f, z),
            };
            var uvs = new[]
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 0f),
            };
            var mesh = new Mesh
            {
                name = projection == Projection.Full360 ? "Theatre Screen" : "Theatre Screen 180 Format",
                vertices = vertices,
                uv = uvs,
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // Passes a gaze click on this collider to whoever listens.
    public class ClickRelay : MonoBehaviour, IPointerClickHandler
    {
        public event Action Clicked;

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke();
    }
}
