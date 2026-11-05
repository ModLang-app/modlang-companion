using Verse;

namespace ModlangCompanion
{
    /// 동의 게이트 — 동의 전에는 네트워크 호출 대신 동의 창만 띄운다.
    public static class ModlangConsent
    {
        public static bool Granted
        {
            get
            {
                var s = CompanionMod.Settings;
                return s != null && s.consented && s.consentVersion == CompanionMod.CONSENT_VERSION;
            }
        }

        /// 동의가 있으면 true. 없으면 동의 창을 띄우고 false.
        public static bool Ensure()
        {
            if (Granted) return true;
            if (Find.WindowStack != null) Find.WindowStack.Add(new Dialog_ModlangConsent());
            return false;
        }
    }
}
