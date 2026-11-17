using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    public enum SpineRenderMode {
        [InspectorName("自动（Canvas 下用 UI，否则用场景）")]
        Auto,

        [InspectorName("UI / SkeletonGraphic")]
        Graphic,

        [InspectorName("场景 / SkeletonAnimation")]
        Animation
    }
}
