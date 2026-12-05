using System;

namespace GraveyardShift.Core.Powers
{
    /// <summary>
    /// The mana pool the powers spend (piece 2, the powers made real). Plain C#: a current amount held between 0 and
    /// <see cref="Max"/> (StatId.ManaMax). It is full at nightfall, regenerates at StatId.ManaRegen a second while the
    /// night runs, and gains StatId.ManaPerDeposit for every item the portal takes. Nothing here reads the stat sheet:
    /// the session keeps <see cref="Max"/> in step with it and the night controller feeds the regen rate.
    /// </summary>
    public sealed class ManaPool
    {
        float _max = 100f, _current = 100f;

        public float Current => _current;
        public float Max => _max;

        /// <summary>Sets the ceiling. A lower ceiling pulls the current amount down to it; a higher one leaves it alone.</summary>
        public void SetMax(float max)
        {
            _max = Math.Max(0f, max);
            if (_current > _max) _current = _max;
        }

        public bool CanAfford(float cost) => cost <= _current + 1e-4f;

        /// <summary>Spends the cost if the pool holds it. False, and nothing spent, if it is short.</summary>
        public bool TrySpend(float cost)
        {
            if (cost < 0f || !CanAfford(cost)) return false;
            _current = Math.Max(0f, _current - cost);
            return true;
        }

        /// <summary>Adds mana, never past <see cref="Max"/>. A negative amount does nothing.</summary>
        public void Gain(float amount)
        {
            if (amount <= 0f) return;
            _current = Math.Min(_max, _current + amount);
        }

        public void Refill() => _current = _max;

        /// <summary>Regenerates for one frame at the given rate (mana a second).</summary>
        public void Tick(float dt, float regenPerSecond)
        {
            if (dt <= 0f || regenPerSecond <= 0f) return;
            Gain(regenPerSecond * dt);
        }
    }
}
