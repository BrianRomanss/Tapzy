using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Firebase;
using Firebase.Auth;
using Firebase.Extensions;
using Tapzy.Contract;
using Tapzy.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Tapzy.Online
{
    /// <summary>
    /// The real server. Firebase Auth identifies the player (guest first, then Google or phone),
    /// and every IBackend call goes to the `api` Cloud Function (functions/src/index.ts), which
    /// applies the coin rules and stores everything in Firestore. The app never writes coins.
    /// </summary>
    public class FirebaseBackend : IBackend
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            if (Application.isEditor && !OnlineConfig.UseServerInEditor) return;
            Services.BackendFactory = catalogue => new FirebaseBackend();
        }

        const string NoConnection = "No connection. Check your internet and try again.";

        FirebaseAuth auth;
        string projectId;
        bool ready;
        readonly List<Action> waiting = new List<Action>();

        // phone sign-in in progress
        string verificationId;
        string lastPhone;
        PhoneAuthProvider.ForceResendingToken resendToken;

        public bool Online => true;

        public FirebaseBackend()
        {
            MainThread.Init();
            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(t =>
            {
                if (t.IsFaulted || t.Result != DependencyStatus.Available)
                    Debug.LogError("Tapzy: Firebase is not available: " + (t.IsFaulted ? t.Exception?.ToString() : t.Result.ToString()));
                auth = FirebaseAuth.DefaultInstance;
                projectId = FirebaseApp.DefaultInstance.Options.ProjectId;
                ready = true;
                var queued = waiting.ToArray();
                waiting.Clear();
                foreach (var action in queued) action();
            });
        }

        void WhenReady(Action action)
        {
            if (ready) action();
            else waiting.Add(action);
        }

        // ---------- player ----------

        public void SignIn(Action<PlayerState> done)
        {
            // the splash screen waits here, so keep trying until the server answers
            Call<StateResult>("signIn", null, r => done?.Invoke(r.state), error =>
            {
                Debug.LogWarning("Tapzy: sign-in failed, retrying: " + error);
                MainThread.After(3f, () => SignIn(done));
            });
        }

        public void GetState(Action<PlayerState> done)
        {
            Call<StateResult>("getState", null, r => done?.Invoke(r.state), _ => done?.Invoke(Services.State));
        }

        // ---------- daily systems (GDD v2): calendar, spin, missions, skins ----------

        public void CheckIn(Action<ActionReply> done) =>
            Call<ActionReply>("checkIn", null, done, e => done?.Invoke(Fail(e)));

        public void RestoreDay(int dayOfMonth, Action<ActionReply> done) =>
            Call<ActionReply>("restoreDay", new DayArgs { day = dayOfMonth }, done, e => done?.Invoke(Fail(e)));

        public void OpenChest(int index, Action<ActionReply> done) =>
            Call<ActionReply>("openChest", new IndexArgs { index = index }, done, e => done?.Invoke(Fail(e)));

        public void Spin(bool afterAd, Action<SpinReply> done) =>
            Call<SpinReply>("spin", new SpinArgs { afterAd = afterAd }, done, e => done?.Invoke(new SpinReply { message = e, state = Services.State }));

        public void ClaimMission(string missionId, Action<ActionReply> done) =>
            Call<ActionReply>("claimMission", new MissionArgs { missionId = missionId }, done, e => done?.Invoke(Fail(e)));

        public void BuySkin(string skinId, bool withDiamonds, Action<ActionReply> done) =>
            Call<ActionReply>("buySkin", new SkinArgs { skinId = skinId, withDiamonds = withDiamonds }, done, e => done?.Invoke(Fail(e)));

        public void EquipSkin(string skinId, Action<ActionReply> done) =>
            Call<ActionReply>("equipSkin", new SkinArgs { skinId = skinId }, done, e => done?.Invoke(Fail(e)));

        public void CreditPurchase(PurchaseReceipt receipt, Action<ActionReply> done) =>
            Call<ActionReply>("creditPurchase", receipt, done, e => done?.Invoke(Fail(e)));

        // ---------- online matches ----------

        public void QuickMatch(string gameId, Action<MatchReply> done) =>
            Call<MatchReply>("quickMatch", new GameArgs { gameId = gameId }, done, e => done?.Invoke(new MatchReply { status = "error", message = e }));

        public void CancelMatch(string gameId) => Call<MatchReply>("cancelMatch", new GameArgs { gameId = gameId }, null, null);

        public void CreateRoom(string gameId, Action<RoomReply> done) =>
            Call<RoomReply>("createRoom", new GameArgs { gameId = gameId }, done, e => done?.Invoke(new RoomReply { message = e }));

        public void JoinRoom(string code, Action<MatchReply> done) =>
            Call<MatchReply>("joinRoom", new CodeArgs { code = code }, r =>
            {
                if (r.ok && r.match != null) r.status = "matched";
                done?.Invoke(r);
            }, e => done?.Invoke(new MatchReply { status = "error", message = e }));

        public void MatchStatus(Action<MatchReply> done) =>
            Call<MatchReply>("matchStatus", null, done, e => done?.Invoke(new MatchReply { status = "error", message = e }));

        public void MatchPoll(string matchId, int since, Action<PollReply> done) =>
            Call<PollReply>("matchPoll", new PollArgs { matchId = matchId, since = since }, done, _ => done?.Invoke(null));

        public void MatchEmote(string matchId, int emote) =>
            Call<MoveReply>("matchEmote", new EmoteArgs { matchId = matchId, emote = emote }, null, _ => { });

        public void MatchMove(string matchId, int seq, int seat, string data, bool rollDice, Action<MoveReply> done) =>
            Call<MoveReply>("matchMove", new MoveArgs { matchId = matchId, seq = seq, seat = seat, data = data, rollDice = rollDice }, done,
                e => done?.Invoke(new MoveReply { message = e, seq = -1 }));

        /// <summary>Seed 0 marks a round started without a connection: it can be played, but it won't count.</summary>
        const long OfflineSeed = 0;

        public void StartRound(string gameId, Action<long> seed)
        {
            Call<SeedResult>("startRound", new GameArgs { gameId = gameId }, r => seed?.Invoke(r.seed), _ => seed?.Invoke(OfflineSeed));
        }

        public void SubmitResult(GameResult result, Action<RoundReply> done)
        {
            RoundReply Failed(string reason) => new RoundReply
            {
                gameId = result.gameId,
                score = result.score,
                rejectReason = reason,
                personalBest = Services.State != null ? Services.State.BestFor(result.gameId) : 0,
                state = Services.State
            };

            if (result.seed == OfflineSeed)
            {
                done?.Invoke(Failed("Played offline, so this round didn't count."));
                return;
            }
            Submit(result, done, Failed, 0);
        }

        /// <summary>Waits before each retry of a round result: a dropped connection at the end of a round should not lose it.</summary>
        static readonly float[] SubmitRetryDelays = { 1.5f, 4f };

        /// <summary>
        /// Sends a round result, retrying when the call fails. The server counts a round once (by its seed,
        /// or by the match for online play), so a retry never pays twice. If an earlier try did arrive and
        /// only its reply was lost, the retry is refused as "already submitted": the round did count, so
        /// say so and fetch the new balances instead of telling the player it was lost.
        /// </summary>
        void Submit(GameResult result, Action<RoundReply> done, Func<string, RoundReply> failed, int attempt)
        {
            Call<RoundReply>("submitResult", result, reply =>
            {
                if (attempt > 0 && reply != null && !reply.accepted && IsAlreadySubmitted(reply.rejectReason))
                {
                    GetState(state =>
                    {
                        Services.Apply(state);
                        done?.Invoke(failed("Your result was saved, but the reply got lost on the way. Your balances are up to date."));
                    });
                    return;
                }
                done?.Invoke(reply);
            }, error =>
            {
                if (attempt < SubmitRetryDelays.Length)
                {
                    Debug.LogWarning("Tapzy: submitting the round failed (" + error + "), trying again");
                    MainThread.After(SubmitRetryDelays[attempt], () => Submit(result, done, failed, attempt + 1));
                    return;
                }
                done?.Invoke(failed("Couldn't reach the server. This round didn't count."));
            });
        }

        static bool IsAlreadySubmitted(string reason) =>
            !string.IsNullOrEmpty(reason) && reason.IndexOf("already submitted", StringComparison.OrdinalIgnoreCase) >= 0;

        public void DoubleRound(Action<ActionReply> done) =>
            Call<ActionReply>("doubleRound", null, done, e => done?.Invoke(Fail(e)));

        public void GetLeaderboard(string gameId, Action<Leaderboard> done)
        {
            Call<Leaderboard>("getLeaderboard", new GameArgs { gameId = gameId }, board =>
            {
                // JsonUtility turns a null object into an empty one; the screen expects null
                if (board.player != null && string.IsNullOrEmpty(board.player.name)) board.player = null;
                done?.Invoke(board);
            }, _ => done?.Invoke(new Leaderboard { gameId = gameId }));
        }

        public void GetGiftCards(Action<List<GiftCard>> done) =>
            Call<CardsResult>("getGiftCards", null, r => done?.Invoke(r.cards), _ => done?.Invoke(new List<GiftCard>()));

        public void RequestRedemption(string cardId, bool confirmedAdult, Action<ActionReply> done) =>
            Call<ActionReply>("requestRedemption", new CardArgs { cardId = cardId, adult = confirmedAdult }, done, e => done?.Invoke(Fail(e)));

        public void SetDisplayName(string name, Action<ActionReply> done) =>
            Call<ActionReply>("setDisplayName", new NameArgs { name = name }, done, e => done?.Invoke(Fail(e)));

        public void SetPushId(string id, bool on, Action<bool> done) =>
            Call<ActionReply>("setPushId", new PushArgs { id = id, on = on }, r => done?.Invoke(r.ok), _ => done?.Invoke(false));

        public void DeleteMyData(Action<ActionReply> done)
        {
            Call<ActionReply>("deleteMyData", null, reply =>
            {
                // the server deleted the login too: start again as a new guest
                auth.SignOut();
                Call<StateResult>("signIn", null,
                    r => done?.Invoke(new ActionReply { ok = true, message = reply.message, state = r.state }),
                    e => done?.Invoke(new ActionReply { ok = true, message = reply.message }));
            }, e => done?.Invoke(Fail(e)));
        }

        static ActionReply Fail(string message) => new ActionReply { ok = false, message = message, state = Services.State };

        // ---------- Google and phone sign-in ----------

        public void SignInWithGoogle(Action<SignInReply> done)
        {
            WhenReady(() => GoogleSignInAndroid.GetIdToken((idToken, error) =>
            {
                if (idToken == null)
                {
                    done?.Invoke(SignInFailed(error));
                    return;
                }
                LinkOrSignIn(GoogleAuthProvider.GetCredential(idToken, null), () => GoogleAuthProvider.GetCredential(idToken, null), done);
            }));
        }

        public void SendPhoneCode(string phoneNumber, Action<SignInReply> done)
        {
            WhenReady(() =>
            {
                var provider = PhoneAuthProvider.GetInstance(auth);
                var options = new PhoneAuthOptions
                {
                    PhoneNumber = phoneNumber,
                    TimeoutInMilliseconds = 60000,
                    ForceResendingToken = phoneNumber == lastPhone ? resendToken : null
                };
                provider.VerifyPhoneNumber(options,
                    verificationCompleted: credential => MainThread.Run(() => LinkOrSignIn(credential, null, done)),
                    verificationFailed: error => MainThread.Run(() =>
                    {
                        Debug.LogWarning("Tapzy: phone verification failed: " + error);
                        done?.Invoke(SignInFailed(DescribePhoneError(error)));
                    }),
                    codeSent: (id, token) => MainThread.Run(() =>
                    {
                        verificationId = id;
                        resendToken = token;
                        lastPhone = phoneNumber;
                        done?.Invoke(new SignInReply { ok = true, needsCode = true, message = "Code sent to " + phoneNumber });
                    }),
                    codeAutoRetrievalTimeOut: id => { });
            });
        }

        public void VerifyPhoneCode(string code, Action<SignInReply> done)
        {
            WhenReady(() =>
            {
                if (string.IsNullOrEmpty(verificationId))
                {
                    done?.Invoke(SignInFailed("Ask for a code first."));
                    return;
                }
                var credential = PhoneAuthProvider.GetInstance(auth).GetCredential(verificationId, (code ?? "").Trim());
                LinkOrSignIn(credential, null, done);
            });
        }

        /// <summary>
        /// Adds the login to the current guest account so progress is kept. If the login already
        /// belongs to another Tapzy account (a reinstall, a second phone), switches to that account.
        /// </summary>
        void LinkOrSignIn(Credential credential, Func<Credential> again, Action<SignInReply> done)
        {
            var user = auth.CurrentUser;
            if (user == null)
            {
                SignInWith(credential, false, done);
                return;
            }
            user.LinkWithCredentialAsync(credential).ContinueWithOnMainThread(t =>
            {
                if (!t.IsFaulted && !t.IsCanceled)
                {
                    Finish(false, done);
                    return;
                }
                var error = AuthErrorOf(t.Exception);
                if (error == AuthError.ProviderAlreadyLinked)
                {
                    Finish(false, done);
                    return;
                }
                if (error == AuthError.CredentialAlreadyInUse || error == AuthError.AccountExistsWithDifferentCredentials)
                {
                    var other = UpdatedCredential(t.Exception) ?? again?.Invoke();
                    if (other != null)
                    {
                        SignInWith(other, true, done);
                        return;
                    }
                }
                Debug.LogWarning("Tapzy: link failed: " + t.Exception);
                done?.Invoke(SignInFailed(Describe(error)));
            });
        }

        void SignInWith(Credential credential, bool switched, Action<SignInReply> done)
        {
            auth.SignInWithCredentialAsync(credential).ContinueWithOnMainThread(t =>
            {
                if (t.IsFaulted || t.IsCanceled)
                {
                    Debug.LogWarning("Tapzy: sign-in failed: " + t.Exception);
                    done?.Invoke(SignInFailed(Describe(AuthErrorOf(t.Exception))));
                    return;
                }
                Finish(switched, done);
            });
        }

        /// <summary>Fetches the state with a fresh token, so the server sees the new login.</summary>
        void Finish(bool switched, Action<SignInReply> done)
        {
            Call<StateResult>(switched ? "signIn" : "getState", null, r => done?.Invoke(new SignInReply
            {
                ok = true,
                switchedAccount = switched,
                message = switched ? "Welcome back! Your saved account was restored." : "Signed in. Your progress is saved.",
                state = r.state
            }), e => done?.Invoke(SignInFailed(e)), forceTokenRefresh: true);
        }

        static SignInReply SignInFailed(string message) => new SignInReply { ok = false, message = message };

        static AuthError AuthErrorOf(AggregateException e)
        {
            if (e == null) return AuthError.Failure;
            foreach (var inner in e.Flatten().InnerExceptions)
                if (inner is FirebaseException fe)
                    return (AuthError)fe.ErrorCode;
            return AuthError.Failure;
        }

        static Credential UpdatedCredential(AggregateException e)
        {
            if (e == null) return null;
            foreach (var inner in e.Flatten().InnerExceptions)
                if (inner is FirebaseAccountLinkException link && link.UserInfo.UpdatedCredential != null && link.UserInfo.UpdatedCredential.IsValid())
                    return link.UserInfo.UpdatedCredential;
            return null;
        }

        static string Describe(AuthError error)
        {
            switch (error)
            {
                case AuthError.InvalidVerificationCode: return "That code is wrong. Check the SMS and try again.";
                case AuthError.SessionExpired: return "That code has expired. Ask for a new one.";
                case AuthError.InvalidPhoneNumber: return "That phone number doesn't look right.";
                case AuthError.TooManyRequests: return "Too many tries. Please wait a while and try again.";
                case AuthError.QuotaExceeded: return "SMS is busy right now. Try Google sign-in or try again later.";
                case AuthError.NetworkRequestFailed: return NoConnection;
                case AuthError.CredentialAlreadyInUse: return "That login is already used by another account.";
                case AuthError.UserDisabled: return "This account has been disabled.";
                default: return "Sign-in failed. Please try again.";
            }
        }

        static string DescribePhoneError(string error)
        {
            var e = (error ?? "").ToLowerInvariant();
            if (e.Contains("format") || e.Contains("invalid")) return "That phone number doesn't look right.";
            if (e.Contains("blocked") || e.Contains("unusual activity") || e.Contains("too many")) return "Too many tries. Please wait a while and try again.";
            if (e.Contains("network")) return NoConnection;
            return "Couldn't send the code. Please try again.";
        }

        // ---------- calling the server ----------

        /// <summary>
        /// Calls the `api` callable function over HTTPS with the player's Firebase ID token.
        /// Signs in as a guest first if nobody is signed in. Callbacks run on the main thread.
        /// </summary>
        void Call<T>(string op, object args, Action<T> ok, Action<string> fail, bool forceTokenRefresh = false)
        {
            WhenReady(() => EnsureUser(signedIn =>
            {
                if (!signedIn)
                {
                    fail?.Invoke(NoConnection);
                    return;
                }
                auth.CurrentUser.TokenAsync(forceTokenRefresh).ContinueWithOnMainThread(t =>
                {
                    if (t.IsFaulted || t.IsCanceled)
                    {
                        Debug.LogWarning("Tapzy: could not get a token: " + t.Exception);
                        fail?.Invoke(NoConnection);
                        return;
                    }
                    MainThread.Start(Post(op, args, t.Result, ok, fail));
                });
            }));
        }

        readonly List<Action<bool>> waitingForUser = new List<Action<bool>>();

        /// <summary>Signs in as a guest if nobody is signed in. Calls made meanwhile share one sign-in.</summary>
        void EnsureUser(Action<bool> done)
        {
            if (auth.CurrentUser != null)
            {
                done(true);
                return;
            }
            waitingForUser.Add(done);
            if (waitingForUser.Count > 1) return;
            auth.SignInAnonymouslyAsync().ContinueWithOnMainThread(t =>
            {
                var signedIn = !t.IsFaulted && !t.IsCanceled && auth.CurrentUser != null;
                if (!signedIn) Debug.LogWarning("Tapzy: guest sign-in failed: " + t.Exception);
                var callers = waitingForUser.ToArray();
                waitingForUser.Clear();
                foreach (var caller in callers) caller(signedIn);
            });
        }

        IEnumerator Post<T>(string op, object args, string idToken, Action<T> ok, Action<string> fail)
        {
            var url = "https://" + OnlineConfig.Region + "-" + projectId + ".cloudfunctions.net/api";
            var body = "{\"data\":{\"op\":\"" + op + "\",\"args\":" + (args != null ? JsonUtility.ToJson(args) : "{}") + "}}";
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + idToken);
                req.timeout = OnlineConfig.TimeoutSeconds;
                yield return req.SendWebRequest();

                var text = req.downloadHandler.text;
                if (req.result == UnityWebRequest.Result.Success)
                {
                    T result;
                    try
                    {
                        result = JsonUtility.FromJson<Envelope<T>>(text).result;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("Tapzy: bad reply to " + op + ": " + e.Message + "\n" + text);
                        fail?.Invoke("Something went wrong. Please try again.");
                        yield break;
                    }
                    ok?.Invoke(result);
                    yield break;
                }

                // the function's HttpsError messages are written for the player
                string message = null;
                if (!string.IsNullOrEmpty(text) && text.TrimStart().StartsWith("{"))
                {
                    try
                    {
                        message = JsonUtility.FromJson<ErrorEnvelope>(text).error?.message;
                    }
                    catch
                    {
                        // not JSON
                    }
                }
                Debug.LogWarning("Tapzy: " + op + " failed (" + req.responseCode + " " + req.error + "): " + text);
                fail?.Invoke(req.result == UnityWebRequest.Result.ConnectionError || string.IsNullOrEmpty(message) ? NoConnection : message);
            }
        }

        // ---------- JSON shapes ----------

        [Serializable] class Envelope<T> { public T result; }
        [Serializable] class ErrorEnvelope { public ErrorBody error; }
        [Serializable] class ErrorBody { public string message; public string status; }

        [Serializable] class StateResult { public PlayerState state; }
        [Serializable] class SeedResult { public long seed; }
        [Serializable] class CardsResult { public List<GiftCard> cards; }

        [Serializable] class GameArgs { public string gameId; }
        [Serializable] class MissionArgs { public string missionId; }
        [Serializable] class CardArgs { public string cardId; public bool adult; }
        [Serializable] class NameArgs { public string name; }
        [Serializable] class PushArgs { public string id; public bool on; }
        [Serializable] class DayArgs { public int day; }
        [Serializable] class IndexArgs { public int index; }
        [Serializable] class SpinArgs { public bool afterAd; }
        [Serializable] class SkinArgs { public string skinId; public bool withDiamonds; }
        [Serializable] class CodeArgs { public string code; }
        [Serializable] class PollArgs { public string matchId; public int since; }
        [Serializable] class EmoteArgs { public string matchId; public int emote; }
        [Serializable] class MoveArgs { public string matchId; public int seq; public int seat; public string data; public bool rollDice; }
    }
}
