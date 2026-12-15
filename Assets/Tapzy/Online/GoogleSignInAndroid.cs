using System;
using UnityEngine;

namespace Tapzy.Online
{
    /// <summary>
    /// Shows Android's "Sign in with Google" sheet (Credential Manager) and returns a Google ID
    /// token, which FirebaseBackend turns into a Firebase login. Talks to the Android libraries
    /// listed in Editor/TapzyOnlineDependencies.xml directly, so no Java plugin is needed.
    /// </summary>
    public static class GoogleSignInAndroid
    {
        const string GoogleIdTokenType = "com.google.android.libraries.identity.googleid.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL";

        /// <summary>Calls back on the main thread with (idToken, null) or (null, message for the player).</summary>
        public static void GetIdToken(Action<string, string> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var activity = UnityEngine.Android.AndroidApplication.currentActivity;
                var clientId = string.IsNullOrEmpty(OnlineConfig.WebClientId) ? ReadWebClientId(activity) : OnlineConfig.WebClientId;
                if (string.IsNullOrEmpty(clientId))
                {
                    Debug.LogError("Tapzy: no web client ID. Check google-services.json has Google sign-in enabled, or set OnlineConfig.WebClientId.");
                    done(null, "Google sign-in is not set up yet.");
                    return;
                }

                var option = new AndroidJavaObject("com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption$Builder", clientId)
                    .Call<AndroidJavaObject>("build");
                var request = new AndroidJavaObject("androidx.credentials.GetCredentialRequest$Builder")
                    .Call<AndroidJavaObject>("addCredentialOption", option)
                    .Call<AndroidJavaObject>("build");
                var manager = new AndroidJavaClass("androidx.credentials.CredentialManager")
                    .CallStatic<AndroidJavaObject>("create", activity);
                var executor = new AndroidJavaClass("java.util.concurrent.Executors")
                    .CallStatic<AndroidJavaObject>("newSingleThreadExecutor");

                manager.Call("getCredentialAsync", activity, request, new AndroidJavaObject("android.os.CancellationSignal"), executor,
                    new Callback(done));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                done(null, "Google sign-in is not available on this phone.");
            }
#else
            done(null, "Google sign-in works on Android phones only.");
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>The Firebase SDK writes this resource from google-services.json at build time.</summary>
        static string ReadWebClientId(AndroidJavaObject activity)
        {
            var resources = activity.Call<AndroidJavaObject>("getResources");
            var id = resources.Call<int>("getIdentifier", "default_web_client_id", "string", activity.Call<string>("getPackageName"));
            return id == 0 ? null : resources.Call<string>("getString", id);
        }

        /// <summary>androidx.credentials.CredentialManagerCallback. Runs on a background Java thread.</summary>
        class Callback : AndroidJavaProxy
        {
            readonly Action<string, string> done;

            public Callback(Action<string, string> done) : base("androidx.credentials.CredentialManagerCallback")
            {
                this.done = done;
            }

            // GetCredentialResponse
            void onResult(AndroidJavaObject response)
            {
                string token = null, error = null;
                try
                {
                    var credential = response.Call<AndroidJavaObject>("getCredential");
                    if (credential.Call<string>("getType") == GoogleIdTokenType)
                    {
                        var google = new AndroidJavaClass("com.google.android.libraries.identity.googleid.GoogleIdTokenCredential")
                            .CallStatic<AndroidJavaObject>("createFrom", credential.Call<AndroidJavaObject>("getData"));
                        token = google.Call<string>("getIdToken");
                    }
                    else error = "That account type is not supported.";
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    error = "Google sign-in failed. Please try again.";
                }
                MainThread.Run(() => done(token, error));
            }

            // GetCredentialException
            void onError(AndroidJavaObject exception)
            {
                var type = "";
                var message = "";
                try
                {
                    type = exception.Call<string>("getType") ?? "";
                    message = exception.Call<string>("getMessage") ?? "";
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
                Debug.Log("Tapzy: Google sign-in error " + type + ": " + message);

                string error;
                if (type.EndsWith("TYPE_USER_CANCELED")) error = "Sign-in cancelled.";
                else if (type.EndsWith("TYPE_NO_CREDENTIAL")) error = "No Google account found. Add one in your phone's Settings.";
                else if (type.EndsWith("TYPE_INTERRUPTED")) error = "Sign-in was interrupted. Please try again.";
                else error = "Google sign-in failed. Check your internet and try again.";
                MainThread.Run(() => done(null, error));
            }
        }
#endif
    }
}
