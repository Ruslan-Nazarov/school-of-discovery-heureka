using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Discovery.Agents;
using Discovery.Content;
using Discovery.Desktop.Services;
using Discovery.Domain.Models;
using Discovery.Domain.Units;
using Discovery.Instruments;
using Discovery.Persistence;

namespace Discovery.Desktop;

public sealed class ObservationRowView
{
    public string Id { get; init; } = "";
    public string RunId { get; init; } = "";
    public string QuantityName { get; init; } = "";
    public string ObservedDisplay { get; init; } = "";
    public string UncDisplay { get; init; } = "";
    public string InstrumentId { get; init; } = "";
    public string CalibrationId { get; init; } = "";
    public string IsHeldOut { get; init; } = "";
    public string TimestampDisplay { get; init; } = "";
}

public partial class MainWindow : Window
{
    public WorkshopController Controller { get; }
    private readonly DispatcherTimer _simTimer;
    private DateTime _lastTick = DateTime.UtcNow;
    private bool _prevTicking = false;
    private bool _uiInitialized = false;

    public MainWindow() : this(new WorkshopController()) { }

    public MainWindow(WorkshopController controller)
    {
        Controller = controller;
        InitializeComponent();

        Controller.SoundEngine.AudioSubtitleRaised += msg =>
            Dispatcher.Invoke(() => AudioSubtitleText.Text = msg);

        WorkshopViewport.PendulumAngleDraggedDeg += deg =>
        {
            if (Controller.CurrentParameters.ContainsKey("angle"))
            {
                Controller.SetParameterWithUndo("angle", deg, "deg");
                BuildVariableControls();
                UpdateViewportScene();
            }
        };

        PopulateStaticCatalogs();
        _uiInitialized = true;
        RefreshAllBindings();
        SwitchToScreen(2); // Start directly on interactive Workshop (with Museum 1 click away)

        _simTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16) // 60 FPS visual update; physics time step is independent
        };
        _simTimer.Tick += OnSimTick;
        _simTimer.Start();
    }

    public double GetWorkshopViewportWidth() => WorkshopViewport.ActualWidth;

    public void SwitchToScreen(int index)
    {
        if (index >= 0 && index < MainTabControl.Items.Count)
        {
            MainTabControl.SelectedIndex = index;
            foreach (var child in NavBarPanel.Children.OfType<Button>())
            {
                bool active = int.TryParse(child.Tag?.ToString(), out int tag) && tag == index;
                child.Style = active ? (Style)FindResource("PrimaryActionButton") : (Style)FindResource(typeof(Button));
            }
        }
    }

    private void OnSimTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Min(0.05, (now - _lastTick).TotalSeconds);
        _lastTick = now;

        if (Controller.IsPlaying)
        {
            Controller.SimTimeSeconds += dt * Controller.PlaybackSpeed;
            UpdateViewportScene();
        }
    }

    private void UpdateViewportScene()
    {
        var state = Controller.GetVisualState();
        var compState = DualPendulumCheck.IsChecked == true ? Controller.GetVisualState(heavyComparison: true) : null;
        string instName = Controller.InstrumentCatalog.TryGet(Controller.SelectedInstrumentId, out var p) && p is not null
            ? p.NameRu : Controller.SelectedInstrumentId;

        if (state.IsCollidingOrTicking && !_prevTicking && Controller.IsPlaying)
        {
            Controller.SoundEngine.TriggerEvent(Controller.CurrentScenario.SoundEventId,
                $"Событие модели ({Controller.CurrentScenario.Code}) при t={state.SimTimeSeconds:F2} с");
        }
        _prevTicking = state.IsCollidingOrTicking;

        bool dark = Controller.Settings.Theme != "light";
        WorkshopViewport.UpdateScene(state, Controller.CurrentProject.World.EraYear, instName,
            Controller.CurrentProject.Apparatus, 1.0, ShowVectorsCheck.IsChecked == true,
            false, null, dark, Controller.Settings.ReducedMotion);

        DetailedViewport.UpdateScene(state, Controller.CurrentProject.World.EraYear, instName,
            Controller.CurrentProject.Apparatus, ZoomSlider.Value, ShowVectorsCheck.IsChecked == true,
            DualPendulumCheck.IsChecked == true, compState, dark, Controller.Settings.ReducedMotion);
    }

    private void PopulateStaticCatalogs()
    {
        // Museum Era Cards (5 eras)
        EraCardsPanel.Children.Clear();
        foreach (var era in Controller.HistoricalCatalog.Eras)
        {
            int count = Controller.ExperimentCatalog.GetByEra(era.CampaignYear).Count;
            var card = new Border
            {
                Width = 240,
                Margin = new Thickness(6),
                Padding = new Thickness(12),
                Background = new SolidColorBrush(Color.FromRgb(0x29, 0x30, 0x37)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = $"{era.CampaignYear} г. · {era.NameRu}", FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C)), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = era.MainConflictRu, Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xD2, 0xC5)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6), FontSize = 12 });
            sp.Children.Add(new TextBlock { Text = $"Опытов в эпохе: {count}", Foreground = new SolidColorBrush(Color.FromRgb(0x4B, 0x84, 0xA5)), FontSize = 12 });
            var btn = new Button { Content = $"Открыть эпоху {era.CampaignYear}", Margin = new Thickness(0, 8, 0, 0) };
            int eraYear = era.CampaignYear;
            btn.Click += (_, _) =>
            {
                var firstExp = Controller.ExperimentCatalog.GetByEra(eraYear).First();
                Controller.StartNewExpedition(firstExp.Code, eraYear, true, false, 101, DifficultyLayer.Investigation, GameMode.Researcher, AutonomyMode.AutonomousLimited);
                RefreshAllBindings();
                SwitchToScreen(2);
            };
            sp.Children.Add(btn);
            card.Child = sp;
            EraCardsPanel.Children.Add(card);
        }

        // Expedition Creator Experiment List (all 24 experiments)
        CreatorExperimentCombo.Items.Clear();
        foreach (var exp in Controller.ExperimentCatalog.All)
        {
            CreatorExperimentCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{exp.Code} — {exp.TitleRu} ({exp.EraYear}{(exp.IsCampaignMission ? ", кампания" : ", доп.")})",
                Tag = exp.Code
            });
        }
        CreatorExperimentCombo.SelectedIndex = 0;

        // History cards
        HistoryCardsGrid.ItemsSource = Controller.HistoricalCatalog.Cards;

        // Default Scenario JSON template in Screen 9 Editor
        ScenarioEditorBox.Text = JsonSerializer.Serialize(new
        {
            schema_version = "1.0.0",
            id = "custom_pendulum_user",
            title_ru = "Пользовательский маятник",
            era_year = 1600,
            strict_history = true,
            scientific_model_id = "nonlinear_pendulum_v1",
            question_ru = "Как меняется период при увеличенном затухании?",
            apparatus_catalog_ids = new[] { "pendulum_stand", "period_timer" },
            controllable_variables = new[] { new { name = "length", unit = "m", minimum = 0.2, maximum = 3.0 } },
            measurable_variables = new[] { new { name = "period", unit = "s" } },
            source_refs = new[] { new { url = "https://plato.stanford.edu/archives/spr2026/entries/galileo/", evidence_level = "academic" } },
            assumptions = new[] { "Точечный груз, нерастяжимый подвес" },
            validation = new { out_of_sample = true, minimum_alternatives = 2, minimum_repeats = 3 }
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    public void RefreshAllBindings()
    {
        if (!_uiInitialized) return;
        var world = Controller.CurrentProject.World;
        var spec = Controller.CurrentScenario;

        TopEraText.Text = $"ЭПОХА {world.EraYear} · {spec.Code}: {spec.TitleRu}";
        TopModeText.Text = $"Режим: {world.Mode} | Сложность: {world.Difficulty}";
        CounterfactualBadge.Visibility = world.CounterfactualBranch ? Visibility.Visible : Visibility.Collapsed;
        OfflineStatusText.Text = Controller.LlmAdapter.OnlineOptInEnabled ? "LLM OPT-IN ВКЛЮЧЁН" : "АВТОНОМНЫЙ ОФЛАЙН";
        BudgetHudText.Text = $"Бюджет: {world.Budget.FundsRemaining:F0} | Время: {world.Budget.LabHoursRemaining:F1} ч | Сид: {world.Seed}";
        FooterStatusText.Text = Controller.LastStatusMessage;
        StoragePathText.Text = $"БД: {Path.GetFileName(Controller.Repository.DatabasePath)}";

        WorkshopQuestionText.Text = spec.QuestionRu;
        ApparatusAssumptionsText.Text = "Допущения и границы:\n• " + string.Join("\n• ", spec.Assumptions.Concat(spec.ModelLimits));

        // Permitted instruments
        var permitted = Controller.GetPermittedInstruments();
        WorkshopInstrumentCombo.ItemsSource = permitted;
        WorkshopInstrumentCombo.DisplayMemberPath = "NameRu";
        WorkshopInstrumentCombo.SelectedItem = permitted.FirstOrDefault(p => p.Id == Controller.SelectedInstrumentId) ?? permitted.FirstOrDefault();

        BuildVariableControls();
        UpdateViewportScene();

        // Observations bound 1:1 to Chart AND Table (UX-04)
        var rowViews = Controller.CurrentProject.Observations.Select(o => new ObservationRowView
        {
            Id = o.Id,
            RunId = o.RunId,
            QuantityName = o.QuantityName,
            ObservedDisplay = $"{o.Observed.ToSiValue():G6} {o.Observed.Unit}",
            UncDisplay = $"±{o.Observed.ToSiUncertainty():G3}",
            InstrumentId = o.InstrumentId,
            CalibrationId = o.CalibrationId,
            IsHeldOut = o.IsHeldOut ? "Да" : "Нет",
            TimestampDisplay = o.RecordedAt.ToString("HH:mm:ss")
        }).ToList();

        WorkshopMiniTable.ItemsSource = rowViews;
        FullMeasurementsGrid.ItemsSource = rowViews;

        var xSpec = spec.ControllableVariables.First(v => v.Name == spec.IndependentVar);
        string xDispUnit = Controller.UseHistoricalDisplayUnits && xSpec.Unit == "m" ? "braccio" : xSpec.Unit;
        string yUnit = Controller.CurrentProject.Observations.FirstOrDefault()?.Observed.Unit ?? spec.MeasurableVariables[0].Unit;
        bool dark = Controller.Settings.Theme != "light";

        WorkshopChart.SetData(Controller.CurrentProject.Observations, Controller.CurrentFits, Controller.LastEvaluation, spec.IndependentVar, xDispUnit, yUnit, dark, showResiduals: false);
        HypothesesResidualChart.SetData(Controller.CurrentProject.Observations, Controller.CurrentFits, Controller.LastEvaluation, spec.IndependentVar, xDispUnit, yUnit, dark, showResiduals: true);

        HypothesesGrid.ItemsSource = null;
        HypothesesGrid.ItemsSource = Controller.CurrentProject.Hypotheses;
        WorkshopHypothesesList.ItemsSource = Controller.CurrentProject.Hypotheses.Select(h => $"[{h.PosteriorWeight:F2}] {h.FormulaExpression} ({h.Status})").ToList();

        // Stats Summary
        var summary = Controller.GetMeasurementSummary();
        StatsSummaryText.Text = summary.Count == 0
            ? "Пока нет измерений."
            : $"n={summary.Count} | Среднее={summary.Mean:G5} | Медиана={summary.Median:G5} | SD={summary.StandardDeviation:G4} | SE={summary.StandardError:G4} | 95% ДИ=±{summary.Ci95HalfWidth:G4} ({summary.IntervalAssumption})";

        // Agent Trace
        AgentStateBadge.Text = $"Состояние: {Controller.ActiveAgent.State.LifecycleState}";
        AgentTraceList.ItemsSource = Controller.ActiveAgent.State.DecisionTrace
            .Select(t => $"#{t.StepIndex} [{t.State}] {t.ActionKind}: {t.ReasonRu}").ToList();

        // Timeline
        TimelineList.ItemsSource = Controller.Timeline.Records
            .Select(r => $"[{r.Year} · {r.Layer}] {r.TitleRu}: {r.DetailsRu}").ToList();

        // Saved projects, discoveries, diary, events
        SavedProjectsList.ItemsSource = Controller.Repository.ListProjects()
            .Select(p => $"{p.ProjectName} [{p.BranchName}] — {p.ObservationCount} изм., {p.DiscoveryCount} откр. | {p.ProjectId}").ToList();
        DiscoveriesAtlasList.ItemsSource = Controller.CurrentProject.Discoveries
            .Select(d => $"{d.TitleRu} [{d.Strength}, Качество={d.QualityScores.WeightedSummary:F1}/100] SHA={d.PrecommittedPredictionSha256[..10]}").ToList();
        DiaryEntriesList.ItemsSource = Controller.CurrentProject.DiaryEntries
            .Select(d => $"[{d.ErrorTag}] {d.Title}: {d.Body}").ToList();
        EventReplayList.ItemsSource = Controller.CurrentProject.Events
            .Select(ev => $"#{ev.Sequence} {ev.EventType} @t={ev.SimTimeSeconds:F2}s | sha={ev.HashSha256[..12]}").ToList();
    }

    private void BuildVariableControls()
    {
        WorkshopVariablesPanel.Children.Clear();
        foreach (var v in Controller.CurrentScenario.ControllableVariables)
        {
            double currentVal = Controller.CurrentParameters.TryGetValue(v.Name, out var qty)
                ? UnitConverter.Convert(qty.ToSiValue(), qty.Unit, v.Unit)
                : v.DefaultValue;

            string unitLabel = Controller.UseHistoricalDisplayUnits && v.Unit == "m"
                ? $"braccio (~{UnitConverter.Convert(currentVal, "m", "braccio"):F2})"
                : v.Unit;

            var lbl = new TextBlock { Text = $"{v.DisplayNameRu}: {currentVal:G4} {unitLabel}", FontSize = 12, Margin = new Thickness(0, 4, 0, 1) };
            var slider = new Slider
            {
                Minimum = v.Minimum,
                Maximum = v.Maximum,
                Value = Math.Clamp(currentVal, v.Minimum, v.Maximum),
                TickFrequency = (v.Maximum - v.Minimum) / 20.0
            };
            string varName = v.Name;
            string varUnit = v.Unit;
            slider.ValueChanged += (_, args) =>
            {
                Controller.SetParameterWithUndo(varName, Math.Round(args.NewValue, 4), varUnit);
                double disp = Controller.UseHistoricalDisplayUnits && varUnit == "m"
                    ? UnitConverter.Convert(args.NewValue, "m", "braccio") : args.NewValue;
                lbl.Text = $"{v.DisplayNameRu}: {disp:G4} {(Controller.UseHistoricalDisplayUnits && varUnit == "m" ? "braccio" : varUnit)}";
                UpdateViewportScene();
            };
            WorkshopVariablesPanel.Children.Add(lbl);
            WorkshopVariablesPanel.Children.Add(slider);
        }
    }

    // --- EVENT HANDLERS ---
    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int idx))
            SwitchToScreen(idx);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox or PasswordBox) return;
        if (e.Key == Key.Space) { PlayPause_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { SaveProject_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Undo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Redo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.S) { StepSim_Click(this, new RoutedEventArgs()); }
        else if (e.Key == Key.R) { ResetSim_Click(this, new RoutedEventArgs()); }
        else if (e.Key == Key.M) { MeasureOnce_Click(this, new RoutedEventArgs()); }
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        Controller.Repository.SaveProjectAtomic(Controller.CurrentProject);
        Controller.LastStatusMessage = "Проект атомарно сохранён в SQLite WAL + резервная копия.";
        RefreshAllBindings();
    }

    private void ContinueLast_Click(object sender, RoutedEventArgs e)
    {
        var first = Controller.Repository.ListProjects().FirstOrDefault();
        if (first is not null)
        {
            var loaded = Controller.Repository.LoadProjectWithRecovery(first.ProjectId);
            if (loaded is not null)
            {
                Controller.StartNewExpedition(loaded.World.ScenarioId.Split('_')[0], loaded.World.EraYear,
                    loaded.World.StrictHistory, loaded.World.CounterfactualBranch, loaded.World.Seed,
                    loaded.World.Difficulty, loaded.World.Mode, loaded.World.Autonomy);
            }
        }
        RefreshAllBindings();
        SwitchToScreen(2);
    }

    private void StartFreeSandbox_Click(object sender, RoutedEventArgs e)
    {
        Controller.StartNewExpedition("E01", 1900, strictHistory: false, counterfactual: true, seed: 777,
            DifficultyLayer.Investigation, GameMode.Researcher, AutonomyMode.AutonomousLimited, resourceScarcity: false,
            customProjectName: "Свободная лаборатория (без ограничений эпохи)");
        RefreshAllBindings();
        SwitchToScreen(2);
    }

    private void StartDailyChallenge_Click(object sender, RoutedEventArgs e)
    {
        Controller.StartNewExpedition("E01", 1600, strictHistory: true, counterfactual: false, seed: 2026,
            DifficultyLayer.Investigation, GameMode.Student, AutonomyMode.Collaborative);
        Controller.SetParameterWithUndo("angle", 60.0, "deg");
        RefreshAllBindings();
        SwitchToScreen(2);
    }

    private void SavedProjectsList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SavedProjectsList.SelectedItem is string s && s.Contains('|'))
        {
            string pid = s.Split('|')[^1].Trim();
            var loaded = Controller.Repository.LoadProjectWithRecovery(pid);
            if (loaded is not null)
            {
                Controller.StartNewExpedition(loaded.World.ScenarioId.Split('_')[0], loaded.World.EraYear,
                    loaded.World.StrictHistory, loaded.World.CounterfactualBranch, loaded.World.Seed,
                    loaded.World.Difficulty, loaded.World.Mode, loaded.World.Autonomy);
                RefreshAllBindings();
                SwitchToScreen(2);
            }
        }
    }

    private void CreatorExperimentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CreatorExperimentCombo.SelectedItem is ComboBoxItem item && item.Tag is string code)
        {
            var spec = Controller.ExperimentCatalog.GetByCode(code);
            CreatorDescText.Text = $"{spec.QuestionRu}\n\nДопущения: {string.Join(" ", spec.Assumptions)}";
        }
    }

    private void LaunchCreatedExpedition_Click(object sender, RoutedEventArgs e)
    {
        string code = (CreatorExperimentCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "E01";
        int era = int.Parse((CreatorEraCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1600", CultureInfo.InvariantCulture);
        var diff = Enum.Parse<DifficultyLayer>((CreatorDifficultyCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Investigation");
        var mode = Enum.Parse<GameMode>((CreatorModeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Researcher");
        ulong seed = ulong.TryParse(CreatorSeedBox.Text, out ulong s) ? s : 101;
        double g = double.TryParse(CreatorGravityBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double gv) ? Math.Clamp(gv, 0.5, 50) : 9.80665;

        Controller.StartNewExpedition(code, era,
            CreatorStrictHistoryCheck.IsChecked == true,
            CreatorCounterfactualCheck.IsChecked == true,
            seed, diff, mode, AutonomyMode.AutonomousLimited, g,
            CreatorScarcityCheck.IsChecked == true);
        RefreshAllBindings();
        SwitchToScreen(2);
    }

    private void WorkshopInstrumentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_uiInitialized && WorkshopInstrumentCombo.SelectedItem is InstrumentProfile p)
            Controller.SelectedInstrumentId = p.Id;
    }

    private void PlaceInstrumentOnBench_Click(object sender, RoutedEventArgs e)
    {
        if (WorkshopInstrumentCombo.SelectedItem is InstrumentProfile p)
        {
            Controller.CurrentProject.Apparatus.Add(new ApparatusItemPlacement(
                $"bench_{Controller.CurrentProject.Apparatus.Count + 1}", p.Id, p.NameRu,
                36 + (Controller.CurrentProject.Apparatus.Count % 4) * 116, 315, true, new Dictionary<string, double>()));
            UpdateViewportScene();
        }
    }

    private void HistoricalUnitsCheck_Changed(object sender, RoutedEventArgs e)
    {
        Controller.UseHistoricalDisplayUnits = HistoricalUnitsCheck.IsChecked == true;
        RefreshAllBindings();
    }

    private void RepeatsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_uiInitialized && RepeatsCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int r))
            Controller.SelectedRepeats = r;
    }

    private void SpeedCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_uiInitialized && SpeedCombo.SelectedItem is ComboBoxItem item && double.TryParse(item.Tag?.ToString(), out double s))
            Controller.PlaybackSpeed = s;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        Controller.IsPlaying = !Controller.IsPlaying;
        PlayPauseBtn.Content = Controller.IsPlaying ? "⏸ Пауза (Space)" : "▶ Пуск (Space)";
    }

    private void StepSim_Click(object sender, RoutedEventArgs e)
    {
        Controller.IsPlaying = false;
        PlayPauseBtn.Content = "▶ Пуск (Space)";
        Controller.SimTimeSeconds += 0.1;
        UpdateViewportScene();
    }

    private void ResetSim_Click(object sender, RoutedEventArgs e)
    {
        Controller.SimTimeSeconds = 0.0;
        Controller.ResetParametersToScenarioDefaults();
        RefreshAllBindings();
    }

    private void Undo_Click(object sender, RoutedEventArgs e) { if (Controller.Undo()) RefreshAllBindings(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { if (Controller.Redo()) RefreshAllBindings(); }

    private void MeasureOnce_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Controller.MeasureOnce();
            RefreshAllBindings();
        }
        catch (Exception ex)
        {
            Controller.LastStatusMessage = $"Ошибка измерения: {ex.Message}";
            FooterStatusText.Text = Controller.LastStatusMessage;
        }
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Controller.CalibrateSelectedInstrument();
            RefreshAllBindings();
        }
        catch (Exception ex)
        {
            Controller.LastStatusMessage = $"Ошибка калибровки: {ex.Message}";
            FooterStatusText.Text = Controller.LastStatusMessage;
        }
    }

    private void CommitPredictionOnly_Click(object sender, RoutedEventArgs e)
    {
        try { Controller.CommitCurrentPrediction(); RefreshAllBindings(); }
        catch (Exception ex) { Controller.LastStatusMessage = ex.Message; FooterStatusText.Text = ex.Message; }
    }

    private void CommitAndTest_Click(object sender, RoutedEventArgs e)
    {
        try { Controller.RunHeldOutVerification(); RefreshAllBindings(); }
        catch (Exception ex) { Controller.LastStatusMessage = ex.Message; FooterStatusText.Text = ex.Message; }
    }

    private void PublishDiscovery_Click(object sender, RoutedEventArgs e)
    {
        try { Controller.PublishDiscovery(); RefreshAllBindings(); }
        catch (Exception ex) { Controller.LastStatusMessage = ex.Message; FooterStatusText.Text = ex.Message; }
    }

    private void RunOfflineAgent_Click(object sender, RoutedEventArgs e)
    {
        Controller.RunOfflineBlindScientist();
        RefreshAllBindings();
    }

    private void RunDispute_Click(object sender, RoutedEventArgs e)
    {
        Controller.RunAgentDispute();
        RefreshAllBindings();
        SwitchToScreen(6);
    }

    private void WhyThisExperiment_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(Controller.LastAgentRationale, "Обоснование выбора опыта (проверяемые данные)", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void GoToHypotheses_Click(object sender, RoutedEventArgs e) => SwitchToScreen(5);

    private void HintL1_Click(object sender, RoutedEventArgs e)
    {
        var h = Controller.RequestHint(HintLevel.GuidingQuestion);
        Controller.LastStatusMessage = $"Подсказка L1: {h.ResponseRu}";
        RefreshAllBindings();
    }

    private void HintL3_Click(object sender, RoutedEventArgs e)
    {
        var h = Controller.RequestHint(HintLevel.SuggestDiscriminatingExperiment);
        Controller.LastStatusMessage = $"Подсказка L3: {h.ResponseRu}";
        RefreshAllBindings();
    }

    private async void AskLlmResearcher_Click(object sender, RoutedEventArgs e)
    {
        string ctx = $"Измерений={Controller.CurrentProject.Observations.Count}; гипотеза={(Controller.CurrentProject.Hypotheses.FirstOrDefault()?.FormulaExpression ?? "нет")}";
        var res = await Controller.LlmAdapter.AskResearcherAsync(LlmUserPromptBox.Text, ctx, Controller.CurrentScenario, Controller.ActiveAgent);
        LlmDisclosureLabel.Text = res.DisclosureBadgeRu;
        LlmDialogueOutputBox.Text = res.MessageRu + (res.Warnings.Count > 0 ? "\n\nПредупреждения:\n• " + string.Join("\n• ", res.Warnings) : "");
    }

    private void SaveSnapshot_Click(object sender, RoutedEventArgs e)
    {
        string sid = Controller.Repository.SaveNamedSnapshot(Controller.CurrentProject, $"Снимок {DateTime.Now:HH:mm:ss}");
        Controller.LastStatusMessage = $"Сохранён именованный снимок {sid}.";
        RefreshAllBindings();
    }

    private void ForkBranch_Click(object sender, RoutedEventArgs e)
    {
        var forked = Controller.Repository.ForkBranch(Controller.CurrentProject, $"alt_{DateTime.Now:HHmmss}", counterfactualBranch: true);
        Controller.LastStatusMessage = $"Создана контрфактическая ветвь: {forked.ProjectName}.";
        RefreshAllBindings();
    }

    private void AddDiaryEntry_Click(object sender, RoutedEventArgs e)
    {
        string tag = (DiaryTagCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Заметка";
        Controller.CurrentProject.DiaryEntries.Add(new PlayerDiaryEntry(
            $"diary_{Controller.CurrentProject.DiaryEntries.Count + 1}", DateTimeOffset.UtcNow, DiaryTitleBox.Text, DiaryBodyBox.Text, tag));
        Controller.Repository.SaveProjectAtomic(Controller.CurrentProject);
        RefreshAllBindings();
    }

    private void ExportCsvQuick_Click(object sender, RoutedEventArgs e) => ExportFullArchive_Click(sender, e);

    private void ExportFullArchive_Click(object sender, RoutedEventArgs e)
    {
        string outDir = Path.Combine(Controller.Repository.SandboxRoot, "exports", $"{Controller.CurrentScenario.Code}_{DateTime.Now:yyyyMMdd_HHmmss}");
        var res = Controller.ExportBundle(outDir);
        ExportResultText.Text = $"Экспорт завершён:\nZIP: {res.ArchiveZipPath}\nHTML: {res.HtmlReportPath}\nCSV: {res.CsvPath}\nSHA256: {res.ManifestSha256}";
        Controller.LastStatusMessage = "Научный архив успешно экспортирован.";
        RefreshAllBindings();
    }

    private void ValidateCustomScenario_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SchemaValidator.ValidateScenarioJson(ScenarioEditorBox.Text);
            ScenarioValidationStatusText.Text = "PASS: JSON сценария полностью соответствует схеме scenario-v1.schema.json.";
            ScenarioValidationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x78, 0xB8, 0x7A));
        }
        catch (Exception ex)
        {
            ScenarioValidationStatusText.Text = $"ОШИБКА СХЕМЫ: {ex.Message}";
            ScenarioValidationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C));
        }
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (_uiInitialized) UpdateViewportScene(); }
    private void DetailToggle_Changed(object sender, RoutedEventArgs e) { if (_uiInitialized) UpdateViewportScene(); }

    private void SettingsScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiInitialized) return;
        double scale = e.NewValue;
        UiScaleTransform.ScaleX = scale;
        UiScaleTransform.ScaleY = scale;
        SettingsScaleLabel.Text = $"{scale * 100:F0}%";
        Controller.Settings = Controller.Settings with { UiScale = scale };
    }

    private void SettingsChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiInitialized) return;
        string lang = (SettingsLangCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ru";
        string theme = (SettingsThemeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "dark";
        bool sound = SettingsSoundCheck.IsChecked == true;
        bool sonif = SettingsSonificationCheck.IsChecked == true;
        bool redMot = SettingsReducedMotionCheck.IsChecked == true;
        bool cloudOptIn = SettingsCloudOptInCheck.IsChecked == true;

        Controller.Settings = Controller.Settings with
        {
            Language = lang, Theme = theme, SoundEnabled = sound,
            SonificationEnabled = sonif, ReducedMotion = redMot, CloudLlmOptIn = cloudOptIn
        };
        Controller.SoundEngine.SoundEnabled = sound;
        Controller.SoundEngine.SonificationEnabled = sonif;
        Controller.LlmAdapter.OnlineOptInEnabled = cloudOptIn;
        Title = LocalizationService.T("AppTitle", lang == "en" ? AppLanguage.En : AppLanguage.Ru);
        RefreshAllBindings();
    }

    private void SaveApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ApiKeyPasswordBox.Password))
        {
            Controller.CredentialStore.SaveSecret("llm_api_key", ApiKeyPasswordBox.Password);
            ApiKeyStatusText.Text = $"Ключ зашифрован Windows DPAPI ({CredentialStore.MaskSecret(ApiKeyPasswordBox.Password)}).";
            ApiKeyPasswordBox.Clear();
        }
    }

    private void DeleteApiKey_Click(object sender, RoutedEventArgs e)
    {
        Controller.CredentialStore.DeleteSecret();
        ApiKeyStatusText.Text = "Ключ удалён из хранилища DPAPI.";
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        Controller.Repository.SaveUserSettings(Controller.Settings);
        Controller.LastStatusMessage = "Настройки сохранены в SQLite (без секретов и телеметрии).";
        RefreshAllBindings();
    }
}
