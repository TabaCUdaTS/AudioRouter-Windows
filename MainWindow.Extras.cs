using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace AudioRouter;

public partial class MainWindow
{
    private Forms.NotifyIcon? tray;
    private Drawing.Icon? trayIcon;
    private bool trayNoticeShown;
    private Forms.ContextMenuStrip? trayMenu;
    private readonly string profilesPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioRouter", "profiles.json");
    private List<RouteProfile> profiles = new();

    private sealed record SavedRoute(string Key, string Name, string DeviceId);
    private sealed record RouteProfile(string Name, List<SavedRoute> Routes);

    private void InitExtras()
    {
        try
        {
            trayIcon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
            trayMenu = new Forms.ContextMenuStrip();
            trayMenu.Items.Add("Abrir Audio Router", null, (_, _) => Dispatcher.Invoke(ShowFromTray));
            trayMenu.Items.Add("Sair", null, (_, _) => Dispatcher.Invoke(Close));
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "Audio Router", Visible = true, ContextMenuStrip = trayMenu };
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        }
        catch (Exception ex) { Status("Bandeja indisponível: " + ex.Message, true); }
        try
        {
            if (File.Exists(profilesPath))
            {
                profiles = JsonSerializer.Deserialize<List<RouteProfile>>(File.ReadAllText(profilesPath)) ?? new();
                profiles = profiles.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name) && p.Routes != null).ToList();
            }
        }
        catch (Exception ex) { Status("Não foi possível ler os perfis: " + ex.Message, true); }
        ReloadProfiles();
    }

    private void Tray_Click(object sender, RoutedEventArgs e)
    {
        if (tray == null) { Status("Bandeja indisponível.", true); return; }
        HideToTray();
    }

    private void HideToTray()
    {
        FlushVolumes();
        Hide();
        meterTimer.Stop();
        peakSampler?.SetVisible(false);
        timer.Stop();
        if (!trayNoticeShown && tray != null)
        {
            trayNoticeShown = true;
            try { tray.ShowBalloonTip(2500, "AudioRouter", "O aplicativo continua na bandeja. Clique duas vezes no ícone para abrir.", Forms.ToolTipIcon.Info); }
            catch { }
        }
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Refresh(true);
        timer.Start();
        peakSampler?.SetVisible(true);
        meterTimer.Start();
    }

    private void DisposeExtras()
    {
        if (tray != null) { tray.Visible = false; tray.Dispose(); }
        trayMenu?.Dispose();
        trayIcon?.Dispose();
    }

    private ImageSource? GetAppIcon(string key)
    {
        if (icons.TryGetValue(key, out var cached)) return cached;
        ImageSource? image = null;
        try
        {
            using var icon = key.StartsWith("exe:", StringComparison.OrdinalIgnoreCase)
                ? Drawing.Icon.ExtractAssociatedIcon(key[4..])
                : (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
            if (icon != null)
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32,32));
                bitmap.Freeze();
                image = bitmap;
            }
        }
        catch { }
        icons[key] = image;
        return image;
    }

    private void ReloadProfiles(string? selected = null)
    {
        ProfilesBox.ItemsSource = profiles.Select(p => p.Name).OrderBy(n => n).ToArray();
        if (selected != null) ProfilesBox.SelectedItem = selected;
        if (ProfilesBox.SelectedIndex < 0 && ProfilesBox.Items.Count > 0) ProfilesBox.SelectedIndex = 0;
    }

    private void PersistProfiles(List<RouteProfile> next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(profilesPath)!);
        string temp = profilesPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, profilesPath, true);
        profiles = next;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (policy == null) { Status("Roteamento indisponível.", true); return; }
        string name = ProfileName.Text.Trim();
        if (name.Length == 0 || name.Length > 60) { Status("Digite um nome de perfil (1 a 60 caracteres).", true); return; }
        try
        {
            var routes = new List<SavedRoute>();
            var snap = AudioEngine.Read();
            foreach (var group in snap.Sessions.Where(s => !s.System && s.Key.StartsWith("exe:")).GroupBy(s => s.Key))
            {
                var values = group.Select(s => s.Pid).Distinct().SelectMany(pid => new[] { policy.Get(pid,0), policy.Get(pid,1) }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (values.Length == 1 && values[0] != null) routes.Add(new(group.Key, group.First().Name, values[0]!));
            }
            if (routes.Count == 0) { Status("Nenhuma preferência de saída pôde ser salva.", true); return; }
            var existing = profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null && MessageBox.Show(this, $"Substituir o perfil {existing.Name}?", "Audio Router", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var next = profiles.Where(p => !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            next.Add(new(name, routes));
            PersistProfiles(next);
            ReloadProfiles(name); ProfileName.Clear();
            Status($"Perfil {name} salvo: {routes.Count} aplicativo(s) com preferências verificadas.");
        }
        catch (Exception ex) { Status("Erro ao salvar perfil: " + ex.Message, true); }
    }

    private void ApplyProfile_Click(object sender, RoutedEventArgs e)
    {
        if (policy == null || ProfilesBox.SelectedItem is not string name) { Status("Escolha um perfil e verifique o roteamento.", true); return; }
        var profile = profiles.FirstOrDefault(p => p.Name == name);
        if (profile == null) return;
        try
        {
            var snap = AudioEngine.Read();
            int ok = 0, skipped = 0, failed = 0;
            foreach (var route in profile.Routes)
            {
                if (route == null || route.DeviceId == null) { skipped++; continue; }
                var pids = snap.Sessions.Where(s => !s.System && s.Key == route.Key).Select(s => s.Pid).Distinct().ToArray();
                if (pids.Length == 0 || (route.DeviceId != "" && !snap.Outputs.Any(o => string.Equals(o.Id, route.DeviceId, StringComparison.OrdinalIgnoreCase))))
                { skipped++; continue; }
                foreach (var pid in pids)
                {
                    try { policy.Set(pid, route.DeviceId); ok++; }
                    catch { failed++; }
                }
            }
            Status($"Perfil {name}: {ok} processo(s) aplicado(s), {skipped} app(s)/saída(s) indisponível(is), {failed} falha(s).", skipped > 0 || failed > 0);
            Refresh(true, true);
        }
        catch (Exception ex) { Status("Erro ao aplicar perfil: " + ex.Message, true); }
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesBox.SelectedItem is not string name) return;
        if (MessageBox.Show(this, $"Excluir o perfil {name}? As saídas atuais não serão alteradas.", "Audio Router", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { PersistProfiles(profiles.Where(p => p.Name != name).ToList()); ReloadProfiles(); Status("Perfil excluído."); }
        catch (Exception ex) { Status("Erro ao excluir perfil: " + ex.Message, true); }
    }
}
