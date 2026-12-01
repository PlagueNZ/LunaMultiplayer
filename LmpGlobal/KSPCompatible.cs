using System;

namespace LmpGlobal
{
    public static class KspCompatible
    {
        public static readonly Version MinKspVersion = new Version("1.12.0");
        // PiMP fork (1 Dec 2026, Jacob: the client and server must work on both stock KSP and KSP Retooled):
        // KSP Retooled (github.com/KSP1Retooled, KSP 1.12.5 rebuilt on Unity 6.7) reports itself as 1.13.x,
        // so 1.13 is accepted too. Stock KSP is 1.12.x and is unaffected.
        public static readonly Version MaxKspVersion = new Version("1.13.99");
    }
}
