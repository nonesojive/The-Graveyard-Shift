using System;

namespace GraveyardShift.Core.Economy
{
    /// <summary>
    /// Power, Metal and Wood held by the player. Doubles so incremental numbers can run away.
    /// Tracks lifetime and this-night earnings per resource (the shift report and the win condition).
    /// </summary>
    public sealed class Wallet
    {
        ResourceSet _current, _lifetime, _night;

        public event Action Changed;

        public double Get(Resource r) => _current[r];
        public double LifetimeEarned(Resource r) => _lifetime[r];
        public ResourceSet Current => _current;
        public ResourceSet EarnedThisNight => _night;

        public void Add(Resource r, double amount)
        {
            if (amount <= 0) return;
            _current.Add(r, amount);
            _lifetime.Add(r, amount);
            _night.Add(r, amount);
            Changed?.Invoke();
        }

        public void Add(in ResourceSet amounts)
        {
            for (int i = 0; i < ResourceSet.Count; i++) Add((Resource)i, amounts[(Resource)i]);
        }

        public bool CanAfford(Resource r, double cost) => _current[r] >= cost;

        public bool TrySpend(Resource r, double cost)
        {
            if (cost < 0 || _current[r] < cost) return false;
            _current[r] -= cost;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Loads a saved run: what is held and what was ever earned; this night's earnings start at zero. Raises Changed once.</summary>
        public void Restore(in ResourceSet current, in ResourceSet lifetime)
        {
            _current = current;
            _lifetime = lifetime;
            _night = default;
            Changed?.Invoke();
        }

        /// <summary>Zeroes what is held, what was ever earned and this night's earnings (Your Apprenticeship's price: Night 0's haul is spent and the run's earnings start from zero). Raises Changed once.</summary>
        public void ResetAll()
        {
            _current = default;
            _lifetime = default;
            _night = default;
            Changed?.Invoke();
        }

        public void BeginNight()
        {
            _night = default;
            Changed?.Invoke();
        }
    }
}
