using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace Cogas.Services;

/// <summary>
/// What Cogas is doing right now, while it is doing something the user is waiting
/// on: launching, or rescanning the library. One instance is created before the
/// window and shared by every surface that reports progress — the startup overlay,
/// the top-bar sync pill and the library's progress row — so they can never
/// disagree about the phase.
/// </summary>
/// <remarks>
/// Phases are reported from background threads, so state is written where it is
/// raised and only the change notification is marshalled to the UI thread.
/// </remarks>
public sealed class StartupStatus : INotifyPropertyChanged
{
    string _phase = "Starting Cogas";
    /// <summary>The coarse step: "Opening library", "Scanning platforms".</summary>
    public string Phase
    {
        get => _phase;
        private set => Set(ref _phase, value);
    }

    string _detail = "";
    /// <summary>What the phase is on right now — usually a platform name.</summary>
    public string Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    int _done;
    public int Done
    {
        get => _done;
        private set
        {
            if (Set(ref _done, value)) RaiseProgress();
        }
    }

    int _total;
    public int Total
    {
        get => _total;
        private set
        {
            if (Set(ref _total, value)) RaiseProgress();
        }
    }

    string _unit = "";

    bool _isBusy = true;
    /// <summary>True from launch until the first scan settles, and during a rescan.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    bool _isStarting = true;
    /// <summary>
    /// True until the first phase sequence finishes — that is, until there is
    /// something worth looking at in the window. The startup overlay watches this
    /// rather than <see cref="IsBusy"/>, so a later rescan updates the pill and the
    /// library's progress row without throwing a curtain back over the app.
    /// </summary>
    public bool IsStarting
    {
        get => _isStarting;
        private set => Set(ref _isStarting, value);
    }

    bool _failed;
    /// <summary>Set when a phase threw; the label then carries the reason.</summary>
    public bool Failed
    {
        get => _failed;
        private set => Set(ref _failed, value);
    }

    /// <summary>A step count is only known once a phase reports one.</summary>
    public bool IsDeterminate => Total > 0;

    public double Progress => Total > 0 ? Math.Clamp(Done * 100.0 / Total, 0, 100) : 0;

    /// <summary>"Scanning platforms · Steam" — the one-line form the pill shows.</summary>
    public string Label => Detail.Length > 0 ? $"{Phase} · {Detail}" : Phase;

    /// <summary>"3 of 8 platforms". Empty while a phase has no step count.</summary>
    public string CountText => Total > 0 ? $"{Done} of {Total} {_unit}" : "";

    /// <summary>Starts a phase whose length is not known ahead of time.</summary>
    public void Begin(string phase, string detail = "")
    {
        _phase = phase;
        _lastRaisedPercent = -1;
        _detail = detail;
        _done = 0;
        _total = 0;
        _unit = "";
        _failed = false;
        _isBusy = true;
        RaiseAll();
    }

    /// <summary>Starts a phase of <paramref name="total"/> steps, counted by <see cref="Step"/>.</summary>
    public void BeginSteps(string phase, int total, string unit)
    {
        _phase = phase;
        _lastRaisedPercent = -1;
        _detail = "";
        _done = 0;
        _total = Math.Max(0, total);
        _unit = unit;
        _failed = false;
        _isBusy = true;
        RaiseAll();
    }

    int _lastRaisedPercent = -1;
    readonly object _stepGate = new();

    /// <summary>
    /// Records one completed step of the current phase. Steps arrive from several
    /// worker threads at once, so the count is taken under a lock.
    ///
    /// A phase can have thousands of steps, so notifications are held back until
    /// the bar would actually move: no reader can see finer than a whole percent.
    /// </summary>
    public void Step(string detail = "")
    {
        lock (_stepGate)
        {
            _done++;
            _detail = detail;

            var percent = _total > 0 ? (int)(_done * 100.0 / _total) : -1;
            if (percent == _lastRaisedPercent && _done < _total) return;
            _lastRaisedPercent = percent;
        }
        RaiseAll();
    }

    /// <summary>Changes what the current phase is working on without counting a step.</summary>
    public void Report(string detail)
    {
        Detail = detail;
        Raise(nameof(Label));
    }

    /// <summary>
    /// There is something worth looking at now: the library is on screen. Takes the
    /// startup overlay down while leaving the phase running, because what follows —
    /// fetching artwork and scores over the network — can take a while and is no
    /// reason to keep the app behind a curtain.
    /// </summary>
    public void Ready()
    {
        IsStarting = false;
    }

    /// <summary>Everything the user was waiting on has finished.</summary>
    public void Finish()
    {
        _isStarting = false;
        _lastRaisedPercent = -1;
        _phase = "";
        _detail = "";
        _done = 0;
        _total = 0;
        _unit = "";
        _isBusy = false;
        RaiseAll();
    }

    /// <summary>A phase threw. The app carries on; the reason stays on the label.</summary>
    public void Fail(string reason)
    {
        // IsStarting is deliberately left alone. Failing before Ready means the
        // window has no content to show, so the overlay stays up carrying the
        // reason rather than lifting to reveal an empty shell.
        _phase = "Startup problem";
        _detail = reason;
        _failed = true;
        _isBusy = false;
        RaiseAll();
    }

    // ---- change notification ----

    public event PropertyChangedEventHandler? PropertyChanged;

    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    void RaiseProgress()
    {
        Raise(nameof(Progress));
        Raise(nameof(IsDeterminate));
        Raise(nameof(CountText));
    }

    void RaiseAll()
    {
        Raise(nameof(Phase));
        Raise(nameof(Detail));
        Raise(nameof(Done));
        Raise(nameof(Total));
        Raise(nameof(IsBusy));
        Raise(nameof(IsStarting));
        Raise(nameof(Failed));
        Raise(nameof(Label));
        RaiseProgress();
    }

    void Raise(string? name)
    {
        if (PropertyChanged == null) return;
        // Phases are reported from worker threads; bindings must hear about them on
        // the UI thread. Dispatcher.UIThread exists even with no app running (tests),
        // where CheckAccess is true and the handler simply runs inline.
        if (Dispatcher.UIThread.CheckAccess())
            PropertyChanged.Invoke(this, new PropertyChangedEventArgs(name));
        else
            Dispatcher.UIThread.Post(
                () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)),
                DispatcherPriority.Background);
    }
}
