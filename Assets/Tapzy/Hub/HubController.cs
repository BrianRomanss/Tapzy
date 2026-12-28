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

        public const float HeaderHeight = 210f, HomeHeaderHeight = 290f;
        public const float NavHeight = 180f;
        const float SlideWidth = 260f;

        struct PageEntry
        {
            public Page page;
            public GameDefinition game;
            public RoundReply reply;
        }

        Canvas canvas;
        RectTransform column, header, nav, content, pageLayer, popupLayer, fxLayer;
        Text toast;
        RectTransform toastBox;
        CanvasGroup toastFade;
        float toastLeft;
        float slideFrom; // where the next screen drawn slides in from; 0 = it just appears
        Tab tab = Tab.Home;
        float bannerRoom; // canvas units of content kept clear for the banner
        readonly List<PageEntry> pages = new List<PageEntry>();
        readonly Dictionary<string, float> scrollMemory = new Dictionary<string, float>();
        bool built;

        /// <summary>The calendar opens by itself on the first visit of each day; this remembers that it did.</summary>
        static string calendarShownDay;

        public RectTransform PopupLayer => popupLayer;
        /// <summary>Effects that must survive a redraw (rewards flying to the balance).</summary>
        public RectTransform FxLayer => fxLayer;
        /// <summary>The balance pills on the screen, which count up as rewards land on them.</summary>
        public Purse Purse { get; } = new Purse();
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
            Kit.Backdrop(canvas.transform);

            column = Ui.Column(canvas.transform, "Column");
            content = Ui.Fill(column, "Content", 0f, HeaderHeight, 0f, NavHeight);
            header = Ui.Node(column, "Header", new Vector2(0f, -HeaderHeight * 0.5f), new Vector2(Ui.W, HeaderHeight), Ui.Top);
            nav = Ui.Node(column, "Nav", new Vector2(0f, NavHeight * 0.5f), new Vector2(Ui.W, NavHeight), Ui.Bottom);
            pageLayer = Ui.Fill(canvas.transform, "Pages");
            fxLayer = Ui.Fill(canvas.transform, "Fx");
            popupLayer = Ui.Fill(canvas.transform, "Popups");
            var bar = Kit.Plate(canvas.transform, Theme.Inset, new Vector2(0f, NavHeight + 110f), new Vector2(980f, 120f), 40f, Ui.Bottom, 0f, false);
            toastBox = bar.rectTransform;
            toastFade = bar.gameObject.AddComponent<CanvasGroup>();
            toastFade.blocksRaycasts = false;
            toast = Kit.Strong(toastBox, "", 38, Theme.Text, new Vector2(0f, 1f), new Vector2(920f, 104f), TextAnchor.MiddleCenter);
            Ui.Fit(toast, 26);
            toastBox.Show(false);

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

        public void ClosePopups() => Ui.Clear(popupLayer);

        void Update()
        {
            KeepRoomForBanner();
            if (toastLeft <= 0f) return;
            toastLeft -= Time.unscaledDeltaTime;
            toastFade.alpha = Mathf.Clamp01(toastLeft * 2f);
            if (toastLeft <= 0f) toastBox.Show(false);
        }

        public void Toast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            toast.text = message;
            // the bar is as wide as its message
            toastBox.SetSize(Mathf.Clamp(Ui.WidthOf(toast) + 90f, 320f, 1000f), 120f);
            toastBox.SetAsLastSibling();
            toastBox.Show(true);
            toastFade.alpha = 1f;
            toastLeft = 2.5f;
        }

        // ---------- navigation ----------

        public void Show(Tab next)
        {
            if (next != tab) Sfx.Play(Cue.Swish, 0.45f);
            if (next != tab || pages.Count > 0) slideFrom = next >= tab ? SlideWidth : -SlideWidth;
            tab = next;
            pages.Clear();
            Redraw();
        }

        public void Open(Page page, GameDefinition game = null, RoundReply reply = null)
        {
            pages.Add(new PageEntry { page = page, game = game, reply = reply });
            slideFrom = SlideWidth;
            Redraw();
        }

        /// <summary>Changes which game the open page is about (the leaderboard's row of games).</summary>
        public void Turn(GameDefinition game)
        {
            if (pages.Count == 0) return;
            var top = pages[pages.Count - 1];
            top.game = game;
            pages[pages.Count - 1] = top;
            Redraw();
        }

        public void Back()
        {
            if (pages.Count > 0)
            {
                pages.RemoveAt(pages.Count - 1);
                slideFrom = -SlideWidth;
            }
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
            var from = slideFrom;
            slideFrom = 0f;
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
                Kit.Backdrop(cover);
                cover.gameObject.AddComponent<Image>().color = Color.clear; // swallow taps meant for the tab below
                switch (top.page)
                {
                    case Page.Calendar: CalendarPage.Draw(this, root); break;
                    case Page.Spin: SpinPage.Draw(this, root); break;
                    case Page.Mode: ModePage.Draw(this, root, top.game); break;
                    case Page.Result: ResultPage.Draw(this, root, top.reply, top.game); break;
                    case Page.Leaderboard: LeaderboardPage.Draw(this, root, top.game); break;
                    case Page.Profile: ProfilePage.Draw(this, root); break;
                }
                Restore(pageLayer, key);
                if (from != 0f) SlideIn.Play(root, from);
                return;
            }

            DrawHeader();
            DrawNav();
            Ui.Clear(content);
            switch (tab)
            {
                case Tab.Home: HubScreens.Home(this, content); break;
                case Tab.Games: HubScreens.Games(this, content); break;
                case Tab.Missions: MissionsScreen.Draw(this, content); break;
                case Tab.Shop: ShopPage.Draw(this, content); break;
                case Tab.Redeem: RedeemPage.Draw(this, content); break;
            }
            Restore(content, key);
            if (from != 0f) SlideIn.Play(content, from);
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
            var height = tab == Tab.Home ? HomeHeaderHeight : HeaderHeight;
            header.SetPos(0f, -height * 0.5f);
            header.SetSize(Ui.W, height);
            content.offsetMax = new Vector2(content.offsetMax.x, -height);
            var s = Services.State;
            if (tab == Tab.Home)
            {
                // the player's face over a name plate, the logo beside it, and the three balances under the logo
                var avatar = Kit.Face(header, s.displayName, new Vector2(-420f, 22f), 180f);
                Kit.Tap(avatar.transform, () => Open(Page.Profile));
                var plate = Kit.Plate(header, Theme.Inset, new Vector2(-420f, -92f), new Vector2(210f, 56f), 999f, null, 0f, false);
                var player = string.IsNullOrEmpty(s.displayName) ? "Player" : s.displayName;
                Ui.FitLine(Kit.Strong(plate.transform, player, 30, Theme.Text, new Vector2(0f, 1f), new Vector2(182f, 44f), TextAnchor.MiddleCenter), 11);
                Kit.Tap(plate.transform, () => Open(Page.Profile));
                if (Ui.Picture(header, "ui_logo", new Vector2(-82f, 70f), new Vector2(430f, 168f)) == null)
                    Ui.Label(header, "TAPZY", 110, Theme.Coin, new Vector2(-82f, 70f), new Vector2(430f, 140f), bold: true);
                Purse.Pill(header, Icon.Coin, new Vector2(-138f, -72f), new Vector2(290f, 94f));
                Purse.Pill(header, Icon.Diamond, new Vector2(166f, -72f), new Vector2(270f, 94f));
                Kit.Pill(header, Icon.Flame, s.Streak.ToString(), new Vector2(416f, -72f), new Vector2(186f, 94f));
                return;
            }
            var title = tab.ToString();
            Ui.Label(header, title, 88, Theme.Text, new Vector2(-250f, 0f), new Vector2(460f, 120f), TextAnchor.MiddleLeft, bold: true);
            switch (tab)
            {
                case Tab.Missions:
                    Purse.Pill(header, Icon.Coin, new Vector2(28f, 0f), new Vector2(236f, 86f));
                    Purse.Pill(header, Icon.Diamond, new Vector2(251f, 0f), new Vector2(192f, 86f));
                    Purse.Pill(header, Icon.Flame, new Vector2(434f, 0f), new Vector2(156f, 86f));
                    break;
                case Tab.Redeem:
                    Purse.Pill(header, Icon.Diamond, new Vector2(370f, 0f), new Vector2(240f, 86f));
                    break;
                default:
                    Purse.Pill(header, Icon.Coin, new Vector2(150f, 0f), new Vector2(250f, 86f));
                    Purse.Pill(header, Icon.Diamond, new Vector2(400f, 0f), new Vector2(220f, 86f));
                    break;
            }
        }

        void DrawNav()
        {
            Ui.Clear(nav);
            // the bar runs past the column and under the phone's gesture area
            var bar = Ui.Box(nav, Theme.Inset, new Vector2(0f, -150f), new Vector2(Ui.W * 3f, NavHeight + 300f), null, false);
            bar.raycastTarget = true;
            Ui.Box(nav, Theme.Outline, new Vector2(0f, NavHeight * 0.5f - 3f), new Vector2(Ui.W * 3f, 6f), null, false);
            Ui.Box(nav, Theme.PanelLight.Alpha(0.7f), new Vector2(0f, NavHeight * 0.5f - 9f), new Vector2(Ui.W * 3f, 5f), null, false);
            var icons = new[] { Icon.Home, Icon.Games, Icon.Missions, Icon.Shop, Icon.Redeem };
            for (var i = 0; i < icons.Length; i++)
            {
                var t = (Tab)i;
                var active = t == tab;
                var ink = active ? Theme.Coin : Theme.TextDim;
                var cell = Ui.Node(nav, "Tab " + t, new Vector2(-432f + i * 216f, 0f), new Vector2(216f, NavHeight));
                if (active) Kit.Plate(cell, Theme.Panel, new Vector2(0f, 6f), new Vector2(204f, NavHeight + 8f), 30f, null, 6f);
                Kit.Draw(cell, icons[i], new Vector2(0f, active ? 34f : 24f), active ? 104f : 86f, ink);
                Ui.Label(cell, t.ToString(), 32, ink, new Vector2(0f, -50f), new Vector2(204f, 46f), bold: true);
                if (t == Tab.Missions && HasClaimable()) Kit.Badge(cell, new Vector2(46f, 62f), 40f);
                Kit.Tap(cell, () => Show(t));
            }
        }

        /// <summary>A finished mission, or the daily bonus, is waiting to be claimed.</summary>
        public static bool HasClaimable()
        {
            var s = Services.State;
            foreach (var m in s.missions) if (m.completed && !m.claimed) return true;
            foreach (var m in s.weekly) if (m.completed && !m.claimed) return true;
            return s.DailyMissionsAllDone() && !s.dailyBonusClaimed;
        }
    }
}
