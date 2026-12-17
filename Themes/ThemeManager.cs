using System;
using System.Windows;

namespace Salter.Themes
{
    /// <summary>Koyu / açık tema geçişi: uygulama kaynaklarındaki ilk sözlük (renkler) değiştirilir.</summary>
    public static class ThemeManager
    {
        public static event Action ThemeChanged;

        public static string Current { get; private set; }

        public static bool IsDark { get { return Current != "light"; } }

        public static void Apply(string theme)
        {
            string name = theme == "light" ? "light" : "dark";
            Application app = Application.Current;
            if (app == null) return;
            var uri = new Uri("pack://application:,,,/Salter;component/Themes/" + (name == "light" ? "Light.xaml" : "Dark.xaml"), UriKind.Absolute);
            var colors = new ResourceDictionary { Source = uri };
            var merged = app.Resources.MergedDictionaries;
            if (merged.Count > 0) merged[0] = colors;
            else merged.Add(colors);
            Current = name;
            var handler = ThemeChanged;
            if (handler != null) handler();
        }
    }
}
