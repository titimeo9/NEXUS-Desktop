using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Nexus.App
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _timer;
        private ulong _previousIdle, _previousKernel, _previousUser;

        private readonly List<double> _cpuHistory = new();
        private readonly List<double> _ramHistory = new();
        private readonly List<double> _gpuHistory = new();
        private readonly List<PerformanceCounter> _gpuCounters = new();
        private readonly List<AppEntry> _allApps = new();

        private int _gpuRefreshTicks;
        private const int MaxPoints = 60;

        // TUTORIEL
        private bool _tutorialCompleted;
        private const int CurrentTutorialVersion = 5;
        private int _tutorialVersion;
        private Grid? _tutorialOverlay;
        private System.Windows.Shapes.Path? _tutorialShade;
        private Border? _tutorialHighlight;
        private Border? _tutorialCard;
        private FrameworkElement? _tutorialTarget;
        private DispatcherTimer? _tutorialHighlightTimer;
        private int _tutorialStep;

        // ÉCRAN DE DÉMARRAGE
        private DispatcherTimer? _startupLoadingTimer;
        private Stopwatch? _startupClock;
        private bool _startupWelcomeShown;
        private bool _firstRunAtStartup;
        private int _startupTipIndex = -1;
        private bool _startupSheenStarted;
        private static readonly string[] StartupTips =
        {
            "Surveillez les courbes CPU, mémoire et GPU depuis le Monitoring.",
            "Le Benchmark mesure les performances de votre PC sans modifier vos fichiers.",
            "La page Optimisation propose des actions adaptées aux mesures de votre ordinateur.",
            "Vérifiez les applications au démarrage avant de les désactiver dans Windows.",
            "Le nettoyeur analyse les fichiers temporaires et demande confirmation avant suppression."
        };

        // FILE MANAGER
        private ListView? _fileList;
        private TextBox? _addressBox;
        private TextBox? _fileSearchBox;
        private TextBlock? _fileStatus;
        private TextBlock? _currentFolderTitle;

        private string _currentFolder = "";
        private readonly List<string> _backHistory = new();
        private readonly List<string> _forwardHistory = new();
        private List<string> _clipboardFiles = new();
        private bool _clipboardIsCut = false;

        private class FileEntry
        {
            public string Name { get; set; } = "";
            public string Type { get; set; } = "";
            public string Size { get; set; } = "";
            public string Modified { get; set; } = "";
            public string FullPath { get; set; } = "";
            public bool IsDirectory { get; set; }
        }

        // CLEANER
        private class CleanerCategory
        {
            public string Name { get; set; } = "";
            public string Description { get; set; } = "";
            public string Folder { get; set; } = "";
            public string Pattern { get; set; } = "*";
            public long Size { get; set; }
            public List<string> Files { get; set; } = new();
            public TextBlock? SizeLabel { get; set; }
        }

        private sealed class OptimizationRecommendation
        {
            public string Priority { get; init; } = "À examiner";
            public string Title { get; init; } = "";
            public string Description { get; init; } = "";
            public string ButtonText { get; init; } = "Ouvrir";
            public required Action Execute { get; init; }
        }

        // SETTINGS
        private readonly string _settingsFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NEXUS");

        private readonly string _settingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NEXUS",
            "settings.txt");

        private bool _loadingSettings;
        private bool _darkTheme = true;
        private string _accentColor = "#4C8DFF";

        private CheckBox? _darkThemeCheck;
        private ComboBox? _accentSelector;
        private TextBlock? _settingsStatus;

        // APP LAUNCHER
        private class AppEntry
        {
            public string Name { get; set; } = "";
            public string Publisher { get; set; } = "";
            public string ShortcutPath { get; set; } = "";
        }

        public MainWindow()
        {
            InitializeComponent();
            SetActiveNavigation(DashboardNavButton);
            Loaded += MainWindow_Loaded;

            LoadSettings();
            ApplyTheme();

            RefreshGpuCounters();
            DetectHardware();

            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };

            _timer.Tick += UpdateSystemInformation;
            _timer.Start();

            UpdateSystemInformation(null, EventArgs.Empty);
        }

        // TUTORIEL ET ANIMATIONS

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _firstRunAtStartup = !_tutorialCompleted;
            ApplicationShell.Visibility = Visibility.Collapsed;
            StartupLoadingOverlay.Visibility = Visibility.Visible;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(460))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            AnimateStartupElement(WindowTitleBar, 420, 4);

            AnimateStartupElement(StartupLoadingOverlay, 560, 0);
            AnimateStartupElement(StartupLoadingCard, 680, 24, 70,
                new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.12 });
            AnimateStartupMark();
            SetStartupTip(StartupTips[0], animate: false);
            _startupClock = Stopwatch.StartNew();
            _startupLoadingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _startupLoadingTimer.Tick += StartupLoadingTimer_Tick;
            _startupLoadingTimer.Start();
        }

        private static void AnimateStartupElement(
            FrameworkElement element,
            int durationMs,
            double offsetY,
            int delayMs = 0,
            IEasingFunction? easing = null)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 0;
            element.RenderTransform = new TranslateTransform(0, offsetY);

            easing ??= new CubicEase { EasingMode = EasingMode.EaseOut };
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = easing
            });
            element.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
            {
                From = offsetY,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = easing
            });
        }

        private void AnimateStartupMark()
        {
            ScaleTransform scale = new ScaleTransform(0.74, 0.74);
            StartupLogo.RenderTransformOrigin = new Point(0.5, 0.5);
            StartupLogo.RenderTransform = scale;
            BackEase easing = new BackEase
            {
                EasingMode = EasingMode.EaseOut,
                Amplitude = 0.24
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.74, 1, TimeSpan.FromMilliseconds(760))
            {
                BeginTime = TimeSpan.FromMilliseconds(120),
                EasingFunction = easing
            });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.74, 1, TimeSpan.FromMilliseconds(760))
            {
                BeginTime = TimeSpan.FromMilliseconds(120),
                EasingFunction = easing
            });
            StartupLogoRing.RenderTransformOrigin = new Point(0.5, 0.5);
            ScaleTransform ringScale = new ScaleTransform(0.72, 0.72);
            StartupLogoRing.RenderTransform = ringScale;
            ringScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.72, 1.24, TimeSpan.FromMilliseconds(1200))
                {
                    BeginTime = TimeSpan.FromMilliseconds(180),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            ringScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.72, 1.24, TimeSpan.FromMilliseconds(1200))
                {
                    BeginTime = TimeSpan.FromMilliseconds(180),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            StartupLogoRing.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.8, 0, TimeSpan.FromMilliseconds(1200))
                {
                    BeginTime = TimeSpan.FromMilliseconds(180)
                });
        }

        private void AnimateDashboardSections()
        {
            if (DashboardPage.Content is not Panel panel)
                return;

            int index = 0;
            foreach (UIElement child in panel.Children)
            {
                if (child is FrameworkElement element)
                    AnimateStartupElement(element, 480, 12, 170 + index++ * 90);
            }
        }

        private void StartupLoadingTimer_Tick(object? sender, EventArgs e)
        {
            if (_startupClock == null || _startupLoadingTimer == null)
                return;

            if (!_startupSheenStarted && StartupProgressTrack.ActualWidth > 0)
            {
                _startupSheenStarted = true;
                StartupProgressSheenTransform.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(-70, StartupProgressTrack.ActualWidth + 70,
                        TimeSpan.FromMilliseconds(1250))
                    {
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                    });
            }

            if (_startupWelcomeShown)
            {
                if (_startupClock.ElapsedMilliseconds >= 900)
                    CompleteStartupLoading();
                return;
            }

            long elapsed = _startupClock.ElapsedMilliseconds;
            double progress = Math.Clamp(elapsed / 5000d, 0, 1);
            double easedProgress = 1 - Math.Pow(1 - progress, 1.35);
            StartupProgressFill.Width = StartupProgressTrack.ActualWidth * easedProgress;
            StartupProgressPercent.Text = $"{progress * 100:F0} %";
            StartupStageLabel.Text = elapsed < 1200 ? "INITIALISATION" : "PRÉPARATION DE VOTRE ESPACE";

            int tipIndex = (int)(elapsed / 1150) % StartupTips.Length;
            if (tipIndex != _startupTipIndex)
            {
                _startupTipIndex = tipIndex;
                SetStartupTip(StartupTips[tipIndex]);
            }

            if (elapsed >= 5000)
                ShowStartupWelcome();
        }

        private void SetStartupTip(string text, bool animate = true)
        {
            if (!animate)
            {
                StartupLoadingTip.Text = text;
                StartupLoadingTip.Opacity = 1;
                return;
            }

            StartupLoadingTip.BeginAnimation(UIElement.OpacityProperty, null);
            StartupLoadingTip.Opacity = 0;
            StartupLoadingTip.Text = text;
            StartupLoadingTip.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void ShowStartupWelcome()
        {
            _startupWelcomeShown = true;
            _startupClock?.Restart();
            StartupProgressFill.Width = StartupProgressTrack.ActualWidth;
            StartupProgressPercent.Text = "100 %";
            StartupStageLabel.Text = "PRÊT";
            StartupLoadingTitle.Text = "Bienvenue dans NEXUS";
            StartupLoadingMessage.Text = _firstRunAtStartup
                ? "Votre espace est prêt. Le guide de découverte va commencer."
                : "Votre espace est prêt. Ouverture de l’application…";

            AnimateStartupElement(StartupLoadingTitle, 420, 12,
                easing: new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.12 });
            AnimateStartupElement(StartupLoadingMessage, 420, 9, 80);
            SetStartupTip(_firstRunAtStartup
                ? "Votre guide de découverte va commencer."
                : "Votre espace est prêt. Ouverture de NEXUS…");
        }

        private void CompleteStartupLoading()
        {
            _startupLoadingTimer?.Stop();
            _startupClock?.Stop();

            DoubleAnimation fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(340))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (_, _) =>
            {
                StartupLoadingOverlay.Visibility = Visibility.Collapsed;
                StartupLoadingOverlay.BeginAnimation(UIElement.OpacityProperty, null);
                StartupLoadingOverlay.Opacity = 1;

                ApplicationShell.Visibility = Visibility.Visible;
                SetActiveNavigation(DashboardNavButton);

                if (_firstRunAtStartup)
                {
                    OpenTutorial();
                }
                else
                {
                    AnimateStartupElement(ApplicationShell, 620, 18,
                        easing: new CubicEase { EasingMode = EasingMode.EaseOut });
                    AnimateDashboardSections();
                }
            };
            StartupLoadingOverlay.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximizeWindow_Click(sender, e);
                return;
            }

            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        }

        private void MinimizeWindow_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void ToggleMaximizeWindow_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void AnimatePage(FrameworkElement page)
        {
            if (page == null || !page.IsVisible)
                return;

            page.BeginAnimation(UIElement.OpacityProperty, null);
            page.Opacity = 0;
            page.RenderTransform = new TranslateTransform(0, 18);

            CubicEase ease = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            };

            DoubleAnimation fade = new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(380),
                EasingFunction = ease
            };

            DoubleAnimation slide = new DoubleAnimation
            {
                From = 18,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(480),
                EasingFunction = ease
            };

            page.BeginAnimation(UIElement.OpacityProperty, fade);
            page.RenderTransform.BeginAnimation(
                TranslateTransform.YProperty, slide);
        }

        private void OpenTutorial(bool force = false)
        {
            if (_tutorialCompleted && !force)
                return;

            // Le guide est intégré à la zone de contenu, sous la barre de titre.
            Grid host = MainStage;

            if (_tutorialOverlay != null)
            {
                if (!host.Children.Contains(_tutorialOverlay))
                    host.Children.Add(_tutorialOverlay);
                Grid.SetRow(_tutorialOverlay, 0);
                Grid.SetColumn(_tutorialOverlay, 0);
                Grid.SetRowSpan(_tutorialOverlay, Math.Max(1, host.RowDefinitions.Count));
                Grid.SetColumnSpan(_tutorialOverlay, Math.Max(1, host.ColumnDefinitions.Count));
                _tutorialOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                _tutorialOverlay = CreateTutorialOverlay();
                Grid.SetRow(_tutorialOverlay, 0);
                Grid.SetColumn(_tutorialOverlay, 0);
                Grid.SetRowSpan(_tutorialOverlay, Math.Max(1, host.RowDefinitions.Count));
                Grid.SetColumnSpan(_tutorialOverlay, Math.Max(1, host.ColumnDefinitions.Count));
                host.Children.Add(_tutorialOverlay);
            }

            _tutorialStep = 0;
            ShowTutorialStep();
        }

        private Grid CreateTutorialOverlay()
        {
            Grid overlay = new Grid
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _tutorialShade = new System.Windows.Shapes.Path
            {
                Fill = new SolidColorBrush(Color.FromArgb(172, 5, 7, 12)),
                Stretch = Stretch.Fill,
                IsHitTestVisible = true
            };
            overlay.Children.Add(_tutorialShade);

            _tutorialHighlight = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(3),
                BorderBrush = new SolidColorBrush(GetAccent()),
                Background = new SolidColorBrush(Color.FromArgb(30, 76, 141, 255)),
                IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = GetAccent(),
                    BlurRadius = 20,
                    ShadowDepth = 0,
                    Opacity = 0.9
                }
            };
            overlay.Children.Add(_tutorialHighlight);

            Border card = new Border
            {
                Name = "TutorialCard",
                Width = 520,
                MaxWidth = 620,
                MaxHeight = 430,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(24),
                Padding = new Thickness(26),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromRgb(25, 27, 34)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(65, 69, 82)),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 28,
                    ShadowDepth = 5,
                    Opacity = 0.42
                }
            };
            _tutorialCard = card;

            Grid cardLayout = new Grid();
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock brand = new TextBlock
            {
                Text = "N E X U S   /   GUIDE DE DÉCOUVERTE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(GetAccent()),
                Margin = new Thickness(0, 0, 78, 13)
            };
            Grid.SetRow(brand, 0);
            cardLayout.Children.Add(brand);

            TextBlock heading = new TextBlock
            {
                Name = "TutorialHeading",
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(heading, 1);
            cardLayout.Children.Add(heading);

            TextBlock description = new TextBlock
            {
                Name = "TutorialDescription",
                FontSize = 13,
                LineHeight = 20,
                Foreground = new SolidColorBrush(Color.FromRgb(190, 194, 204)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            };
            Grid.SetRow(description, 2);
            cardLayout.Children.Add(description);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock progress = new TextBlock
            {
                Name = "TutorialProgress",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(135, 141, 155)),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            Grid.SetColumn(progress, 0);
            footer.Children.Add(progress);

            Button previous = new Button
            {
                Name = "TutorialPrevious",
                Content = "←",
                Width = 38,
                Height = 36,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(47, 50, 60)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            previous.Click += (_, _) =>
            {
                if (_tutorialStep > 0)
                {
                    _tutorialStep--;
                    ShowTutorialStep();
                }
            };
            Grid.SetColumn(previous, 1);
            footer.Children.Add(previous);

            Button next = new Button
            {
                Name = "TutorialNext",
                Content = "Suivant  →",
                MinWidth = 112,
                Height = 36,
                Padding = new Thickness(13, 5, 13, 5),
                Background = new SolidColorBrush(GetAccent()),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            next.Click += (_, _) =>
            {
                if (_tutorialStep < 7)
                {
                    _tutorialStep++;
                    ShowTutorialStep();
                }
                else
                {
                    FinishTutorial();
                }
            };
            Grid.SetColumn(next, 2);
            footer.Children.Add(next);

            Grid.SetRow(footer, 3);
            cardLayout.Children.Add(footer);
            card.Child = cardLayout;
            overlay.Children.Add(card);

            // Bouton de fermeture discret en haut à droite de la carte.
            Button close = new Button
            {
                Content = "Passer",
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -4, 0, 0),
                Padding = new Thickness(10, 5, 10, 5),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(160, 165, 176)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            close.Click += (_, _) => FinishTutorial();
            Grid.SetRow(close, 0);
            cardLayout.Children.Add(close);

            overlay.SizeChanged += (_, _) => UpdateTutorialHighlight();

            return overlay;
        }

        private void ShowTutorialStep()
        {
            if (_tutorialOverlay == null)
                return;

            string[] titles =
            {
                "Bienvenue sur NEXUS",
                "Accueil — votre aperçu",
                "Monitoring — le suivi en direct",
                "Matériel — votre configuration",
                "Benchmark — tester les performances",
                "Optimisation PC — entretenir votre ordinateur",
                "Applications — vos logiciels",
                "Fichiers — votre explorateur"
            };

            string[] descriptions =
            {
                "Le guide va parcourir les principales pages de NEXUS. À chaque étape, la page correspondante s'affiche derrière ce panneau. Utilisez Suivant pour continuer.",
                "C'est votre page d'accueil. Elle rassemble les informations importantes : utilisation du processeur, mémoire vive, carte graphique et stockage. Les valeurs évoluent automatiquement.",
                "Cette page permet de suivre l'activité de votre PC en temps réel. Les courbes montrent l'évolution du processeur, de la mémoire et du GPU au fil du temps.",
                "Retrouvez ici les informations détectées sur votre ordinateur : processeur, carte graphique, mémoire vive, disque et version de Windows.",
                "Le Benchmark lance des tests CPU, RAM et disque afin d'obtenir des résultats et un score global. Évitez de lancer un test pendant que le guide est affiché.",
                "Le Performance Center suit l'utilisation CPU, RAM et stockage, analyse les fichiers temporaires sans les supprimer et donne accès aux réglages Windows de démarrage, stockage, alimentation et mises à jour.",
                "App Launcher recense les raccourcis des applications Windows. Utilisez la recherche pour filtrer la liste, puis double-cliquez sur une application pour l'ouvrir.",
                "File Manager permet de parcourir les lecteurs et dossiers de votre ordinateur. Vous pouvez naviguer dans l'arborescence et gérer vos fichiers depuis cette page."
            };

            switch (_tutorialStep)
            {
                case 0:
                case 1:
                    Dashboard_Click(this, new RoutedEventArgs());
                    break;
                case 2:
                    Monitor_Click(this, new RoutedEventArgs());
                    break;
                case 3:
                    Hardware_Click(this, new RoutedEventArgs());
                    break;
                case 4:
                    Benchmark_Click(this, new RoutedEventArgs());
                    break;
                case 5:
                    Optimization_Click(this, new RoutedEventArgs());
                    break;
                case 6:
                    Launcher_Click(this, new RoutedEventArgs());
                    break;
                case 7:
                    Files_Click(this, new RoutedEventArgs());
                    break;
            }

            ScrollViewer? tutorialPage = _tutorialStep switch
            {
                0 or 1 => DashboardPage,
                2 => MonitorPage,
                3 => HardwarePage,
                4 => BenchmarkPage,
                5 => OptimizationPage,
                6 => AppLauncherPage,
                _ => null
            };
            tutorialPage?.ScrollToTop();

            _tutorialTarget = _tutorialStep switch
            {
                0 => PageTitle,
                1 => (FrameworkElement?)FindVisualAncestor<Border>(DashboardCpuChart) ?? DashboardCpuChart,
                2 => (FrameworkElement?)FindVisualAncestor<Border>(CpuChart) ?? CpuChart,
                3 => (FrameworkElement?)FindVisualAncestor<Border>(HardwareCpu) ?? HardwareCpu,
                4 => (FrameworkElement?)FindVisualAncestor<Border>(RunBenchmarkButton) ?? RunBenchmarkButton,
                5 => OptimizationScanButton,
                6 => (FrameworkElement?)FindVisualAncestor<Border>(SearchAppsBox) ?? SearchAppsBox,
                7 => _fileList == null
                    ? _addressBox
                    : (FrameworkElement?)FindVisualAncestor<Border>(_fileList) ?? _fileList,
                _ => PageTitle
            };

            TextBlock? heading = FindTutorialElement<TextBlock>("TutorialHeading");
            TextBlock? description = FindTutorialElement<TextBlock>("TutorialDescription");
            TextBlock? progress = FindTutorialElement<TextBlock>("TutorialProgress");
            Button? previous = FindTutorialElement<Button>("TutorialPrevious");
            Button? next = FindTutorialElement<Button>("TutorialNext");

            if (heading != null) heading.Text = titles[_tutorialStep];
            if (description != null) description.Text = descriptions[_tutorialStep];
            if (progress != null) progress.Text = $"ÉTAPE {_tutorialStep + 1} / {titles.Length}";
            if (previous != null) previous.Visibility = _tutorialStep == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (next != null) next.Content = _tutorialStep == titles.Length - 1 ? "Terminer  ✓" : "Suivant  →";

            _tutorialOverlay.Visibility = Visibility.Visible;
            _tutorialOverlay.Opacity = 0;
            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240));
            _tutorialOverlay.BeginAnimation(UIElement.OpacityProperty, fade);

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateTutorialHighlight));
            _tutorialHighlightTimer?.Stop();
            _tutorialHighlightTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(520)
            };
            _tutorialHighlightTimer.Tick += (_, _) =>
            {
                _tutorialHighlightTimer.Stop();
                UpdateTutorialHighlight();
            };
            _tutorialHighlightTimer.Start();
        }

        private static T? FindVisualAncestor<T>(DependencyObject element) where T : DependencyObject
        {
            DependencyObject? current = VisualTreeHelper.GetParent(element);
            while (current != null)
            {
                if (current is T match)
                    return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void UpdateTutorialHighlight()
        {
            if (_tutorialOverlay == null || _tutorialShade == null || _tutorialHighlight == null ||
                _tutorialCard == null || _tutorialTarget == null ||
                _tutorialOverlay.Visibility != Visibility.Visible ||
                _tutorialOverlay.ActualWidth <= 0 || _tutorialOverlay.ActualHeight <= 0 ||
                !_tutorialTarget.IsVisible || _tutorialTarget.ActualWidth <= 0 || _tutorialTarget.ActualHeight <= 0)
                return;

            try
            {
                Rect bounds = _tutorialTarget.TransformToVisual(_tutorialOverlay)
                    .TransformBounds(new Rect(new Point(0, 0), _tutorialTarget.RenderSize));
                bounds.Inflate(7, 7);
                Rect viewport = new Rect(0, 0, _tutorialOverlay.ActualWidth, _tutorialOverlay.ActualHeight);
                Geometry dimmedArea = new CombinedGeometry(
                    GeometryCombineMode.Exclude,
                    new RectangleGeometry(viewport),
                    new RectangleGeometry(bounds));
                _tutorialShade.Data = dimmedArea;

                _tutorialHighlight.Width = bounds.Width;
                _tutorialHighlight.Height = bounds.Height;
                _tutorialHighlight.Margin = new Thickness(0);
                _tutorialHighlight.HorizontalAlignment = HorizontalAlignment.Left;
                _tutorialHighlight.VerticalAlignment = VerticalAlignment.Top;
                _tutorialHighlight.RenderTransform = new TranslateTransform(bounds.Left, bounds.Top);

                bool targetOnLeft = bounds.Left + bounds.Width / 2 < _tutorialOverlay.ActualWidth / 2;
                bool targetOnTop = bounds.Top + bounds.Height / 2 < _tutorialOverlay.ActualHeight / 2;
                _tutorialCard.HorizontalAlignment = targetOnLeft
                    ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                _tutorialCard.VerticalAlignment = targetOnTop
                    ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            }
            catch (InvalidOperationException)
            {
                _tutorialShade.Data = new RectangleGeometry(
                    new Rect(0, 0, _tutorialOverlay.ActualWidth, _tutorialOverlay.ActualHeight));
            }
        }

        private T? FindTutorialElement<T>(string name) where T : FrameworkElement
        {
            if (_tutorialOverlay == null)
                return null;

            return FindVisualChild<T>(_tutorialOverlay, name);
        }

        private T? FindVisualChild<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T element && element.Name == name)
                    return element;
                T? nested = FindVisualChild<T>(child, name);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        private void FinishTutorial()
        {
            _tutorialHighlightTimer?.Stop();
            _tutorialCompleted = true;
            _tutorialVersion = CurrentTutorialVersion;
            SaveSettings();
            if (_tutorialOverlay != null)
                _tutorialOverlay.Visibility = Visibility.Collapsed;
        }

        // APP LAUNCHER

        private void LoadApplications()
        {
            _allApps.Clear();

            string[] startMenuFolders =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
            };

            foreach (string folder in startMenuFolders.Distinct())
            {
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                    continue;

                try
                {
                    foreach (string shortcut in Directory.GetFiles(
                        folder, "*.lnk", SearchOption.AllDirectories))
                    {
                        try
                        {
                            string name = Path.GetFileNameWithoutExtension(shortcut);

                            if (string.IsNullOrWhiteSpace(name) ||
                                name.Equals("Uninstall", StringComparison.OrdinalIgnoreCase))
                                continue;

                            _allApps.Add(new AppEntry
                            {
                                Name = name,
                                Publisher = "Application Windows",
                                ShortcutPath = shortcut
                            });
                        }
                        catch { }
                    }
                }
                catch { }
            }

            var uniqueApps = _allApps
                .GroupBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(app => app.Name)
                .ToList();

            _allApps.Clear();
            _allApps.AddRange(uniqueApps);

            DisplayApplications();
        }

        private void DisplayApplications()
        {
            if (SearchAppsBox == null || AppsList == null || AppCount == null)
                return;

            string search = SearchAppsBox.Text.Trim();

            var filtered = _allApps
                .Where(app => app.Name.Contains(
                    search, StringComparison.OrdinalIgnoreCase))
                .ToList();

            AppsList.ItemsSource = filtered;
            AppCount.Text = filtered.Count == 1
                ? "1 application trouvée"
                : $"{filtered.Count} applications trouvées";
        }

        private void RefreshApps_Click(object sender, RoutedEventArgs e)
        {
            LoadApplications();
        }

        private void SearchAppsBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (AppsList == null || SearchAppsBox == null)
                return;

            DisplayApplications();
        }

        private void AppsList_MouseDoubleClick(
            object sender,
            System.Windows.Input.MouseButtonEventArgs e)
        {
            if (AppsList.SelectedItem is not AppEntry app)
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = app.ShortcutPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Impossible de lancer cette application.\n\n" + ex.Message,
                    "NEXUS App Launcher",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        // HARDWARE

        private void DetectHardware()
        {
            try
            {
                string manufacturer = "Inconnu";
                string computerModel = "Ordinateur inconnu";
                string cpu = "Non détecté";
                string gpu = "Non détecté";
                string ram = "Non détectée";
                string disk = "Non détecté";
                string windows = Environment.OSVersion.VersionString;
                string version = Environment.OSVersion.Version.ToString();

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        manufacturer = item["Manufacturer"]?.ToString() ?? manufacturer;
                        computerModel = item["Model"]?.ToString() ?? computerModel;
                    }
                }

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_Processor"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        cpu = item["Name"]?.ToString() ?? cpu;
                        break;
                    }
                }

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_VideoController"))
                {
                    List<string> names = new();

                    foreach (ManagementObject item in searcher.Get())
                    {
                        string name = item["Name"]?.ToString() ?? "";
                        if (!string.IsNullOrWhiteSpace(name))
                            names.Add(name);
                    }

                    if (names.Count > 0)
                        gpu = string.Join(" / ", names.Distinct());
                }

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        if (ulong.TryParse(item["TotalPhysicalMemory"]?.ToString(), out ulong total))
                            ram = $"{total / 1024d / 1024d / 1024d:F2} Go";
                    }
                }

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Model, Size FROM Win32_DiskDrive"))
                {
                    List<string> disks = new();

                    foreach (ManagementObject item in searcher.Get())
                    {
                        string model = item["Model"]?.ToString() ?? "Disque";
                        string sizeText = item["Size"]?.ToString() ?? "";

                        if (ulong.TryParse(sizeText, out ulong size))
                            disks.Add($"{model} • {size / 1024d / 1024d / 1024d:F0} Go");
                        else
                            disks.Add(model);
                    }

                    if (disks.Count > 0)
                        disk = string.Join("\n", disks);
                }

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Caption, Version FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        windows = item["Caption"]?.ToString() ?? windows;
                        version = item["Version"]?.ToString() ?? version;
                    }
                }

                HardwareComputer.Text = computerModel;
                HardwareManufacturer.Text = $"Fabricant : {manufacturer}";
                HardwareCpu.Text = cpu;
                HardwareGpu.Text = gpu;
                HardwareRam.Text = ram;
                HardwareDisk.Text = disk;
                HardwareWindows.Text = windows;
                HardwareVersion.Text = $"Version : {version}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Impossible de récupérer les informations matérielles.\n\n" + ex.Message,
                    "NEXUS Hardware",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void RefreshHardware_Click(object sender, RoutedEventArgs e)
        {
            DetectHardware();
        }

        // CPU

        private double UpdateCpu()
        {
            if (!GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
                return 0;

            ulong idleNow = ToUInt64(idle);
            ulong kernelNow = ToUInt64(kernel);
            ulong userNow = ToUInt64(user);

            ulong idleDiff = idleNow - _previousIdle;
            ulong total = (kernelNow - _previousKernel) + (userNow - _previousUser);

            _previousIdle = idleNow;
            _previousKernel = kernelNow;
            _previousUser = userNow;

            if (total == 0)
                return 0;

            double usage = Math.Clamp(
                (double)(total - idleDiff) / total * 100, 0, 100);

            CpuValue.Text = $"{usage:F0} %";
            return usage;
        }

        // RAM

        private double UpdateRam()
        {
            MEMORYSTATUSEX memory = new MEMORYSTATUSEX();

            if (!GlobalMemoryStatusEx(memory))
                return 0;

            RamValue.Text = $"{memory.dwMemoryLoad} %";
            return memory.dwMemoryLoad;
        }

        private double GetUsedRam()
        {
            MEMORYSTATUSEX memory = new MEMORYSTATUSEX();

            if (!GlobalMemoryStatusEx(memory))
                return 0;

            return (memory.ullTotalPhys - memory.ullAvailPhys)
                   / 1024d / 1024d / 1024d;
        }

        private double GetTotalRam()
        {
            MEMORYSTATUSEX memory = new MEMORYSTATUSEX();

            if (!GlobalMemoryStatusEx(memory))
                return 0;

            return memory.ullTotalPhys / 1024d / 1024d / 1024d;
        }

        // GPU

        private void RefreshGpuCounters()
        {
            foreach (PerformanceCounter counter in _gpuCounters)
                counter.Dispose();

            _gpuCounters.Clear();

            try
            {
                var category = new PerformanceCounterCategory("GPU Engine");

                foreach (string instance in category.GetInstanceNames())
                {
                    if (!instance.Contains("engtype_3D",
                        StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        var counter = new PerformanceCounter(
                            "GPU Engine",
                            "Utilization Percentage",
                            instance,
                            true);

                        counter.NextValue();
                        _gpuCounters.Add(counter);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private double UpdateGpu()
        {
            _gpuRefreshTicks++;

            if (_gpuRefreshTicks >= 10)
            {
                _gpuRefreshTicks = 0;
                RefreshGpuCounters();
            }

            if (_gpuCounters.Count == 0)
            {
                GpuValue.Text = "-- %";
                DashboardGpuValue.Text = "-- %";
                return -1;
            }

            try
            {
                double maxUsage = 0;

                foreach (PerformanceCounter counter in _gpuCounters)
                {
                    double value = counter.NextValue();
                    if (!double.IsNaN(value) && !double.IsInfinity(value))
                        maxUsage = Math.Max(maxUsage, value);
                }

                maxUsage = Math.Clamp(maxUsage, 0, 100);

                GpuValue.Text = $"{maxUsage:F0} %";
                DashboardGpuValue.Text = $"{maxUsage:F0} %";
                return maxUsage;
            }
            catch
            {
                GpuValue.Text = "-- %";
                DashboardGpuValue.Text = "-- %";
                RefreshGpuCounters();
                return -1;
            }
        }

        // STORAGE

        private void UpdateStorage()
        {
            try
            {
                DriveInfo drive = new DriveInfo(
                    Path.GetPathRoot(Environment.SystemDirectory)!);

                if (!drive.IsReady)
                    return;

                double free = drive.AvailableFreeSpace / 1024d / 1024d / 1024d;
                double total = drive.TotalSize / 1024d / 1024d / 1024d;

                StorageValue.Text = $"{free:F0} GB";
                StorageSubtitle.Text = $"Disponibles sur {total:F0} GB";
            }
            catch
            {
                StorageValue.Text = "-- GB";
                StorageSubtitle.Text = "Stockage indisponible";
            }
        }

        // SYSTEM UPDATE

        private void UpdateSystemInformation(object? sender, EventArgs e)
        {
            double cpu = UpdateCpu();
            double ram = UpdateRam();
            double gpu = UpdateGpu();

            UpdateStorage();

            AddHistory(_cpuHistory, cpu);
            AddHistory(_ramHistory, ram);

            if (gpu >= 0)
                AddHistory(_gpuHistory, gpu);

            UpdateCharts();

            MonitorCpuValue.Text = $"{cpu:F0} %";
            MonitorRamValue.Text = $"{GetUsedRam():F1} Go";
            RamDetails.Text = $"{GetUsedRam():F1} / {GetTotalRam():F1} Go";

            OptimizationCpuValue.Text = $"{cpu:F0} %";
            double totalRam = GetTotalRam();
            double usedRam = GetUsedRam();
            OptimizationRamValue.Text = totalRam > 0
                ? $"{usedRam / totalRam * 100:F0} %" : "-- %";
            OptimizationRamDetail.Text = totalRam > 0
                ? $"{usedRam:F1} / {totalRam:F1} Go" : "Mémoire indisponible";
            try
            {
                DriveInfo systemDrive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
                if (systemDrive.IsReady)
                {
                    double freeGb = systemDrive.AvailableFreeSpace / 1024d / 1024d / 1024d;
                    double totalGb = systemDrive.TotalSize / 1024d / 1024d / 1024d;
                    OptimizationStorageValue.Text = $"{freeGb:F0} GB";
                    OptimizationStorageDetail.Text = $"Disponibles sur {totalGb:F0} GB";
                }
            }
            catch
            {
                OptimizationStorageValue.Text = "-- GB";
                OptimizationStorageDetail.Text = "Stockage indisponible";
            }
        }

        private void AddHistory(List<double> history, double value)
        {
            history.Add(value);
            if (history.Count > MaxPoints)
                history.RemoveAt(0);
        }

        // CHARTS

        private void UpdateCharts()
        {
            DrawChart(CpuChart, CpuLine, _cpuHistory);
            DrawChart(RamChart, RamLine, _ramHistory);
            DrawChart(GpuChart, GpuLine, _gpuHistory);

            DrawChart(DashboardCpuChart, DashboardCpuLine, _cpuHistory);
            DrawChart(DashboardRamChart, DashboardRamLine, _ramHistory);
            DrawChart(DashboardGpuChart, DashboardGpuLine, _gpuHistory);

            DashboardGpuValue.Text = GpuValue.Text;
        }

        private void DrawChart(Canvas canvas, Polyline line, List<double> history)
        {
            double width = canvas.ActualWidth <= 0 ? 300 : canvas.ActualWidth;
            double height = canvas.ActualHeight <= 0 ? 130 : canvas.ActualHeight;

            PointCollection points = new();

            for (int i = 0; i < history.Count; i++)
            {
                double x = history.Count == 1
                    ? width
                    : i * width / (MaxPoints - 1);

                double y = height - history[i] / 100d * height;
                points.Add(new Point(x, y));
            }

            line.Points = points;
        }

        // BENCHMARK

        private void Benchmark_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(BenchmarkNavButton);
            ShowPage(
                "Hardware Benchmark",
                "Mesurez les performances de votre ordinateur.",
                false, false, false, true);
        }

        private async void RunBenchmark_Click(object sender, RoutedEventArgs e)
        {
            RunBenchmarkButton.IsEnabled = false;
            BenchmarkStatus.Text = "Préparation des tests...";

            try
            {
                BenchmarkStatus.Text = "Test CPU en cours...";
                double cpu = await Task.Run(RunCpuBenchmark);

                BenchmarkStatus.Text = "Test RAM en cours...";
                double ram = await Task.Run(RunRamBenchmark);

                BenchmarkStatus.Text = "Test SSD en cours...";
                double disk = await Task.Run(RunDiskBenchmark);

                double cpuScore = Math.Clamp(cpu / 5000000d * 100, 0, 100);
                double ramScore = Math.Clamp(ram / 500d * 100, 0, 100);
                double diskScore = Math.Clamp(disk / 500d * 100, 0, 100);
                double global = (cpuScore + ramScore + diskScore) / 3d;

                BenchmarkCpuResult.Text = cpu.ToString("N0");
                BenchmarkRamResult.Text = ram.ToString("N1");
                BenchmarkDiskResult.Text = disk.ToString("N1");
                BenchmarkGlobalScore.Text = $"{global:F0} / 100";
                BenchmarkStatus.Text = "Tests terminés avec succès.";

                BenchmarkHistory.Items.Insert(
                    0,
                    $"{DateTime.Now:HH:mm:ss} — Score : {global:F0}/100 | CPU : {cpu:N0} op/s | RAM : {ram:F1} MB/s | SSD : {disk:F1} MB/s");

                while (BenchmarkHistory.Items.Count > 10)
                    BenchmarkHistory.Items.RemoveAt(BenchmarkHistory.Items.Count - 1);
            }
            catch (Exception ex)
            {
                BenchmarkStatus.Text = "Une erreur est survenue pendant le benchmark.";
                MessageBox.Show(
                    ex.Message,
                    "NEXUS Benchmark",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                RunBenchmarkButton.IsEnabled = true;
            }
        }

        private static double RunCpuBenchmark()
        {
            Stopwatch watch = Stopwatch.StartNew();
            long operations = 0;
            double result = 0;

            while (watch.Elapsed.TotalSeconds < 2)
            {
                for (int i = 1; i <= 10000; i++)
                {
                    result += Math.Sqrt(i * 1.2345);
                    operations++;
                }
            }

            watch.Stop();
            GC.KeepAlive(result);
            return operations / watch.Elapsed.TotalSeconds;
        }

        private static double RunRamBenchmark()
        {
            const int sizeMb = 64;
            const int passes = 4;
            byte[] buffer = new byte[sizeMb * 1024 * 1024];

            Stopwatch watch = Stopwatch.StartNew();

            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < buffer.Length; i++)
                    buffer[i] = (byte)(i + pass);
            }

            long checksum = 0;

            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < buffer.Length; i++)
                    checksum += buffer[i];
            }

            watch.Stop();
            GC.KeepAlive(checksum);
            return sizeMb * passes * 2d / watch.Elapsed.TotalSeconds;
        }

        private static double RunDiskBenchmark()
        {
            const int sizeMb = 64;

            string filePath = Path.Combine(
                Path.GetTempPath(),
                $"NEXUS_Benchmark_{Guid.NewGuid():N}.tmp");

            byte[] buffer = new byte[1024 * 1024];
            new Random(12345).NextBytes(buffer);

            Stopwatch watch = new Stopwatch();

            try
            {
                watch.Start();

                using (FileStream stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    1024 * 1024,
                    FileOptions.SequentialScan))
                {
                    for (int i = 0; i < sizeMb; i++)
                        stream.Write(buffer, 0, buffer.Length);

                    stream.Flush(true);
                }

                watch.Stop();
                watch.Restart();

                long totalRead = 0;

                using (FileStream stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    1024 * 1024,
                    FileOptions.SequentialScan))
                {
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        totalRead += read;
                }

                watch.Stop();
                return (totalRead / 1024d / 1024d) / watch.Elapsed.TotalSeconds;
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        // FILE MANAGER

        private void BuildFileManager()
        {
            PlaceholderPage.Children.Clear();

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border toolbar = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(23, 26, 33)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(40, 45, 56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            WrapPanel buttons = new WrapPanel();
            AddToolbarButton(buttons, "←", "Retour", (_, _) => GoBack());
            AddToolbarButton(buttons, "→", "Suivant", (_, _) => GoForward());
            AddToolbarButton(buttons, "↑", "Parent", (_, _) => GoParent());
            AddToolbarButton(buttons, "↻", "Actualiser", (_, _) => LoadCurrentFolder());
            AddToolbarButton(buttons, "＋ Dossier", "Créer un dossier", (_, _) => CreateFolder());
            AddToolbarButton(buttons, "Copier", "Copier", (_, _) => CopySelectedFiles());
            AddToolbarButton(buttons, "Couper", "Couper", (_, _) => CutSelectedFiles());
            AddToolbarButton(buttons, "Coller", "Coller", (_, _) => PasteFiles());
            AddToolbarButton(buttons, "Renommer", "Renommer", (_, _) => RenameSelectedFile());
            AddToolbarButton(buttons, "Supprimer", "Supprimer", (_, _) => DeleteSelectedFiles());
            AddToolbarButton(buttons, "🧹 Nettoyage", "Nettoyer les fichiers temporaires", (_, _) => OpenCleaner());

            toolbar.Child = buttons;
            root.Children.Add(toolbar);

            Grid addressGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            addressGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addressGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });

            _addressBox = new TextBox
            {
                Height = 38,
                FontSize = 13,
                Padding = new Thickness(12, 8, 12, 8),
                Background = new SolidColorBrush(Color.FromRgb(11, 13, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 67)),
                VerticalContentAlignment = VerticalAlignment.Center
            };

            _addressBox.KeyDown += (sender, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    NavigateTo(_addressBox.Text, true);
                    e.Handled = true;
                }
            };

            Grid.SetColumn(_addressBox, 0);
            addressGrid.Children.Add(_addressBox);

            _fileSearchBox = new TextBox
            {
                Height = 38,
                Margin = new Thickness(10, 0, 0, 0),
                FontSize = 13,
                Padding = new Thickness(12, 8, 12, 8),
                Background = new SolidColorBrush(Color.FromRgb(11, 13, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 67)),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Rechercher dans ce dossier"
            };

            _fileSearchBox.TextChanged += (_, _) => LoadCurrentFolder();
            Grid.SetColumn(_fileSearchBox, 1);
            addressGrid.Children.Add(_fileSearchBox);

            Grid.SetRow(addressGrid, 1);
            root.Children.Add(addressGrid);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border side = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(23, 26, 33)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(40, 45, 56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 12, 0)
            };

            StackPanel sidePanel = new StackPanel();

            sidePanel.Children.Add(new TextBlock
            {
                Text = "ACCÈS RAPIDE",
                Foreground = new SolidColorBrush(Color.FromRgb(136, 136, 148)),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(7, 5, 0, 12)
            });

            AddSideButton(sidePanel, "Ce PC", () => NavigateTo("DRIVES", true));
            AddSideButton(sidePanel, "Bureau",
                () => NavigateTo(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), true));
            AddSideButton(sidePanel, "Documents",
                () => NavigateTo(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), true));
            AddSideButton(sidePanel, "Téléchargements",
                () => NavigateTo(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads"), true));
            AddSideButton(sidePanel, "Images",
                () => NavigateTo(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), true));
            AddSideButton(sidePanel, "Musique",
                () => NavigateTo(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), true));

            sidePanel.Children.Add(new TextBlock
            {
                Text = "LECTEURS",
                Foreground = new SolidColorBrush(Color.FromRgb(136, 136, 148)),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(7, 20, 0, 10)
            });

            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady)
                    continue;

                string drivePath = drive.RootDirectory.FullName;
                AddSideButton(sidePanel, drive.Name, () => NavigateTo(drivePath, true));
            }

            side.Child = sidePanel;
            Grid.SetColumn(side, 0);
            content.Children.Add(side);

            Border fileBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(23, 26, 33)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(40, 45, 56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12)
            };

            Grid fileGrid = new Grid();
            fileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            fileGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _currentFolderTitle = new TextBlock
            {
                Text = "Fichiers",
                Foreground = Brushes.White,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(5, 3, 5, 12)
            };

            fileGrid.Children.Add(_currentFolderTitle);

            _fileList = new ListView
            {
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                SelectionMode = SelectionMode.Extended
            };

            GridView view = new GridView();
            view.Columns.Add(new GridViewColumn
            {
                Header = "Nom",
                DisplayMemberBinding = new System.Windows.Data.Binding("Name"),
                Width = 260
            });
            view.Columns.Add(new GridViewColumn
            {
                Header = "Type",
                DisplayMemberBinding = new System.Windows.Data.Binding("Type"),
                Width = 110
            });
            view.Columns.Add(new GridViewColumn
            {
                Header = "Taille",
                DisplayMemberBinding = new System.Windows.Data.Binding("Size"),
                Width = 100
            });
            view.Columns.Add(new GridViewColumn
            {
                Header = "Modifié le",
                DisplayMemberBinding = new System.Windows.Data.Binding("Modified"),
                Width = 145
            });

            _fileList.View = view;
            _fileList.MouseDoubleClick += (_, _) => OpenSelectedFile();
            _fileList.ContextMenu = CreateFileContextMenu();

            Grid.SetRow(_fileList, 1);
            fileGrid.Children.Add(_fileList);

            fileBorder.Child = fileGrid;
            Grid.SetColumn(fileBorder, 1);
            content.Children.Add(fileBorder);

            Grid.SetRow(content, 2);
            root.Children.Add(content);

            _fileStatus = new TextBlock
            {
                Text = "Prêt",
                Foreground = new SolidColorBrush(Color.FromRgb(136, 136, 148)),
                FontSize = 11,
                Margin = new Thickness(4, 10, 0, 0)
            };

            Grid.SetRow(_fileStatus, 3);
            root.Children.Add(_fileStatus);

            PlaceholderPage.Children.Add(root);
            NavigateTo("DRIVES", false);
            AnimatePage(PlaceholderPage);
        }

        private void AddToolbarButton(Panel panel, string text, string tooltip, RoutedEventHandler action)
        {
            Button button = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(3),
                Background = new SolidColorBrush(Color.FromRgb(32, 36, 45)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                FontSize = 11
            };

            button.Click += action;
            panel.Children.Add(button);
        }

        private void AddSideButton(Panel panel, string text, Action action)
        {
            Button button = new Button
            {
                Content = text,
                Height = 34,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 0, 5, 0),
                Margin = new Thickness(0, 2, 0, 2),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 228)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                FontSize = 12
            };

            button.Click += (_, _) => action();
            panel.Children.Add(button);
        }

        private ContextMenu CreateFileContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            AddContextItem(menu, "Ouvrir", OpenSelectedFile);
            AddContextItem(menu, "Copier", CopySelectedFiles);
            AddContextItem(menu, "Couper", CutSelectedFiles);
            AddContextItem(menu, "Coller", PasteFiles);
            AddContextItem(menu, "Renommer", RenameSelectedFile);
            AddContextItem(menu, "Supprimer", DeleteSelectedFiles);
            return menu;
        }

        private void AddContextItem(ContextMenu menu, string title, Action action)
        {
            MenuItem item = new MenuItem { Header = title };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        private void NavigateTo(string path, bool saveHistory)
        {
            if (string.Equals(path, "DRIVES", StringComparison.OrdinalIgnoreCase))
            {
                if (saveHistory && !string.IsNullOrEmpty(_currentFolder))
                {
                    _backHistory.Add(_currentFolder);
                    _forwardHistory.Clear();
                }

                _currentFolder = "DRIVES";
                LoadDrives();
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(path);

                if (!Directory.Exists(fullPath))
                {
                    MessageBox.Show(
                        "Ce dossier n'existe pas ou n'est pas accessible.",
                        "NEXUS File Manager",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                if (saveHistory && !string.IsNullOrEmpty(_currentFolder))
                {
                    _backHistory.Add(_currentFolder);
                    _forwardHistory.Clear();
                }

                _currentFolder = fullPath;
                LoadCurrentFolder();
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private void LoadDrives()
        {
            if (_fileList == null)
                return;

            _addressBox!.Text = "Ce PC";
            _currentFolderTitle!.Text = "Lecteurs disponibles";

            List<FileEntry> entries = new();

            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady)
                        continue;

                    entries.Add(new FileEntry
                    {
                        Name = drive.Name,
                        Type = "Lecteur",
                        Size = $"{drive.AvailableFreeSpace / 1024d / 1024d / 1024d:F1} Go libres",
                        Modified = "",
                        FullPath = drive.RootDirectory.FullName,
                        IsDirectory = true
                    });
                }
                catch { }
            }

            _fileList.ItemsSource = entries;
            _fileStatus!.Text = $"{entries.Count} lecteur(s) disponible(s)";
        }

        private void LoadCurrentFolder()
        {
            if (_fileList == null || _currentFolder == "DRIVES" ||
                string.IsNullOrWhiteSpace(_currentFolder))
                return;

            try
            {
                DirectoryInfo directory = new DirectoryInfo(_currentFolder);
                if (!directory.Exists)
                    return;

                _addressBox!.Text = _currentFolder;
                _currentFolderTitle!.Text = directory.Name;

                string search = _fileSearchBox?.Text.Trim() ?? "";
                List<FileEntry> entries = new();

                foreach (DirectoryInfo folder in directory.GetDirectories())
                {
                    if (!folder.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                        continue;

                    entries.Add(new FileEntry
                    {
                        Name = "📁  " + folder.Name,
                        Type = "Dossier",
                        Size = "--",
                        Modified = folder.LastWriteTime.ToString("dd/MM/yyyy HH:mm"),
                        FullPath = folder.FullName,
                        IsDirectory = true
                    });
                }

                foreach (FileInfo file in directory.GetFiles())
                {
                    if (!file.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                        continue;

                    entries.Add(new FileEntry
                    {
                        Name = "📄  " + file.Name,
                        Type = file.Extension.Length > 0 ? file.Extension.ToUpper() : "Fichier",
                        Size = FormatFileSize(file.Length),
                        Modified = file.LastWriteTime.ToString("dd/MM/yyyy HH:mm"),
                        FullPath = file.FullName,
                        IsDirectory = false
                    });
                }

                _fileList.ItemsSource = entries
                    .OrderByDescending(item => item.IsDirectory)
                    .ThenBy(item => item.Name)
                    .ToList();

                _fileStatus!.Text = $"{entries.Count} élément(s)";
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private string FormatFileSize(long bytes)
        {
            string[] units = { "B", "Ko", "Mo", "Go", "To" };
            double size = bytes;
            int unit = 0;

            while (size >= 1024 && unit < units.Length - 1)
            {
                size /= 1024;
                unit++;
            }

            return $"{size:F1} {units[unit]}";
        }

        private void GoBack()
        {
            if (_backHistory.Count == 0)
                return;

            _forwardHistory.Add(_currentFolder);
            string previous = _backHistory[^1];
            _backHistory.RemoveAt(_backHistory.Count - 1);
            NavigateTo(previous, false);
        }

        private void GoForward()
        {
            if (_forwardHistory.Count == 0)
                return;

            _backHistory.Add(_currentFolder);
            string next = _forwardHistory[^1];
            _forwardHistory.RemoveAt(_forwardHistory.Count - 1);
            NavigateTo(next, false);
        }

        private void GoParent()
        {
            if (string.IsNullOrEmpty(_currentFolder) || _currentFolder == "DRIVES")
            {
                NavigateTo("DRIVES", true);
                return;
            }

            DirectoryInfo? parent = Directory.GetParent(_currentFolder);

            if (parent == null)
                NavigateTo("DRIVES", true);
            else
                NavigateTo(parent.FullName, true);
        }

        private FileEntry? GetSelectedFile()
        {
            return _fileList?.SelectedItem as FileEntry;
        }

        private List<FileEntry> GetSelectedFiles()
        {
            return _fileList?.SelectedItems
                .Cast<object>()
                .OfType<FileEntry>()
                .ToList() ?? new List<FileEntry>();
        }

        private void OpenSelectedFile()
        {
            FileEntry? entry = GetSelectedFile();
            if (entry == null)
                return;

            try
            {
                if (entry.IsDirectory)
                    NavigateTo(entry.FullPath, true);
                else
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = entry.FullPath,
                        UseShellExecute = true
                    });
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private void CreateFolder()
        {
            if (_currentFolder == "DRIVES" || string.IsNullOrEmpty(_currentFolder))
                return;

            string? name = AskForName("Créer un dossier", "Nom du nouveau dossier :");
            if (string.IsNullOrWhiteSpace(name))
                return;

            try
            {
                string path = Path.Combine(_currentFolder, name.Trim());

                if (Directory.Exists(path) || File.Exists(path))
                {
                    MessageBox.Show("Un élément portant ce nom existe déjà.");
                    return;
                }

                Directory.CreateDirectory(path);
                LoadCurrentFolder();
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private void CopySelectedFiles()
        {
            List<FileEntry> selected = GetSelectedFiles();
            if (selected.Count == 0)
                return;

            _clipboardFiles = selected.Select(item => item.FullPath).ToList();
            _clipboardIsCut = false;
            _fileStatus!.Text = $"{_clipboardFiles.Count} élément(s) copié(s)";
        }

        private void CutSelectedFiles()
        {
            List<FileEntry> selected = GetSelectedFiles();
            if (selected.Count == 0)
                return;

            _clipboardFiles = selected.Select(item => item.FullPath).ToList();
            _clipboardIsCut = true;
            _fileStatus!.Text = $"{_clipboardFiles.Count} élément(s) prêt(s) à déplacer";
        }

        private void PasteFiles()
        {
            if (_clipboardFiles.Count == 0 ||
                string.IsNullOrWhiteSpace(_currentFolder) ||
                _currentFolder == "DRIVES")
                return;

            try
            {
                foreach (string source in _clipboardFiles)
                {
                    string name = Path.GetFileName(source);
                    string destination = Path.Combine(_currentFolder, name);

                    if (string.Equals(
                        Path.GetFullPath(source),
                        Path.GetFullPath(destination),
                        StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (File.Exists(source))
                    {
                        if (_clipboardIsCut)
                            File.Move(source, destination);
                        else
                            File.Copy(source, destination, false);
                    }
                    else if (Directory.Exists(source))
                    {
                        if (_clipboardIsCut)
                            Directory.Move(source, destination);
                        else
                            CopyDirectory(source, destination);
                    }
                }

                if (_clipboardIsCut)
                {
                    _clipboardFiles.Clear();
                    _clipboardIsCut = false;
                }

                LoadCurrentFolder();
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private void CopyDirectory(string source, string destination)
        {
            DirectoryInfo sourceDirectory = new DirectoryInfo(source);

            if (Directory.Exists(destination))
                throw new IOException("Un dossier portant ce nom existe déjà.");

            Directory.CreateDirectory(destination);

            foreach (FileInfo file in sourceDirectory.GetFiles())
                file.CopyTo(Path.Combine(destination, file.Name), false);

            foreach (DirectoryInfo folder in sourceDirectory.GetDirectories())
                CopyDirectory(folder.FullName, Path.Combine(destination, folder.Name));
        }

        private void RenameSelectedFile()
        {
            FileEntry? entry = GetSelectedFile();
            if (entry == null)
                return;

            string oldName = Path.GetFileName(entry.FullPath);
            string? newName = AskForName("Renommer", "Nouveau nom :", oldName);

            if (string.IsNullOrWhiteSpace(newName) || newName == oldName)
                return;

            try
            {
                string newPath = Path.Combine(
                    Path.GetDirectoryName(entry.FullPath)!,
                    newName.Trim());

                if (entry.IsDirectory)
                    Directory.Move(entry.FullPath, newPath);
                else
                    File.Move(entry.FullPath, newPath);

                LoadCurrentFolder();
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private void DeleteSelectedFiles()
        {
            List<FileEntry> selected = GetSelectedFiles();
            if (selected.Count == 0)
                return;

            MessageBoxResult answer = MessageBox.Show(
                $"Voulez-vous vraiment supprimer {selected.Count} élément(s) ?\n\nCette action ne peut pas être annulée.",
                "Confirmer la suppression",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                foreach (FileEntry entry in selected)
                {
                    if (entry.IsDirectory)
                        Directory.Delete(entry.FullPath, true);
                    else
                        File.Delete(entry.FullPath);
                }

                LoadCurrentFolder();
            }
            catch (Exception ex)
            {
                ShowFileError(ex);
            }
        }

        private string? AskForName(string title, string message, string initialValue = "")
        {
            Window dialog = new Window
            {
                Title = title,
                Width = 400,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(23, 26, 33))
            };

            StackPanel panel = new StackPanel { Margin = new Thickness(20) };

            TextBlock label = new TextBlock
            {
                Text = message,
                Foreground = Brushes.White,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 12)
            };

            TextBox input = new TextBox
            {
                Text = initialValue,
                Height = 34,
                Padding = new Thickness(8),
                Background = new SolidColorBrush(Color.FromRgb(11, 13, 18)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 67))
            };

            string? result = null;

            Button confirm = new Button
            {
                Content = "VALIDER",
                Height = 36,
                Width = 110,
                Margin = new Thickness(0, 15, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = new SolidColorBrush(GetAccent()),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };

            confirm.Click += (_, _) =>
            {
                result = input.Text;
                dialog.DialogResult = true;
            };

            input.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    result = input.Text;
                    dialog.DialogResult = true;
                }
            };

            panel.Children.Add(label);
            panel.Children.Add(input);
            panel.Children.Add(confirm);
            dialog.Content = panel;
            dialog.Loaded += (_, _) => input.Focus();

            return dialog.ShowDialog() == true ? result : null;
        }

        private void ShowFileError(Exception ex)
        {
            MessageBox.Show(
                "Une opération sur les fichiers a échoué.\n\n" + ex.Message,
                "NEXUS File Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        // NEXUS CLEANER

        private List<CleanerCategory> GetCleanerCategories()
        {
            string local = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);

            string windows = Environment.GetFolderPath(
                Environment.SpecialFolder.Windows);

            return new List<CleanerCategory>
            {
                new CleanerCategory
                {
                    Name = "Fichiers temporaires utilisateur",
                    Description = "Fichiers temporaires des applications",
                    Folder = Path.GetTempPath()
                },
                new CleanerCategory
                {
                    Name = "Fichiers temporaires Windows",
                    Description = "Fichiers temporaires système accessibles",
                    Folder = Path.Combine(windows, "Temp")
                },
                new CleanerCategory
                {
                    Name = "Cache des miniatures",
                    Description = "Miniatures enregistrées par Windows",
                    Folder = Path.Combine(local, "Microsoft", "Windows", "Explorer"),
                    Pattern = "thumbcache*.db"
                },
                new CleanerCategory
                {
                    Name = "Cache DirectX",
                    Description = "Cache des shaders graphiques",
                    Folder = Path.Combine(local, "D3DSCache")
                }
            };
        }

        private void OpenCleaner()
        {
            List<CleanerCategory> categories = GetCleanerCategories();

            Window cleaner = new Window
            {
                Title = "NEXUS Cleaner",
                Width = 650,
                Height = 570,
                MinWidth = 550,
                MinHeight = 450,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = new SolidColorBrush(Color.FromRgb(11, 13, 18)),
                Foreground = Brushes.White
            };

            Grid layout = new Grid { Margin = new Thickness(22) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock title = new TextBlock
            {
                Text = "NEXUS CLEANER",
                FontSize = 23,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 5)
            };
            layout.Children.Add(title);

            TextBlock subtitle = new TextBlock
            {
                Text = "Analyse et nettoyage des fichiers inutiles.",
                Foreground = Brushes.Gray,
                FontSize = 12,
                Margin = new Thickness(0, 34, 0, 15)
            };
            Grid.SetRow(subtitle, 1);
            layout.Children.Add(subtitle);

            StackPanel categoryPanel = new StackPanel();
            ScrollViewer scroll = new ScrollViewer
            {
                Content = categoryPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            Grid.SetRow(scroll, 2);
            layout.Children.Add(scroll);

            TextBlock result = new TextBlock
            {
                Text = "Lance une analyse pour détecter les fichiers inutiles.",
                Foreground = Brushes.LightGray,
                FontSize = 13,
                Margin = new Thickness(0, 15, 0, 15)
            };
            Grid.SetRow(result, 3);
            layout.Children.Add(result);

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button scanButton = new Button
            {
                Content = "ANALYSER",
                Padding = new Thickness(20, 10, 20, 10),
                Margin = new Thickness(5),
                Background = new SolidColorBrush(Color.FromRgb(32, 36, 45)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };

            Button cleanButton = new Button
            {
                Content = "NETTOYER",
                Padding = new Thickness(20, 10, 20, 10),
                Margin = new Thickness(5),
                Background = new SolidColorBrush(GetAccent()),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                IsEnabled = false
            };

            actions.Children.Add(scanButton);
            actions.Children.Add(cleanButton);
            Grid.SetRow(actions, 4);
            layout.Children.Add(actions);
            cleaner.Content = layout;

            List<CheckBox> checkboxes = new();

            foreach (CleanerCategory category in categories)
            {
                Border card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(23, 26, 33)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(40, 45, 56)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14),
                    Margin = new Thickness(0, 4, 0, 4)
                };

                CheckBox check = new CheckBox
                {
                    IsChecked = true,
                    VerticalAlignment = VerticalAlignment.Center
                };

                StackPanel info = new StackPanel
                {
                    Margin = new Thickness(8, 0, 0, 0)
                };

                info.Children.Add(new TextBlock
                {
                    Text = category.Name,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13
                });

                info.Children.Add(new TextBlock
                {
                    Text = category.Description,
                    Foreground = Brushes.Gray,
                    FontSize = 11,
                    Margin = new Thickness(0, 4, 0, 0)
                });

                TextBlock size = new TextBlock
                {
                    Text = "Non analysé",
                    Foreground = new SolidColorBrush(GetAccent()),
                    FontSize = 11,
                    Margin = new Thickness(0, 5, 0, 0)
                };

                info.Children.Add(size);

                DockPanel row = new DockPanel();
                row.Children.Add(check);
                row.Children.Add(info);
                card.Child = row;
                categoryPanel.Children.Add(card);

                checkboxes.Add(check);
                category.SizeLabel = size;
            }

            scanButton.Click += async (_, _) =>
            {
                scanButton.IsEnabled = false;
                cleanButton.IsEnabled = false;
                result.Text = "Analyse en cours...";

                try
                {
                    foreach (CleanerCategory category in categories)
                    {
                        category.Files.Clear();
                        category.Size = 0;
                    }

                    await Task.Run(() =>
                    {
                        foreach (CleanerCategory category in categories)
                        {
                            if (Directory.Exists(category.Folder))
                                ScanCleanerFolder(category);
                        }
                    });

                    long total = categories.Sum(c => c.Size);

                    foreach (CleanerCategory category in categories)
                    {
                        if (category.SizeLabel != null)
                            category.SizeLabel.Text = FormatFileSize(category.Size);
                    }

                    result.Text =
                        $"Espace potentiellement récupérable : {FormatFileSize(total)}";

                    cleanButton.IsEnabled = total > 0;
                }
                catch (Exception ex)
                {
                    result.Text = "Erreur pendant l'analyse : " + ex.Message;
                }
                finally
                {
                    scanButton.IsEnabled = true;
                }
            };

            cleanButton.Click += async (_, _) =>
            {
                List<CleanerCategory> selected = categories
                    .Where((category, index) =>
                        checkboxes[index].IsChecked == true &&
                        category.Files.Count > 0)
                    .ToList();

                if (selected.Count == 0)
                {
                    MessageBox.Show("Sélectionne au moins une catégorie à nettoyer.");
                    return;
                }

                long expectedSize = selected.Sum(c => c.Size);

                MessageBoxResult answer = MessageBox.Show(
                    $"Tu vas supprimer environ {FormatFileSize(expectedSize)} de fichiers temporaires.\n\nContinuer ?",
                    "Confirmer le nettoyage",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (answer != MessageBoxResult.Yes)
                    return;

                cleanButton.IsEnabled = false;
                scanButton.IsEnabled = false;
                result.Text = "Nettoyage en cours...";

                long freed = 0;
                int errors = 0;

                await Task.Run(() =>
                {
                    foreach (CleanerCategory category in selected)
                    {
                        foreach (string file in category.Files)
                        {
                            try
                            {
                                if (!File.Exists(file))
                                    continue;

                                long size = new FileInfo(file).Length;
                                File.Delete(file);
                                freed += size;
                            }
                            catch
                            {
                                errors++;
                            }
                        }
                    }
                });

                result.Text = $"Nettoyage terminé : {FormatFileSize(freed)} libérés.";
                if (errors > 0)
                    result.Text += $" {errors} fichier(s) ignoré(s).";

                scanButton.IsEnabled = true;

                MessageBox.Show(
                    result.Text,
                    "NEXUS Cleaner",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            };

            cleaner.ShowDialog();
        }

        private void ScanCleanerFolder(CleanerCategory category)
        {
            Stack<string> folders = new();
            folders.Push(category.Folder);

            while (folders.Count > 0)
            {
                string current = folders.Pop();

                try
                {
                    foreach (string file in Directory.GetFiles(
                        current, category.Pattern, SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            FileInfo info = new FileInfo(file);

                            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                                continue;

                            category.Files.Add(file);
                            category.Size += info.Length;
                        }
                        catch { }
                    }

                    if (category.Pattern != "*")
                        continue;

                    foreach (string folder in Directory.GetDirectories(current))
                    {
                        try
                        {
                            DirectoryInfo info = new DirectoryInfo(folder);

                            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                                continue;

                            folders.Push(folder);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        // SETTINGS

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsFile))
                {
                    string[] lines = File.ReadAllLines(_settingsFile);

                    foreach (string line in lines)
                    {
                        string[] parts = line.Split('=', 2);
                        if (parts.Length != 2)
                            continue;

                        if (parts[0] == "DarkTheme" &&
                            bool.TryParse(parts[1], out bool dark))
                        {
                            _darkTheme = dark;
                        }

                        if (parts[0] == "AccentColor")
                            _accentColor = parts[1];

                        if (parts[0] == "TutorialCompleted" &&
                            bool.TryParse(parts[1], out bool completed))
                        {
                            _tutorialCompleted = completed;
                        }

                        if (parts[0] == "TutorialVersion" &&
                            int.TryParse(parts[1], out int tutorialVersion))
                        {
                            _tutorialVersion = tutorialVersion;
                        }
                    }

                    // Rejoue le guide mis à jour si une ancienne version était terminée.
                    _tutorialCompleted &= _tutorialVersion >= CurrentTutorialVersion;
                }
            }
            catch
            {
                _darkTheme = true;
                _accentColor = "#4C8DFF";
                _tutorialCompleted = false;
                _tutorialVersion = 0;
            }

            ApplyTheme();
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(_settingsFolder);

                File.WriteAllLines(_settingsFile, new[]
                {
                    $"DarkTheme={_darkTheme}",
                    $"AccentColor={_accentColor}",
                    $"TutorialCompleted={_tutorialCompleted}",
                    $"TutorialVersion={_tutorialVersion}"
                });

                if (_settingsStatus != null)
                    _settingsStatus.Text = "Paramètres enregistrés automatiquement.";
            }
            catch (Exception ex)
            {
                if (_settingsStatus != null)
                    _settingsStatus.Text = "Impossible d'enregistrer : " + ex.Message;
            }
        }

        private Color GetAccent()
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(_accentColor);
            }
            catch
            {
                return Color.FromRgb(77, 140, 245);
            }
        }

        private void ApplyTheme()
        {
            Color background = _darkTheme
                ? Color.FromRgb(11, 13, 18)
                : Color.FromRgb(242, 243, 247);

            Color foreground = _darkTheme
                ? Colors.White
                : Color.FromRgb(30, 30, 38);

            Color accent = GetAccent();

            Background = new SolidColorBrush(background);
            Foreground = new SolidColorBrush(foreground);

            if (PlaceholderPage != null)
                PlaceholderPage.Background = new SolidColorBrush(background);

            if (PageTitle != null)
                PageTitle.Foreground = new SolidColorBrush(foreground);

            if (PageSubtitle != null)
            {
                PageSubtitle.Foreground = new SolidColorBrush(
                    _darkTheme
                        ? Color.FromRgb(160, 160, 170)
                        : Color.FromRgb(90, 90, 100));
            }

            if (_settingsStatus != null)
                _settingsStatus.Foreground = new SolidColorBrush(accent);
        }

        private void BuildSettings()
        {
            PlaceholderPage.Children.Clear();

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            StackPanel root = new StackPanel { Margin = new Thickness(5) };

            root.Children.Add(new TextBlock
            {
                Text = "PERSONNALISATION",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = _darkTheme ? Brushes.White : Brushes.Black,
                Margin = new Thickness(0, 0, 0, 12)
            });

            // APPARENCE
            Border themeCard = CreateSettingsCard();
            StackPanel themePanel = new StackPanel();

            themePanel.Children.Add(CreateSettingsTitle("Apparence"));
            themePanel.Children.Add(CreateSettingsDescription(
                "Choisis le thème utilisé par NEXUS Desktop."));

            _darkThemeCheck = new CheckBox
            {
                Content = "Activer le thème sombre",
                IsChecked = _darkTheme,
                Foreground = _darkTheme ? Brushes.White : Brushes.Black,
                FontSize = 13,
                Margin = new Thickness(0, 15, 0, 5)
            };

            _darkThemeCheck.Checked += (_, _) =>
            {
                if (_loadingSettings)
                    return;

                _darkTheme = true;
                SaveSettings();
                BuildSettings();
                ApplyTheme();
            };

            _darkThemeCheck.Unchecked += (_, _) =>
            {
                if (_loadingSettings)
                    return;

                _darkTheme = false;
                SaveSettings();
                BuildSettings();
                ApplyTheme();
            };

            themePanel.Children.Add(_darkThemeCheck);
            themeCard.Child = themePanel;
            root.Children.Add(themeCard);

            // COULEUR D'ACCENTUATION
            Border accentCard = CreateSettingsCard();
            StackPanel accentPanel = new StackPanel();

            accentPanel.Children.Add(CreateSettingsTitle("Couleur d'accentuation"));
            accentPanel.Children.Add(CreateSettingsDescription(
                "Sélectionne la couleur principale de l'interface."));

            _accentSelector = new ComboBox
            {
                Width = 220,
                Height = 36,
                Margin = new Thickness(0, 14, 0, 5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromRgb(18, 21, 27)),
                Foreground = Brushes.White
            };

            _accentSelector.Items.Add(new ComboBoxItem { Content = "Bleu NEXUS", Tag = "#4C8DFF" });
            _accentSelector.Items.Add(new ComboBoxItem { Content = "Rouge", Tag = "#C65361" });
            _accentSelector.Items.Add(new ComboBoxItem { Content = "Violet", Tag = "#8155C7" });
            _accentSelector.Items.Add(new ComboBoxItem { Content = "Vert", Tag = "#299B70" });
            _accentSelector.Items.Add(new ComboBoxItem { Content = "Orange", Tag = "#D87925" });

            _accentSelector.SelectionChanged += (_, _) =>
            {
                if (_loadingSettings)
                    return;

                if (_accentSelector.SelectedItem is ComboBoxItem item &&
                    item.Tag is string color)
                {
                    _accentColor = color;
                    SaveSettings();
                    BuildSettings();
                    ApplyTheme();
                }
            };

            accentPanel.Children.Add(_accentSelector);
            accentCard.Child = accentPanel;
            root.Children.Add(accentCard);

            // TUTORIEL
            Border tutorialCard = CreateSettingsCard();
            StackPanel tutorialPanel = new StackPanel();

            tutorialPanel.Children.Add(CreateSettingsTitle("Découvrir NEXUS"));
            tutorialPanel.Children.Add(CreateSettingsDescription(
                "Relance le guide de présentation et découvre les principales fonctionnalités."));

            Button tutorialButton = new Button
            {
                Content = "↻  RELANCER LE TUTORIEL",
                Height = 42,
                Width = 230,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 14, 0, 0),
                Padding = new Thickness(14, 8, 14, 8),
                Background = new SolidColorBrush(GetAccent()),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                FontWeight = FontWeights.SemiBold
            };

            tutorialButton.Click += (_, _) => OpenTutorial(true);
            tutorialPanel.Children.Add(tutorialButton);
            tutorialCard.Child = tutorialPanel;
            root.Children.Add(tutorialCard);

            // À PROPOS
            Border aboutCard = CreateSettingsCard();
            StackPanel aboutPanel = new StackPanel();

            aboutPanel.Children.Add(CreateSettingsTitle("À propos de NEXUS"));
            aboutPanel.Children.Add(CreateSettingsDescription(
                "NEXUS Desktop est votre centre de contrôle Windows."));

            aboutPanel.Children.Add(new TextBlock
            {
                Text = "NEXUS Desktop • Version 1.0.0",
                Foreground = _darkTheme ? Brushes.White : Brushes.Black,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 15, 0, 5)
            });

            aboutPanel.Children.Add(new TextBlock
            {
                Text = $".NET {Environment.Version}",
                Foreground = _darkTheme ? Brushes.Gray : Brushes.DimGray,
                FontSize = 11
            });

            aboutPanel.Children.Add(new TextBlock
            {
                Text = $"Ordinateur : {Environment.MachineName}",
                Foreground = _darkTheme ? Brushes.Gray : Brushes.DimGray,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0)
            });

            aboutCard.Child = aboutPanel;
            root.Children.Add(aboutCard);

            _settingsStatus = new TextBlock
            {
                Text = "Les paramètres sont enregistrés automatiquement.",
                Foreground = new SolidColorBrush(GetAccent()),
                FontSize = 11,
                Margin = new Thickness(5, 8, 0, 12)
            };

            root.Children.Add(_settingsStatus);
            scroll.Content = root;
            PlaceholderPage.Children.Add(scroll);

            _loadingSettings = true;

            if (_darkThemeCheck != null)
                _darkThemeCheck.IsChecked = _darkTheme;

            if (_accentSelector != null)
            {
                foreach (ComboBoxItem item in _accentSelector.Items)
                {
                    if (item.Tag?.ToString() == _accentColor)
                    {
                        _accentSelector.SelectedItem = item;
                        break;
                    }
                }

                if (_accentSelector.SelectedItem == null)
                    _accentSelector.SelectedIndex = 0;
            }

            _loadingSettings = false;
            ApplyTheme();
            AnimatePage(PlaceholderPage);
        }

        private Border CreateSettingsCard()
        {
            return new Border
            {
                Background = new SolidColorBrush(
                    _darkTheme
                        ? Color.FromRgb(23, 26, 33)
                        : Colors.White),
                BorderBrush = new SolidColorBrush(_darkTheme
                    ? Color.FromRgb(40, 45, 56)
                    : Color.FromRgb(222, 225, 232)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(22),
                Margin = new Thickness(0, 0, 0, 12)
            };
        }

        private TextBlock CreateSettingsTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = _darkTheme ? Brushes.White : Brushes.Black,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 5)
            };
        }

        private TextBlock CreateSettingsDescription(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = _darkTheme
                    ? new SolidColorBrush(Color.FromRgb(155, 155, 165))
                    : new SolidColorBrush(Color.FromRgb(95, 95, 105)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
        }

        // NOTES

        private void ShowPlaceholder(string title, string subtitle, string message)
        {
            ShowPage(
                title,
                subtitle,
                false, false, false, false, false, true);

            PlaceholderPage.Children.Clear();

            Border card = new Border
            {
                Background = new SolidColorBrush(
                    _darkTheme
                        ? Color.FromRgb(23, 26, 33)
                        : Colors.White),
                BorderBrush = new SolidColorBrush(_darkTheme
                    ? Color.FromRgb(40, 45, 56)
                    : Color.FromRgb(222, 225, 232)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(32),
                Margin = new Thickness(5)
            };

            StackPanel panel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            panel.Children.Add(new TextBlock
            {
                Text = "✎",
                FontSize = 42,
                Foreground = new SolidColorBrush(GetAccent()),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 15)
            });

            panel.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = _darkTheme ? Brushes.White : Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            panel.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 13,
                Foreground = _darkTheme ? Brushes.LightGray : Brushes.Gray,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            });

            card.Child = panel;
            PlaceholderPage.Children.Add(card);
            AnimatePage(PlaceholderPage);
        }

        // NAVIGATION

        private void ShowPage(
            string title,
            string subtitle,
            bool dashboard,
            bool monitor,
            bool hardware,
            bool benchmark = false,
            bool appLauncher = false,
            bool placeholder = false,
            bool optimization = false)
        {
            PageTitle.Text = title;
            PageSubtitle.Text = subtitle;

            DashboardPage.Visibility = dashboard
                ? Visibility.Visible : Visibility.Collapsed;

            MonitorPage.Visibility = monitor
                ? Visibility.Visible : Visibility.Collapsed;

            HardwarePage.Visibility = hardware
                ? Visibility.Visible : Visibility.Collapsed;

            BenchmarkPage.Visibility = benchmark
                ? Visibility.Visible : Visibility.Collapsed;

            AppLauncherPage.Visibility = appLauncher
                ? Visibility.Visible : Visibility.Collapsed;

            PlaceholderPage.Visibility = placeholder
                ? Visibility.Visible : Visibility.Collapsed;

            OptimizationPage.Visibility = optimization
                ? Visibility.Visible : Visibility.Collapsed;

            FrameworkElement? activePage =
                dashboard ? DashboardPage :
                monitor ? MonitorPage :
                hardware ? HardwarePage :
                benchmark ? BenchmarkPage :
                appLauncher ? AppLauncherPage :
                placeholder ? PlaceholderPage :
                optimization ? OptimizationPage : null;

            if (activePage != null)
                AnimatePage(activePage);
        }

        private void Dashboard_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(DashboardNavButton);
            ShowPage(
                "Accueil",
                "Bienvenue sur NEXUS Desktop.",
                true, false, false);
        }

        private void Monitor_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(MonitorNavButton);
            ShowPage(
                "Monitoring",
                "Surveillance des performances.",
                false, true, false);
        }

        private void Hardware_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(HardwareNavButton);
            ShowPage(
                "Matériel",
                "Configuration matérielle de votre ordinateur.",
                false, false, true);
        }

        private void Optimization_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(OptimizationNavButton);
            ShowPage(
                "Optimisation PC",
                "Analysez l’état de votre ordinateur et libérez de l’espace en toute sécurité.",
                false, false, false, false, false, false, true);
            OptimizationStartupValue.Text = GetStartupEntries().Count.ToString();
            UpdateSystemInformation(null, EventArgs.Empty);
        }

        private async void OptimizationScan_Click(object sender, RoutedEventArgs e)
        {
            OptimizationScanButton.IsEnabled = false;
            OptimizationProgress.Visibility = Visibility.Visible;
            OptimizationHealthValue.Text = "Analyse en cours…";
            OptimizationScanResult.Text = "Analyse des fichiers temporaires et du démarrage en cours…";
            OptimizationScanDetail.Text = "Cette opération est lancée à votre demande. Aucun fichier ne sera supprimé.";
            OptimizationRecommendationSummary.Text = "Les pistes seront classées dès que les mesures seront disponibles.";
            OptimizationRecommendationList.Children.Clear();
            OptimizationActionStatus.Text = "";

            try
            {
                List<CleanerCategory> categories = GetCleanerCategories();
                foreach (CleanerCategory category in categories)
                {
                    category.Files.Clear();
                    category.Size = 0;
                }

                List<string> topProcesses = await Task.Run(() =>
                {
                    foreach (CleanerCategory category in categories)
                    {
                        if (Directory.Exists(category.Folder))
                            ScanCleanerFolder(category);
                    }
                    return GetTopResourceProcesses();
                });

                long totalBytes = categories.Sum(category => category.Size);
                int fileCount = categories.Sum(category => category.Files.Count);
                List<string> startupEntries = GetStartupEntries();
                int startupCount = startupEntries.Count;
                (int recycleCount, long recycleBytes) = MeasureRecycleBin();
                OptimizationStartupValue.Text = startupCount.ToString();
                OptimizationScanResult.Text = $"{FormatFileSize(totalBytes)} potentiellement récupérables";
                OptimizationScanDetail.Text = $"{fileCount:N0} fichier(s) temporaire(s) dans {categories.Count} catégories · {startupCount} entrée(s) de démarrage · Corbeille : {recycleCount:N0} élément(s), {FormatFileSize(recycleBytes)} (non supprimés).";
                string categorySummary = string.Join("\n", categories.Select(category =>
                    $"• {category.Name} — {FormatFileSize(category.Size)} ({category.Files.Count:N0} fichier(s))"));
                double cpu = UpdateCpu();
                double ram = GetTotalRam() > 0 ? GetUsedRam() / GetTotalRam() * 100 : 0;
                double freePercent = 100;
                try
                {
                    DriveInfo drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
                    if (drive.IsReady && drive.TotalSize > 0)
                        freePercent = (double)drive.AvailableFreeSpace / drive.TotalSize * 100;
                }
                catch { }

                OptimizationAnalysisItems.Text = "Fichiers temporaires/cache :\n" + categorySummary +
                    "\n\nApplications au démarrage :\n" + (startupEntries.Count == 0 ? "• Aucune entrée détectée." : string.Join("\n", startupEntries.Select(name => "• " + name))) +
                    "\nGérez ces entrées dans les paramètres Windows.\n\n" +
                    "Applications gourmandes (instantané CPU/RAM) :\n" + string.Join("\n", topProcesses) +
                    "\n\nStockage système : " + OptimizationStorageValue.Text + " libre — examinez les dossiers volumineux dans les paramètres Stockage Windows.";
                BuildOptimizationRecommendations(cpu, ram, freePercent, totalBytes, startupCount, recycleBytes);
                OptimizationHealthValue.Text = cpu >= 85 || ram >= 85 || freePercent < 15
                    ? "À examiner" : "Aucun problème majeur détecté";
                OptimizationHealthValue.Foreground = cpu >= 85 || ram >= 85 || freePercent < 15
                    ? new SolidColorBrush(Color.FromRgb(233, 173, 104))
                    : new SolidColorBrush(Color.FromRgb(72, 201, 154));
            }
            catch (Exception ex)
            {
                OptimizationHealthValue.Text = "Analyse incomplète";
                OptimizationScanResult.Text = "L’analyse n’a pas pu aboutir.";
                OptimizationScanDetail.Text = ex.Message;
                OptimizationAnalysisItems.Text = "Certains emplacements ou compteurs ne sont pas accessibles. Vous pouvez toujours utiliser les outils Windows.";
                OptimizationRecommendationSummary.Text = "L’analyse est incomplète ; aucune action personnalisée n’est proposée.";
                OptimizationRecommendationList.Children.Clear();
            }
            finally
            {
                OptimizationProgress.Visibility = Visibility.Collapsed;
                OptimizationScanButton.IsEnabled = true;
            }
        }

        private void BuildOptimizationRecommendations(
            double cpuPercent,
            double ramPercent,
            double freePercent,
            long temporaryBytes,
            int startupCount,
            long recycleBinBytes)
        {
            List<OptimizationRecommendation> recommendations = new();

            if (freePercent < 15)
            {
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = freePercent < 8 ? "Prioritaire" : "À examiner",
                    Title = "Récupérer de l’espace sur le disque système",
                    Description = $"Il reste environ {freePercent:F0} % d’espace libre. Examinez les fichiers proposés par Windows et supprimez uniquement ceux que vous reconnaissez.",
                    ButtonText = "Ouvrir Stockage Windows",
                    Execute = () => OpenWindowsSettings("ms-settings:storagesense")
                });
            }

            if (cpuPercent >= 85 || ramPercent >= 85)
            {
                string reason = cpuPercent >= 85 && ramPercent >= 85
                    ? $"CPU à {cpuPercent:F0} % et RAM à {ramPercent:F0} % pendant la mesure. Consultez la liste des processus et fermez manuellement seulement les applications que vous connaissez."
                    : cpuPercent >= 85
                        ? $"CPU à {cpuPercent:F0} % pendant la mesure. Identifiez l’application active avant d’agir."
                        : $"RAM à {ramPercent:F0} % pendant la mesure. Vérifiez les applications et leurs besoins avant d’en fermer une.";
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = "À examiner",
                    Title = "Vérifier les applications qui sollicitent le PC",
                    Description = reason + " Aucun processus ne sera arrêté par NEXUS.",
                    ButtonText = "Ouvrir le Gestionnaire des tâches",
                    Execute = () => OpenTaskManager_Click(this, new RoutedEventArgs())
                });
            }

            if (temporaryBytes >= 512L * 1024 * 1024)
            {
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = temporaryBytes >= 5L * 1024 * 1024 * 1024 ? "Prioritaire" : "À envisager",
                    Title = "Examiner les fichiers temporaires",
                    Description = $"Jusqu’à {FormatFileSize(temporaryBytes)} ont été repérés dans des emplacements temporaires. Vérifiez les catégories et confirmez avant le nettoyage.",
                    ButtonText = "Vérifier et nettoyer",
                    Execute = OpenRecommendedCleaner
                });
            }

            if (startupCount >= 12)
            {
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = startupCount >= 20 ? "À examiner" : "À envisager",
                    Title = "Réduire les lancements inutiles au démarrage",
                    Description = $"{startupCount} entrées de démarrage ont été détectées. Dans Windows, désactivez seulement les applications que vous reconnaissez et qui n’ont pas besoin de démarrer avec le PC.",
                    ButtonText = "Gérer le démarrage",
                    Execute = () => OpenWindowsSettings("ms-settings:startupapps")
                });
            }

            if (recycleBinBytes >= 1024L * 1024 * 1024)
            {
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = "Vérification manuelle",
                    Title = "Vérifier la Corbeille",
                    Description = $"La Corbeille contient environ {FormatFileSize(recycleBinBytes)}. Vérifiez son contenu dans l’Explorateur ; NEXUS ne la vide jamais automatiquement.",
                    ButtonText = "Ouvrir la Corbeille",
                    Execute = OpenRecycleBin
                });
            }

            if (recommendations.Count == 0)
            {
                recommendations.Add(new OptimizationRecommendation
                {
                    Priority = "État stable",
                    Title = "Aucune action importante détectée",
                    Description = "Les mesures ne montrent pas de seuil critique. Si l’ordinateur ralentit à certains moments, relancez l’analyse pendant le ralentissement pour obtenir des conseils plus ciblés.",
                    ButtonText = "Ouvrir le Gestionnaire des tâches",
                    Execute = () => OpenTaskManager_Click(this, new RoutedEventArgs())
                });
            }

            recommendations = recommendations
                .OrderBy(recommendation => recommendation.Priority switch
                {
                    "Prioritaire" => 0,
                    "À examiner" => 1,
                    "À envisager" => 2,
                    "Vérification manuelle" => 3,
                    _ => 4
                })
                .ToList();

            OptimizationRecommendationSummary.Text = recommendations.Count == 1
                ? "Voici la piste la plus utile selon les mesures de cette analyse."
                : $"{recommendations.Count} pistes classées selon les mesures de cette analyse. Commencez par « Prioritaire » si cette étiquette apparaît.";
            OptimizationRecommendationList.Children.Clear();

            foreach (OptimizationRecommendation recommendation in recommendations)
            {
                Color priorityColor = recommendation.Priority == "Prioritaire"
                    ? Color.FromRgb(239, 177, 91)
                    : recommendation.Priority == "État stable"
                        ? Color.FromRgb(72, 201, 154)
                        : GetAccent();

                Border card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(20, 23, 30)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(43, 48, 59)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14),
                    Margin = new Thickness(0, 0, 0, 9)
                };

                Grid layout = new Grid();
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border marker = new Border
                {
                    Background = new SolidColorBrush(priorityColor),
                    CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(0, 2, 0, 2)
                };
                layout.Children.Add(marker);

                StackPanel information = new StackPanel { Margin = new Thickness(13, 0, 14, 0) };
                information.Children.Add(new TextBlock
                {
                    Text = recommendation.Priority.ToUpperInvariant(),
                    Foreground = new SolidColorBrush(priorityColor),
                    FontSize = 9,
                    FontWeight = FontWeights.Bold
                });
                information.Children.Add(new TextBlock
                {
                    Text = recommendation.Title,
                    Foreground = Brushes.White,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 3)
                });
                information.Children.Add(new TextBlock
                {
                    Text = recommendation.Description,
                    Foreground = new SolidColorBrush(Color.FromRgb(158, 165, 177)),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                });
                Grid.SetColumn(information, 1);
                layout.Children.Add(information);

                Button action = new Button
                {
                    Content = recommendation.ButtonText,
                    Style = (Style)FindResource("ActionButton"),
                    MinWidth = 160,
                    Height = 40,
                    Padding = new Thickness(13, 0, 13, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                action.Click += (_, _) =>
                {
                    try
                    {
                        OptimizationActionStatus.Text = $"Ouverture : {recommendation.Title}.";
                        recommendation.Execute();
                    }
                    catch (Exception ex)
                    {
                        OptimizationActionStatus.Text = "L’action n’a pas pu être ouverte : " + ex.Message;
                    }
                };
                Grid.SetColumn(action, 2);
                layout.Children.Add(action);

                card.Child = layout;
                OptimizationRecommendationList.Children.Add(card);
            }
        }

        private void OpenRecommendedCleaner()
        {
            OpenCleaner();
            UpdateSystemInformation(null, EventArgs.Empty);
            OptimizationActionStatus.Text = "Le nettoyeur a affiché son compte-rendu. Relancez l’analyse pour actualiser les recommandations.";
        }

        private void OpenRecycleBin()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder")
                {
                    UseShellExecute = true
                });
                OptimizationActionStatus.Text = "Corbeille ouverte : vérifiez chaque élément avant de la vider.";
            }
            catch (Exception ex)
            {
                OptimizationActionStatus.Text = "Impossible d’ouvrir la Corbeille : " + ex.Message;
            }
        }

        private void OpenCleaner_Click(object sender, RoutedEventArgs e)
        {
            OpenCleaner();
        }

        private void OpenStartupSettings_Click(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:startupapps");
        private void OpenStorageSettings_Click(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:storagesense");
        private void OpenPowerSettings_Click(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:powersleep");
        private void OpenUpdateSettings_Click(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:windowsupdate");

        private void OpenTaskManager_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Impossible d’ouvrir le Gestionnaire des tâches.\n{ex.Message}",
                    "NEXUS Desktop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static List<string> GetStartupEntries()
        {
            List<string> entries = new();
            string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            foreach ((RegistryKey root, string scope) in new[]
            {
                (Registry.CurrentUser, "Utilisateur"),
                (Registry.LocalMachine, "Ordinateur")
            })
            {
                try
                {
                    using RegistryKey? key = root.OpenSubKey(runPath, writable: false);
                    if (key != null)
                        foreach (string? name in key.GetValueNames())
                            entries.Add($"{name} ({scope})");
                }
                catch { }
            }

            foreach ((string folder, string scope) in new[]
            {
                (Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Démarrage utilisateur"),
                (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Démarrage commun")
            })
            {
                try
                {
                    if (Directory.Exists(folder))
                        entries.AddRange(Directory.GetFiles(folder).Select(file => $"{Path.GetFileNameWithoutExtension(file)} ({scope})"));
                }
                catch { }
            }
            return entries;
        }

        private static List<string> GetTopResourceProcesses()
        {
            var samples = new List<(Process Process, TimeSpan Cpu, long Memory)>();
            try
            {
                foreach (Process process in Process.GetProcesses())
                {
                    try { samples.Add((process, process.TotalProcessorTime, process.WorkingSet64)); }
                    catch { process.Dispose(); }
                }
                Thread.Sleep(650);
                int cores = Math.Max(1, Environment.ProcessorCount);
                var usage = new List<(string Name, double Cpu, long Memory)>();
                foreach (var sample in samples)
                {
                    try
                    {
                        double cpu = Math.Max(0, (sample.Process.TotalProcessorTime - sample.Cpu).TotalMilliseconds / (650d * cores) * 100d);
                        usage.Add((sample.Process.ProcessName, cpu, sample.Process.WorkingSet64));
                    }
                    catch { }
                    finally { sample.Process.Dispose(); }
                }
                List<string> cpuLeaders = usage.OrderByDescending(item => item.Cpu)
                    .Take(3).Select(item => $"• {item.Name} — CPU {item.Cpu:F1} % · RAM {item.Memory / 1024d / 1024d:F0} Mo").ToList();
                List<string> memoryLeaders = usage.OrderByDescending(item => item.Memory)
                    .Take(3).Select(item => $"• {item.Name} — RAM {item.Memory / 1024d / 1024d:F0} Mo · CPU {item.Cpu:F1} %").ToList();
                return new List<string> { "Les plus actifs sur le CPU :" }
                    .Concat(cpuLeaders)
                    .Concat(new[] { "Les plus consommateurs de mémoire :" })
                    .Concat(memoryLeaders)
                    .ToList();
            }
            catch
            {
                foreach (var sample in samples) sample.Process.Dispose();
                return new List<string> { "• Mesure des processus indisponible." };
            }
        }

        private static (int Count, long Bytes) MeasureRecycleBin()
        {
            int count = 0;
            long bytes = 0;
            string? systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrEmpty(systemRoot)) return (0, 0);
            Stack<string> folders = new();
            folders.Push(Path.Combine(systemRoot, "$Recycle.Bin"));
            while (folders.Count > 0)
            {
                string folder = folders.Pop();
                try
                {
                    foreach (string file in Directory.GetFiles(folder))
                    {
                        try { count++; bytes += new FileInfo(file).Length; } catch { }
                    }
                    foreach (string child in Directory.GetDirectories(folder))
                    {
                        try
                        {
                            if ((new DirectoryInfo(child).Attributes & FileAttributes.ReparsePoint) == 0)
                                folders.Push(child);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return (count, bytes);
        }

        private static void OpenWindowsSettings(string uri)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Impossible d'ouvrir les paramètres Windows.\n{ex.Message}",
                    "NEXUS Desktop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Launcher_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(LauncherNavButton);
            ShowPage(
                "Applications",
                "Recherchez et lancez vos applications.",
                false, false, false, false, true);

            if (_allApps.Count == 0)
                LoadApplications();
        }

        private void Files_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(FilesNavButton);
            ShowPage(
                "Fichiers",
                "Explorez et gérez vos fichiers Windows.",
                false, false, false, false, false, true);

            BuildFileManager();
        }

        private void Notes_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(NotesNavButton);
            ShowPlaceholder(
                "NEXUS Notes",
                "Votre espace personnel pour organiser vos idées.",
                "Les notes arrivent prochainement…");
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNavigation(SettingsNavButton);
            ShowPage(
                "Paramètres",
                "Personnalisez NEXUS Desktop.",
                false, false, false, false, false, true);

            BuildSettings();
        }

        private void SetActiveNavigation(Button activeButton)
        {
            foreach (Button button in new[]
            {
                DashboardNavButton,
                MonitorNavButton,
                HardwareNavButton,
                BenchmarkNavButton,
                OptimizationNavButton,
                LauncherNavButton,
                FilesNavButton,
                NotesNavButton,
                SettingsNavButton
            })
            {
                button.Tag = ReferenceEquals(button, activeButton) ? "Active" : null;
            }
        }

        // CLEANUP

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            _startupLoadingTimer?.Stop();
            _startupClock?.Stop();

            foreach (PerformanceCounter counter in _gpuCounters)
                counter.Dispose();

            _gpuCounters.Clear();
            base.OnClosed(e);
        }

        // WINDOWS API

        private static ulong ToUInt64(FILETIME time)
        {
            return ((ulong)time.dwHighDateTime << 32)
                   | time.dwLowDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(
            out FILETIME lpIdleTime,
            out FILETIME lpKernelTime,
            out FILETIME lpUserTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(
            MEMORYSTATUSEX lpBuffer);
    }
}
