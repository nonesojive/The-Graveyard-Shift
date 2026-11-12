using System;

namespace GraveyardShift.Core.Economy
{
    /// <summary>
    /// The three things the portal pays out. Power comes from organic matter (bones and bodies) and buys
    /// minions and the Necromancer's magic; Metal buys tools and equipment; Wood buys building and expansion.
    /// Append only: values are serialized by index.
    /// </summary>
    public enum Resource
    {
        Power = 0,
        Metal = 1,
        Wood = 2,
    }

    /// <summary>What a loot item is: the one body every grave holds, or something buried with it.</summary>
    public enum LootKind
    {
        Remains = 0,
        Goods = 1,
    }

    [Serializable]
    public struct ResourceAmount
    {
        public Resource resource;
        public double amount;

        public ResourceAmount(Resource resource, double amount)
        {
            this.resource = resource;
            this.amount = amount;
        }
    }

    /// <summary>An amount of each resource. Value type, so it can be passed around and summed freely.</summary>
    [Serializable]
    public struct ResourceSet
    {
        public const int Count = 3;

        public double power, metal, wood;

        public ResourceSet(double power, double metal, double wood)
        {
            this.power = power;
            this.metal = metal;
            this.wood = wood;
        }

        public double this[Resource r]
        {
            readonly get => r switch { Resource.Power => power, Resource.Metal => metal, Resource.Wood => wood, _ => 0 };
            set
            {
                switch (r)
                {
                    case Resource.Power: power = value; break;
                    case Resource.Metal: metal = value; break;
                    case Resource.Wood: wood = value; break;
                }
            }
        }

        public readonly bool IsZero => power <= 0 && metal <= 0 && wood <= 0;

        public void Add(Resource r, double amount) => this[r] += amount;

        public static ResourceSet operator +(ResourceSet a, ResourceSet b) =>
            new(a.power + b.power, a.metal + b.metal, a.wood + b.wood);

        /// <summary>"+12 Power  +3 Metal", skipping zeroes.</summary>
        public readonly string ToGainString()
        {
            var parts = new System.Collections.Generic.List<string>(3);
            for (int i = 0; i < Count; i++)
            {
                var r = (Resource)i;
                if (this[r] > 0) parts.Add($"+{NumberFormat.Short(this[r])} {r}");
            }
            return parts.Count == 0 ? "nothing" : string.Join("  ", parts);
        }
    }
}
