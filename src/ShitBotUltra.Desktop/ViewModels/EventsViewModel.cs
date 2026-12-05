using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class EventsViewModel : ObservableObject
{
    private const int MaximumVisibleEvents = 500;
    private readonly CoreEventStreamService _eventStream;
    private readonly IUiDispatcher _dispatcher;
    private readonly HashSet<string> _seenEventIds = new(StringComparer.Ordinal);
    private readonly List<CoreEvent> _rawEvents = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectedVisibility))]
    [NotifyPropertyChangedFor(nameof(DisconnectedVisibility))]
    private string streamState = "Disconnected";

    [ObservableProperty]
    private string filterText = string.Empty;

    [ObservableProperty]
    private bool hideConnectionSnapshots;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEventVisibility))]
    [NotifyPropertyChangedFor(nameof(SelectedEventTitle))]
    [NotifyPropertyChangedFor(nameof(SelectedEventTime))]
    [NotifyPropertyChangedFor(nameof(SelectedEventType))]
    [NotifyPropertyChangedFor(nameof(SelectedEventRaw))]
    private CoreEventRow? selectedEvent;

    public Visibility ConnectedVisibility => string.Equals(StreamState, "Connected", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DisconnectedVisibility => string.Equals(StreamState, "Connected", StringComparison.Ordinal) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SelectedEventVisibility => SelectedEvent is not null ? Visibility.Visible : Visibility.Collapsed;
    public string SelectedEventTitle => SelectedEvent?.Title ?? string.Empty;
    public string SelectedEventTime => SelectedEvent?.TimeDisplay ?? string.Empty;
    public string SelectedEventType => SelectedEvent?.Type ?? string.Empty;
    public string SelectedEventRaw => SelectedEvent?.RawData ?? string.Empty;

    public ObservableCollection<CoreEventRow> Events { get; } = [];
    public ObservableCollection<CoreEventRow> FilteredEvents { get; } = [];

    public EventsViewModel(CoreEventStreamService eventStream, IUiDispatcher dispatcher)
    {
        _eventStream = eventStream;
        _dispatcher = dispatcher;
        _eventStream.EventReceived += OnEventReceived;
        _eventStream.StateChanged += OnStateChanged;
        _eventStream.HistoryCleared += OnHistoryCleared;
        LocalizationService.Current.LanguageChanged += () => _dispatcher.Enqueue(RebuildFromRaw);
        var snapshot = _eventStream.Snapshot();
        for (var i = snapshot.Count - 1; i >= 0 && Events.Count < MaximumVisibleEvents; i--)
        {
            var value = snapshot[i];
            var row = CoreEventRow.From(value);
            if (!_seenEventIds.Add(row.Id)) continue;
            _rawEvents.Add(value);
            Events.Add(row);
            if (MatchesFilter(row)) FilteredEvents.Add(row);
        }
    }

    partial void OnFilterTextChanged(string value) => RebuildFiltered();
    partial void OnHideConnectionSnapshotsChanged(bool value) => RebuildFiltered();

    [RelayCommand]
    private void Clear()
    {
        Events.Clear();
        FilteredEvents.Clear();
        _rawEvents.Clear();
        _seenEventIds.Clear();
        SelectedEvent = null;
    }

    private void OnEventReceived(CoreEvent value) => _dispatcher.Enqueue(() => AddEvent(value));

    private void AddEvent(CoreEvent value)
    {
        var row = CoreEventRow.From(value);
        if (!_seenEventIds.Add(row.Id))
        {
            return;
        }

        _rawEvents.Insert(0, value);
        Events.Insert(0, row);
        if (MatchesFilter(row))
        {
            FilteredEvents.Insert(0, row);
        }

        while (Events.Count > MaximumVisibleEvents)
        {
            var removed = Events[^1];
            _seenEventIds.Remove(removed.Id);
            Events.RemoveAt(Events.Count - 1);
            _rawEvents.RemoveAt(_rawEvents.Count - 1);
            if (MatchesFilter(removed)) FilteredEvents.Remove(removed);
            if (ReferenceEquals(SelectedEvent, removed))
            {
                SelectedEvent = null;
            }
        }
    }

    private void RebuildFromRaw()
    {
        var selectedId = SelectedEvent?.Id;
        Events.Clear();
        foreach (var raw in _rawEvents)
        {
            Events.Add(CoreEventRow.From(raw));
        }

        RebuildFiltered();
        if (!string.IsNullOrEmpty(selectedId))
        {
            SelectedEvent = FilteredEvents.FirstOrDefault(item => item.Id == selectedId);
        }
    }

    private void RebuildFiltered()
    {
        var selectedId = SelectedEvent?.Id;
        FilteredEvents.Clear();
        foreach (var row in Events)
        {
            if (MatchesFilter(row))
            {
                FilteredEvents.Add(row);
            }
        }

        if (!string.IsNullOrEmpty(selectedId) && !FilteredEvents.Any(item => item.Id == selectedId))
        {
            SelectedEvent = null;
        }
    }

    private bool MatchesFilter(CoreEventRow row)
    {
        if (HideConnectionSnapshots && string.Equals(row.Type, "connections", StringComparison.Ordinal))
        {
            return false;
        }

        var query = FilterText.Trim();
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        return row.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || row.Summary.Contains(query, StringComparison.OrdinalIgnoreCase)
            || row.Type.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void OnStateChanged(string value)
    {
        _dispatcher.Enqueue(() => StreamState = value);
    }

    private void OnHistoryCleared()
    {
        _dispatcher.Enqueue(Clear);
    }
}
