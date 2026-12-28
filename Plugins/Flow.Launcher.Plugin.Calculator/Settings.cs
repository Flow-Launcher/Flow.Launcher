namespace Flow.Launcher.Plugin.Calculator;

public class Settings
{
    public DecimalSeparator DecimalSeparator { get; set; } = DecimalSeparator.UseSystemLocale;

    public int MaxDecimalPlaces { get; set; } = 10;

    public bool ShowErrorMessage { get; set; } = false;

    public bool AutoCloseParentheses { get; set; } = false;

    public bool UseThousandsSeparator { get; set; } = true;

    public bool EnableHistory { get; set; } = false;

    public HistoryCreationMode HistoryCreationMode { get; set; } = HistoryCreationMode.OnQuery;
}
