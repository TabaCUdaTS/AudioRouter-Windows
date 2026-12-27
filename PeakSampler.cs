using System.Diagnostics;
using System.Threading;
using NAudio.CoreAudioApi;

namespace AudioRouter;

// All meter COM objects live on a dedicated MTA thread. Only numeric snapshots
// cross to the WPF thread; routing remains on its original STA thread.
internal sealed class PeakSampler : IDisposable
{
    private sealed record MeterEntry(string Key, AudioSessionControl Session, Func<float> Peak);
    private sealed class MeterCache : IDisposable
    {
        public readonly List<MMDevice> Devices = new();
        public readonly List<MeterEntry> Entries = new();
        public void Dispose()
        {
            foreach (var entry in Entries) try { entry.Session.Dispose(); } catch { }
            foreach (var device in Devices) try { device.Dispose(); } catch { }
            Entries.Clear(); Devices.Clear();
        }
    }

    private readonly AutoResetEvent wake = new(false);
    private readonly Thread thread;
    private volatile bool visible;
    private volatile bool stopping;
    private Dictionary<string, float> latest = new();

    public PeakSampler()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Audio Router peak sampler" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public IReadOnlyDictionary<string, float> Latest => Volatile.Read(ref latest);

    public void SetVisible(bool value)
    {
        if (stopping) return;
        visible = value;
        if (!value) Volatile.Write(ref latest, new Dictionary<string, float>());
        wake.Set();
    }

    private static MeterCache Discover()
    {
        var cache = new MeterCache();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var device in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                cache.Devices.Add(device);
                try
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        AudioSessionControl? session = null;
                        try
                        {
                            session = sessions[i];
                            if ((int)session.State == 2) continue;
                            uint pid = session.GetProcessID;
                            var key = AudioEngine.Identity(pid, session.IsSystemSoundsSession || pid == 0).Key;
                            var meter = session.AudioMeterInformation;
                            cache.Entries.Add(new(key, session, () => meter.MasterPeakValue));
                            session = null; // ownership transferred
                        }
                        catch { }
                        finally { try { session?.Dispose(); } catch { } }
                    }
                }
                catch { }
            }
        }
        catch { }
        return cache;
    }

    private void Run()
    {
        MeterCache? cache = null;
        var clock = Stopwatch.StartNew();
        long nextDiscovery = 0;
        try
        {
            while (!stopping)
            {
                if (!visible)
                {
                    cache?.Dispose(); cache = null;
                    Volatile.Write(ref latest, new Dictionary<string, float>());
                    nextDiscovery = 0;
                    wake.WaitOne();
                    continue;
                }

                if (cache == null || clock.ElapsedMilliseconds >= nextDiscovery)
                {
                    var replacement = Discover();
                    cache?.Dispose();
                    cache = replacement;
                    nextDiscovery = clock.ElapsedMilliseconds + 1500;
                }

                var levels = new Dictionary<string, float>();
                bool failed = false;
                foreach (var entry in cache.Entries)
                {
                    try
                    {
                        if ((int)entry.Session.State != 1) continue;
                        float peak = entry.Peak();
                        if (!float.IsFinite(peak)) continue;
                        levels[entry.Key] = Math.Max(levels.GetValueOrDefault(entry.Key), Math.Clamp(peak, 0f, 1f));
                    }
                    catch { failed = true; }
                }
                if (visible && !stopping) Volatile.Write(ref latest, levels);
                if (failed) nextDiscovery = Math.Min(nextDiscovery, clock.ElapsedMilliseconds + 350);

                // No busy loop and no change to the system timer resolution.
                wake.WaitOne(cache.Entries.Count == 0 ? 100 : 33);
            }
        }
        finally { cache?.Dispose(); }
    }

    public void Dispose()
    {
        if (stopping) return;
        stopping = true;
        wake.Set();
        // Never block the UI indefinitely if an audio driver is unresponsive.
        if (thread.Join(250)) wake.Dispose();
    }
}
