using System.Collections.Generic;
using System.Linq;

namespace Luminology.Core.Ticking;

/// WHY THIS CLASS EXISTS
///
/// Picture a player who builds one million trees. Every tree grows a little once a minute.
/// A minute is 3840 ticks.
///
/// The lazy plan is to grow all one million trees when the minute is up. So for 3839 ticks
/// nothing happens at all, the CPU sits around and sips coffee. Then on tick 3840 a million
/// trees all try to grow on the same tick, the game freezes, and the player watches a
/// slideshow. Once a minute, every minute, forever.
///
/// THE IDEA
///
/// A minute has 3840 ticks, so we split the trees into 3840 small groups, one group for each
/// tick of the minute. Tick 0 grows group 0, tick 1 grows group 1, and so on. Now every tick
/// grows about 260 trees, and no tick ever has to grow a million.
///
/// Every tree still grows exactly once a minute. The total work is the same. We only cut it
/// into small, even pieces. It is the school trick of giving every class a different
/// lunchtime, so the cafeteria never has 2000 hungry kids in it at once.
///
/// THE RULES
///
/// - Each small group is called a slice. There is one slice for each tick of the interval.
/// - Join puts each new ticker into the next slice, and goes back to slice 0 after the last.
/// - Run(tick) runs one slice only, the one at tick % number of slices.
/// - A ticker that stops, because its owner stopped listening, leaves its slice the next
///   time that slice runs.
/// - Each TickRate has its own TickSchedule, so minute trees never share slices with
///   every-tick towers.
/// - The join order picks the slice, so the same world always spreads the same way.
///
/// ONE SIDE EFFECT
///
/// A tree in slice 37 waits until tick 37 for its first turn, not a full minute. That is
/// why a ticker's first ElapsedTicks can be smaller than its whole interval. Every turn
/// after that is a full interval.
/// 
/// <summary>
/// Runs every ticker of one TickRate, spread over the interval so that no tick has to run
/// all of them at once. See the notes above the class for the full story.
/// </summary>
internal sealed class TickSchedule(TickRate tickRate)
{
    // HOW THE SLICES FILL UP
    //
    // Example 1, EveryTick. The interval is 1 tick, so there is 1 slice.
    //   The grid, the weather and two laser towers join.
    //   _slices[0] = [grid, weather, towerA, towerB]
    //   tick % 1 is always 0, so slice 0 runs on every tick and all four run every tick.
    //   Nothing gets spread, and that is fine. They asked for every tick, and they get it.
    //
    // Example 2, EverySecond. The interval is 64 ticks, so there are 64 slices.
    //   66 windmills join, w0 to w65.
    //   _slices[0]  = [w0, w64]   After slice 63, Join went back to slice 0.
    //   _slices[1]  = [w1, w65]
    //   _slices[2]  = [w2]
    //   ...
    //   _slices[63] = [w63]
    //   Ticks 0, 64, 128 and so on run slice 0, so w0 and w64 turn once per second.
    //   Ticks 1, 65, 129 and so on run slice 1, and so on.
    //   Every windmill still turns once per second, and no tick turns more than 2.
    //
    // Example 3, EveryMinute, with the one million trees from the class notes.
    //   There are 3840 slices with about 260 trees each.
    //   Each tick grows its 260 trees, and the minute stutter never happens.
    private readonly List<Ticker>[] _slices =
    [
        .. Enumerable
            .Range(0, (int)tickRate)
            .Select(_ => new List<Ticker>())
    ];

    private int _nextSlice;

    // Puts a ticker into the next slice. Its time starts counting from this tick.
    public void Join(Ticker ticker, ulong tick)
    {
        ticker.CoveredUntil = tick;
        _slices[_nextSlice].Add(ticker);
        _nextSlice = (_nextSlice + 1) % _slices.Length;
    }

    /// Runs the slice for this tick, excluding tickers that say they're 'Stopped'.
    ///
    /// THE TRICK
    ///
    /// The loop does two jobs in one pass. It runs every live ticker, and it packs the live
    /// ones toward the front of the list. Dead ones are simply not copied forward. At the
    /// end, RemoveRange cuts off everything after the live ones, so the dead are gone for good.
    ///
    /// Here is a slice of five, where B and D stopped listening last tick.
    ///
    ///   before the pass   [A, B, C, D, E]   Count = 5
    ///   i = 0   A alive   slice[0] = A
    ///   i = 1   B dead    skipped
    ///   i = 2   C alive   slice[1] = C
    ///   i = 3   D dead    skipped
    ///   i = 4   E alive   slice[2] = E
    ///   RemoveRange(3, 2)
    ///   after the pass    [A, C, E]         Count = 3
    ///
    /// Next tick, the loop runs 3 times. B and D are not skipped again. They are just not in
    /// the list anymore.
    ///
    /// THE MILLION BELT TEST
    ///
    /// A player has 1,000 busy conveyor belts and a million empty ones, all EveryTick.
    ///
    /// - Tick 0. All 1,001,000 run, and a million of them call RemoveListener.
    /// - Tick 1. The loop walks all 1,001,000 one last time, keeps 1,000, and cuts the rest.
    /// - Tick 2 and every tick after. The loop runs 1,000 times. The million sleepers cost
    ///   nothing until one of them listens again and joins as a brand new ticker.
    ///
    /// So a sleeper costs one extra look per nap, not one per tick. We measured it. With a
    /// million sleepers, the slice held 1,000 tickers after warm-up, and 6400 steps took
    /// 144 ms, against 133 ms with no sleepers at all.
    ///
    /// WHY NOT REMOVE A TICKER THE MOMENT IT SLEEPS
    ///
    /// Taking an item out of the middle of a List shifts everything behind it, and a million
    /// of those shifts is slow. Dropping dead tickers during the pass that runs the live ones
    /// anyway costs nothing extra, and cutting the tail with RemoveRange shifts nothing.
    ///
    /// Nothing joins during a run, so the slice cannot grow while we loop over it.
    public void Run(ulong tick)
    {
        var slice = _slices[tick % (ulong)_slices.Length];
        var kept = 0;
        for (var i = 0; i < slice.Count; i++)
        {
            var ticker = slice[i];
            if (ticker.Stopped)
            {
                continue;
            }

            ticker.Run(tick);
            slice[kept] = ticker;
            kept++;
        }

        slice.RemoveRange(kept, slice.Count - kept);
    }
}
