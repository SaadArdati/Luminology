using System;
using Luminology.Core.Map;

namespace Luminology.Core.Physics;

/// Where a world object or a mob is solid inside its tile. Beam.Trace tests a beam against it
/// exactly, with whole numbers only.
public abstract class Geometry
{
    // Only the kinds below can exist, so Beam.Trace always knows how to test a geometry.
    private Geometry()
    {
    }

    /// A box with its sides along the axes, inside its tile. Use it for a full block, a half
    /// slab, a short building or the hitbox of an enemy. Something taller than a tile puts
    /// one box on each tile that it fills.
    public sealed class Box : Geometry
    {
        /// The whole tile cube.
        public static readonly Box Full = new(
            new Point(0, 0, 0),
            new Point(Point.PerTile, Point.PerTile, Point.PerTile));

        /// Min and Max are offsets from the low corner of the tile, from 0 to Point.PerTile.
        public Box(Point min, Point max)
        {
            if (!Fits(min.X, max.X) || !Fits(min.Y, max.Y) || !Fits(min.Z, max.Z))
            {
                throw new ArgumentException(
                    $"A box needs 0 <= Min < Max <= {Point.PerTile} on each axis. " +
                    $"It got Min {min} and Max {max}.");
            }

            Min = min;
            Max = max;
        }

        public Point Min { get; }

        public Point Max { get; }

        private static bool Fits(long min, long max) =>
            min >= 0 && min < max && max <= Point.PerTile;
    }

    public sealed class Pane : Geometry
    {
        /// How far a corner or an edge can reach from the low corner of the tile, 16 tiles.
        /// It keeps the exact math of Beam.Trace inside an Int128.
        public const long MaxReach = 16 * Point.PerTile;

        public Pane(Point corner, Point edgeA, Point edgeB)
        {
            CheckReach(corner, nameof(corner));
            CheckReach(edgeA, nameof(edgeA));
            CheckReach(edgeB, nameof(edgeB));

            // Each part is below 2^41, so a long holds it.
            var x = edgeA.Y * edgeB.Z - edgeA.Z * edgeB.Y;
            var y = edgeA.Z * edgeB.X - edgeA.X * edgeB.Z;
            var z = edgeA.X * edgeB.Y - edgeA.Y * edgeB.X;
            if (x == 0 && y == 0 && z == 0)
            {
                throw new ArgumentException(
                    "The edges of a panel cannot be zero or parallel. " +
                    $"It got {edgeA} and {edgeB}.");
            }

            Corner = corner;
            EdgeA = edgeA;
            EdgeB = edgeB;
            Normal = Direction.Fit(x, y, z);
        }

        public Point Corner { get; }

        public Point EdgeA { get; }

        public Point EdgeB { get; }

        /// The way the panel faces, EdgeA × EdgeB, cut down to 30 bits. Beam.Trace finds the
        /// plane with it. The cut tilts the plane by less than 2^-28 radians, which moves it
        /// less than 1/50 of a unit within MaxReach. In return, two panel hits compare inside an
        /// Int128.
        public Direction Normal { get; }

        private static void CheckReach(Point point, string name)
        {
            if (!IsWithinReach(point.X) || !IsWithinReach(point.Y) || !IsWithinReach(point.Z))
            {
                throw new ArgumentOutOfRangeException(
                    name, point, $"A panel reaches at most {MaxReach} units on each axis.");
            }
        }

        // Compares both ends, because Math.Abs(long.MinValue) overflows.
        private static bool IsWithinReach(long value) => value is >= -MaxReach and <= MaxReach;
    }
}
