using CardboardXR.UI;
using TMPro;
using UnityEngine;

namespace CardboardXR.Demos.YouTube
{
    // A YouTube screen fixed in the room, with a control bar below it. Look at a button and pinch.
    // Step 1: no video yet, only the panels and the buttons. Logs [YouTube].
    public class YouTubeDemo : Demo
    {
        const float k_Distance = 2f;

        CoreServices m_Core;
        RectTransform m_Screen;
        RectTransform m_Controls;
        TMP_Text m_Status;

        public override void OnDemoEnter(CoreServices core)
        {
            m_Core = core;
            Build();
            Debug.Log("[YouTube] Ready: screen placed in the room");
        }

        public override void OnDemoExit(CoreServices core)
        {
            Debug.Log("[YouTube] Closed");
        }

        void Build()
        {
            m_Screen = WorldUi.Panel("YouTube Screen", transform, new Vector2(640f, 360f), k_Distance, Color.black);
            m_Status = M3.Text("Status", m_Screen, "YouTube yahan chalega", M3Theme.Type.BodyLarge,
                Vector2.zero, new Vector2(560f, 80f), Color.white);

            m_Controls = WorldUi.Panel("YouTube Controls", transform, new Vector2(360f, 88f), k_Distance);
            M3.IconButton("Back", m_Controls, "replay_10", M3Button.Variant.Tonal, new Vector2(-120f, 0f), () => Press("Back 10s"));
            M3.IconButton("Play", m_Controls, "play_arrow", M3Button.Variant.Tonal, new Vector2(-40f, 0f), () => Press("Play"));
            M3.IconButton("Pause", m_Controls, "pause", M3Button.Variant.Tonal, new Vector2(40f, 0f), () => Press("Pause"));
            M3.IconButton("Forward", m_Controls, "forward_10", M3Button.Variant.Tonal, new Vector2(120f, 0f), () => Press("Forward 10s"));

            // Placed once, ahead of where the user looks: after that it stays where it is in the room.
            WorldUi.PlaceInFront(m_Screen, m_Core.Head, k_Distance, 4f);
            WorldUi.PlaceInFront(m_Controls, m_Core.Head, k_Distance, -18f);
        }

        void Press(string what)
        {
            m_Status.text = what + " dabaya";
            Debug.Log($"[YouTube] Button: {what}");
        }
    }
}
