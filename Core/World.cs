using System;
using System.Collections.Generic;
using System.Linq;
using Luminology.Core.Map;
using Luminology.Core.Ticking;

namespace Luminology.Core;

// TODO: move Core into its own class library, so the compiler keeps it free of Godot and game
// code, and internal types like Place stay hidden from the game. A pilot in a copy worked.
// - Core/Luminology.Core.csproj: net10.0, nullable, overflow checks in Debug, Optimize in
//   ExportRelease, and Configurations set to Debug;ExportDebug;ExportRelease.
// - Luminology.csproj: <Compile Remove="Core/**" /> and a ProjectReference to the library.
// - An empty Core/.gdignore, so Godot does not import Core's bin and obj folders.
// - Add the library to Luminology.sln.
// Still to check: editor hot reload and a real export. WorldClock's day length and daytime
// hours are game rules, and may move out of Core at the same time.

/// WHAT THE WORLD IS
///
/// Where everything lives. It has a seed, so the same seed always grows the same world, and
/// a clock that moves one tick every time Root calls Step. Things are added and removed here.
///
/// It is also a giant notice board. Anything can pin a note that says "tell me when THIS
/// happens HERE", where HERE is a tile, a chunk, or nowhere in particular. Anything can shout
/// "THIS just happened HERE", and the World taps the right shoulders. Even ticks are notes,
/// like "give me a turn every second".
///
/// It knows nothing about the game. A StepEvent is just a type that game code made up.
/// Tomorrow someone adds explosions and gossiping villagers, and the World does not change a
/// single line.
///
/// AN EXAMPLE
///
/// - A pressure plate pins a note to its own tile, "tell me about StepEvent".
/// - A walker pins a note for a turn every tick. When it moves onto a new tile, it shouts
///   Emit(tile, new StepEvent(...)).
/// - The World finds the plate's note on that tile, and the plate clicks.
///
/// FAST AND DETERMINISTIC
///
/// - Every Listen, Emit and Remove is a lookup or two, however many entities and event types
///   exist.
/// - Notes run in the order they were pinned, and tickers in the order they joined.
/// - The dictionaries are only used for lookups, never for loops.
///
/// Each method below explains its own part.
///
/// <summary>
/// Where everything lives. It keeps the seed and the clock, adds and removes entities, and is
/// a notice board for events at places, global events and ticks. See the notes above.
/// </summary>
public sealed class World
{
    // One tick listen: whose, and how often.
    private readonly record struct TickKey(object Owner, TickRate Rate);

    private static readonly TickRate[] TickRates = Enum.GetValues<TickRate>();

    // One Channel of TEvent per event type, made the first time someone listens for or sticks
    // that type.
    private readonly Dictionary<Type, object> _channels = [];

    // Every note of every owner, so Remove can kill them without searching the board.
    private readonly Dictionary<object, List<Note>> _notesByOwner = [];

    private readonly Dictionary<TickRate, TickSchedule> _schedules =
        TickRates.ToDictionary(rate => rate, rate => new TickSchedule(rate));

    // The live ticker of each tick listen. Used only for lookups, never for loops.
    private readonly Dictionary<TickKey, Ticker> _tickers = [];

    // Tickers that join their schedule at the start of the next Step.
    private readonly List<Ticker> _joining = [];

    // Seeds every random choice, so the same seed always gives the same world.
    public required int Seed { get; init; }

    public ulong Tick { get; private set; }

    public WorldClock Clock => new(Tick);

    /// Calls the entity's Prepare, and that is all. The entity sets itself up there, and does
    /// everything after that through listens.
    public void Add(IEntity entity)
    {
        entity.Prepare(this);
        Emit(new EntityAddedEvent(entity));
    }

    /// Calls the entity's Destroy, removes every listen it made, ticks included, then emits an
    /// EntityRemovedEvent so everyone who tracks it can forget it. A removed tower can never
    /// stay on the board or keep ticking.
    public void Remove(IEntity entity)
    {
        entity.Destroy(this);
        RemoveAll(entity);
        Emit(new EntityRemovedEvent(entity));
    }

    /// Moves the clock one tick, and gives every tick listener whose turn it is its turn.
    public void Step()
    {
        foreach (var ticker in _joining.Where(ticker => !ticker.Stopped))
        {
            _schedules[ticker.Rate].Join(ticker, Tick);
        }

        _joining.Clear();

        foreach (var rate in TickRates)
        {
            _schedules[rate].Run(Tick);
        }

        Tick++;
    }

    /// Calls back for every TEvent emitted at this exact tile, until the owner leaves.
    ///
    /// How every Listen works. The owner is almost always this, and Remove takes away all of
    /// its listens. Outside code, like Root, can pass itself, and its listens last forever.
    /// Name the event type, because C# cannot guess it from a method name. The callback can
    /// be private, so nobody outside can call it.
    public void Listen<TEvent>(object owner, Tile tile, Action<TEvent> callback) =>
        PinNote(Place.Of(tile), owner, callback);

