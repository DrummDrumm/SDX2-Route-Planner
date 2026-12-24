// Windows only (WinForms / GDI+): Pulsar defines LINUX on Linux, where these libraries are not there.
#if !LINUX
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SDX2_RoutePlanner;

/// <summary>
/// One of the planner's windows on the second screen, on its own thread: it plays back the frames the game thread
/// records (<see cref="DrawList"/>) and passes mouse and touch back (<see cref="Feed"/>). It never takes the focus from
/// the game (WS_EX_NOACTIVATE). Without a border it fills the place it is given; as a normal window you move and size it.
/// </summary>
internal sealed class ScreenWindow : Form
{
    public readonly PointerFeed Feed = new PointerFeed();
    private readonly ConcurrentQueue<DrawList> free = new ConcurrentQueue<DrawList>();
    private DrawList ready, shown;
    private readonly GdiCanvas canvas = new GdiCanvas();
    private readonly System.Windows.Forms.Timer timer;
    private readonly bool doubleClickFills;
    private volatile int width, height;
    private volatile bool gone, full;
    private volatile string display = "", windowed = "";
    private Rectangle place, normal;
    private bool placing, maximized;

    /// <summary>The window's drawing area (px), for the game thread.</summary>
    public int ClientW => width;
    public int ClientH => height;
    /// <summary>The monitor most of it is on (its Windows device name).</summary>
    public string Display => display;
    /// <summary>Closed (by you, or Windows): the game thread lets it go.</summary>
    public bool Gone => gone;
    /// <summary>Without a border, in the place it was given.</summary>
    public bool Full => full;
    /// <summary>Where it stands as a normal window, for the settings: "x,y,w,h,max" (empty until it has been one).</summary>
    public string Windowed => windowed;

