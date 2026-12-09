using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Salter.Themes;
using Salter.ViewModels;

namespace Salter.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;

        public MainWindow(MainViewModel viewModel)
        {
            _viewModel = viewModel;
            InitializeComponent();
            DataContext = viewModel;
            SourceInitialized += (s, e) => ApplyTitleBarTheme();
            ThemeManager.ThemeChanged += ApplyTitleBarTheme;
            Closed += (s, e) => ThemeManager.ThemeChanged -= ApplyTitleBarTheme;
        }

        private void OnScrimClick(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel.CloseDetailCommand.CanExecute(null)) _viewModel.CloseDetailCommand.Execute(null);
        }

        // Windows 10 (20H1+) / 11: başlık çubuğu temaya uysun
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private const int DwmUseImmersiveDarkMode = 20;
        private const int DwmUseImmersiveDarkModeOld = 19;

        private void ApplyTitleBarTheme()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            int dark = ThemeManager.IsDark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeOld, ref dark, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
    }
}
