using System.Runtime.InteropServices;

namespace IndoorNavigation.Adapters.Device
{
    /// <summary>
    /// Whether Apple's on-device language model can run on this phone (build 25, the first step of
    /// the RQ2 search). Apple: "Model availability depends on whether the device and region supports
    /// Apple Intelligence" (SystemLanguageModel). The answer is one line for the session log and the
    /// developer panel, such as "available; English yes; Swedish yes" or "unavailable:
    /// appleIntelligenceNotEnabled". The search adapter that uses the model comes once this says
    /// "available" on the test phone.
    /// </summary>
    public static class OnDeviceModel
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern string INModel_Availability();
#endif

        public static string Availability()
        {
#if UNITY_IOS && !UNITY_EDITOR
            try
            {
                return INModel_Availability() ?? "no answer";
            }
            catch (System.Exception e)
            {
                return "probe failed: " + e.GetType().Name;
            }
#else
            return "only on the iPhone";
#endif
        }
    }
}
