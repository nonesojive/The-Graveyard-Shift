using System;

namespace GraveyardShift.Core.Stamina
{
    /// <summary>
    /// The player's stamina (owner, playtest 2026-11-21; spec 2026-11-21-stamina-design). Plain C#: sprinting spends
    /// <see cref="SprintPerSecond"/> a second, every blow <see cref="BlowCost"/>, both times the cost multiplier
    /// (StatId.StaminaCost). It refills at the regen rate once nothing has spent for <see cref="RestDelay"/>.
    /// Reaching 0 exhausts: no sprint and slower strokes until it is back to 30% of max. Work never stops. While
    /// exhausted, blows and sprinting cost nothing and the refill runs with no rest delay (controller ruling, Task 2
    /// fix); from 30% the normal rules resume. "Since last spend" means since the last SpendBlow/SpendSprint call that
    /// actually spent.
    /// </summary>
    public sealed class StaminaCore
    {
        public const float RestDelay = 0.75f;
        public const float ExhaustedRecover = 0.3f;
        public const float ExhaustedStrokeFactor = 0.6f;
        public const float BlowCost = 4f;
        public const float SprintPerSecond = 20f;
        /// <summary>Smallest cost multiplier SetLimits accepts (a zero or negative one would make work free).</summary>
        public const float MinCostMultiplier = 0.01f;

        float _max = 100f, _cost = 1f, _regen = 25f, _current = 100f, _sinceSpend = RestDelay;
        bool _exhausted;

        public float Current => _current;
        public float Max => _max;
        public bool Exhausted => _exhausted;
        public bool CanSprint => !_exhausted && _current > 0f;
        public float StrokeFactor => _exhausted ? ExhaustedStrokeFactor : 1f;

        public void SetLimits(float max, float costMultiplier, float regenPerSecond)
        {
            _max = Math.Max(1f, max);
            _cost = Math.Max(MinCostMultiplier, costMultiplier);
            _regen = Math.Max(0f, regenPerSecond);
            if (_current > _max) _current = _max;
        }

        /// <summary>Takes on another core's whole state (the progression sim tries a dig on a copy before doing it).</summary>
        public void CopyFrom(StaminaCore other)
        {
            _max = other._max; _cost = other._cost; _regen = other._regen; _current = other._current;
            _sinceSpend = other._sinceSpend; _exhausted = other._exhausted;
        }

        public void Refill()
        {
            _current = _max;
            _exhausted = false;
            _sinceSpend = RestDelay;
        }

        public void SpendBlow() => Spend(BlowCost * _cost);

        public void SpendSprint(float dt)
        {
            if (dt <= 0f) return;
            Spend(SprintPerSecond * _cost * dt);
        }

        void Spend(float amount)
        {
            // Exhausted (controller ruling, Task 2 fix): spending is free and does not restart the rest delay, so
            // nonstop swinging at 60% still refills to 30% instead of staying exhausted forever.
            if (amount <= 0f || _exhausted) return;
            _current -= amount;
            _sinceSpend = 0f;
            if (_current <= 0f) { _current = 0f; _exhausted = true; }
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            _sinceSpend += dt;
            if (_exhausted)
            {
                // No rest delay while exhausted: refill from the first tick; normal rules resume at 30%.
                _current = Math.Min(_max, _current + _regen * dt);
                if (_current >= ExhaustedRecover * _max) _exhausted = false;
                return;
            }
            if (_sinceSpend > RestDelay)
            {
                // Only the time past the rest delay refills.
                float regenTime = Math.Min(dt, _sinceSpend - RestDelay);
                _current = Math.Min(_max, _current + _regen * regenTime);
            }
        }
    }
}
