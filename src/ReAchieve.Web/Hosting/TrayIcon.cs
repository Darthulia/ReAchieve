using System.Drawing;
using System.Windows.Forms;

namespace ReAchieve.Web.Hosting;

/// <summary>
/// The published exe's icon in the notification area, its only window on the desktop: opens the dashboard or stops
/// the app. It runs on a thread of its own, because Windows Forms needs an STA thread with a message loop.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Thread _thread;
    private readonly TaskCompletionSource<SynchronizationContext> _ready = new();

    private TrayIcon(string title, Action open, Action exit)
    {
        _thread = new Thread(() => Run(title, open, exit)) { IsBackground = true, Name = "Tray icon" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public static TrayIcon Show(string title, Action open, Action exit) => new(title, open, exit);

    /// <summary>Removes the icon; Windows would otherwise keep showing it until the mouse passes over it.</summary>
    public void Dispose()
    {
        _ready.Task.GetAwaiter().GetResult().Post(_ => Application.ExitThread(), null);
        _thread.Join();
    }

    private void Run(string title, Action open, Action exit)
    {
        Application.EnableVisualStyles();
        using var context = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);

        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("app.ico")
            ?? throw new InvalidOperationException("app.ico is missing from the program.");
        using var image = new Icon(stream, SystemInformation.SmallIconSize);
        using var menu = new ContextMenuStrip();
        using var icon = new NotifyIcon { Icon = image, Text = title, ContextMenuStrip = menu };

        menu.Items.Add("Open dashboard", null, (_, _) => open());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            // Stopping can take a moment; the icon goes at once.
            icon.Visible = false;
            exit();
        });
        icon.DoubleClick += (_, _) => open();
        icon.Visible = true;

        _ready.SetResult(context);
        Application.Run();
    }
}
