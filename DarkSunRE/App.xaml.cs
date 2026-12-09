using DarkSunRE.Services;
using DarkSunRE.ViewModels;
using DarkSunRE.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Windows;
using System.Threading.Tasks;

namespace DarkSunRE
{
    public partial class App : Application
    {
        public IServiceProvider ServiceProvider { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "--export-images", StringComparison.OrdinalIgnoreCase))
            {
                RunImageExportCli(e.Args);
                return;
            }

            base.OnStartup(e);

            var serviceCollection = new ServiceCollection();
            ServiceProvider = ConfigureServices(serviceCollection);

            RegisterDialogs(ServiceProvider);

            // Global exception handlers — логируем необработанные ошибки
            var logger = ServiceProvider.GetRequiredService<ILogger<App>>();
            Application.Current.DispatcherUnhandledException += (s, args) =>
            {
                logger.LogError(args.Exception, "Unhandled UI exception");
                args.Handled = true;
            };

            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                logger.LogError(args.Exception, "Unobserved task exception");
                args.SetObserved();
            };

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                    logger.LogCritical(ex, "Unhandled domain exception");
            };

            var mainViewModel = ServiceProvider.GetRequiredService<MainViewModel>();
            var mainWindow = ServiceProvider.GetRequiredService<MainWindow>();

            mainWindow.DataContext = mainViewModel;
            mainWindow.Show();
        }

        private void RunImageExportCli(string[] args)
        {
            if (args.Length < 3)
            {
                Shutdown(2);
                return;
            }

            string outputDirectory = System.IO.Path.GetFullPath(args[2]);
            string logPath = System.IO.Path.Combine(outputDirectory, "export.log");
            try
            {
                GraphicsExportService.Result result =
                    GraphicsExportService.ExportAll(args[1], outputDirectory);

                var log = new System.Text.StringBuilder();
                log.AppendLine($"Exported {result.PngFiles} PNG file(s) from {result.ImageResources} image resource(s).");
                if (result.Errors.Count > 0)
                {
                    log.AppendLine($"{result.Errors.Count} error(s):");
                    foreach (string error in result.Errors)
                        log.AppendLine(error);
                }
                System.IO.File.WriteAllText(logPath, log.ToString());
                Shutdown(result.Errors.Count == 0 ? 0 : 1);
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(outputDirectory);
                    System.IO.File.WriteAllText(logPath, ex.ToString());
                }
                catch
                {
                    // Nothing else to report to a GUI-subsystem process.
                }
                Shutdown(1);
            }
        }

        private IServiceProvider ConfigureServices(IServiceCollection services)
        {
            // Register logging providers first
            services.AddLogging(builder =>
            {
                // avoid AddDebug if package not referenced
                builder.AddConsole();
            });

            services.AddSingleton<IStatusService, StatusService>();
            services.AddSingleton<IDialogService, DialogService>();
            services.AddSingleton<IProjectService, ProjectService>();
            services.AddSingleton<IResourceService, ResourceService>();
            services.AddSingleton<IFileService, FileService>();
            services.AddSingleton<IGameDefinitionService, GameDefinitionService>();

            // register UI service (dialogs) separately
            services.AddSingleton<IUiService, UiService>();

            services.AddTransient<MainViewModel>();
            services.AddTransient<CreateProjectViewModel>();
            services.AddTransient<StatusBarViewModel>();
            services.AddTransient<ProjectTreeViewModel>(provider =>
                new ProjectTreeViewModel(
                    provider.GetRequiredService<IProjectService>(),
                    provider.GetRequiredService<IStatusService>(),
                    provider.GetRequiredService<IResourceService>()));
            services.AddTransient<ProjectSettingsViewModel>();

            // register view types if you want to resolve them via DI
            services.AddTransient<MainWindow>();
            services.AddTransient<CreateProjectDialog>();

            // Enable validations to catch common registration errors early
            return services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
        }

        private void RegisterDialogs(IServiceProvider serviceProvider)
        {
            var dialogService = serviceProvider.GetRequiredService<IDialogService>();

            dialogService.RegisterDialog<CreateProjectViewModel, CreateProjectDialog>();
            dialogService.RegisterDialog<ProjectSettingsViewModel, ProjectSettingsView>();
            // other dialog registrations...
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (ServiceProvider is IDisposable disposable)
            {
                disposable.Dispose();
            }

            base.OnExit(e);
        }
    }
}
