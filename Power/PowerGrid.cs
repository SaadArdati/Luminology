using System.Collections.Generic;
using Luminology.Core;
using Luminology.Core.Ticking;
using Luminology.Events;

namespace Luminology.Power;

/// HOW THE GRID WORKS
///
/// It never goes looking for producers or consumers. They report to it.
///
/// - In Prepare, the grid emits a sticky PowerGridReadyEvent. Sticky means everyone hears
///   it, whether they joined before the grid or after.
/// - Every producer answers with a PowerOutputEvent, and again whenever its output changes.
///   The grid keeps the running total in Supply, so it never asks every producer on every
///   tick, and a generator never has to tick at all.
/// - Every consumer answers with a PowerDemandEvent that names its tile.
/// - Each tick, the grid adds Supply to EnergyProduced, then powers consumers in the order
///   they first reported, while the supply lasts. When a consumer gains or loses power, the
///   grid emits a PowerChangedEvent on that consumer's tile, so only that tile hears it.
/// - When the World removes a producer or a consumer, the grid hears EntityRemovedEvent
///   and forgets it. Nobody has to remember to report zero on the way out.
///
/// Nothing stores power yet, so unused power is lost.
public sealed class PowerGrid : IEntity
{
    // The latest output of each producer. Used only for lookups. Supply is their total.
    private readonly Dictionary<IEntity, Rate> _outputs = [];

    // In the order they first reported, so power always goes out in the same order.
    private readonly List<PowerDemandEvent> _consumers = [];

    // Used only for lookups, never for loops.
    private readonly HashSet<IEntity> _powered = [];

    private World _world = null!;

    public Rate Supply { get; private set; }
    public Rate Demand { get; private set; }

    // The exact total of all energy produced, in joules.
    public Amount EnergyProduced { get; private set; }

    public bool IsPowered(IEntity consumer) => _powered.Contains(consumer);

    public void Prepare(World world)
    {
        _world = world;
        _world.Listen<PowerOutputEvent>(this, OnOutput);
        _world.Listen<PowerDemandEvent>(this, OnDemand);
        _world.Listen<EntityRemovedEvent>(this, OnEntityRemoved);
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
        // var consumer = new Consumer(e.Consumer, e.Tile, e.Demand);
        var index = _consumers.FindIndex(known => known.Entity == e.Entity);
        if (index >= 0)
        {
            _consumers[index] = e;
        }
        else
        {
            _consumers.Add(e);
        }
    }

    private void OnEntityRemoved(EntityRemovedEvent e)
    {
        if (_outputs.Remove(e.Entity, out var output))
        {
            Supply -= output;
        }

        _consumers.RemoveAll(consumer => consumer.Entity == e.Entity);
        _powered.Remove(e.Entity);
    }

    private void OnTick(TickEvent tick)
    {
        EnergyProduced += Supply.Over(tick.ElapsedTicks);

        Demand = Rate.Zero;
        var unused = Supply;

        // An index loop, so a reaction can report or leave without breaking the loop.
        foreach (var consumer in _consumers)
        {
            Demand += consumer.Demand;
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
            ? _powered.Add(consumer.Entity)
            : _powered.Remove(consumer.Entity);
        if (changed)
        {
            _world.Emit(consumer.Tile, new PowerChangedEvent(consumer.Entity, hasPower));
        }
    }
}