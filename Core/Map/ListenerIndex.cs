using System;
using System.Collections.Generic;

namespace Luminology.Core.Map;

/// Every event listener in the World, by event type and place, and by owner. The World sends
/// its event Listen and Emit calls here. The World docs tell how a listen behaves.
internal sealed class ListenerIndex
{
    // The listeners at each key, as a ListenerList of its event type. A key that nobody
    // listens at has no entry.
    private readonly Dictionary<ListenerKey, object> _lists = [];

    // The latest sticky event of each event type.
    private readonly Dictionary<Type, object?> _sticky = [];

    // The listeners of each owner, so RemoveAll can stop them without searching.
    private readonly Dictionary<object, List<Listener>> _byOwner = [];

    public void Listen<TEvent>(object owner, Tile tile, Action<TEvent> callback) =>
        Add(TileKey<TEvent>(tile), owner, callback);

    public void Listen<TEvent>(object owner, Chunk chunk, Action<TEvent> callback) =>
        Add(ChunkKey<TEvent>(chunk), owner, callback);

    public void Listen<TEvent>(object owner, Action<TEvent> callback)
    {
        var added = Add(GlobalKey<TEvent>(), owner, callback);
        if (added && _sticky.TryGetValue(typeof(TEvent), out var sticky))
        {
            callback((TEvent)sticky!);
        }
    }

    public void Emit<TEvent>(Tile tile, TEvent e)
    {
        Find<TEvent>(TileKey<TEvent>(tile))?.Deliver(e);

        // A chunk listener hears every event on any of its tiles, so two steps inside one
        // chunk are two deliveries. A laser tower needs each one, to aim and to let go.
        // TODO: a mechanic can need "something entered this chunk", like chunk loading or fog
        // of war. Then add a ChunkEnteredEvent that mobs emit only when Tile.Chunk changes.
        Find<TEvent>(ChunkKey<TEvent>(tile.Chunk))?.Deliver(e);
    }

    public void Emit<TEvent>(TEvent e) => Find<TEvent>(GlobalKey<TEvent>())?.Deliver(e);

    public void EmitSticky<TEvent>(TEvent e)
    {
        _sticky[typeof(TEvent)] = e;
        Emit(e);
    }

    // Stops every listener of the owner.
    public void RemoveAll(object owner)
    {
        if (!_byOwner.Remove(owner, out var listeners))
        {
            return;
        }

        foreach (var listener in listeners)
        {
            listener.Stop();
        }
    }

    private static ListenerKey TileKey<TEvent>(Tile tile) =>
        new(typeof(TEvent), PlaceKind.Tile, tile.X, tile.Y, tile.Z);

    private static ListenerKey ChunkKey<TEvent>(Chunk chunk) =>
        new(typeof(TEvent), PlaceKind.Chunk, chunk.X, chunk.Y, chunk.Z);

    private static ListenerKey GlobalKey<TEvent>() =>
        new(typeof(TEvent), PlaceKind.Global, 0, 0, 0);

    // The listeners at this key, or null if nobody listens there.
    private ListenerList<TEvent>? Find<TEvent>(ListenerKey key) =>
        (ListenerList<TEvent>?)_lists.GetValueOrDefault(key);

    // The listeners at this key, made if this is the first listen there. An empty list drops
    // itself, so the index does not keep every key that anyone ever listened at.
    private ListenerList<TEvent> ListAt<TEvent>(ListenerKey key)
    {
        if (Find<TEvent>(key) is { } list)
        {
            return list;
        }

        var made = new ListenerList<TEvent>(forget: () => _lists.Remove(key));
        _lists[key] = made;
        return made;
    }

    // Adds a listener and remembers it for RemoveAll. False if the owner already listens with
    // the same callback here. That check only looks at the owner's own few listeners, never at
    // everyone else at the key.
    private bool Add<TEvent>(ListenerKey key, object owner, Action<TEvent> callback)
    {
        var list = ListAt<TEvent>(key);
        if (!_byOwner.TryGetValue(owner, out var owned))
        {
            owned = [];
            _byOwner[owner] = owned;
        }

        foreach (var listener in owned)
        {
            var same = listener is Listener<TEvent> mine
                && mine.List == list
                && mine.Callback.Equals(callback);
            if (same)
            {
                return false;
            }
        }

        var added = new Listener<TEvent>(callback, list);
        list.Add(added);
        owned.Add(added);
        return true;
    }

    // Where a list of listeners is kept, by event type and place. The place is a tile, a
    // chunk, or nowhere, for global events.
    private readonly record struct ListenerKey(Type Event, PlaceKind Kind, int X, int Y, int Z);

    private enum PlaceKind
    {
        Tile,
        Chunk,
        Global,
    }
}