    private ScreenWindow(string title, Rectangle place, bool full, string windowedAt, bool doubleClickFills)
    {
        this.place = place; this.doubleClickFills = doubleClickFills;
        var p = (windowedAt ?? "").Split(',');
        if (p.Length >= 4 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int y) && int.TryParse(p[2], out int w) && int.TryParse(p[3], out int h) && w >= 100 && h >= 80)
        { normal = new Rectangle(x, y, w, h); maximized = p.Length > 4 && p[4] == "1"; windowed = windowedAt; }
        for (int i = 0; i < 3; i++) free.Enqueue(new DrawList());
        Text = title;
        BackColor = Color.Black;
        StartPosition = FormStartPosition.Manual;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Fill(full);
        timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (s, e) => { if (Volatile.Read(ref ready) != null) Invalidate(); };
        timer.Start();
    }

    private void Fill(bool wantFull, bool centred = false)
    {
        bool was = full;
        full = wantFull;
        placing = true; // the border change resizes it before it's in place: nothing is noted meanwhile
        try
        {
            if (wantFull) { WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; Bounds = place; }
            else
            {
                var s = Screen.FromRectangle(place).WorkingArea;
                FormBorderStyle = FormBorderStyle.Sizable;
                int w = Math.Min(normal.Width > 0 ? normal.Width : 620, s.Width), h = Math.Min(normal.Height > 0 ? normal.Height : 760, s.Height);
                var t = Rectangle.Intersect(normal, s);
                Bounds = !centred && normal.Width > 0 && t.Width >= 100 && t.Height >= 60 ? new Rectangle(normal.X, normal.Y, w, h)
                    : new Rectangle(s.X + (s.Width - w) / 2, s.Y + (s.Height - h) / 2, w, h);
                // maximised as it was left, but not with one monitor: it would cover the game
                if (maximized && Screen.AllScreens.Length > 1) WindowState = FormWindowState.Maximized;
            }
        }
        finally { placing = false; }
        Sizes(); Track();
        if (was != wantFull) SecondScreenHub.Relist(this);
    }

    private void Sizes() { width = Math.Max(1, ClientSize.Width); height = Math.Max(1, ClientSize.Height); }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Sizes(); Track(); }
    protected override void OnMove(EventArgs e) { base.OnMove(e); Track(); }

    private void Track()
    {
        try
        {
            if (placing || WindowState == FormWindowState.Minimized) return;
            display = Screen.FromRectangle(Bounds).DeviceName;
            if (full) return;
            maximized = WindowState == FormWindowState.Maximized;
            if (!maximized) normal = Bounds;
            if (normal.Width > 0) windowed = normal.X + "," + normal.Y + "," + normal.Width + "," + normal.Height + "," + (maximized ? "1" : "0");
        }
        catch { }
    }

    private volatile bool dragged;
    /// <summary>The mouse has it: it is being moved or sized.</summary>
    public bool Dragged => dragged;
    protected override void OnResizeBegin(EventArgs e) { dragged = true; base.OnResizeBegin(e); }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); dragged = false; }

    /// <summary>Game thread: as a normal window, to the middle of this monitor.</summary>
    public void SendTo(Rectangle monitor) => Post(() =>
    {
        if (full || dragged) return;
        place = monitor;
        WindowState = FormWindowState.Normal;
        Fill(false, true);
    });

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle = SecondScreenHub.Listed(p.ExStyle, full); return p; }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SecondScreenHub.TouchReady(this);
    }

    protected override void WndProc(ref Message m)
    {
        if (SecondScreenHub.PointerMessage(this, ref m, Touched)) return;
        base.WndProc(ref m);
    }

    private void Touched(int id, SecondScreenHub.TouchKind kind, Point at) => Feed.Add(
        kind == SecondScreenHub.TouchKind.Down ? PointerFeed.Kind.Down : kind == SecondScreenHub.TouchKind.Move ? PointerFeed.Kind.Move
        : kind == SecondScreenHub.TouchKind.Up ? PointerFeed.Kind.Up : PointerFeed.Kind.Lost, id, at.X, at.Y);

    private Point mouseWas = new Point(int.MinValue, 0);
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Location == mouseWas) return; // Windows repeats this for a resting mouse, which must not count as you being here
        mouseWas = e.Location;
        Feed.Add(PointerFeed.Kind.Move, PointerFeed.Mouse, e.X, e.Y);
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Feed.Add(PointerFeed.Kind.Move, PointerFeed.Mouse, float.NaN, float.NaN); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Feed.Add(PointerFeed.Kind.Down, PointerFeed.Mouse, e.X, e.Y); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Feed.Add(PointerFeed.Kind.Up, PointerFeed.Mouse, e.X, e.Y); }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (!doubleClickFills || !full && Screen.AllScreens.Length < 2) return; // (filling the only monitor would cover the game)
        if (!full) place = Screen.FromRectangle(Bounds).Bounds;
        Fill(!full);
        toggled = true;
    }

    private volatile bool toggled;
    /// <summary>Game thread: a double-click changed <see cref="Full"/> since the last call.</summary>
    public bool TakeToggled() { if (!toggled) return false; toggled = false; return true; }

    private void Post(Action a) { try { if (IsHandleCreated && !gone) BeginInvoke(a); } catch { } }

    /// <summary>Game thread: fill its monitor, or become a normal window.</summary>
    public void SetFull(bool on) => Post(() =>
    {
        if (on == full) return;
        if (!full) place = Screen.FromRectangle(Bounds).Bounds;
        Fill(on);
    });

    /// <summary>Game thread: where it stands while it has no border.</summary>
    public void PlaceAt(Rectangle r) => Post(() =>
    {
        if (place == r && (!full || Bounds == r)) return;
        place = r;
        if (full) Fill(true);
    });

    /// <summary>Game thread: a list to record the next frame into, or null while the window is still behind.</summary>
    public DrawList TakeFree() => free.TryDequeue(out var l) ? l : null;

    /// <summary>Game thread: the frame is recorded; the window shows it next.</summary>
    public void Publish(DrawList l)
    {
        var old = Interlocked.Exchange(ref ready, l);
        if (old != null) free.Enqueue(old);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var next = Interlocked.Exchange(ref ready, null);
        if (next != null) { if (shown != null) free.Enqueue(shown); shown = next; }
        var g = e.Graphics;
        g.Clear(Color.Black);
        if (shown != null)
        {
            try { canvas.Bind(g, ClientSize.Width, ClientSize.Height); shown.Replay(canvas); }
            catch (Exception ex) { Plugin.LogThrottled("second screen paint failed: " + ex.Message); }
        }
        try { SecondScreenHub.DrawFrame(g, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height)); } catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        gone = true;
        timer.Stop(); timer.Dispose();
        canvas.Dispose();
        base.OnFormClosed(e);
    }

    /// <summary>From any thread.</summary>
    public void CloseSoon()
    {
        gone = true;
        try { if (IsHandleCreated) BeginInvoke(new Action(Close)); } catch { }
    }

    /// <summary>Starts a window on its own thread (its message loop); returns it once its handle exists, or null.</summary>
    public static ScreenWindow Start(string title, Rectangle place, bool full, string windowedAt, bool doubleClickFills)
    {
        ScreenWindow w = null;
        var made = new ManualResetEventSlim(); // not disposed: the window's thread may still set it
        var t = new Thread(() =>
        {
            try
            {
                w = new ScreenWindow(title, place, full, windowedAt, doubleClickFills);
                w.Show();
                made.Set();
                Application.Run(w);
            }
            catch (Exception e) { Plugin.Log("second screen failed: " + e); if (w != null) w.gone = true; made.Set(); }
        }) { IsBackground = true, Name = title + " second screen" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        made.Wait(5000);
        return w != null && !w.gone ? w : null;
    }
}
#endif
