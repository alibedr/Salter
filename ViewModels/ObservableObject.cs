using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Salter.Services;

namespace Salter.ViewModels
{
    /// <summary>INotifyPropertyChanged tabanı.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(propertyName);
            return true;
        }

        protected void Raise(string propertyName)
        {
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }

        protected void Raise(params string[] propertyNames)
        {
            foreach (string name in propertyNames) Raise(name);
        }
    }

    /// <summary>Basit komut.</summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object> _execute;
        private readonly Func<object, bool> _canExecute;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

        public RelayCommand(Action execute, Func<bool> canExecute = null)
            : this(p => execute(), canExecute == null ? (Func<object, bool>)null : p => canExecute())
        {
        }

        public RelayCommand(Action<object> execute, Func<object, bool> canExecute)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged;

        public bool CanExecute(object parameter)
        {
            return _canExecute == null || _canExecute(parameter);
        }

        public void Execute(object parameter)
        {
            if (CanExecute(parameter)) _execute(parameter);
        }

        /// <summary>Düğmeler yalnız arayüz iş parçacığında güncellenebilir: başka iş parçacığından çağrılırsa aktarılır.</summary>
        public void RaiseCanExecuteChanged()
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(RaiseCanExecuteChanged));
                return;
            }
            var handler = CanExecuteChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Zaman uyumsuz komut: çalışırken yeniden tetiklenmez; beklenmeyen hata arayüzü düşürmez, günlüğe yazılır
    /// ve <see cref="ErrorHandler"/>'a iletilir.
    /// </summary>
    public sealed class AsyncCommand : ICommand
    {
        private readonly Func<Task> _execute;
        private readonly Func<bool> _canExecute;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private bool _running;

        public AsyncCommand(Func<Task> execute, Func<bool> canExecute = null)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            _execute = execute;
            _canExecute = canExecute;
        }

        /// <summary>Beklenmeyen hata için uygulama genelinde gösterici (bildirim).</summary>
        public static Action<string> ErrorHandler;

        public event EventHandler CanExecuteChanged;

        public bool IsRunning { get { return _running; } }

        public bool CanExecute(object parameter)
        {
            return !_running && (_canExecute == null || _canExecute());
        }

        public async void Execute(object parameter)
        {
            if (!CanExecute(parameter)) return;
            _running = true;
            RaiseCanExecuteChanged();
            try
            {
                await _execute();
            }
            catch (Exception ex)
            {
                Log.Error("Komut çalışırken beklenmeyen hata", ex);
                var handler = ErrorHandler;
                if (handler != null) handler(ErrorText.Describe(ex));
            }
            finally
            {
                _running = false;
                RaiseCanExecuteChanged();
            }
        }

        public void RaiseCanExecuteChanged()
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(RaiseCanExecuteChanged));
                return;
            }
            var handler = CanExecuteChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
