namespace LmpCommon
{
    public class PlayerStatus
    {
        /// <summary>StatusText of a game that is joining (LMP's own text).</summary>
        public const string SyncingText = "Syncing";
        /// <summary>PiMP (pimp.35): StatusText of a game that is changing scene, sent as the change starts.</summary>
        public const string LoadingText = "Loading";

        /// <summary>PiMP (pimp.35): this game is behind a loading screen, so its player cannot answer anything.</summary>
        public bool IsLoading => StatusText == SyncingText || StatusText == LoadingText;

        public string PlayerName { get; set; }

        private string _statusText;
        public string StatusText
        {
            get => _statusText;
            set
            {
                _statusText = value;
                DisplayText = !string.IsNullOrEmpty(_vesselText) ? $"{_statusText} ({_vesselText})" : _statusText;
            }
        }

        private string _vesselText;
        public string VesselText
        {
            get => _vesselText;
            set
            {
                _vesselText = value;
                DisplayText = !string.IsNullOrEmpty(_vesselText) ? $"{_statusText} ({_vesselText})" : _statusText;
            }
        }

        public string DisplayText { get; private set; }
    }
}