    /// Calls back for every TEvent emitted on any tile of this chunk, until the owner leaves.
    /// Use chunks for an area. A tower with a 20-tile range needs 9 to 16 chunk notes, instead
    /// of about 1,257 tile notes.
    public void Listen<TEvent>(object owner, Chunk chunk, Action<TEvent> callback) =>
        PinNote(Place.Of(chunk), owner, callback);

    /// Calls back for every TEvent emitted with no place, until the owner leaves. It never
    /// hears an Emit at a tile. If a sticky TEvent was emitted before, the callback gets the
    /// latest one at once, inside this call, so set up your fields before you listen.
    public void Listen<TEvent>(object owner, Action<TEvent> callback)
    {
        bool pinned = PinNote(Place.Global, owner, callback);
        if (pinned && ChannelOf<TEvent>().TryGetSticky(out var sticky))
        {
            callback(sticky);
        }
    }

    /// Calls back on every turn at this rate, from the next tick on, until RemoveListener or
    /// until the owner leaves. ElapsedTicks counts from this call. Listening again at the same
    /// rate does nothing, so a callback can wake its owner without checking first. The
    /// TickRate is a CPU budget, not a game rule. See TickRate.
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

    /// Stops the owner's turns at this rate at once, even in the middle of a tick. This is how
    /// a thing sleeps. Picture 49,000 empty conveyor belts asking "do I have an item?" 64 times
    /// a second, over 3 million pointless questions. Each one calls RemoveListener instead and
    /// costs nothing, until one of its own callbacks, like an item landing on it, listens again.
    /// <seealso href="https://www.factorio.com/blog/post/fff-148">
    /// Factorio Friday Facts #148. "Most entities will 'go to sleep' when they have nothing to
    /// do - consuming zero processing time when asleep."
    /// </seealso>
    public void RemoveListener(object owner, TickRate rate)
    {
        if (_tickers.Remove(new TickKey(owner, rate), out var ticker))
        {
            ticker.Stopped = true;
        }
    }

    /// Tells everyone who listens at this tile, and everyone who listens on its chunk.
    public void Emit<TEvent>(Tile tile, TEvent e)
    {
        if (!_channels.TryGetValue(typeof(TEvent), out var found))
        {
            return;
        }

        var channel = (Channel<TEvent>)found;
        channel.Find(Place.Of(tile))?.Deliver(e);

        // A chunk listener hears every event on any of its tiles, so two steps inside one
        // chunk are two deliveries. A laser tower needs each one, to aim and to let go.
        // TODO: if a mechanic needs "something entered this chunk", like chunk loading or fog
        // of war, add a ChunkEnteredEvent that movers emit only when Position.Chunk changes.
        channel.Find(Place.Of(tile.Chunk))?.Deliver(e);
    }

    /// Tells everyone who listens for TEvent with no place.
    public void Emit<TEvent>(TEvent e)
    {
        if (_channels.TryGetValue(typeof(TEvent), out var found))
        {
            ((Channel<TEvent>)found).Find(Place.Global)?.Deliver(e);
        }
    }

    /// Like the global Emit, but the World also keeps the event, and hands the latest one to
    /// anyone who listens for TEvent later. For state, not news. The sky is day or night all
    /// the time, so a solar panel built at noon must know at once. It also makes join order
    /// stop mattering. Generators answer the grid's sticky PowerGridReadyEvent, whether they
    /// were built before the grid or after.
    public void EmitSticky<TEvent>(TEvent e)
    {
        var channel = ChannelOf<TEvent>();
        channel.Stick(e);
        channel.Find(Place.Global)?.Deliver(e);
    }

    // Removes every listen the owner made, ticks included.
    private void RemoveAll(object owner)
    {
        foreach (var rate in TickRates)
        {
            RemoveListener(owner, rate);
        }

        if (!_notesByOwner.Remove(owner, out var notes))
        {
            return;
        }

        foreach (var note in notes)
        {
            note.Kill();
        }
    }

    private Channel<TEvent> ChannelOf<TEvent>()
    {
        if (_channels.TryGetValue(typeof(TEvent), out var channel)) return (Channel<TEvent>)channel;
        
        channel = new Channel<TEvent>();
        _channels[typeof(TEvent)] = channel;

        return (Channel<TEvent>)channel;
    }

    // Pins a note and remembers it for Remove. False if the owner already pinned the same
    // callback here. That check only looks at the owner's own few notes, never at everyone
    // else at the place.
    private bool PinNote<TEvent>(Place place, object owner, Action<TEvent> callback)
    {
        var notes = ChannelOf<TEvent>().At(place);
        if (!_notesByOwner.TryGetValue(owner, out var owned))
        {
            owned = [];
            _notesByOwner[owner] = owned;
        }

        foreach (var note in owned)
        {
            if (note is Note<TEvent> mine && mine.List == notes && mine.Callback.Equals(callback))
            {
                return false;
            }
        }

        var pinned = new Note<TEvent>(owner, callback, notes);
        notes.Add(pinned);
        owned.Add(pinned);
        return true;
    }
}