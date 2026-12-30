using System;
using System.Collections.Generic;
using System.Linq;

namespace Luminology.Core.Ticking;

/// Every tick listener in the World, by owner and rate, with one TickSchedule for each rate.
/// The World sends its tick Listen, RemoveListener and Step calls here.
internal sealed class TickerIndex
{
    private static readonly TickRate[] Rates = Enum.GetValues<TickRate>();

    private readonly Dictionary<TickRate, TickSchedule> _schedules =
        Rates.ToDictionary(rate => rate, rate => new TickSchedule(rate));

    // The live ticker of each tick listen. Used only for lookups, never for loops.
    private readonly Dictionary<TickKey, Ticker> _tickers = [];

    // Tickers that join their schedule at the start of the next Run.
    private readonly List<Ticker> _joining = [];

    public void Listen(object owner, TickRate rate, Action<TickEvent> callback)
    {
        var key = new TickKey(owner, rate);
        if (_tickers.ContainsKey(key))
        {
            return;
        }

        var ticker = new Ticker(rate, callback);
        _tickers[key] = ticker;
        _joining.Add(ticker);
    }

    public void Remove(object owner, TickRate rate)
    {
        if (_tickers.Remove(new TickKey(owner, rate), out var ticker))
        {
            ticker.Stopped = true;
        }
    }

    // Stops the owner's tickers at every rate.
    public void RemoveAll(object owner)
    {
        foreach (var rate in Rates)
        {
            Remove(owner, rate);
        }
    }

    // Puts the waiting tickers into their schedules, then gives every ticker whose turn it is
    // its turn.
    public void Run(ulong tick)
    {
        foreach (var ticker in _joining.Where(ticker => !ticker.Stopped))
        {
            _schedules[ticker.Rate].Join(ticker, tick);
        }

        _joining.Clear();

        foreach (var rate in Rates)
        {
            _schedules[rate].Run(tick);
        }
    }

    // One tick listen, by its owner and its rate.
    private readonly record struct TickKey(object Owner, TickRate Rate);
}