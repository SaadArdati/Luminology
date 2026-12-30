using System;
using System.Collections.Generic;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Core.Ticking;

namespace Luminology.Core;

/// WHAT THE WORLD IS
///
/// Where everything lives. It has a seed, so the same seed always grows the same world, and
/// a clock that moves one tick every time Root calls Step. Things are added and removed here.
///
/// It is also a giant notice board. Anything can listen for "tell me when THIS happens HERE",
/// where HERE is a tile, a chunk, or nowhere in particular. Anything can shout "THIS just
/// happened HERE", and the World calls the right listeners. Even ticks are listens, like
/// "give me a turn every second".
///
/// It knows nothing about the game. A StepEvent is just a type that game code made up.
/// Tomorrow someone adds explosions and gossiping villagers, and the World does not change a
/// single line.
///
/// The map is a 3D grid of tiles. World objects, like walls and towers, stand still on it.
/// Mobs, like enemies and the player, move on it. Beams trace through both, and game code
/// decides what each one is made of, through its Material. Systems, like the weather, have no
/// place on the map.
///
/// AN EXAMPLE
///
/// - A pressure plate listens on its own tile, "tell me about StepEvent".
/// - A walker listens for a turn every tick. When it moves onto a new tile, it shouts
///   Emit(tile, new StepEvent(...)).
/// - The World finds the plate's listener on that tile, and the plate clicks.
///
/// FAST AND DETERMINISTIC
///
/// - Every Listen, Emit and Remove is a lookup or two, however many things and event types
///   exist.
/// - Listeners run in the order they started listening, and tickers in the order they
///   joined.
/// - The dictionaries are only used for lookups, never for loops.
///
/// Each method below explains its own part. Three helpers do the work. ListenerIndex keeps
/// the event listeners, TickerIndex keeps the tick listeners, and SolidIndex keeps the map.
///
/// <summary>
/// Where everything lives. It keeps the seed and the clock, the systems, and the world objects
/// and mobs on the map. It is also a notice board for events at places, global events and
/// ticks. See the notes above.
/// </summary>
public sealed class World
{
    /// Ticks in one second of sim time. Changing it changes the results, so it is a constant.
    public const int TicksPerSecond = 64;

    private readonly ListenerIndex _listeners = new();
    private readonly TickerIndex _tickers = new();

    // Seeds every random choice, so the same seed always gives the same world.
    public required int Seed { get; init; }

    // Every world object on the map, under its Tile. Beam.Trace reads it.
    internal SolidIndex WorldObjects { get; } = new();

    // Every mob on the map, under the tile of its middle. Beam.Trace reads it.
    internal SolidIndex Mobs { get; } = new();

    // The next Mob.Serial.
    private long _nextSerial;

    public ulong Tick { get; private set; }

    /// A random stream of its own for one system, like "weather". The same seed and name always
    /// give the same numbers. Use a different name for every stream.
    public SimRandom CreateRandom(string stream) => new(Seed, stream);

    /// Calls the system's Prepare, and that is all. The system sets itself up there, and does
    /// everything after that through listens.
    public void Add(ISystem system) => system.Prepare(this);

    /// Puts the world object on the map at its Tile, calls its Prepare, then emits a
    /// WorldObjectAddedEvent. It throws if the world object is in a World already.
    public void Add(WorldObject worldObject)
    {
        WorldObjects.Add(worldObject, worldObject.Tile);
        worldObject.World = this;
        worldObject.Prepare(this);
        Emit(new WorldObjectAddedEvent(worldObject));
    }

    /// Puts the mob on the map at its Position, calls its Prepare, then emits a MobAddedEvent.
    /// It throws if the mob is in a World already.
    public void Add(Mob mob)
    {
        Mobs.Add(mob, mob.Center.Tile);
        mob.World = this;
        mob.Serial = _nextSerial++;
        mob.Prepare(this);
        Emit(new MobAddedEvent(mob));
    }

    /// Calls the world object's Destroy, removes every listen it made, ticks included, and
    /// takes it off the map. Then it emits a WorldObjectRemovedEvent so everyone who tracks it
    /// can forget it. A removed tower can never stay on the board or keep ticking.
    public void Remove(WorldObject worldObject)
    {
        RemoveSolid(worldObject);
        Emit(new WorldObjectRemovedEvent(worldObject));
    }

