using System.Collections.Concurrent;

namespace SDX2_RoutePlanner;

/// <summary>
/// A second-screen window's mouse and touch, read a frame at a time for <see cref="PanelUi"/>: the window's thread adds
/// what happens, the game thread takes it with <see cref="Step"/>. A press and its release never share a frame, so a
/// quick tap isn't lost. One finger at a time: others are ignored until it lifts.
/// </summary>
public sealed class PointerFeed
{
    public enum Kind : byte { Down, Move, Up, Lost }
    private struct Ev { public Kind Kind; public int Id; public float X, Y; }
    /// <summary>The mouse's id (touches have their own, never negative).</summary>
    public const int Mouse = -1;
    private const int Nobody = -2;

    private readonly ConcurrentQueue<Ev> events = new ConcurrentQueue<Ev>();
    private int holder = Nobody;
    private bool lifted;

    /// <summary>Where it points (window pixels), NaN when it points nowhere (a finger that lifted, the mouse gone).</summary>
    public float X { get; private set; } = float.NaN;
    public float Y { get; private set; } = float.NaN;
    public bool Down { get; private set; }
    public bool Pressed { get; private set; }
    public bool Released { get; private set; }
    /// <summary>Something hasn't been taken yet.</summary>
    public bool Waiting => !events.IsEmpty;
    /// <summary>Waiting input, a held press, or a finished tap whose highlight is still to go: draw again soon.</summary>
    public bool Busy => Waiting || Down || lifted;

    /// <summary>The window's thread.</summary>
    public void Add(Kind kind, int id, float x, float y) => events.Enqueue(new Ev { Kind = kind, Id = id, X = x, Y = y });

    /// <summary>The game thread, once a frame: reads up to the next press or release.</summary>
    public void Step()
    {
        Pressed = Released = false;
        if (lifted) { lifted = false; X = Y = float.NaN; }
        while (events.TryDequeue(out var e))
        {
            if (holder != Nobody && e.Id != holder) continue; // another finger, or the mouse while one is down
            switch (e.Kind)
            {
                case Kind.Move:
                    if (e.Id == Mouse || holder == e.Id) { X = e.X; Y = e.Y; }
                    break;
                case Kind.Down:
                    if (Down) break;
                    holder = e.Id; X = e.X; Y = e.Y; Down = Pressed = true;
                    return;
                case Kind.Up:
                    if (!Down) break;
                    X = e.X; Y = e.Y; Down = false; Released = true; holder = Nobody;
                    lifted = e.Id != Mouse;
                    return;
                case Kind.Lost: // taken away: nothing is clicked
                    if (!Down) break;
                    Down = false; holder = Nobody; X = Y = float.NaN;
                    return;
            }
        }
    }

    /// <summary>Forgets everything (the window was reopened, or its input isn't taken now).</summary>
    public void Drop()
    {
        while (events.TryDequeue(out _)) { }
        Down = Pressed = Released = lifted = false; holder = Nobody; X = Y = float.NaN;
    }
}
