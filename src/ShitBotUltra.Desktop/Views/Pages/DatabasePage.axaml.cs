using System.ComponentModel;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class DatabasePage : UserControl, IDraftPage
{
    private static readonly string[] PoolFieldPaths = ["max_open_conns", "max_idle_conns"];

    private readonly SectionsViewModel _sections;
    private bool _subscribed;
    private bool _rendering;
    private bool _selfEditing;
    private int _driverColumns = 3;
    private int _poolColumns = 2;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public DatabasePage(SectionsViewModel sections)
    {
        _sections = sections;
        DataContext = _sections;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;

        ApplyDriverCardsLayout(_driverColumns);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _sections.SelectedSection = "database";

        if (!_subscribed)
        {
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            _sections.DraftChanged += OnExternalDraftChanged;
            _sections.EditorChanged += OnExternalDraftChanged;
            I18n.LanguageChanged += OnLanguageChanged;
            _subscribed = true;
        }

        await _sections.EnsureLoadedAsync();
        if (!_subscribed) return;
        SyncFromModel(rebuildPoolFields: true);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed) return;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        _sections.DraftChanged -= OnExternalDraftChanged;
        _sections.EditorChanged -= OnExternalDraftChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
        _subscribed = false;
    }

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.IsBusy)
                or nameof(SectionsViewModel.HasDocument)
                or nameof(SectionsViewModel.HasAdvancedDraft))
        {
            SyncInteractivity();
        }
    }

    private void OnExternalDraftChanged()
    {
        if (_selfEditing) return;
        SyncFromModel(rebuildPoolFields: true);
    }

    private void OnLanguageChanged() => SyncFromModel(rebuildPoolFields: true);

    private void SyncInteractivity()
    {
        FormRoot.IsEnabled = !_sections.IsBusy && _sections.HasDocument && !_sections.HasAdvancedDraft;
    }

    private void OnDriverCardsGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 3 : 1;
        if (cols == _driverColumns) return;
        _driverColumns = cols;
        ApplyDriverCardsLayout(cols);
    }

    private void ApplyDriverCardsLayout(int cols)
    {
        DriverCardsGrid.ColumnDefinitions.Clear();
        DriverCardsGrid.RowDefinitions.Clear();
        for (var c = 0; c < cols; c++)
            DriverCardsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var rows = cols == 3 ? 1 : 3;
        for (var r = 0; r < rows; r++)
            DriverCardsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        Button[] cards = [SqliteCardButton, MysqlCardButton, PostgresCardButton];
        for (var i = 0; i < cards.Length; i++)
        {
            Grid.SetColumn(cards[i], cols == 3 ? i : 0);
            Grid.SetRow(cards[i], cols == 3 ? 0 : i);
        }
    }

    private void OnPoolFieldsGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 2 : 1;
        if (cols == _poolColumns) return;
        _poolColumns = cols;
        if (_sections.HasDocument)
            RebuildPoolFields();
    }

    private void SyncFromModel(bool rebuildPoolFields)
    {
        SyncInteractivity();
        var obj = _sections.GetSectionObject("database");
        if (obj is null)
        {
            ShapeErrorText.IsVisible = false;
            return;
        }

        _rendering = true;
        try
        {
            var fields = _sections.GetFields("database", obj, persisted: true);
            var driver = (ReadString(obj, fields, "driver")).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(driver)) driver = "sqlite";

            ApplyDriverHighlight(driver);
            SyncDsnHint(driver);
            DsnTextBox.Text = ReadString(obj, fields, "dsn");
        }
        finally
        {
            _rendering = false;
        }

        if (rebuildPoolFields)
            RebuildPoolFields();
    }

    private void ApplyDriverHighlight(string driver)
    {
        var isSqlite = driver == "sqlite";
        var isMysql = driver == "mysql";
        var isPostgres = driver == "postgres";

        SqliteCardButton.Classes.Set("ultra-driver-active", isSqlite);
        SqliteSelectedBadge.IsVisible = isSqlite;
        MysqlCardButton.Classes.Set("ultra-driver-active", isMysql);
        MysqlSelectedBadge.IsVisible = isMysql;
        PostgresCardButton.Classes.Set("ultra-driver-active", isPostgres);
        PostgresSelectedBadge.IsVisible = isPostgres;
    }

    private void SyncDsnHint(string driver)
    {
        DsnHintText.Text = driver switch
        {
            "mysql" => I18n.Text("Required for MySQL. Use a secret reference like file:database.dsn or env:SBU_DB_DSN (format: user:pass@tcp(host:3306)/dbname?parseTime=true)."),
            "postgres" => I18n.Text("Required for PostgreSQL. Use a secret reference like file:database.dsn or env:SBU_DB_DSN (format: postgres://user:pass@host:5432/dbname?sslmode=disable)."),
            _ => I18n.Text("Leave DSN empty to use the built-in default SQLite file under data/, or specify a custom file path.")
        };
    }

    private void RebuildPoolFields()
    {
        var obj = _sections.GetSectionObject("database");
        PoolFieldsGrid.Children.Clear();
        PoolFieldsGrid.ColumnDefinitions.Clear();
        PoolFieldsGrid.RowDefinitions.Clear();
        ShapeErrorText.IsVisible = false;

        if (obj is null) return;

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            for (var c = 0; c < _poolColumns; c++)
                PoolFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var fields = _sections.GetFields("database", obj, persisted: true);
            var index = 0;
            foreach (var path in PoolFieldPaths)
            {
                var field = FindField(fields, path);
                if (field is null) continue;
                if (index % _poolColumns == 0)
                    PoolFieldsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var control = RecordEditorDialog.CreateFieldControl(
                    I18n,
                    obj,
                    field,
                    () => _rendering,
                    SetDatabaseField,
                    () => { });
                Grid.SetColumn(control, index % _poolColumns);
                Grid.SetRow(control, index / _poolColumns);
                PoolFieldsGrid.Children.Add(control);
                index++;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            PoolFieldsGrid.Children.Clear();
            ShapeErrorText.Text = I18n.Text("The record has an incompatible JSON shape. Repair it in the advanced editor.");
            ShapeErrorText.IsVisible = true;
        }
        finally
        {
            _rendering = wasRendering;
        }
    }

    private void OnSelectSqliteClick(object? sender, RoutedEventArgs e) => SelectDriver("sqlite");
    private void OnSelectMysqlClick(object? sender, RoutedEventArgs e) => SelectDriver("mysql");
    private void OnSelectPostgresClick(object? sender, RoutedEventArgs e) => SelectDriver("postgres");

    private void SelectDriver(string driver)
    {
        SetDatabaseFieldByPath("driver", driver);
        ApplyDriverHighlight(driver);
        SyncDsnHint(driver);
    }

    private void OnDsnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering) return;
        SetDatabaseFieldByPath("dsn", DsnTextBox.Text ?? "");
    }

    private async void OnCreateSecretAndFillClick(object? sender, RoutedEventArgs e)
    {
        var rawValue = (SecretValueBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(rawValue))
        {
            _sections.StatusMessage = "Enter the database DSN value first (at least 8 characters).";
            return;
        }

        var name = (SecretNameBox.Text ?? "").Trim();
        await _sections.SaveDatabaseSecretAsync(string.IsNullOrEmpty(name) ? "database.dsn" : name, rawValue);
        if (!string.IsNullOrEmpty(_sections.CreatedSecret))
            SecretValueBox.Text = "";
    }

    private async void OnTestDatabaseClick(object? sender, RoutedEventArgs e)
    {
        await _sections.TestDatabaseAsync();
    }

    private void SetDatabaseFieldByPath(string path, object value)
    {
        var obj = _sections.GetSectionObject("database");
        if (obj is null) return;
        var field = FindField(_sections.GetFields("database", obj, persisted: true), path);
        if (field is null) return;
        SetDatabaseField(field, value);
    }

    private void SetDatabaseField(ConfigurationField field, object value)
    {
        var obj = _sections.GetSectionObject("database");
        if (obj is null) return;

        _selfEditing = true;
        try
        {
            var rebuild = _sections.SetSectionField("database", obj, field, value);
            if (rebuild)
                SyncFromModel(rebuildPoolFields: true);
        }
        finally
        {
            _selfEditing = false;
        }
    }

    private static string ReadString(JsonObject obj, IReadOnlyList<ConfigurationField> fields, string path)
    {
        var field = FindField(fields, path);
        return field is not null ? SectionsViewModel.ReadFieldValue(obj, field) : "";
    }

    private static ConfigurationField? FindField(IReadOnlyList<ConfigurationField> fields, string path)
    {
        foreach (var field in fields)
        {
            if (string.Equals(field.Path, path, StringComparison.Ordinal))
                return field;
        }
        return null;
    }
}
