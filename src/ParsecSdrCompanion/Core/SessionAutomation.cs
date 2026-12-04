using System;
using System.Collections.Generic;

namespace ParsecSdrCompanion
{
    internal sealed class SessionAutomation
    {
        private readonly GuestSessions guests = new GuestSessions();
        private bool applyRequested;
        private bool appliedForSession;
        internal long? RestoreAt { get; private set; }
        internal int ActiveGuests { get { return guests.Count; } }

        internal void Arm()
        {
            applyRequested = ActiveGuests > 0;
        }

        internal void Reset()
        {
            guests.Clear();
            applyRequested = false;
            appliedForSession = false;
            RestoreAt = null;
        }

        internal void Advance(IEnumerable<GuestEvent> events, bool hostExited, bool enabled, long now,
            Action<GuestChange, int> onGuestChange, Func<bool> apply, Action restore)
        {
            if (hostExited)
            {
                guests.Clear();
                applyRequested = false;
                RestoreAt = now;
            }

            foreach (var entry in events)
            {
                GuestChange change = guests.Observe(entry);
                if (change == GuestChange.None)
                    continue;
                onGuestChange(change, ActiveGuests);
                if (change == GuestChange.Started)
                {
                    if (!hostExited)
                        RestoreAt = null;
                    applyRequested = hostExited || !appliedForSession;
                }
                if (change == GuestChange.Ended)
                {
                    applyRequested = false;
                    RestoreAt = now + 3000;
                }
            }

            if (!enabled)
            {
                applyRequested = false;
                appliedForSession = false;
                RestoreAt = null;
                return;
            }

            if (RestoreAt.HasValue && now >= RestoreAt.Value)
            {
                RestoreAt = null;
                appliedForSession = false;
                restore();
            }
            if (applyRequested && ActiveGuests > 0)
            {
                applyRequested = false;
                appliedForSession = apply();
            }
        }
    }
}
