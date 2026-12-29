using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BladeSpin
{
    /// <summary>
    /// What makes the later stages new once the log no longer gets faster (stage 9). One rule covers all of them, the same
    /// as for a blade in the log: hit it and the run ends.
    ///
    /// Stages 11 to 14: an iron plate over a piece of the rim. 16 to 19: thorns that come out and go in again; a blade
    /// thrown where a thorn hides breaks it. 21 to 24: a guard that paces below the log. From 26: two of them at once.
    /// The boss Iron Bark wears a plate too.
    /// </summary>
    public partial class BladeSpinGame
    {
        [System.Flags]
        enum Extra { None = 0, Plate = 1, Thorns = 2, Guard = 4 }

        class Thorn { public float angle; public Image image; }

        // half widths in degrees; a blade itself is about 7 degrees wide at the rim
        const float PlateHalf = 18f, BladeHalf = 3.5f, ThornHalf = 7f, GuardHalf = 20f;
        const float ThornOut = 1.1f, ThornIn = 1.4f, ThornWarning = 0.35f;
        const float GuardRadius = 365f, GuardOuter = 384f, GuardReach = 105f, GuardPace = 110f / GuardReach;
        static readonly Color ThornColour = Theme.Hex("B0379A"), Sparks = Theme.Hex("FFE08A");

        Extra extras, seenExtras;
        bool seenTwo;
        Image plate, guard;
        float plateAngle, thornClock, thornOut, guardClock, guardAngle;
        readonly List<Thorn> thorns = new List<Thorn>();

        /// <summary>What stage n adds. The two of a late stage are drawn by lot.</summary>
        Extra ExtrasOf(int n)
        {
            if (IsBoss(n)) return Bosses[BossOf(n)].turn == Turn.Faster ? Extra.Plate : Extra.None;
            if (n <= 10) return Extra.None;
            if (n <= 15) return Extra.Plate;
            if (n <= 20) return Extra.Thorns;
            if (n <= 25) return Extra.Guard;
            var leftOut = Rand(0, 3);
            return leftOut == 0 ? Extra.Thorns | Extra.Guard : leftOut == 1 ? Extra.Plate | Extra.Guard : Extra.Plate | Extra.Thorns;
        }

        void BuildExtras(int n)
        {
            ClearExtras();
            extras = ExtrasOf(n);
            if ((extras & Extra.Plate) != 0)
            {
                plateAngle = Rand(-180f, 180f);
                plate = Picture(target, "blade_plate", Around(plateAngle, 200f), new Vector2(160f, 92f), Color.white);
                plate.name = "Plate";
                plate.SetRot(plateAngle - 90f);
                plate.transform.SetAsLastSibling(); // over the log's face
            }
            if ((extras & Extra.Thorns) != 0)
            {
                thornClock = ThornOut; // they start hidden
                thornOut = 0f;
                var first = Rand(-180f, 180f);
                for (var i = 0; i < 3; i++)
                {
                    var a = first + i * 120f + Rand(-25f, 25f);
                    if (OnPlate(a, 14f)) continue;
                    var img = Picture(target, "blade_thorn", Vector2.zero, new Vector2(48f, 100f), Color.white);
                    img.name = "Thorn";
                    img.SetRot(a - 90f);
                    img.transform.SetAsFirstSibling(); // behind the face, where it hides
                    thorns.Add(new Thorn { angle = a, image = img });
                }
                PlaceThorns();
            }
            if ((extras & Extra.Guard) != 0)
            {
                guard = Picture(Field, "blade_guard", Vector2.zero, new Vector2(280f, 90f), Color.white);
                guard.name = "Guard";
                guardClock = (Rng.NextDouble() < 0.5 ? 0.5f : 1.5f) * Mathf.PI / GuardPace; // from one far side or the other
                PlaceGuard();
            }

            // each one is introduced once a run
            var fresh = extras & ~seenExtras;
            seenExtras |= extras;
            if (IsBoss(n) || extras == Extra.None) return;
            var two = (extras & (extras - 1)) != 0;
            if (two && !seenTwo) Banner("Two at once!", BannerKind.Info, "Watch out for both", -170f, 1f);
            else if ((fresh & Extra.Plate) != 0) Banner("Iron plate!", BannerKind.Info, "Blades can't get through metal", -170f, 1f);
            else if ((fresh & Extra.Thorns) != 0) Banner("Thorns!", BannerKind.Info, "Throw while they are in", -170f, 1f);
            else if ((fresh & Extra.Guard) != 0) Banner("A guard!", BannerKind.Info, "Throw when it is out of the way", -170f, 1f);
            seenTwo |= two;
        }

        void ClearExtras()
        {
            if (plate != null) Destroy(plate.gameObject);
            if (guard != null) Destroy(guard.gameObject);
            foreach (var t in thorns) Destroy(t.image.gameObject);
            plate = guard = null;
            thorns.Clear();
            extras = Extra.None;
        }

        static Vector2 Around(float angle, float radius)
        {
            var rad = angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
        }

        bool OnPlate(float angle, float spare) => plate != null && Mathf.Abs(Mathf.DeltaAngle(plateAngle, angle)) < PlateHalf + spare;

        bool NearThorn(float angle, float gap) => thorns.Exists(t => Mathf.Abs(Mathf.DeltaAngle(t.angle, angle)) < gap);

        /// <summary>True while thorns are far enough out to stop a blade.</summary>
        bool ThornsOut => thornOut > 0.6f;

        /// <summary>Room for a blade or an apple that the stage itself puts on the log.</summary>
        bool Free(float angle, float gap) => !Clashes(angle, gap) && !OnPlate(angle, gap) && !NearThorn(angle, gap);

        void TickExtras(float dt)
        {
            if (thorns.Count > 0)
            {
                var before = Mathf.Repeat(thornClock, ThornOut + ThornIn);
                thornClock += dt;
                var now = Mathf.Repeat(thornClock, ThornOut + ThornIn);
                if (now < before) Sfx.Play(Cue.Swish, 0.3f, 1.3f);
                // their tips show just before they come
                var goal = now < ThornOut ? 1f : now > ThornOut + ThornIn - ThornWarning ? 0.35f : 0f;
                thornOut = Mathf.MoveTowards(thornOut, goal, dt * 8f);
                PlaceThorns();
            }
            if (guard != null)
            {
                guardClock += dt;
                PlaceGuard();
            }
        }

        void PlaceThorns()
        {
            foreach (var t in thorns) t.image.SetPos(Around(t.angle, Radius - 62f + 92f * thornOut));
        }

        void PlaceGuard()
        {
            guardAngle = -90f + GuardReach * Mathf.Sin(guardClock * GuardPace);
            guard.SetPos(target.GetPos() + Around(guardAngle, GuardRadius));
            guard.SetRot(guardAngle - 90f);
        }

        /// <summary>The guard is in the way of a blade whose tip went from one height to another in this frame.</summary>
        bool GuardStops(float tipBefore, float tipNow)
        {
            var line = target.GetPos().y - GuardOuter;
            return guard != null && tipBefore < line && tipNow >= line && Mathf.Abs(Mathf.DeltaAngle(guardAngle, -90f)) < GuardHalf + BladeHalf;
        }

        /// <summary>A blade went in: a thorn hiding there is gone for good.</summary>
        void BreakThorns(float angle, Vector2 at)
        {
            for (var i = thorns.Count - 1; i >= 0; i--)
            {
                if (Mathf.Abs(Mathf.DeltaAngle(thorns[i].angle, angle)) > ThornHalf + BladeHalf) continue;
                Burst(at, ThornColour, 10, 460f, 16f, 0.45f, 1400f);
                Sfx.Play(Cue.Splat, 0.5f, 0.8f);
                Destroy(thorns[i].image.gameObject);
                thorns.RemoveAt(i);
            }
        }

        /// <summary>The log broke: whatever was on it flies off as well.</summary>
        void FlingExtras()
        {
            if (plate != null) Fling(plate, 800f, 1200f, 500f);
            if (guard != null) debris.Add(new Debris { image = guard, vel = new Vector2(Rand(-300f, 300f), 300f), spin = Rand(-200f, 200f) });
            plate = guard = null;
            ClearExtras();
        }
    }
}
