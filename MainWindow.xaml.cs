using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AudioRouter;

public partial class MainWindow : Window
{
    private RoutingPolicy? policy;
    private string policyError = "";
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private string lastSignature = "";
    private PeakSampler? peakSampler;
    private readonly DispatcherTimer meterTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer volumeTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly Dictionary<string, float> pendingVolumes = new();
    private readonly Dictionary<string, ProgressBar> meters = new();
    private readonly Dictionary<string, System.Windows.Media.ImageSource?> icons = new();
    private static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
    private static TextBlock Label(string text, double size = 13, string color = "#9AABBD") =>
        new() { Text = text, FontSize = size, Foreground = Brush(color), TextWrapping = TextWrapping.Wrap };

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            try { policy = new RoutingPolicy(); }
            catch (Exception ex) { policyError = ex.Message; }
            Refresh(true);
            timer.Tick += (_, _) =>
            {
                // Do not replace controls while a dropdown or other row control is focused.
                if (IsVisible && !AppsPanel.IsMouseOver && !AppsPanel.IsKeyboardFocusWithin && pendingVolumes.Count == 0) Refresh(false);
            };
            timer.Start();
            peakSampler = new PeakSampler();
            peakSampler.SetVisible(IsVisible);
            meterTimer.Tick += (_, _) => UpdateMeters();
            meterTimer.Start();
            volumeTimer.Tick += (_, _) => FlushVolumes();
            InitExtras();
        };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized && tray != null) HideToTray(); };
        Closed += (_, _) => { timer.Stop(); meterTimer.Stop(); peakSampler?.Dispose(); FlushVolumes(); DisposeExtras(); policy?.Dispose(); };
    }

    private void Status(string message, bool error = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = Brush(error ? "#FFB17D" : "#82ACFF");
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) { FlushVolumes(); Refresh(true); }
    private void OpenMixer_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true }); }
        catch (Exception ex) { Status(ex.Message, true); }
    }

    private void Refresh(bool force, bool quiet = false)
    {
        try
        {
            var snap = AudioEngine.Read();
            var signature = snap.DefaultId + "|" + string.Join("|", snap.Outputs.Select(o => o.Id + o.Name)) + "|" +
                string.Join("|", snap.Sessions.Select(s => $"{s.Key}/{s.Pid}/{s.DeviceId}/{s.Active}/{s.Volume:F2}/{s.Muted}").OrderBy(s => s));
            if (!force && signature == lastSignature) return;
            lastSignature = signature;
            DevicesPanel.Children.Clear();
            foreach (var o in snap.Outputs)
            {
                var tag = Label(o.Name + (o.Id == snap.DefaultId ? "  · padrão" : ""), 13, "#D6E0EF");
                DevicesPanel.Children.Add(new Border {
                    Background = Brush(o.Id == snap.DefaultId ? "#233B57" : "#222B3B"), BorderBrush = Brush(o.Id == snap.DefaultId ? "#426DA2" : "#344057"), BorderThickness = new Thickness(1), Padding = new Thickness(11,7,11,7),
                    Margin = new Thickness(0,0,8,5), CornerRadius = new CornerRadius(11), MaxWidth = 460, Child = tag });
            }
            if (snap.Outputs.Count == 0) DevicesPanel.Children.Add(Label("Nenhuma saída ativa."));
            AppsPanel.Children.Clear();
            meters.Clear();
            var groups = snap.Sessions.GroupBy(s => s.Key).OrderByDescending(g => g.Any(x => x.Active)).ThenBy(g => g.First().Name).ToList();
            CountText.Text = $"{groups.Count} aplicativos · {groups.Count(g => g.Any(x => x.Active))} em atividade";
            foreach (var g in groups) AppsPanel.Children.Add(CreateCard(g.ToList(), snap));
            if (groups.Count == 0) AppsPanel.Children.Add(Label("Nenhuma sessão de áudio. Reproduza algum som e atualize.", 16));
            if (!quiet && (force || string.IsNullOrEmpty(StatusText.Text)))
                Status(policy is null ? $"Roteamento indisponível: {policyError} · Volume e diagnóstico disponíveis." :
                    snap.Errors.Count > 0 ? $"Detecção parcial: {snap.Errors.Count} leitura(s) indisponível(is)." : "Pronto · Nenhuma mudança feita automaticamente.",
                    policy is null || snap.Errors.Count > 0);
        }
        catch (Exception ex) { Status($"Falha ao consultar áudio: {ex.Message}", true); }
    }

    private Border CreateCard(List<AudioSession> sessions, Snapshot snap)
    {
        var first = sessions[0];
        var pids = sessions.Where(s => !s.System).Select(s => s.Pid).Distinct().ToArray();
        bool active = sessions.Any(s => s.Active);
        var card = new Border { Background = Brush("#1B2230"), BorderBrush = Brush(active ? "#405D88" : "#30394C"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(18,16,18,16), Margin = new Thickness(0,0,5,10) };
        var root = new Grid(); card.Child = root;
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });

        var info = new StackPanel { Margin = new Thickness(0,0,18,0) };
        var heading = new DockPanel { Margin = new Thickness(0,0,0,7) };
        var image = GetAppIcon(first.Key);
        if (image != null)
        {
            var icon = new Image { Source = image, Width = 28, Height = 28 };
            var tile = new Border { Child = icon, Width = 40, Height = 40, CornerRadius = new CornerRadius(11), Background = Brush("#29354B"), Margin = new Thickness(0,0,10,0) };
            DockPanel.SetDock(tile, Dock.Left); heading.Children.Add(tile);
        }
        heading.Children.Add(new TextBlock { Text = first.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        info.Children.Add(heading);
        var state = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,4) };
        state.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Brush(active ? "#82ACFF" : "#71879B"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,6,0) });
        state.Children.Add(Label(active ? "Sessão ativa" : "Sessão inativa", 12, active ? "#82ACFF" : "#9AABBD"));
        info.Children.Add(state);
        var activeOutputs = sessions.Where(s => s.Active).Select(s => s.DeviceName).Distinct().ToArray();
        info.Children.Add(Label(activeOutputs.Length == 0 ? "Saída em uso: sem sessão ativa" : "Sessões ativas em: " + string.Join(", ", activeOutputs), 12));
        info.Children.Add(Label($"Sessões registradas: {sessions.Select(s => s.DeviceId).Distinct().Count()}" + (first.System ? " · Sistema" : $" · PID: {string.Join(", ", pids)}"), 11));
        root.Children.Add(info);
        var separator = new Border { BorderBrush = Brush("#30394C"), BorderThickness = new Thickness(0,0,1,0), Margin = new Thickness(0,2,9,2), IsHitTestVisible = false };
        root.Children.Add(separator);

        // Only a deliberate click commits a change. Refreshing never writes preferences.
        var route = new StackPanel { Margin = new Thickness(0,0,18,0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(route, 1); root.Children.Add(route);
        route.Children.Add(Label("Saída preferida"));
        var choices = new List<Output> { new("", "Padrão do Windows") };
        choices.AddRange(snap.Outputs);
        var selected = new ComboBox { ItemsSource = choices, DisplayMemberPath = "Name", Margin = new Thickness(0,5,0,6), IsEnabled = policy != null && pids.Length > 0 };
        route.Children.Add(selected);
        string? preference = null;
        bool mixed = false;
        if (policy != null && pids.Length > 0)
        {
            try
            {
                var values = pids.SelectMany(pid => new[] { policy.Get(pid,0), policy.Get(pid,1) }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                mixed = values.Length > 1;
                if (!mixed) preference = values[0];
            }
            catch { }
        }
        if (preference != null)
            selected.SelectedItem = choices.FirstOrDefault(o => string.Equals(o.Id, preference, StringComparison.OrdinalIgnoreCase));
        if (selected.SelectedIndex < 0)
            route.Children.Add(Label(first.System ? "Gerenciado pelo Windows" : mixed ? "Preferências diferentes" : preference != null ? "Saída salva indisponível" : "Preferência não lida", 11));
        var apply = new Button { Content = "Aplicar saída", HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Brush("#263C5E"), BorderBrush = Brush("#476DAB"), Foreground = Brush("#B9D0FF"),
            IsEnabled = policy != null && pids.Length > 0 };
        if (!apply.IsEnabled) apply.ClearValue(Control.ForegroundProperty);
        if (first.System) apply.ToolTip = "O áudio do sistema usa o mixer do Windows.";
        route.Children.Add(apply);
        apply.Click += (_, _) =>
        {
            if (selected.SelectedItem is not Output destination) { Status("Escolha uma saída.", true); return; }
            // Refresh PIDs before writing, protecting against exited or reused process IDs.
            try
            {
                var fresh = AudioEngine.Read();
                if (destination.Id != "" && !fresh.Outputs.Any(o => o.Id == destination.Id)) { Status("Saída desconectada. Atualize.", true); return; }
                var live = fresh.Sessions.Where(s => !s.System && s.Key == first.Key && pids.Contains(s.Pid)).Select(s => s.Pid).Distinct().ToArray();
                if (live.Length == 0) { Status("Sessão encerrada. Atualize.", true); return; }
                int ok = 0; var errors = new List<string>();
                foreach (uint pid in live)
                {
                    try { policy!.Set(pid, destination.Id); ok++; }
                    catch (Exception ex) { errors.Add($"{pid}: {ex.Message}"); }
                }
                Status(errors.Count == 0
                    ? $"Preferência solicitada para {first.Name}: {destination.Name} ({ok} processo(s)). Caso não mude, reabra o app."
                    : $"Alteração parcial: {ok}/{live.Length}. {string.Join("; ", errors)}", errors.Count > 0);
                Refresh(true, true);
            }
            catch (Exception ex) { Status(ex.Message, true); }
        };

        var vol = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(vol,2); root.Children.Add(vol);
        var available = sessions.Where(s => s.Volume.HasValue).ToList();
        bool hasVolume = available.Count != 0;
        double percent = hasVolume ? available[0].Volume!.Value * 100 : 0;
        var valueText = Label(hasVolume ? $"Volume · {percent:0}%" : "Volume indisponível", 13, "#D6E0EF");
        vol.Children.Add(valueText);
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = percent, IsEnabled = hasVolume, Margin = new Thickness(0,5,0,5) };
        vol.Children.Add(slider);
        slider.ValueChanged += (_, _) =>
        {
            valueText.Text = $"Volume · {slider.Value:0}%";
            pendingVolumes[first.Key] = (float)(slider.Value / 100);
            volumeTimer.Stop(); volumeTimer.Start();
        };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; vol.Children.Add(buttons);
        var meter = new ProgressBar { Minimum = 0, Maximum = 1, Height = 12, Margin = new Thickness(0,5,0,8),
            Foreground = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#4D82E8"), (Color)ColorConverter.ConvertFromString("#79E4C2"), 0), Background = Brush("#10151F"), BorderThickness = new Thickness(0) };
        vol.Children.Insert(vol.Children.Count - 1, meter);
        if (peakSampler != null && peakSampler.Latest.TryGetValue(first.Key, out var initialPeak)) meter.Value = initialPeak;
        meters[first.Key] = meter;
        var meterLabel = Label("Pico de sinal", 11);
        vol.Children.Insert(vol.Children.Count - 2, meterLabel);
        bool anyMute = sessions.Any(s=>s.Muted.HasValue);
        var mute = new CheckBox { Content = "Mudo", IsThreeState = false, IsChecked = anyMute && sessions.Where(s=>s.Muted.HasValue).All(s=>s.Muted==true),
            IsEnabled = anyMute, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(mute);
        mute.Click += (_, _) => { FlushVolumes(); WriteVolume(first.Key, null, mute.IsChecked == true); };
        return card;
    }

    private void WriteVolume(string key, float? value, bool? mute)
    {
        try
        {
            var r = AudioEngine.SetVolume(key, value, mute);
            Status(r.count == 0 || r.errors.Count > 0
                ? $"{r.count} sessão(ões) alterada(s); {r.errors.Count} erro(s). " + string.Join("; ", r.errors.Take(2))
                : $"Volume atualizado em {r.count} sessão(ões).", r.count == 0 || r.errors.Count > 0);
        }
        catch (Exception ex) { Status(ex.Message, true); }
    }

    private void FlushVolumes()
    {
        volumeTimer.Stop();
        var batch = pendingVolumes.ToArray();
        pendingVolumes.Clear();
        foreach (var (key, value) in batch) WriteVolume(key, value, null);
    }

    private void UpdateMeters()
    {
        if (!IsVisible || peakSampler == null) return;
        var peaks = peakSampler.Latest;
        foreach (var (key, meter) in meters)
        {
            float target = peaks.TryGetValue(key, out var value) ? value : 0f;
            // Immediate attack; quick decay avoids hard jumps between samples.
            double next = target >= meter.Value ? target : target + (meter.Value - target) * 0.62;
            if (next < 0.005) next = 0;
            meter.Value = next;
        }
    }
}
