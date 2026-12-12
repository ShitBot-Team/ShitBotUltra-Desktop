using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class LogsPage : UserControl
{
    public LocalizationService I18n => LocalizationService.Current;
    public LogsViewModel ViewModel { get; }
    private bool _syncingLevel;

    public LogsPage(LogsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncLocalizedTexts;
        SyncLevelSelection();
        SyncLocalizedTexts();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(LogsViewModel.StatusMessage))
            SyncLocalizedTexts();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(LogsViewModel.SelectedLevel))
            SyncLevelSelection();
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
    }

    private void SyncLevelSelection()
    {
        _syncingLevel = true;
        try
        {
            foreach (var obj in LevelPicker.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag as string, ViewModel.SelectedLevel, StringComparison.Ordinal))
                {
                    LevelPicker.SelectedItem = item;
                    return;
                }
            }
            if (LevelPicker.Items.Count > 0) LevelPicker.SelectedIndex = 0;
        }
        finally
        {
            _syncingLevel = false;
        }
    }

    private void OnLevelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingLevel || LevelPicker.SelectedItem is not ComboBoxItem { Tag: string level }) return;
        ViewModel.SelectedLevel = level;
    }
}
