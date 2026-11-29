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
        GameParametersChanged   // pimp.18, server to every game: an admin changed it (S3)
    }
}
