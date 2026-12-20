using System;

namespace LmpCommon
{
    /// <summary>
    /// PiMP (0.31.0-pimp.29, 20 Dec 2026; plan Documents/plans/2026-12-20_Mission_Control_PC.md): the server
    /// to join from KSP's command line, so an unattended game (Mission Control) reconnects after a restart.
    ///   -lmp lmp://host            port 8800
    ///   -lmp lmp://host:port
    ///   -lmpPassword secret        the server password, if it has one
    /// Upstream's parser took the port's position from the text with "lmp://" still on it, so any address
    /// with a port ran past the end of the string and threw, and it had no password.
    /// </summary>
    public static class LmpCommandLine
    {
        public const int DefaultPort = 8800;
        private const string Scheme = "lmp://";

        /// <summary>False when there is no -lmp or its address is not valid (<paramref name="error"/> says why).</summary>
        public static bool TryParseServer(string[] args, out string address, out int port, out string password, out string error)
        {
            address = null; port = DefaultPort; password = null; error = null;
            if (args == null) return false;
            var i = Array.IndexOf(args, "-lmp");
            if (i < 0) return false;
            if (i + 1 >= args.Length) { error = "-lmp has no address after it"; return false; }

            var text = args[i + 1] ?? "";
            if (!text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) { error = $"'{text}' does not start with {Scheme}"; return false; }
            var hostPort = text.Substring(Scheme.Length).TrimEnd('/');
            var colon = hostPort.LastIndexOf(':');
            var host = colon >= 0 ? hostPort.Substring(0, colon) : hostPort;
            if (colon >= 0)
            {
                if (!int.TryParse(hostPort.Substring(colon + 1), out port) || port < 1 || port > 65535)
                { error = $"'{text}' has no valid port"; port = DefaultPort; return false; }
            }
            if (host.Length == 0) { error = $"'{text}' has no host"; return false; }
            address = host;

            var p = Array.IndexOf(args, "-lmpPassword");
            if (p >= 0 && p + 1 < args.Length) password = args[p + 1];
            return true;
        }
    }
}
