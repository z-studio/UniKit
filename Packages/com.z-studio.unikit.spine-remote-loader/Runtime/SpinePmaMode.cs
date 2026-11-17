using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    public enum SpinePmaMode {
        /// <summary>根据 .atlas 中的 pma 字段自动判断</summary>
        [InspectorName("自动（读取 atlas）")]
        Auto,

        [InspectorName("PMA / 预乘 Alpha")]
        ForceOn,

        [InspectorName("Straight Alpha / 直通 Alpha")]
        ForceOff
    }
}