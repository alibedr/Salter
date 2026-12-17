using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Salter.Models;
using Salter.Services;
using Salter.Themes;
using Salter.ViewModels;
using Salter.Views;

namespace SalterTests
{
    /// <summary>
    /// Arayüz duman testi: gerçek pencereyi simülatörle açar, tüm ekranları dolaşır. XAML hataları, eksik kaynaklar ve
    /// bağlama (binding) yol hataları testi düşürür. Her ekranın görüntüsü "Ekranlar" klasörüne yazılır (CI'de yüklenir).
    /// </summary>
    public class UiSmokeTests
    {
        private sealed class BindingErrorListener : TraceListener
        {
            public readonly List<string> Messages = new List<string>();
            public override void Write(string message) { lock (Messages) Messages.Add(message); }
            public override void WriteLine(string message) { lock (Messages) Messages.Add(message); }
        }

        private static readonly string ShotFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Ekranlar");

        private static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                var match = child as T;
                if (match != null) yield return match;
                foreach (T inner in Descendants<T>(child)) yield return inner;
            }
        }

        /// <summary>
        /// Panoyu adım adım kaydırıp her kareyi yazılımla çizer ve ortalama süreyi yazar. Yazılımla çizim, uzak
        /// masaüstü ve ekran kartı olmayan makinelerdeki durumu temsil eder; gölge efektleri burada pahalıdır.
        /// </summary>
        private static void MeasureScroll(Window window, string label)
        {
            System.Windows.Controls.ScrollViewer scroll = Descendants<System.Windows.Controls.ScrollViewer>(window)
                .FirstOrDefault(s => s.ScrollableHeight > 0);
            if (scroll == null) { Console.WriteLine("  Kaydırma ölçümü (" + label + "): kaydırılacak alan yok"); return; }
            var content = (FrameworkElement)window.Content;
            int w = (int)Math.Ceiling(content.ActualWidth), h = (int)Math.Ceiling(content.ActualHeight);
            const int frames = 24;
            var watch = new Stopwatch();
            for (int i = 0; i <= frames; i++)
            {
                scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * i / frames);
                if (i == 1) watch.Start(); // ilk kare ısınma
                window.UpdateLayout();
                var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
            }
            watch.Stop();
            scroll.ScrollToVerticalOffset(0);
            window.UpdateLayout();
            Console.WriteLine(string.Format("  Kaydırma ölçümü ({0}): {1:0.0} ms/kare, {2} kare", label,
                watch.Elapsed.TotalMilliseconds / frames, frames));
        }

        private static void Shot(Window window, string name)
        {
            Pump(250);
            var content = (FrameworkElement)window.Content;
            int w = (int)Math.Ceiling(content.ActualWidth);
            int h = (int)Math.Ceiling(content.ActualHeight);
            if (w <= 0 || h <= 0) return;
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (DrawingContext dc = background.RenderOpen())
                dc.DrawRectangle((Brush)Application.Current.FindResource("BgBrush"), null, new Rect(0, 0, w, h));
            bitmap.Render(background);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(ShotFolder);
            using (var file = File.Create(Path.Combine(ShotFolder, name + ".png")))
                encoder.Save(file);
        }

        /// <summary>
        /// Panoyu pencereden bağımsız, verilen boyutta çizer (CI ekranı 1024 × 768; pencere ondan büyük açılamıyor).
        /// 1920 × 1080 ekranda tam boy pencerenin pano alanı ≈ 1920 × 900. Panonun içerik yüksekliğini döndürür.
        /// </summary>
        private static double ShotDashboard(object dataContext, string name, int w, int h)
        {
            var view = new DashboardView { DataContext = dataContext };
            var host = new System.Windows.Controls.Border { Child = view, Background = (Brush)Application.Current.FindResource("BgBrush") };
            // Pencere dışında çizildiği için yazı rengini pencere gibi temadan al
            TextElement.SetForeground(host, (Brush)Application.Current.FindResource("TextBrush"));
            host.Measure(new Size(w, h));
            host.Arrange(new Rect(0, 0, w, h));
            host.UpdateLayout();
            Pump(250);
            host.UpdateLayout();
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(ShotFolder);
            using (var file = File.Create(Path.Combine(ShotFolder, name + ".png")))
                encoder.Save(file);
            System.Windows.Controls.ScrollViewer scroll = Descendants<System.Windows.Controls.ScrollViewer>(host).FirstOrDefault();
            double extent = scroll == null ? 0 : scroll.ExtentHeight;
            Console.WriteLine(string.Format("  Pano {0} × {1}: içerik yüksekliği {2:0} px", w, h, extent));
            return extent;
        }

        [Test]
        public void Arayuz_TumEkranlarSimulatorleAcilir()
        {
            var listener = new BindingErrorListener();
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;

            var errors = new List<string>();
            DispatcherUnhandledExceptionEventHandler onError = (s, e) => { errors.Add(e.Exception.ToString()); e.Handled = true; };
            Dispatcher.CurrentDispatcher.UnhandledException += onError;

            // Gerçek uygulamadaki gibi: await sonrası devam arayüz iş parçacığında olsun
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var app = Application.Current as Salter.App ?? new Salter.App();
            app.InitializeComponent();
            ThemeManager.Apply("dark");

            var settings = new AppSettings();
            SettingsStore.Normalize(settings);
            settings.Devices[0].Name = "Test PDU";
            settings.Devices[0].Ip = "10.0.0.1";
            settings.Devices[0].LockedOutlets.Add(1);
            var vm = new MainViewModel(settings, null);
            // Gerçek ağ yerine sahte cihaz (uygulamada simülatör yok)
            vm.ClientFactory = () => new SimulatedPdu(settings.Oids, settings.OnValue, settings.OffValue, settings.RebootValue);
            var window = new MainWindow(vm) { Width = 1440, Height = 940, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            try
            {
                window.Show();
                Pump(300);
                Shot(window, "00_baslangic");

                vm.ConnectCommand.Execute(null);
                Pump(2500);
                Check.True(vm.ConnectionText.StartsWith("Bağlı"), "sahte cihaza bağlanmalı, durum: " + vm.ConnectionText);
                Check.Equal("Core-Switch-01", vm.Outlets[0].Name, "çıkış 1 adı okundu");
                Check.True(vm.Outlets[1].Current.HasValue && vm.Outlets[1].Current.Value > 0.1, "çıkış 2 akımı okundu");
                Check.Equal("PDU-SIMULATOR", vm.PduName, "PDU adı");
                Check.True(vm.Outlets[0].IsLocked, "çıkış 1 kilitli");
                Check.Equal("{taban}.2.2.0", vm.Outlets[0].StatusOidShort, "kartta çıkış 1 OID'i");
                Check.Equal("{taban}.2.11.0", vm.Outlets[8].StatusOidShort, "kartta çıkış 9 OID'i (.2.10 atlanır)");
                Check.Equal(OidMap.DefaultBase + ".2.18.0", vm.Outlets[15].StatusOid, "çıkış 16 tam OID");
                Shot(window, "01_pano_koyu");
                double extent = ShotDashboard(vm, "01b_pano_1920x1080", 1920, 900);
                Check.True(extent > 0 && extent <= 900, "16 çıkış 1920 × 1080 ekranda kaydırmadan sığar (içerik " + extent.ToString("0") + " px)");
                ShotDashboard(vm, "01c_pano_1440x900", 1440, 760);
                MeasureScroll(window, "koyu");

                vm.Outlets[4].DetailCommand.Execute(null);
                Pump(1500);
                Check.True(vm.IsDetailOpen, "detay paneli açık");
                Shot(window, "02_detay_paneli");
                Sparkline chart = Descendants<Sparkline>(window).FirstOrDefault(s => s.ShowHover);
                Check.NotNull(chart, "detay grafiği üzerine gelince değer gösterir");
                Check.Equal(chart.Values.Count, chart.Times.Count, "grafikte her noktanın saati var");
                Pump(4000); // birkaç tam okuma daha: grafikte birden çok nokta olsun
                chart.SetHover(chart.ActualWidth * 0.6);
                Shot(window, "02b_detay_grafik_degeri");
                chart.SetHover(null);
                vm.CloseOverlayCommand.Execute(null);
                Check.True(!vm.IsDetailOpen, "Esc paneli kapatır");

                vm.Outlets[4].PowerCommand.Execute(null);
                Pump(200);
                Check.True(vm.IsConfirmOpen, "açık çıkışı kapatmak onay ister");
                Shot(window, "03_onay");
                vm.ConfirmYesCommand.Execute(null);
                Pump(1500);
                Check.Equal(OutletStatus.Off, vm.Outlets[4].Status, "onaydan sonra çıkış 5 kapandı");
                Check.True(vm.Outlets[4].IsOff && !vm.Outlets[1].IsOff, "kapalı kart ayrı görünür (IsOff)");
                Shot(window, "04_kapatildi_bildirim");

                vm.FilterAlert = true;
                Pump(300);
                Check.Equal(2, vm.OutletsView.Cast<object>().Count(), "uyarı filtresi: arıza + kullanılamıyor");
                Shot(window, "05_filtre_uyari");
                vm.FilterAll = true;

                vm.ToggleThemeCommand.Execute(null);
                Pump(500);
                Shot(window, "06_pano_acik");
                ShotDashboard(vm, "06b_pano_acik_1920x1080", 1920, 900);
                MeasureScroll(window, "açık");
                vm.ToggleThemeCommand.Execute(null);

                vm.IsDiagnostics = true;
                vm.Diagnostics.IsWalk = true;
                vm.Diagnostics.SendCommand.Execute(null);
                Pump(6000);
                Check.True(vm.Diagnostics.Rows.Count > 50, "WALK satırları: " + vm.Diagnostics.Rows.Count);
                Shot(window, "07_tanilama");

                vm.IsSettings = true;
                Pump(500);
                SettingsViewModel page = vm.SettingsPage;
                Check.True(page.IsDevicesTab, "Ayarlar cihaz listesiyle açılır");
                Check.Equal(1, page.Rows.Count, "bir cihaz");
                Check.True(page.Rows[0].IsActive, "açık cihaz işaretli");
                Check.Contains("Bağlı", page.Rows[0].StatusText, "satırda bağlantı durumu");
                Check.Equal("Core-Switch-01", page.Locks[0].Name, "kilit listesinde çıkış adı");
                Shot(window, "08_ayarlar_cihazlar");

                // Bağlantıyı test et (kaydetmeden)
                page.TestCommand.Execute(null);
                Pump(800);
                Check.Contains("Ulaşıldı", page.TestText, "bağlantı testi");

                // Yeni cihaz: boş form, Ekle'ye basınca listeye girer
                page.NewDeviceCommand.Execute(null);
                Pump(200);
                Check.True(page.IsNewDevice && page.Name == "" && page.Ip == "", "yeni cihaz formu boş");
                Check.Equal(1, settings.Devices.Count, "Ekle'ye basmadan kaydedilmez");
                page.SaveDeviceCommand.Execute(null);
                Check.True(page.HasDeviceErrors, "boş form kaydedilmez");
                page.Name = "Rack B · PDU-01";
                page.Ip = "10.0.0.1";
                page.SaveDeviceCommand.Execute(null);
                Check.Contains("zaten kayıtlı", page.DeviceErrors, "aynı IP iki kez eklenmez");
                page.Ip = "10.0.0.2";
                page.SaveDeviceCommand.Execute(null);
                Pump(300);
                Check.Equal(2, settings.Devices.Count, "cihaz eklendi");
                Check.Equal(2, page.Rows.Count, "listede iki satır");
                Check.Equal(2, vm.Devices.Count, "üst çubuk listesinde iki cihaz");
                Check.True(vm.ConnectionText.StartsWith("Bağlı"), "ekleme açık bağlantıyı bozmaz");
                Shot(window, "09_ayarlar_cihaz_eklendi");

                page.IsOidsTab = true;
                Pump(300);
                Shot(window, "10_ayarlar_oid");
                page.IsGeneralTab = true;
                Pump(300);
                Shot(window, "11_ayarlar_genel");
                page.IsDevicesTab = true;

                // Silme onaylı
                page.Rows[1].RemoveCommand.Execute(null);
                Pump(200);
                Check.True(vm.IsConfirmOpen, "silme onay ister");
                vm.ConfirmYesCommand.Execute(null);
                Pump(300);
                Check.Equal(1, settings.Devices.Count, "cihaz silindi");

                // Üst çubukta kayıtlı olmayan IP: kaydet / yeni cihaz / kaydetmeden bağlan sorusu
                vm.IsDashboard = true;
                vm.IpText = "10.0.0.9";
                vm.ConnectFromIpCommand.Execute(null);
                Pump(200);
                Check.True(vm.IsConfirmOpen && vm.HasConfirmAlt && vm.ConfirmIsInfo, "farklı IP'de soru sorulur");
                Shot(window, "12_ip_sorusu");
                vm.ConfirmAltCommand.Execute(null);
                Pump(2500);
                Check.Equal(2, settings.Devices.Count, "yeni cihaz olarak eklendi");
                Check.Equal("10.0.0.9", vm.SelectedDevice.Settings.Ip, "yeni cihaz seçildi");
                Check.True(vm.ConnectionText.StartsWith("Bağlı"), "yeni cihaza bağlandı");
                Check.Equal("ok", vm.SelectedDevice.Settings.LastStatus, "son bağlantı kaydedildi");

                window.Width = 1024;
                Pump(500);
                Shot(window, "13_dar_pencere");
            }
            finally
            {
                vm.Dispose();
                window.Close();
                Dispatcher.CurrentDispatcher.UnhandledException -= onError;
                PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            }

            List<string> messages;
            lock (listener.Messages) messages = listener.Messages.ToList();
            foreach (string m in messages) Console.WriteLine("          bağlama: " + m);
            var pathErrors = messages.Where(m => m.Contains("BindingExpression path error")).ToList();
            Check.True(errors.Count == 0, "arayüzde beklenmeyen hata: " + string.Join(" | ", errors));
            Check.True(pathErrors.Count == 0, "bağlama yol hatası: " + string.Join(" | ", pathErrors));
        }
    }
}
