using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace RoboArmControl.ViewModels;

public class JointViewModel : INotifyPropertyChanged
{
    const int SendEveryMs = 80;
    const int Step = 5;

    readonly Func<string, bool, Task> _send;
    double _value;
    bool _silent;
    bool _sendQueued;
    DateTime _lastSend = DateTime.MinValue;

    public JointViewModel(int number, string title, string hint, int min, int max, int home, Func<string, bool, Task> send)
    {
        Number = number;
        Title = title;
        Hint = hint;
        Min = min;
        Max = max;
        Home = home;
        _send = send;
        _value = home;

        Decrease = new Command(() => Value = _value - Step);
        Increase = new Command(() => Value = _value + Step);
    }

    public int Number { get; }
    public string Title { get; }
    public string Hint { get; }
    public double Min { get; }
    public double Max { get; }
    public int Home { get; }

    public ICommand Decrease { get; }
    public ICommand Increase { get; }

    public string ValueText => $"{(int)_value}°";
    public string MinText => $"{Min}°";
    public string MaxText => $"{Max}°";

    public double Value
    {
        get => _value;
        set
        {
            double v = Math.Round(Math.Clamp(value, Min, Max));
            if (Math.Abs(v - _value) < 0.5) return;
            _value = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ValueText));
            if (!_silent) QueueSend();
        }
    }

    public void SetSilently(int angle)
    {
        _silent = true;
        Value = angle;
        _silent = false;
    }

    async void QueueSend()
    {
        if (_sendQueued) return;
        _sendQueued = true;

        double wait = SendEveryMs - (DateTime.Now - _lastSend).TotalMilliseconds;
        if (wait > 0) await Task.Delay((int)wait);

        _sendQueued = false;
        _lastSend = DateTime.Now;
        await _send($"servo {Number} {(int)_value}", true);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
