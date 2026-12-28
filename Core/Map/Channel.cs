using System;
using System.Collections.Generic;

namespace Luminology.Core.Map;

/// One note on the board: who pinned it, and whether it still counts. The World keeps every
/// note of an owner, so Remove can kill them all without searching the board.
internal abstract class Note(object owner)
{
    public object Owner => owner;

    public bool Dead { get; protected set; }

    public abstract void Kill();
}

/// A note for one event type, with its callback and the list it sits in.
internal sealed class Note<TEvent>(object owner, Action<TEvent> callback, Notes<TEvent> list)
    : Note(owner)
{
    public Action<TEvent> Callback => callback;

    public Notes<TEvent> List => list;

    public override void Kill()
    {
        if (Dead)
        {
            return;
        }

        Dead = true;
        list.NoteDied();
    }
}

/// All notes for one event type at one place, in the order they were pinned.
///
/// THE TRICK
///
/// Removing a note from the middle of a list means finding it first, and a busy place can
/// hold thousands. So a removed note is only marked Dead. Delivery skips dead notes, and once
/// more than half the list is dead, one pass throws them all out. Each note is thrown out
/// once, so removal costs the same no matter how crowded the place is.
///
/// Delivery walks the list by index and never copies it. A note pinned during a delivery
/// waits for the next event, and the list is never compacted in the middle of a delivery.
internal sealed class Notes<TEvent>(Channel<TEvent> channel, Place place)
{
    private readonly List<Note<TEvent>> _items = [];
    private int _dead;
    private int _delivering;

    public void Add(Note<TEvent> note) => _items.Add(note);

    public void Deliver(TEvent e)
    {
        _delivering++;
        try
        {
            var count = _items.Count;
            for (var i = 0; i < count; i++)
            {
                var note = _items[i];
                if (!note.Dead)
                {
                    note.Callback(e);
                }
            }
        }
        finally
        {
            _delivering--;
        }

        CompactIfMostlyDead();
    }

    public void NoteDied()
    {
        _dead++;
        CompactIfMostlyDead();
    }

    private void CompactIfMostlyDead()
    {
        if (_delivering > 0 || _dead * 2 <= _items.Count)
        {
            return;
        }

        _items.RemoveAll(note => note.Dead);
        _dead = 0;
        if (_items.Count == 0)
        {
            channel.Forget(place, this);
        }
    }
}

/// The notes for one event type, by place. It also keeps the latest sticky event of its type.
/// Only World uses it.
internal sealed class Channel<TEvent>
{
    // Used only for lookups, never for loops.
    private readonly Dictionary<Place, Notes<TEvent>> _places = [];

    private TEvent _sticky = default!;
    private bool _hasSticky;

    /// The notes at this place, or null if nobody listens there.
    public Notes<TEvent>? Find(Place place) => _places.GetValueOrDefault(place);

    /// The notes at this place, made if this is the first listen there.
    public Notes<TEvent> At(Place place)
    {
        if (_places.TryGetValue(place, out var notes)) return notes;
        
        notes = new Notes<TEvent>(this, place);
        _places[place] = notes;

        return notes;
    }

    /// Drops an empty place, so the board does not keep every place anyone ever listened at.
    public void Forget(Place place, Notes<TEvent> notes)
    {
        if (Find(place) == notes)
        {
            _places.Remove(place);
        }
    }

    /// Keeps this event as the latest sticky one, for listeners who come later.
    public void Stick(TEvent e)
    {
        _sticky = e;
        _hasSticky = true;
    }

    /// The latest sticky event. False if none was ever emitted.
    public bool TryGetSticky(out TEvent e)
    {
        e = _sticky;
        return _hasSticky;
    }
}