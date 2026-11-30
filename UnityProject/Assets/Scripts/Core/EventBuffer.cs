using System.Collections.Generic;

namespace Electoral.Core
{
    /// <summary>
    /// Holds events received from the API until the display clock reaches their timestamp.
    /// Events are strictly ordered by seq (gapless on the server), so a gap means a lost response.
    /// </summary>
    public sealed class EventBuffer
    {
        readonly Queue<SimEvent> queue = new Queue<SimEvent>();

        public int LastIngestedSeq { get; private set; }
        public bool HasGap { get; private set; }
        public int Count => queue.Count;

        public void Reset(int lastSeq = 0)
        {
            queue.Clear();
            LastIngestedSeq = lastSeq;
            HasGap = false;
        }

        /// <summary>Adds the events not seen yet. Sets HasGap if seq numbers were skipped.</summary>
        public int Ingest(IEnumerable<SimEvent> events)
        {
            int added = 0;
            foreach (var e in events)
            {
                if (e.seq <= LastIngestedSeq) continue; // duplicate from an overlapping poll
                if (e.seq != LastIngestedSeq + 1) { HasGap = true; return added; }
                queue.Enqueue(e);
                LastIngestedSeq = e.seq;
                added++;
            }
            return added;
        }

        /// <summary>Time of the first buffered event after <paramref name="after"/> that satisfies the predicate.</summary>
        public bool TryFindNext(System.Func<SimEvent, bool> predicate, double after, out double t)
        {
            foreach (var e in queue)
                if (e.t > after && predicate(e)) { t = e.t; return true; }
            t = 0;
            return false;
        }

        /// <summary>Pops the next event whose simulation time has been reached.</summary>
        public bool TryPopDue(double displayClock, out SimEvent e)
        {
            if (queue.Count > 0 && queue.Peek().t <= displayClock) { e = queue.Dequeue(); return true; }
            e = null;
            return false;
        }
    }

    /// <summary>
    /// Playback clock in simulated seconds. It advances with real time times the speed, but never
    /// passes the server clock, so it can only play what has been received.
    /// </summary>
    public sealed class DisplayClock
    {
        public double Time;
        public double Speed = 60;
        public bool Paused = true;

        public void Reset(double time = 0) { Time = time; }

        public void Advance(double realDeltaSeconds, double serverClock)
        {
            if (Paused) return;
            Time = System.Math.Min(Time + realDeltaSeconds * Speed, serverClock);
        }
    }

    /// <summary>Decides how many ticks to ask the server for, so it stays a little ahead of the display.</summary>
    public static class StepPlanner
    {
        public const int MaxTicksPerRequest = 3600;

        public static int TicksToRequest(double displayTime, int serverClock, double speed, double leadRealSeconds)
        {
            double target = displayTime + leadRealSeconds * speed;
            int need = (int)System.Math.Ceiling(target - serverClock);
            if (need < 0) need = 0;
            return need > MaxTicksPerRequest ? MaxTicksPerRequest : need;
        }
    }
}
