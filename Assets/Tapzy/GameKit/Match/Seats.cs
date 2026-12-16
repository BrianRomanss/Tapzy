using System;
using Tapzy.Contract;

namespace Tapzy.GameKit.Match
{
    /// <summary>Fills the seats of a board game from the mode the hub chose. Seat 0 is this phone's player, except online, where it is RoundMode.localSeat.</summary>
    public static class Seats
    {
        /// <summary>
        /// vs Bot: "You" plus bots at the chosen level. Pass-and-play: "Player 1".."Player N", all on this phone.
        /// Online: "You" in this phone's seat, the other players by name.
        /// </summary>
        /// <param name="count">Seats in all, this phone's player included.</param>
        /// <param name="rng">The round's seeded generator; picks bot names.</param>
        /// <param name="decide">The game's bot move logic.</param>
        /// <param name="minSkill">Bottom of the game's own bot skill range (see <see cref="Bots.ForLevel"/>).</param>
        /// <param name="maxSkill">Top of that range.</param>
        public static ITurnPlayer<TMove>[] For<TMove>(RoundMode mode, int count, System.Random rng, Func<Bot, TMove> decide,
            float minSkill = 0.2f, float maxSkill = 0.9f)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            var seats = new ITurnPlayer<TMove>[count];
            switch (mode.play)
            {
                case GameMode.PassAndPlay:
                    for (var i = 0; i < count; i++) seats[i] = new LocalPlayer<TMove>("Player " + (i + 1));
                    break;
                case GameMode.Online:
                    // seats are numbered the same on every phone; this phone plays mode.localSeat
                    for (var i = 0; i < count; i++)
                        seats[i] = i == mode.localSeat
                            ? (ITurnPlayer<TMove>)new LocalPlayer<TMove>("You")
                            : new RemotePlayer<TMove>(i < MatchLink.Names.Length && !string.IsNullOrEmpty(MatchLink.Names[i]) ? MatchLink.Names[i] : "Player " + (i + 1));
                    break;
                default:
                    seats[0] = new LocalPlayer<TMove>("You");
                    var bots = Bots.ForLevel(rng, count - 1, mode.level, minSkill, maxSkill);
                    for (var i = 1; i < count; i++) seats[i] = new BotPlayer<TMove>(bots[i - 1], decide);
                    break;
            }
            return seats;
        }
    }
}
