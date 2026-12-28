using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The balance pills on the screen now, and the rewards still flying to them. The backend has already paid by
    /// the time anything flies: a pill shows the real total less what is still in the air, so the number climbs as
    /// the coins land and always ends on the backend's figure.
    /// </summary>
    public class Purse
    {
        class Slot
        {
            public Image pill;
            public Text label;
            public int flying;
        }

        readonly Dictionary<Icon, Slot> slots = new Dictionary<Icon, Slot>();

        Slot For(Icon icon)
        {
            if (!slots.TryGetValue(icon, out var s)) slots[icon] = s = new Slot();
            return s;
        }

        static int Total(Icon icon)
        {
            var s = Services.State;
            if (s == null) return 0;
            return icon == Icon.Diamond ? s.diamonds : icon == Icon.Flame ? s.embers : s.coins;
        }

        /// <summary>The balance as the player sees it now.</summary>
        public int Shown(Icon icon) => Mathf.Max(0, Total(icon) - For(icon).flying);

        /// <summary>Draws the pill for coins, diamonds or Embers (the flame). Rewards fly to the last one drawn.</summary>
        public Image Pill(Transform parent, Icon icon, Vector2 pos, Vector2 size, Vector2? anchor = null)
        {
            var slot = For(icon);
            slot.pill = Kit.Pill(parent, icon, Ui.Coins(Total(icon)), pos, size, anchor); // sized for the full total
            slot.label = slot.pill.GetComponentInChildren<Text>();
            Refresh(icon);
            return slot.pill;
        }

        /// <summary>Takes a reward off the shown balance until it lands.</summary>
        public void Hold(Icon icon, int amount)
        {
            For(icon).flying += amount;
            Refresh(icon);
        }

        /// <summary>Part of a reward has arrived. With a bump the pill swells for a moment.</summary>
        public void Land(Icon icon, int amount, bool bump = true)
        {
            var slot = For(icon);
            slot.flying = Mathf.Max(0, slot.flying - amount);
            Refresh(icon);
            if (!bump || slot.pill == null) return;
            var pop = slot.pill.GetComponent<PopIn>();
            if (pop == null) pop = slot.pill.gameObject.AddComponent<PopIn>();
            pop.Restart(1.12f);
        }

        /// <summary>Where the pill's icon is on the screen. False when this balance is not on the screen.</summary>
        public bool Target(Icon icon, out Vector2 screen)
        {
            var slot = For(icon);
            if (slot.pill == null)
            {
                screen = Vector2.zero;
                return false;
            }
            var rt = slot.pill.rectTransform;
            screen = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(new Vector3(-rt.rect.width * 0.5f + rt.rect.height * 0.5f, 0f)));
            return true;
        }

        void Refresh(Icon icon)
        {
            var slot = For(icon);
            if (slot.label != null) slot.label.text = Ui.Coins(Shown(icon));
        }
    }
}
