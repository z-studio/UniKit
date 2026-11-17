using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    public enum SpineLogLevel {
        Verbose = 0,
        Info = 1,
        Warning = 2,
        Error = 3,
    }

    /// <summary>
    /// 库内统一日志出口，业务层可通过 <see cref="Level"/> 控制输出等级。
    /// </summary>
    public static class SpineRemoteLog {
        private const string k_Tag = "[SpineRemoteLoader]";

        /// <summary>输出等级，默认 <see cref="SpineLogLevel.Warning"/>。</summary>
        public static SpineLogLevel Level = SpineLogLevel.Warning;

        public static void Verbose(string message) {
            if (Level <= SpineLogLevel.Verbose) {
                Debug.Log($"{k_Tag} {message}");
            }
        }

        public static void Info(string message) {
            if (Level <= SpineLogLevel.Info) {
                Debug.Log($"{k_Tag} {message}");
            }
        }

        public static void Warning(string message) {
            if (Level <= SpineLogLevel.Warning) {
                Debug.LogWarning($"{k_Tag} {message}");
            }
        }

        public static void Error(string message) {
            if (Level <= SpineLogLevel.Error) {
                Debug.LogError($"{k_Tag} {message}");
            }
        }
    }
}
