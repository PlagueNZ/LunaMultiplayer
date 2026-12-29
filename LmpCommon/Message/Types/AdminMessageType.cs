namespace LmpCommon.Message.Types
{
    public enum AdminMessageType
    {
        Reply,
        Ban,
        Kick,
        Dekessler,
        Nuke,
        RestartServer,
        SetGameParameters,   // PiMP 0.31.0-pimp.18 (30 Nov 2026): the universe difficulty (Universe/GameParameters.cfg)
        GameParametersChanged,   // pimp.18, server to every game: an admin changed it (S3)
        UniverseClaim,   // PiMP 0.31.0-pimp.41 (30 Dec 2026): an admin asks to create the universe, or cancels
        UniverseCreate,   // pimp.41: the settings, starting values and first crew
        UniverseState   // pimp.41, server to every waiting game: who is creating it, or that it was created
    }
}
