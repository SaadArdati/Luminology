using System.Collections.Generic;
using Luminology.Core;
using Luminology.Core.Things;
using Luminology.Core.Ticking;
using Luminology.Game.Events;

namespace Luminology.Game.Power;

/// Shares the power of all producers among the consumers. It never goes looking for them.
/// They report to it, and it forgets them when the World removes them.
///
/// - Producers report their output, and again when it changes. The grid keeps the total in
///   Supply, so a generator never has to tick.
/// - Consumers report their demand.
/// - Each tick, the grid powers consumers in the order they first reported, while the supply
///   lasts. A consumer whose power changes hears a PowerChangedEvent on its tile.
///
/// Nothing stores power yet, so unused power is lost.
public sealed class PowerGrid : ISystem
{
    // The latest output of each producer. Used only for lookups. Supply is their total.
    private readonly Dictionary<WorldObject, Rate> _outputs = [];

    // In the order they first reported, so power always goes out in the same order.
    private readonly List<PowerDemandEvent> _consumers = [];

    // Used only for lookups, never for loops.
    private readonly HashSet<WorldObject> _powered = [];

    private World _world = null!;

    public Rate Supply { get; private set; }

    public void Prepare(World world)
    {
        _world = world;
        _world.Listen<PowerOutputEvent>(this, OnOutput);
        _world.Listen<PowerDemandEvent>(this, OnDemand);
        _world.Listen<WorldObjectRemovedEvent>(this, OnWorldObjectRemoved);
        _world.Listen(this, TickRate.EveryTick, OnTick);

        // Last, so the listens above already catch the answers.
        _world.EmitSticky(new PowerGridReadyEvent());
    }

    private void OnOutput(PowerOutputEvent e)
    {
        Supply -= _outputs.GetValueOrDefault(e.Producer, Rate.Zero);
        Supply += e.Output;
        _outputs[e.Producer] = e.Output;
    }

    private void OnDemand(PowerDemandEvent e)
    {
        var index = _consumers.FindIndex(known => known.Consumer == e.Consumer);
        if (index >= 0)
        {
            _consumers[index] = e;
        }
        else
        {
            _consumers.Add(e);
        }
    }

    private void OnWorldObjectRemoved(WorldObjectRemovedEvent e)
    {
        if (_outputs.Remove(e.WorldObject, out var output))
        {
            Supply -= output;
        }

        _consumers.RemoveAll(consumer => consumer.Consumer == e.WorldObject);
        _powered.Remove(e.WorldObject);
    }

    private void OnTick(TickEvent tick)
    {
        var unused = Supply;

        // An index loop, so a consumer can report again or leave while it hears about its
        // power. A consumer that moves up into the place of one that left waits one tick.
        for (var i = 0; i < _consumers.Count; i++)
        {
            var consumer = _consumers[i];
            var hasPower = consumer.Demand <= unused;
            if (hasPower)
            {
                unused -= consumer.Demand;
            }

            SetPowered(consumer, hasPower);
        }
    }

    // Tells a consumer only when its power actually changes. What it does about it is its
    // own business.
    private void SetPowered(PowerDemandEvent consumer, bool hasPower)
    {
        var changed = hasPower
            ? _powered.Add(consumer.Consumer)
            : _powered.Remove(consumer.Consumer);
        if (changed)
        {
            _world.Emit(consumer.Consumer.Tile, new PowerChangedEvent(consumer.Consumer, hasPower));
        }
    }
}
