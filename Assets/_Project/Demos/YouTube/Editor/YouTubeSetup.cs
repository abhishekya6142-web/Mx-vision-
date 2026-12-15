using CardboardXR.Demos;
using CardboardXR.Demos.YouTube;
using UnityEngine;

namespace ProjectBootstrap
{
    // YouTube: the app library entry and the starter scene (just the demo's root).
    class YouTubeSetup : DemoSetup
    {
        public override string Name => "YouTube";
        public override int Order => 50;

        public override DemoCatalog.Entry Entry => new()
        {
            Id = "youtube",
            Title = "YouTube",
            Description = "A YouTube screen fixed in your room. Look at the buttons and pinch to control it.",
            Tagline = "YouTube on a screen in your room",
            Icon = "play_arrow",
            Tint = new Color(0.8f, 0.1f, 0.1f),
            Requirements = new DemoRequirements { SixDof = Need.On, Passthrough = Need.On, Hands = Need.On },
        };

        public override void BuildScene(string folder)
        {
            new GameObject("YouTube Demo").AddComponent<YouTubeDemo>();
        }
    }
}
