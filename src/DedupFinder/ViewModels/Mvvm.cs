using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DedupFinder.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;

        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T>? _action;
    private readonly Func<T, Task>? _asyncAction;
    private readonly Func<T, bool>? _canExecute;

    public RelayCommand(Action<T> action, Func<T, bool>? canExecute = null)
    {
        _action = action;
        _canExecute = canExecute;
    }

    public RelayCommand(Func<T, Task> asyncAction, Func<T, bool>? canExecute = null)
    {
        _asyncAction = asyncAction;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter)
        => parameter is T value && (_canExecute?.Invoke(value) ?? true);

    public async void Execute(object? parameter)
    {
        if (parameter is not T value) return;

        if (_asyncAction is not null)
        {
            await _asyncAction(value);
        }
        else
        {
            _action?.Invoke(value);
        }
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action? _action;
    private readonly Func<Task>? _asyncAction;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action action, Func<bool>? canExecute = null)
    {
        _action = action;
        _canExecute = canExecute;
    }

    public RelayCommand(Func<Task> asyncAction, Func<bool>? canExecute = null)
    {
        _asyncAction = asyncAction;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public async void Execute(object? parameter)
    {
        if (_asyncAction is not null)
        {
            await _asyncAction();
        }
        else
        {
            _action?.Invoke();
        }
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}
