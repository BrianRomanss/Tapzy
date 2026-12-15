namespace Tapzy.Online
{
    /// <summary>Settings for the Firebase backend.</summary>
    public static class OnlineConfig
    {
        /// <summary>Where the Cloud Function runs. Must match setGlobalOptions in functions/src/index.ts.</summary>
        public const string Region = "asia-south1";

        /// <summary>
        /// The OAuth "Web client" ID that Google sign-in asks for. Leave empty: on Android it is read
        /// from the default_web_client_id resource that the Firebase SDK generates from
        /// google-services.json. Only fill this in if Google sign-in reports a missing client ID
        /// (the oauth_client entry with "client_type": 3 in google-services.json).
        /// </summary>
        public const string WebClientId = "";

        /// <summary>
        /// Use the real server in the editor's Play mode too. Turn off to play against the offline
        /// LocalBackend in the editor (the smoke tests expect that) while devices still use the server.
        /// </summary>
        public static readonly bool UseServerInEditor = true;

        /// <summary>Seconds before a server call is given up.</summary>
        public const int TimeoutSeconds = 15;
    }
}