    /// Like Remove for a world object, but it emits a MobRemovedEvent.
    public void Remove(Mob mob)
    {
        RemoveSolid(mob);
        Emit(new MobRemovedEvent(mob));
    }

    /// The world objects on a tile, newest first.
    public IEnumerable<WorldObject> WorldObjectsAt(Tile tile)
    {
        for (var solid = WorldObjects.NewestAt(tile); solid is not null; solid = solid.Older)
        {
            yield return (WorldObject)solid;
        }
    }

    /// True if a world object on the tile stops mobs. See WorldObject.IsObstacle.
    public bool IsBlocked(Tile tile)
    {
        for (var solid = WorldObjects.NewestAt(tile); solid is not null; solid = solid.Older)
        {
            if (((WorldObject)solid).IsObstacle)
            {
                return true;
            }
        }

        return false;
    }

    /// Moves the clock one tick, and gives every tick listener whose turn it is its turn.
    public void Step()
    {
        _tickers.Run(Tick);
        Tick++;
    }

    /// Calls back for every TEvent emitted at this exact tile, until the owner leaves.
    ///
    /// How every Listen works. The owner is almost always this, and Remove takes away all of
    /// its listens. Outside code, like Root, can pass itself, and its listens last forever.
    /// Name the event type, because C# cannot guess it from a method name. The callback can
    /// be private, so nobody outside can call it.
    public void Listen<TEvent>(object owner, Tile tile, Action<TEvent> callback) =>
        _listeners.Listen(owner, tile, callback);

    /// Calls back for every TEvent emitted on any tile of this chunk, until the owner leaves.
    /// Use chunks for an area. A tower with a 20-tile range needs 27 to 64 chunk listeners,
    /// instead of about 33,500 tile listeners.
    public void Listen<TEvent>(object owner, Chunk chunk, Action<TEvent> callback) =>
        _listeners.Listen(owner, chunk, callback);

    /// Calls back for every TEvent emitted with no place, until the owner leaves. It never
    /// hears an Emit at a tile. If a sticky TEvent was emitted before, the callback gets the
    /// latest one at once, inside this call. So set up your fields before you listen.
    public void Listen<TEvent>(object owner, Action<TEvent> callback) =>
        _listeners.Listen(owner, callback);

    /// Calls back on every turn at this rate, from the next tick on, until RemoveListener or
    /// until the owner leaves. ElapsedTicks counts from this call. Listening again at the same
    /// rate does nothing, so a callback can wake its owner without checking first. The
    /// TickRate is a CPU budget, not a game rule. See TickRate.
    public void Listen(object owner, TickRate rate, Action<TickEvent> callback) =>
        _tickers.Listen(owner, rate, callback);

    /// Stops the owner's turns at this rate at once, even in the middle of a tick. This is how
    /// a thing sleeps. Picture 49,000 empty conveyor belts asking "do I have an item?" 64 times
    /// a second, over 3 million pointless questions. Each one calls RemoveListener instead and
    /// costs nothing, until one of its own callbacks, like an item landing on it, listens again.
    /// <seealso href="https://www.factorio.com/blog/post/fff-148">
    /// Factorio Friday Facts #148. "Most entities will 'go to sleep' when they have nothing to
    /// do - consuming zero processing time when asleep."
    /// </seealso>
    public void RemoveListener(object owner, TickRate rate) => _tickers.Remove(owner, rate);

    /// Tells everyone who listens at this tile, and everyone who listens on its chunk.
    public void Emit<TEvent>(Tile tile, TEvent e) => _listeners.Emit(tile, e);

    /// Tells everyone who listens for TEvent with no place.
    public void Emit<TEvent>(TEvent e) => _listeners.Emit(e);

    /// Like the global Emit, but the World also keeps the event, and hands the latest one to
    /// anyone who listens for TEvent later. For state, not news. The sky is day or night all
    /// the time, so a solar panel built at noon must know at once. It also makes join order
    /// stop mattering. Generators answer the grid's sticky PowerGridReadyEvent, whether they
    /// were built before the grid or after.
    public void EmitSticky<TEvent>(TEvent e) => _listeners.EmitSticky(e);

    private void RemoveSolid(Solid solid)
    {
        solid.Destroy(this);
        _tickers.RemoveAll(solid);
        _listeners.RemoveAll(solid);
        solid.Index?.Remove(solid);
        solid.World = null;
    }
}
