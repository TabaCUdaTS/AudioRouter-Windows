using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace AudioRouter;

internal sealed record Output(string Id, string Name)
{
    public override string ToString() => Name;
}
internal sealed record AudioSession(uint Pid, string Key, string Name, string DeviceId, string DeviceName,
    float? Volume, bool? Muted, bool Active, bool System);
internal sealed record Snapshot(List<Output> Outputs, List<AudioSession> Sessions, string DefaultId, List<string> Errors);

internal static class AudioEngine
{
    internal static (string Key, string Name) Identity(uint pid, bool system)
    {
        if (system || pid == 0) return ("system", "Sons do Windows");
        try
        {
            using var process = Process.GetProcessById((int)pid);
            string name = process.ProcessName;
            // Group actual sessions from the same executable; never guess unrelated processes.
            string? path = null;
            try { path = process.MainModule?.FileName; } catch { }
            var key = path is null ? $"pid:{pid}" : "exe:" + path.ToLowerInvariant();
            return (key, name);
        }
        catch { return ($"pid:{pid}", $"Processo {pid}"); }
    }

    public static Snapshot Read()
    {
        var outputs = new List<Output>();
        var result = new List<AudioSession>();
        var errors = new List<string>();
        string defaultId = "";
        using var en = new MMDeviceEnumerator();
        try { using var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); defaultId = d.ID; }
        catch { }
        foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (d)
            {
                try
                {
                    string id = d.ID, name = d.FriendlyName;
                    outputs.Add(new(id, name));
                    var sessions = d.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        try
                        {
                            using var s = sessions[i];
                            int state = (int)s.State;
                            if (state == 2) continue;
                            uint pid = s.GetProcessID;
                            bool system = s.IsSystemSoundsSession || pid == 0;
                            var identity = Identity(pid, system);
                            float? volume = null; bool? mute = null;
                            try { volume = s.SimpleAudioVolume.Volume; mute = s.SimpleAudioVolume.Mute; } catch { }
                            result.Add(new(pid, identity.Key, identity.Name, id, name, volume, mute, state == 1, system));
                        }
                        catch (Exception ex) { errors.Add($"Sessão em {name}: {ex.Message}"); }
                    }
                }
                catch (Exception ex) { errors.Add($"Dispositivo: {ex.Message}"); }
            }
        }
        return new(outputs, result, defaultId, errors);
    }

    public static (int count, List<string> errors) SetVolume(string key, float? volume, bool? mute)
    {
        int count = 0; var errors = new List<string>();
        using var en = new MMDeviceEnumerator();
        foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (d)
            {
                try
                {
                    var sessions = d.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        try
                        {
                            using var s = sessions[i];
                            if ((int)s.State == 2) continue;
                            uint pid = s.GetProcessID;
                            if (Identity(pid, s.IsSystemSoundsSession || pid == 0).Key != key) continue;
                            if (volume.HasValue) s.SimpleAudioVolume.Volume = Math.Clamp(volume.Value, 0f, 1f);
                            if (mute.HasValue) s.SimpleAudioVolume.Mute = mute.Value;
                            count++;
                        }
                        catch (Exception ex) { errors.Add(ex.Message); }
                    }
                }
                catch (Exception ex) { errors.Add(ex.Message); }
            }
        }
        return (count, errors);
    }
}
