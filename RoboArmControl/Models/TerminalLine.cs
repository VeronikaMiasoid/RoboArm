namespace RoboArmControl.Models;

public enum LineKind
{
    Sent,
    Received,
    Info,
    Error
}

public class TerminalLine
{
    public TerminalLine(LineKind kind, string text)
    {
        Kind = kind;
        Text = text;
        Time = DateTime.Now;
    }

    public LineKind Kind { get; }
    public string Text { get; }
    public DateTime Time { get; }

    public string TimeText => Time.ToString("HH:mm:ss.fff") + " ";

    public string Body => Kind switch
    {
        LineKind.Sent => "→ ",
        LineKind.Received => "← ",
        LineKind.Info => "• ",
        _ => "! "
    } + Text;

    public Color Color => Kind switch
    {
        LineKind.Sent => Color.FromArgb("#64B5F6"),
        LineKind.Received => Color.FromArgb("#81C784"),
        LineKind.Info => Color.FromArgb("#BDBDBD"),
        _ => Color.FromArgb("#E57373")
    };

    public override string ToString() => TimeText + Body;
}
