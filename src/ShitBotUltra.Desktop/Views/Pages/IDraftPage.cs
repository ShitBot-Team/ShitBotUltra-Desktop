namespace shitbotteam.ultra.desktop.Views.Pages;

/// <summary>Presentation-only indication used before leaving a page.</summary>
public interface IDraftPage
{
    bool HasUnsavedChanges { get; }
    bool SharesConfigDraft => false;
}
