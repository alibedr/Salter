using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Salter.Models;
using Salter.Services;
using Salter.Themes;
using Salter.ViewModels;
using Salter.Views;

namespace Salter
{
    public partial class App : Application
    {
        private MainViewModel _viewModel;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Sayılar ve tarihler Türkçe biçimde (ondalık virgül)
            var tr = CultureInfo.GetCultureInfo("tr-TR");
            Thread.CurrentThread.CurrentCulture = tr;
            Thread.CurrentThread.CurrentUICulture = tr;
            CultureInfo.DefaultThreadCurrentCulture = tr;
            CultureInfo.DefaultThreadCurrentUICulture = tr;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(tr.IetfLanguageTag)));

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            Log.Info(AppInfo.Name + " " + AppInfo.Version + " başlatıldı");

            var store = new SettingsStore(SettingsStore.DefaultPath);
            AppSettings settings = store.Load();
            ThemeManager.Apply(settings.Theme);

            _viewModel = new MainViewModel(settings, store);
            var window = new MainWindow(_viewModel);
            MainWindow = window;
            window.Show();

            if (store.CorruptBackupPath != null)
                _viewModel.ShowToast("Ayar dosyası bozuktu; varsayılanlarla açıldı. Eski dosya: " + store.CorruptBackupPath, true);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_viewModel != null) _viewModel.Dispose();
            Log.Info("Uygulama kapatıldı");
            base.OnExit(e);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Arayüz çökmesin: hata günlüğe yazılır, kullanıcıya kısa bildirim gösterilir
            Log.Error("Beklenmeyen arayüz hatası", e.Exception);
            e.Handled = true;
            if (_viewModel != null) _viewModel.ShowToast("Beklenmeyen hata: " + e.Exception.Message + " (ayrıntı günlükte)", true);
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Log.Error("Beklenmeyen hata (uygulama kapanıyor: " + e.IsTerminating + ")", e.ExceptionObject as Exception);
        }

        private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            Log.Warn("Gözlenmemiş görev hatası", e.Exception);
            e.SetObserved();
        }
    }
}
