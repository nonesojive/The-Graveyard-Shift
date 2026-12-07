using System;

namespace GraveyardShift.Core.Carts
{
    public enum CartState { Waiting, Outbound, Tipping, Returning }

    /// <summary>
    /// One ghost minecart's rules (plain C#). It waits at its stop and takes loot by slots. It leaves when full, when
    /// an item is refused (<see cref="DepartNow"/>), or <see cref="PartLoadWait"/> seconds after the last load of a
    /// part load. It then runs the track at <see cref="Speed"/>, tips for <see cref="TipSeconds"/> at the far end
    /// (raising <see cref="TakeTipped"/>), and runs back. An empty cart always takes its first item, however big, like
    /// the carry rule. Time left over in a tick carries into the next state (at most one change per state per tick).
    /// Nothing moves while not running. Nothing allocates in Tick.
    /// </summary>
    public sealed class CartCore
    {
        /// <summary>Seconds a part load waits after its last item before leaving.</summary>
        public const float PartLoadWait = 20f;

        /// <summary>Seconds spent tipping at the far end.</summary>
        public const float TipSeconds = 1.0f;

        readonly float _length;
        float _sinceLoad;
        float _tipTimer;
        bool _tipped;

        public CartCore(float trackLength)
        {
            _length = Math.Max(0f, trackLength);
        }

        public CartState State { get; private set; } = CartState.Waiting;
        public int UsedSlots { get; private set; }
        public int Capacity { get; set; } = 12;
        public float Speed { get; set; } = 6f;

        /// <summary>Metres along the track from the stop.</summary>
        public float Position { get; private set; }

        /// <summary>Set when an item was refused; the cart leaves on its next running tick.</summary>
        public bool DepartNow { get; private set; }

        public float TrackLength => _length;

        /// <summary>Puts an item of <paramref name="slots"/> in. Only while waiting; refuses (and sends the cart off) when it does not fit.</summary>
        public bool TryLoad(int slots)
        {
            if (State != CartState.Waiting) return false;
            if (slots < 0) slots = 0;
            if (UsedSlots > 0 && UsedSlots + slots > Capacity)
            {
                DepartNow = true;
                return false;
            }
            UsedSlots += slots;
            _sinceLoad = 0f;
            return true;
        }

        /// <summary>True once per tip, then clears.</summary>
        public bool TakeTipped()
        {
            bool t = _tipped;
            _tipped = false;
            return t;
        }

        public void ResetToStop()
        {
            State = CartState.Waiting;
            Position = 0f;
            UsedSlots = 0;
            DepartNow = false;
            _sinceLoad = 0f;
            _tipTimer = 0f;
            _tipped = false;
        }

        public void Tick(float dt, bool running)
        {
            if (!running || dt <= 0f) return;
            float left = dt;

            if (State == CartState.Waiting)
            {
                _sinceLoad += left;
                bool full = UsedSlots > 0 && UsedSlots >= Capacity;
                bool partDone = UsedSlots > 0 && _sinceLoad >= PartLoadWait;
                if (UsedSlots > 0 && (full || DepartNow || partDone))
                {
                    // A part load only leaves once the wait is over, so only the time past it is left to travel.
                    if (!full && !DepartNow) left = _sinceLoad - PartLoadWait;
                    State = CartState.Outbound;
                    DepartNow = false;
                }
                else
                {
                    if (UsedSlots == 0) DepartNow = false;
                    return;
                }
            }

            if (State == CartState.Outbound)
            {
                float next = Position + Speed * left;
                if (next < _length || Speed <= 0f)
                {
                    Position = Speed > 0f ? next : Position;
                    return;
                }
                left = (next - _length) / Speed;
                Position = _length;
                State = CartState.Tipping;
                _tipTimer = 0f;
                _tipped = true;
                UsedSlots = 0;
            }

            if (State == CartState.Tipping)
            {
                _tipTimer += left;
                if (_tipTimer < TipSeconds) return;
                left = _tipTimer - TipSeconds;
                State = CartState.Returning;
            }

            if (State == CartState.Returning)
            {
                float next = Position - Speed * left;
                if (next > 0f)
                {
                    Position = next;
                    return;
                }
                Position = 0f;
                State = CartState.Waiting;
                _sinceLoad = 0f;
            }
        }
    }
}
