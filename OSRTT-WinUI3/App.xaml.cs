using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using OSRTT_WinUI3.Services;
using OSRTT_WinUI3.ViewModels;

namespace OSRTT_WinUI3
{
    public partial class App : Application
    {
        private Window? _window;

        public static Window? MainWindow { get; private set; }

        public static IServiceProvider Services { get; private set; } = null!;

        public App()
        {
            this.InitializeComponent();
            Services = ConfigureServices();
        }

        private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            // Services
            services.AddSingleton<SerialPortService>();
            services.AddSingleton<DisplayService>();
            services.AddSingleton<ResultsService>();
            services.AddSingleton<SettingsService>();
            services.AddSingleton<UpdateService>();
            services.AddSingleton<ProcessDataService>();
            services.AddSingleton<TestRunnerService>();

            // ViewModels — Results/Heatmap shared across pages, must be singleton
            services.AddSingleton<ResultsViewModel>();
            services.AddSingleton<HeatmapViewModel>();
            services.AddSingleton<MainViewModel>();
            // Per-page ViewModels can be transient
            services.AddTransient<LiveViewViewModel>();
            services.AddTransient<GammaViewModel>();
            services.AddTransient<InputLagViewModel>();
            services.AddTransient<SettingsViewModel>();

            return services.BuildServiceProvider();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            _window = new MainWindow();
            MainWindow = _window;
            _window.Activate();
        }

        public static T GetService<T>() where T : class
        {
            return Services.GetRequiredService<T>();
        }
    }
}
