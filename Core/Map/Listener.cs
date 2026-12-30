using System;
using System.Collections.Generic;

namespace Luminology.Core.Map;

/// A listen that an owner made, for any event type. ListenerIndex keeps every listener of an
/// owner, so Remove can stop them all without searching.
internal abstract class Listener
{
    public abstract void Stop();
}

/// A listen for one event type, with its callback and the list it sits in.
internal sealed class Listener<TEvent>(Action<TEvent> callback, ListenerList<TEvent> list)
    : Listener
{
    public Action<TEvent> Callback => callback;

    public ListenerList<TEvent> List => list;

    /// True after Stop. Delivery skips a stopped listener.
    public bool Stopped { get; private set; }

    public override void Stop()
    {
        if (Stopped)
        {
            return;
        }

        Stopped = true;
        list.ListenerStopped();
    }
}

/// All listeners for one event type at one place, in the order they started listening.
///
/// THE TRICK
///
/// Removing a listener from the middle of a list means finding it first, and a busy place can
/// hold thousands. So a stopped listener is only marked Stopped. Delivery skips it, and once
/// more than half the list has stopped, one pass throws them all out. Each listener is thrown
/// out once, so removal costs the same no matter how crowded the place is.
///
/// Delivery walks the list by index and never copies it. A listener that starts during a
/// delivery waits for the next event, and the list is never compacted in the middle of a
/// delivery.
///
/// When the last listener goes, the list calls forget, and ListenerIndex drops it.
internal sealed class ListenerList<TEvent>(Action forget)
{
    private readonly List<Listener<TEvent>> _items = [];
    private int _stopped;
    private int _delivering;

    public void Add(Listener<TEvent> listener) => _items.Add(listener);

    public void Deliver(TEvent e)
    {
        _delivering++;
        try
        {
            var count = _items.Count;
            for (var i = 0; i < count; i++)
            {
                var listener = _items[i];
                if (!listener.Stopped)
                {
                    listener.Callback(e);
                }
            }
        }
        finally
        {
            _delivering--;
        }

        CompactIfMostlyStopped();
    }

    public void ListenerStopped()
    {
        _stopped++;
        CompactIfMostlyStopped();
    }

    private void CompactIfMostlyStopped()
    {
        if (_delivering > 0 || _stopped * 2 <= _items.Count)
        {
            return;
        }

        _items.RemoveAll(listener => listener.Stopped);
        _stopped = 0;
        if (_items.Count == 0)
        {
            forget();
        }
    }
}
