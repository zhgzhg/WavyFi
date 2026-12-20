using System.ComponentModel;
using System.Runtime.CompilerServices;
using WavyFi.WifiDirect;

namespace WavyFi.Models;

/// <summary>
/// A WiFi Direct peer tracked for display, updated in place so the grid can
/// sort live without losing selection. Peers re-advertise roughly once per
/// watcher restart cycle (~15 s), hence the generous stale threshold.
/// </summary>
public class PeerEntry : INotifyPropertyChanged
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(45);

    private string _name = "";
    private bool _isPaired;
    private int? _signalDbm;
    private string _deviceType = "";
    private string _vendor = "";
    private string _address = "";
    private bool _isStale;
    private int _lastSeenSeconds;

    public PeerEntry(WifiDirectPeer peer, DateTime now)
    {
        Id = peer.Id;
        UpdateFrom(peer, now);
    }

    public string Id { get; }
    public DateTime LastSeen { get; private set; }

    /// <summary>Sparse RSSI samples — peers only yield a reading when Windows
    /// catches a fresh advertisement, so this fills in bursts (last 10 min).</summary>
    public List<(DateTime Time, int Rssi)> History { get; } = new();

    public string Name { get => _name; private set => Set(ref _name, value); }

    public bool IsPaired
    {
        get => _isPaired;
        private set { if (Set(ref _isPaired, value)) OnPropertyChanged(nameof(PairedText)); }
    }

    public string PairedText => IsPaired ? "yes" : "";

    public int? SignalDbm
    {
        get => _signalDbm;
        private set { if (Set(ref _signalDbm, value)) OnPropertyChanged(nameof(SignalText)); }
    }

    /// <summary>Bare number — the column header carries "dBm".</summary>
    public string SignalText => SignalDbm?.ToString() ?? "";

    public string DeviceType { get => _deviceType; private set => Set(ref _deviceType, value); }
    public string Vendor { get => _vendor; private set => Set(ref _vendor, value); }
    public string Address { get => _address; private set => Set(ref _address, value); }
    public bool IsStale { get => _isStale; private set => Set(ref _isStale, value); }

    public int LastSeenSeconds { get => _lastSeenSeconds; private set => Set(ref _lastSeenSeconds, value); }

    public void UpdateFrom(WifiDirectPeer peer, DateTime now)
    {
        Name = peer.Name;
        IsPaired = peer.IsPaired;
        SignalDbm = peer.SignalDbm;
        DeviceType = peer.DeviceType;
        Vendor = peer.Vendor;
        Address = peer.Address;
        LastSeen = peer.LastSeen;

        if (peer.SignalDbm is int rssi &&
            (History.Count == 0 || History[^1].Time != peer.LastSeen))
        {
            History.Add((peer.LastSeen, rssi));
            while (History.Count > 0 && now - History[0].Time > TimeSpan.FromMinutes(10))
                History.RemoveAt(0);
        }

        Tick(now);
    }

    public void Tick(DateTime now)
    {
        var age = now - LastSeen;
        LastSeenSeconds = (int)age.TotalSeconds;
        IsStale = age >= StaleAfter;
    }

    /// <summary>The interface language changed: every bound cell re-reads
    /// its value, so translated words follow.</summary>
    public void NotifyLanguageChanged() => OnPropertyChanged(string.Empty);

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
