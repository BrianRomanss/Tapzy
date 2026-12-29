using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// The table the dice games share (Ludo, Snakes &amp; Ladders), after the look approved in Dec 2026: a square board in the
    /// middle, a card for every player at their corner of it, one dice that hops to the card of whoever rolls, a line that says
    /// what is going on, the emotes below, and the goal beside the pause button.
    /// </summary>
    public abstract partial class MiniGameBase
    {
        /// <summary>A player's card beside the board.</summary>
        protected sealed class SeatCard
        {
            public RectTransform node;
            public Image glow, gold, last; // last: the player's last roll, in their colour, while the dice is elsewhere
            public PlayerBadge badge;
            /// <summary>The small line under the name, after the player's pawn: tokens home, the square they stand on.</summary>
            public Text info;
            /// <summary>The middle of the dice's place and of the face, in the Field.</summary>
            public Vector2 die, face;
            /// <summary>Where the name begins and the dice's place starts, on the card.</summary>
            public float left, right;
            /// <summary>Set to 1 when the info line changes for the better: it jumps.</summary>
            public float cheer;
        }

        protected static readonly Vector2 TableCentre = new Vector2(0f, 58f);
        /// <summary>The line of words under the cards.</summary>
        protected static readonly Vector2 StatusPos = new Vector2(0f, -716f);
        /// <summary>The row the thumb reaches: emotes, or two buttons while there is something to choose.</summary>
        protected static readonly Vector2 ThumbRow = new Vector2(0f, -838f);
        const float DieSize = 176f, SlotSize = 134f;
        const float CardTop = 698f, CardLow = -582f, CardHeight = 172f;
        const float TableLow = -474f; // the board's lower edge: a tap below it rolls

        // pips: top-left, top-right, mid-left, mid-right, bottom-left, bottom-right, centre
        static readonly bool[][] DicePips =
        {
            new[] { false, false, false, false, false, false, true },
            new[] { true, false, false, false, false, true, false },
            new[] { true, false, false, false, false, true, true },
            new[] { true, true, false, false, true, true, false },
            new[] { true, true, false, false, true, true, true },
            new[] { true, true, true, true, true, true, false }
        };

        protected SeatCard[] seatCards;
        protected Image diceBox;
        protected RectTransform statusPill;
        Text status;
        Color dieTint = Color.white;
        readonly Image[] pips = new Image[7];
        int dieSeat, dieFace = 1, tumble;
        bool dieRolled;                 // somebody has rolled, so there is a last roll to leave behind
        Vector2 dieFrom, dieAt;
        float dieHop = 1f, dieFlicker, dieSquash, dieWobble;
        bool prompting;                 // the status line asks this phone's player to do something

        /// <summary>
        /// Which corner of the board each seat takes, clockwise from 0 at the bottom left: two players sit opposite each other,
        /// and each phone turns the table until its own player sits at the bottom left.
        /// </summary>
        protected int[] TableCorners(int players)
        {
            var corner = players == 2 ? new[] { 0, 2 } : players == 3 ? new[] { 0, 1, 2 } : new[] { 0, 1, 2, 3 };
            var mine = corner[MySeat];
            for (var p = 0; p < players; p++) corner[p] = (corner[p] - mine + 4) % 4;
            return corner;
        }

        /// <summary>A player's name without "(CPU)", which their card shows as a tag.</summary>
        protected string ShortName(int seat) => seatNames[seat].Replace(" (CPU)", "");

        /// <summary>Everything round the board. Call after <see cref="SetSeats"/> and after the board, so the dice flies over it.</summary>
        /// <param name="corner">From <see cref="TableCorners"/>.</param>
        /// <param name="goal">What wins, in a few words.</param>
        /// <param name="pawn">The art of the pawn that stands before each card's info line.</param>
        protected void BuildTable(int[] corner, string goal, string pawn)
        {
            GoalSign(goal, -220f, 600f);

            seatCards = new SeatCard[corner.Length];
            for (var p = 0; p < corner.Length; p++) seatCards[p] = BuildCard(p, corner, pawn);

            BuildStatus(StatusPos);

            dieTint = Looks.Dice(SkinOf("Dice"), SkinColour("Dice"));
            dieAt = dieFrom = seatCards[0].die;
            diceBox = Box(dieAt, new Vector2(110f, 110f), dieTint);
            const float o = 28f;
            var spots = new[]
            {
                new Vector2(-o, o), new Vector2(o, o), new Vector2(-o, 0f), new Vector2(o, 0f),
                new Vector2(-o, -o), new Vector2(o, -o), Vector2.zero
            };
            for (var i = 0; i < pips.Length; i++) pips[i] = Ui.Disc(diceBox.transform, Theme.Dark, spots[i], 20f);
            if (DiceArt.Ready) diceBox.rectTransform.sizeDelta = Vector2.one * DieSize; // the render has a margin round the die
            Looks.Gems(SkinOf("Dice"), diceBox.transform, SkinColour("Dice") ?? Color.white, 150f);
            ShowDie(6);
            BuildEmoteBar(ThumbRow);
        }

        /// <summary>What wins, in a few words, in the top row beside the pause button.</summary>
        protected void GoalSign(string goal, float x, float width)
        {
            var sign = Kit.Plate(HudRoot, Theme.Inset, new Vector2(x, -106f), new Vector2(width, 96f), 40f, Ui.Top, 0f, false);
            Kit.Draw(sign.transform, Icon.Trophy, new Vector2(56f - width * 0.5f, 2f), 82f);
            Ui.FitLine(Kit.Strong(sign.transform, goal, 37, Theme.Text, new Vector2(42f, 1f), new Vector2(width - 120f, 54f)), 24);
        }

        /// <summary>A small "CPU" under a bot's face.</summary>
        protected void CpuTag(Transform face, int seat, float size)
        {
            if (!seatNames[seat].EndsWith(" (CPU)")) return;
            var tag = Kit.Plate(face, Theme.Inset, new Vector2(0f, -size * 0.56f), new Vector2(86f, 40f), 999f, null, 0f, false);
            Kit.Strong(tag.transform, "CPU", 25, Theme.Text, new Vector2(0f, 1f), new Vector2(80f, 34f), TextAnchor.MiddleCenter);
        }

        /// <summary>One card per player at their corner of the board; alone on its side, a card takes the whole width.</summary>
        SeatCard BuildCard(int p, int[] corner, string pawn)
        {
            var c = corner[p];
            bool left = c <= 1, top = c == 1 || c == 2;
            var alone = System.Array.IndexOf(corner, 3 - c) < 0;
            var size = new Vector2(alone ? 1048f : 514f, CardHeight);
            var at = new Vector2(alone ? 0f : left ? -267f : 267f, top ? CardTop : CardLow);
            var card = new SeatCard { node = Ui.Node(Field, "Card " + p, at, size) };
            card.glow = Ui.Box(Field, Color.clear, at, new Vector2(size.x * 1.3f, size.y * 2.1f), null, false);
            card.glow.sprite = Plates.Glow;
            card.glow.transform.SetAsFirstSibling(); // light on the background only: never over the board or a neighbour
            card.gold = Kit.Plate(card.node, Theme.Coin, new Vector2(0f, -1f), size + new Vector2(28f, 28f), 54f, null, 8f, false);
            Kit.OutlinedCard(card.node, Vector2.zero, size, seatColours[p], null, 7f);

            var half = size.x * 0.5f;
            var face = new Vector2(-half + 92f, 3f);
            card.face = at + face;
            card.badge = new PlayerBadge(card.node, face, 100f);
            SeatFace(card.badge.Face, p, Vector2.zero, 100f);
            CpuTag(card.badge.Face, p, 100f);

            var slot = new Vector2(half - 88f, 3f);
            card.die = at + slot;
            Kit.Shape(card.node, Theme.Outline, slot, Vector2.one * SlotSize, 34f);
            Kit.Shape(card.node, Theme.Inset, slot, Vector2.one * (SlotSize - 10f), 30f);
            card.last = Ui.Box(card.node, Color.clear, slot, Vector2.one * DieSize * 0.78f, null, false);

            // between the face and the dice
            float from = -half + 172f, to = half - 164f;
            card.left = from;
            card.right = to;
            var middle = (from + to) * 0.5f;
            Ui.FitLine(Ui.Label(card.node, ShortName(p), alone ? 60 : 46, Theme.Text, new Vector2(middle, 30f), new Vector2(to - from, 74f), TextAnchor.MiddleLeft, bold: true), 24);
            var piece = Ui.Box(card.node, seatColours[p], new Vector2(from + 22f, -33f), Vector2.one * 56f, null, false);
            piece.sprite = Art.Get(pawn);
            piece.preserveAspect = true;
            card.info = Kit.Strong(card.node, "", alone ? 34 : 27, Theme.Text, new Vector2(middle + 26f, -34f), new Vector2(to - from - 52f, 50f));
            return card;
        }

        /// <summary>The line that says what is going on. See <see cref="Status"/>.</summary>
        protected void BuildStatus(Vector2 at, float height = 80f, int size = 48, float shade = 0.55f)
        {
            statusPill = Kit.Shape(Field, Theme.Dark.Alpha(shade), at, new Vector2(700f, height), height * 0.5f).rectTransform;
            status = Ui.Label(statusPill, "", size, Theme.Text, Vector2.zero, new Vector2(900f, height - 4f), bold: true);
            statusPill.Show(false);
        }

        /// <summary>The line under the cards. <paramref name="ask"/>: it asks this phone's player for something, so it pulses.</summary>
        protected void Status(string text, bool ask = false)
        {
            status.text = text;
            prompting = ask;
            statusPill.Show(text.Length > 0);
            if (text.Length > 0) statusPill.sizeDelta = new Vector2(Mathf.Clamp(Ui.WidthOf(status) + 90f, 300f, 1000f), statusPill.sizeDelta.y);
        }

        // ---------- the dice ----------

        /// <summary>Tap the dice or anywhere below the board, or swipe to throw. A touch on the emotes is not one on the dice.</summary>
        protected bool RollTouch =>
            !OnEmoteBar(PointerDownPos) &&
            (PointerDown && (PointerDownPos.y < TableLow || Vector2.Distance(PointerDownPos, seatCards[dieSeat].die) < SlotSize) || Swipe != Vector2Int.zero);

        /// <summary>The dice hops over to this player's card; the card it leaves keeps that player's last roll.</summary>
        protected void SendDie(int seat)
        {
            if (seat == dieSeat) return;
            var last = seatCards[dieSeat].last;
            if (dieRolled && !DiceArt.ShowFace(last, dieFace, Color.Lerp(seatColours[dieSeat], Color.white, 0.18f))) last.color = Color.clear;
            seatCards[seat].last.color = Color.clear;
            dieSeat = seat;
            dieFrom = dieAt;
            dieHop = 0f;
        }

        /// <summary>The dice starts rattling. <see cref="TumbleDie"/> it until it lands.</summary>
        protected void ShakeDie(bool mine)
        {
            prompting = false;
            dieFlicker = 0f;
            Sfx.Play(Cue.DiceShake, 0.8f); // it rattles in the hand
            if (mine) Haptics.Light();
        }

        /// <summary>Shows it rolling. Cosmetic: the real roll comes from the seeded generator, or from the server.</summary>
        protected void TumbleDie(float dt)
        {
            dieFlicker -= dt;
            if (dieFlicker > 0f) return;
            dieFlicker = 0.06f;
            if (DiceArt.ShowTumble(diceBox, tumble++, dieTint)) foreach (var pip in pips) pip.Show(false);
            else
            {
                ShowDie(Random.Range(1, 7));
                diceBox.SetRot(Random.Range(-18f, 18f));
            }
        }

        /// <summary>The dice lands on this number.</summary>
        protected void LandDie(int value, bool mine)
        {
            dieRolled = true;
            ShowDie(value);
            diceBox.SetRot(0f);
            dieSquash = 1f;
            Sfx.Play(Cue.DiceThrow, 0.9f);
            if (value == 6) Sfx.Play(Cue.Glass, 0.6f, 1.2f); // a six rings
            if (mine) Haptics.Medium();
        }

        /// <summary>The roll was no use: the dice shakes its head, harder for bad news.</summary>
        protected void WobbleDie(float howMuch) => dieWobble = howMuch;

        protected void ShowDie(int value)
        {
            dieFace = Mathf.Clamp(value, 1, 6);
            var face = DicePips[dieFace - 1];
            var rendered = DiceArt.ShowFace(diceBox, dieFace, dieTint);
            for (var i = 0; i < pips.Length; i++) pips[i].Show(!rendered && face[i]);
        }

        /// <summary>Call every frame: the dice, the status line and the cards.</summary>
        /// <param name="active">The seat whose card is lit, or -1.</param>
        /// <param name="rolling">Seconds until the rolling dice lands, or -1 while it lies still.</param>
        /// <param name="invite">This phone's player may roll: the dice calls for a tap.</param>
        /// <param name="clock">What is left of the active player's time, 0 to 1; 1 while no clock runs.</param>
        /// <returns>0 to 1, the slow beat the lit card breathes with.</returns>
        protected float TickTable(float dt, int active, float rolling, bool invite, float clock, bool hurry)
        {
            var home = seatCards[dieSeat].die;
            if (dieHop < 1f)
            {
                dieHop = Mathf.Min(1f, dieHop + dt / 0.34f);
                var k = dieHop * dieHop * (3f - 2f * dieHop);
                dieAt = Vector2.Lerp(dieFrom, home, k) + new Vector2(0f, 90f * Mathf.Sin(k * Mathf.PI));
                if (dieHop >= 1f) dieSquash = 0.5f;
            }
            else dieAt = home;

            if (dieSquash > 0f) dieSquash = Mathf.Max(0f, dieSquash - dt * 5f);
            if (dieWobble > 0f)
            {
                dieWobble = Mathf.Max(0f, dieWobble - dt * 1.4f);
                diceBox.SetRot(Mathf.Sin(dieWobble * 40f) * 22f * dieWobble);
            }
            var size = dieSeat == MySeat || Mode.play == GameMode.PassAndPlay ? 1f : 0.86f;
            var at = dieAt;
            if (rolling >= 0f)
            {
                var k = Mathf.Clamp01(1f - rolling / 0.5f);
                size *= 1f + 0.4f * Mathf.Sin(k * Mathf.PI);
                at += new Vector2(Random.Range(-7f, 7f), 60f * Mathf.Sin(k * Mathf.PI));
            }
            else if (invite) size *= 1f + 0.09f * Mathf.Abs(Mathf.Sin(Elapsed * 4.5f)); // come on, tap me
            diceBox.SetPos(at);
            diceBox.transform.localScale = new Vector3(size * (1f + 0.25f * dieSquash), size * (1f - 0.2f * dieSquash), 1f);
            statusPill.SetScale(prompting ? 1f + 0.035f * Mathf.Sin(Elapsed * 6f) : 1f);

            var beat = 0.5f + 0.5f * Mathf.Sin(Elapsed * 5f);
            if (seatCrown != null) seatCrown.localScale = Vector3.one * Mathf.MoveTowards(seatCrown.localScale.x, 1f, dt * 4f);
            for (var p = 0; p < seatCards.Length; p++)
            {
                var card = seatCards[p];
                var lit = p == active;
                card.gold.Show(lit);
                card.glow.color = Theme.Coin.Alpha(lit ? 0.4f + 0.2f * beat : 0f);
                card.badge.Tick(lit, clock, hurry, dt, Elapsed);
                card.cheer = Mathf.Max(0f, card.cheer - dt * 1.6f);
                card.info.SetScale(1f + 0.35f * card.cheer);
            }
            return beat;
        }

        RectTransform seatCrown;

        /// <summary>A crown drops onto the winner's face.</summary>
        protected void CrownSeat(int seat)
        {
            seatCrown = Kit.Draw(seatCards[seat].badge.Face, Icon.Crown, new Vector2(0f, 68f), 92f);
            seatCrown.localScale = Vector3.zero;
        }
    }
}
