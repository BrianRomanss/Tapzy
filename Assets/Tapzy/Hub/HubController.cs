using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The hub shell (GDD v2): a header, five tabs (Home, Games, Missions, Shop, Redeem) and
    /// full-screen pages on top of them (calendar, spin, mode select, result, leaderboard,
    /// profile). It displays only what the services report and never names a game in code.
    /// </summary>
    public class HubController : MonoBehaviour
    {
        public enum Tab { Home, Games, Missions, Shop, Redeem }
        public enum Page { None, Calendar, Spin, Mode, Result, Leaderboard, Profile }

        public const float HeaderHeight = 210f;
        public const float NavHeight = 180f;

        struct PageEntry
        {
            public Page page;
            public GameDefinition game;
            public RoundReply reply;
        }

        Canvas canvas;
        RectTransform column, header, nav, content, pageLayer, popupLayer, fxLayer;
        Text toast;
        float toastLeft;
        Tab tab = Tab.Home;
        float bannerRoom; // canvas units of content kept clear for the banner
        readonly List<PageEntry> pages = new List<PageEntry>();
        readonly Dictionary<string, float> scrollMemory = new Dictionary<string, float>();
        bool built;

        /// <summary>The calendar opens by itself on the first visit of each day; this remembers that it did.</summary>
        static string calendarShownDay;

        public RectTransform PopupLayer => popupLayer;
        /// <summary>Effects that must survive a redraw (coin bursts).</summary>
        public RectTransform FxLayer => fxLayer;
        public Tab CurrentTab => tab;
        public Page CurrentPage => pages.Count > 0 ? pages[pages.Count - 1].page : Page.None;

        /// <summary>While true, state changes do not rebuild the screen (the spin wheel is turning).</summary>
        public bool Frozen { get; set; }

        void Start()
        {
            Application.targetFrameRate = 60;
            Music.Play(Music.Track.Hub);
            Services.Ensure(Build);
        }

        void OnDestroy()
        {
            Services.Changed -= Redraw;
            Reminders.Tapped -= OnReminderTapped;
            PushLink.Toast -= Toast;
            Services.Ads?.SetBanner(false, 0f); // games never show the banner
        }

        void Build()
        {
            canvas = Ui.Canvas("HubCanvas", 0);
            Gradient(canvas.transform);

            column = Ui.Column(canvas.transform, "Column");
            content = Ui.Fill(column, "Content", 0f, HeaderHeight, 0f, NavHeight);
            header = Ui.Node(column, "Header", new Vector2(0f, -HeaderHeight * 0.5f), new Vector2(Ui.W, HeaderHeight), Ui.Top);
            nav = Ui.Node(column, "Nav", new Vector2(0f, NavHeight * 0.5f), new Vector2(Ui.W, NavHeight), Ui.Bottom);
            pageLayer = Ui.Fill(canvas.transform, "Pages");
            fxLayer = Ui.Fill(canvas.transform, "Fx");
            popupLayer = Ui.Fill(canvas.transform, "Popups");
            toast = Ui.Label(canvas.transform, "", 42, Theme.Text, new Vector2(0f, NavHeight + 90f), new Vector2(980f, 110f), anchor: Ui.Bottom, bold: true, outline: false);
            toast.raycastTarget = false;

            built = true;
            Services.Changed += Redraw;
            Reminders.Tapped += OnReminderTapped;
            PushLink.Toast += Toast;

            // coming back from a round shows its result; otherwise the calendar opens once a day
            var reply = Services.SceneLoader.TakePendingReply();
            if (reply != null) pages.Add(new PageEntry { page = Page.Result, game = Services.SceneLoader.LastGame, reply = reply });
            else if (!OpenFromReminder(true)) OpenCalendarIfFirstVisit();
            Redraw();
            HubPopups.Notices(this);
            // a match left running (the app closed, or the connection dropped): offer to rejoin it
            if (reply == null) Services.Match.CheckRejoin(match => HubPopups.Rejoin(this, match));
            DevCapture.TryStart(this);
        }

        /// <summary>
        /// The player came back by tapping a reminder or push: opens the page it names (calendar, Redeem) or, for a
        /// match, offers to rejoin it. True when it added a page (the caller redraws).
        /// </summary>
        bool OpenFromReminder(bool starting = false)
        {
            switch (Reminders.TakeOpened())
            {
                case Reminders.OpenCalendar:
                    if (CurrentPage == Page.Calendar) return false;
                    pages.Add(new PageEntry { page = Page.Calendar });
                    return true;
                case Reminders.OpenRedeem:
                    tab = Tab.Redeem;
                    pages.Clear();
                    return true;
                case Reminders.OpenMatch:
                    // Build already checks for a match to rejoin when the hub starts
                    if (!starting) Services.Match.CheckRejoin(match => HubPopups.Rejoin(this, match));
                    return false;
                default:
                    return false;
            }
        }

        void OnReminderTapped()
        {
            if (!built || Frozen) return;
            if (OpenFromReminder()) Redraw();
        }

        void OpenCalendarIfFirstVisit()
        {
            var c = Services.State?.calendar;
            var key = c == null ? null : c.year + "-" + c.month + "-" + c.today;
            if (c == null || c.checkedInToday || calendarShownDay == key) return;
            calendarShownDay = key;
            pages.Add(new PageEntry { page = Page.Calendar });
        }

        static void Gradient(Transform parent)
        {
            var bg = Ui.Fill(parent, "Background").gameObject.AddComponent<Image>();
            bg.raycastTarget = false;
            var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (var y = 0; y < 64; y++) tex.SetPixel(0, y, Color.Lerp(Theme.BgBottom, Theme.Bg, y / 63f));
            tex.Apply();
            bg.sprite = Sprite.Create(tex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f));
        }

        public void ClosePopups() => Ui.Clear(popupLayer);

        void Update()
        {
            KeepRoomForBanner();
            if (toastLeft <= 0f) return;
            toastLeft -= Time.unscaledDeltaTime;
            toast.color = Theme.Text.Alpha(Mathf.Clamp01(toastLeft));
        }

        public void Toast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            toast.text = message;
            toast.transform.SetAsLastSibling();
            toastLeft = 2.5f;
        }

        // ---------- navigation ----------

        public void Show(Tab next)
        {
            if (next != tab) Sfx.Play(Cue.Swish, 0.45f);
            tab = next;
            pages.Clear();
            Redraw();
        }

        public void Open(Page page, GameDefinition game = null, RoundReply reply = null)
        {
            pages.Add(new PageEntry { page = page, game = game, reply = reply });
            Redraw();
        }

        public void Back()
        {
            if (pages.Count > 0) pages.RemoveAt(pages.Count - 1);
            Redraw();
        }

        /// <summary>Solo games start straight away; board games open their mode screen first.</summary>
        public void PlayGame(GameDefinition game)
        {
            if (game == null) return;
            if (game.IsBoard) Open(Page.Mode, game);
            else Services.SceneLoader.StartGame(game, RoundMode.Solo);
        }

        public void StartGame(GameDefinition game, RoundMode mode) => Services.SceneLoader.StartGame(game, mode);

        // ---------- banner (GDD: Home, Games, leaderboard and Shop) ----------

        bool BannerScreen() => pages.Count > 0
            ? CurrentPage == Page.Leaderboard
            : tab == Tab.Home || tab == Tab.Games || tab == Tab.Shop;

        /// <summary>Shows the banner just above the tab bar on the screens that carry one, and hides it elsewhere.</summary>
        void UpdateBanner()
        {
            if (Services.Ads == null || nav == null) return;
            var corners = new Vector3[4];
            nav.GetWorldCorners(corners); // an overlay canvas: world units are screen pixels
            Services.Ads.SetBanner(BannerScreen(), corners[1].y);
        }

        /// <summary>Shrinks the scrolling content by the banner's height while it shows, so nothing hides behind it.</summary>
        void KeepRoomForBanner()
        {
            if (content == null || canvas == null) return;
            var room = Services.Ads != null ? Services.Ads.BannerHeightPx / Mathf.Max(0.01f, canvas.scaleFactor) : 0f;
            if (Mathf.Abs(room - bannerRoom) < 0.5f) return;
            bannerRoom = room;
            content.offsetMin = new Vector2(content.offsetMin.x, NavHeight + room);
        }

        // ---------- drawing ----------

        public void Redraw()
        {
            if (!built || Frozen || !Services.Ready) return;
            UpdateBanner();
            var key = ScrollKey();
            Remember(content, key);
            Remember(pageLayer, key);
            Ui.Clear(pageLayer);

            if (pages.Count > 0)
            {
                var top = pages[pages.Count - 1];
                var root = Ui.Column(pageLayer, "Page");
                var cover = Ui.Fill(pageLayer, "Cover");
                cover.SetAsFirstSibling();
                Gradient(cover);
                cover.gameObject.AddComponent<Image>().color = Color.clear; // swallow taps meant for the tab below
                switch (top.page)
                {
                    case Page.Calendar: HubPages.Calendar(this, root); break;
                    case Page.Spin: HubPages.Spin(this, root); break;
                    case Page.Mode: HubPages.Mode(this, root, top.game); break;
                    case Page.Result: HubPages.Result(this, root, top.reply, top.game); break;
                    case Page.Leaderboard: HubPages.Leaderboard(this, root, top.game); break;
                    case Page.Profile: HubPages.Profile(this, root); break;
                }
                Restore(pageLayer, key);
                return;
            }

            DrawHeader();
            DrawNav();
            Ui.Clear(content);
            switch (tab)
            {
                case Tab.Home: HubScreens.Home(this, content); break;
                case Tab.Games: HubScreens.Games(this, content); break;
                case Tab.Missions: HubScreens.Missions(this, content); break;
                case Tab.Shop: HubScreens.Shop(this, content); break;
                case Tab.Redeem: HubScreens.Redeem(this, content); break;
            }
            Restore(content, key);
        }

        string ScrollKey() => pages.Count > 0 ? "page_" + pages[pages.Count - 1].page + "_" + pages.Count : "tab_" + tab;

        // a rebuild keeps the scroll position, so claiming a mission does not jump to the top
        void Remember(Transform root, string key)
        {
            var sr = root.GetComponentInChildren<ScrollRect>();
            if (sr != null && sr.content != null && lastKey == key) scrollMemory[key] = sr.content.anchoredPosition.y;
        }

        string lastKey;

        void Restore(Transform root, string key)
        {
            if (lastKey != key) scrollMemory.Remove(key);
            lastKey = key;
            if (!scrollMemory.TryGetValue(key, out var y)) return;
            var sr = root.GetComponentInChildren<ScrollRect>();
            if (sr == null || sr.content == null) return;
            var max = Mathf.Max(0f, sr.content.sizeDelta.y - ((RectTransform)sr.transform).rect.height);
            sr.content.anchoredPosition = new Vector2(sr.content.anchoredPosition.x, Mathf.Clamp(y, 0f, max));
        }

        void DrawHeader()
        {
            Ui.Clear(header);
            var s = Services.State;
            if (tab == Tab.Home)
            {
                // avatar, name, then coins, diamonds and the streak flame
                var avatar = Kit.Dot(header, Theme.Coin, new Vector2(-435f, 0f), 128f);
                Kit.Dot(avatar.transform, Theme.Accent, Vector2.zero, 108f);
                Ui.Label(avatar.transform, Initial(s.displayName), 56, Theme.Text, Vector2.zero, new Vector2(108f, 108f), bold: true, outline: false);
                Kit.Tap(avatar.transform, () => Open(Page.Profile));
                Ui.Fit(Kit.Strong(header, s.displayName, 40, Theme.Text, new Vector2(-250f, 22f), new Vector2(210f, 54f)), 18);
                Kit.Label(header, s.isGuest ? "Guest" : "Signed in", 32, Theme.TextDim, new Vector2(-250f, -26f), new Vector2(210f, 44f));
                Kit.Pill(header, Icon.Coin, Ui.Coins(s.coins), new Vector2(-15f, 0f), new Vector2(240f, 86f));
                Kit.Pill(header, Icon.Diamond, Ui.Coins(s.diamonds), new Vector2(233f, 0f), new Vector2(220f, 86f));
                Kit.Pill(header, Icon.Flame, s.Streak.ToString(), new Vector2(426f, 0f), new Vector2(130f, 86f));
                return;
            }
            var title = tab.ToString();
            Ui.Label(header, title, 88, Theme.Text, new Vector2(-250f, 0f), new Vector2(460f, 120f), TextAnchor.MiddleLeft, bold: true, outline: false);
            switch (tab)
            {
                case Tab.Missions:
                    Kit.Pill(header, Icon.Flame, s.embers + " Embers", new Vector2(330f, 0f), new Vector2(300f, 86f));
                    break;
                case Tab.Redeem:
                    Kit.Pill(header, Icon.Diamond, Ui.Coins(s.diamonds), new Vector2(370f, 0f), new Vector2(240f, 86f));
                    break;
                default:
                    Kit.Pill(header, Icon.Coin, Ui.Coins(s.coins), new Vector2(150f, 0f), new Vector2(250f, 86f));
                    Kit.Pill(header, Icon.Diamond, Ui.Coins(s.diamonds), new Vector2(400f, 0f), new Vector2(220f, 86f));
                    break;
            }
        }

        static string Initial(string name) => string.IsNullOrEmpty(name) ? "P" : name.Substring(0, 1).ToUpperInvariant();

        void DrawNav()
        {
            Ui.Clear(nav);
            var bar = Ui.Box(nav, Theme.Inset, Vector2.zero, new Vector2(Ui.W, NavHeight), null, false);
            bar.raycastTarget = true;
            Ui.Box(nav, Theme.PanelLight.Alpha(0.6f), new Vector2(0f, NavHeight * 0.5f - 2f), new Vector2(Ui.W, 4f), null, false);
            var icons = new[] { Icon.Home, Icon.Games, Icon.Missions, Icon.Shop, Icon.Redeem };
            for (var i = 0; i < icons.Length; i++)
            {
                var t = (Tab)i;
                var active = t == tab;
                var ink = active ? Theme.Coin : Theme.TextDim;
                var cell = Ui.Node(nav, "Tab " + t, new Vector2(-432f + i * 216f, 0f), new Vector2(216f, NavHeight));
                Kit.Draw(cell, icons[i], new Vector2(0f, 24f), 64f, ink);
                Ui.Label(cell, t.ToString(), 32, ink, new Vector2(0f, -46f), new Vector2(216f, 46f), bold: true, outline: false);
                if (t == Tab.Missions && HasClaimable()) Kit.Badge(cell, new Vector2(40f, 56f), 34f);
                Kit.Tap(cell, () => Show(t));
            }
        }

        static bool HasClaimable()
        {
            var s = Services.State;
            foreach (var m in s.missions) if (m.completed && !m.claimed) return true;
            foreach (var m in s.weekly) if (m.completed && !m.claimed) return true;
            return s.DailyMissionsAllDone() && !s.dailyBonusClaimed;
        }
    }
}
