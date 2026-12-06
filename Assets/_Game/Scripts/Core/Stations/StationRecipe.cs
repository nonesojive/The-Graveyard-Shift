using GraveyardShift.Core.Orders;

namespace GraveyardShift.Core.Stations
{
    /// <summary>How a station's jobs advance: by the clock on their own, or only while a minion or the player works them.</summary>
    public enum StationMode { Timed, Worked }

    /// <summary>
    /// One thing a station takes in. The station counts its stock in units and holds at most
    /// <see cref="capacity"/> of them; one job uses <see cref="perJob"/> units. One item of the material is worth
    /// <see cref="unitsPerMaterialUnit"/> units per material unit (1, except charcoal at the smelter: 2).
    /// </summary>
    public readonly struct StationInput
    {
        public readonly MaterialKind material;
        public readonly int capacity;
        public readonly int perJob;
        public readonly int unitsPerMaterialUnit;

        public StationInput(MaterialKind material, int capacity, int perJob, int unitsPerMaterialUnit = 1)
        {
            this.material = material;
            this.capacity = capacity;
            this.perJob = perJob;
            this.unitsPerMaterialUnit = unitsPerMaterialUnit;
        }
    }

    /// <summary>A station's rules as data: what goes in, what comes out, how long a job takes and how many run at once.</summary>
    public sealed class StationRecipe
    {
        public readonly string id;
        public readonly StationMode mode;
        public readonly StationInput[] inputs;
        public readonly MaterialKind output;
        public readonly float jobSeconds;
        public readonly int maxSlots;

        public StationRecipe(string id, StationMode mode, StationInput[] inputs, MaterialKind output, float jobSeconds, int maxSlots)
        {
            this.id = id;
            this.mode = mode;
            this.inputs = inputs;
            this.output = output;
            this.jobSeconds = jobSeconds;
            this.maxSlots = maxSlots;
        }
    }
}
