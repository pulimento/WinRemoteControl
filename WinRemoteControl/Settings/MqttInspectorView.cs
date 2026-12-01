namespace WinRemoteControl.Settings;

internal sealed class MqttInspectorView : UserControl
{
    private readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, VirtualMode = true, MultiSelect = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly TextBox filter = new() { Width = 220, PlaceholderText = "Filter topic or payload" };
    private readonly CheckBox hideSystem = new() { Text = "Hide $SYS", Checked = true, AutoSize = true };
    private readonly Label status = new() { Dock = DockStyle.Top, AutoSize = true };
    private readonly Label count = new() { Dock = DockStyle.Bottom, AutoSize = true };
    private readonly Button use = new() { Text = "Use as trigger", AutoSize = true, Enabled = false };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 200 };
    private readonly SettingsStore store;
    private readonly CommandPipeline pipeline;
    private MqttInspectionSession? session;
    private CapturedMqttMessage[] captured = [];
    private CapturedMqttMessage[] visible = [];
    private long revision = -1;
    private long dropped;

    internal MqttInspectorView(SettingsStore store, CommandPipeline pipeline, Action<CapturedMqttMessage> useTrigger)
    {
        this.store = store;
        this.pipeline = pipeline;
        Dock = DockStyle.Fill;

        foreach (var (title, weight) in new[] { ("Time", 18), ("Topic", 35), ("Payload", 38), ("Retained", 9) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= visible.Length) return;
            var row = visible[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => row.Time.ToString("HH:mm:ss.fff"),
                1 => row.Topic,
                2 => row.Preview,
                3 => row.Retained ? "Yes" : "",
                _ => null
            };
        };
        grid.SelectionChanged += (_, _) => UpdateSelection();
        var clear = new Button { Text = "Clear", AutoSize = true };
        clear.Click += (_, _) => { session?.Clear(); RefreshCapture(); };
        var restart = new Button { Text = "Restart capture", AutoSize = true };
        restart.Click += (_, _) => { if (session != null) { Stop(); Start(); } };
        use.Click += (_, _) => { if (Selected() is { Truncated: false } row) useTrigger(row); };
        filter.TextChanged += (_, _) => ApplyFilter();
        hideSystem.CheckedChanged += (_, _) => ApplyFilter();
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
        toolbar.Controls.AddRange([filter, hideSystem, clear, restart, use]);
        Controls.Add(grid);
        Controls.Add(count);
        Controls.Add(toolbar);
        Controls.Add(status);
        Controls.Add(new Label { Dock = DockStyle.Top, AutoSize = true, Text = "Actions paused while inspecting MQTT." });
        timer.Tick += (_, _) => RefreshCapture();
    }

    internal void Start()
    {
        if (session != null) return;
        pipeline.BeginInspection();
        session = new MqttInspectionSession(store.Current.Connection);
        revision = -1;
        RefreshCapture();
        timer.Start();
    }

    internal void Stop()
    {
        if (session == null) return;
        timer.Stop();
        _ = session.StopAsync();
        session = null;
        captured = [];
        ApplyFilter();
        pipeline.EndInspection();
    }

    private CapturedMqttMessage? Selected() =>
        grid.SelectedRows.Count == 1 && grid.SelectedRows[0].Index < visible.Length
            ? visible[grid.SelectedRows[0].Index] : null;

    private void UpdateSelection() => use.Enabled = Selected() is { Truncated: false };

    private void RefreshCapture()
    {
        if (session == null) return;
        status.Text = session.Status;
        if (session.ReadChanges(ref revision, out dropped) is { } rows)
        {
            captured = rows;
            ApplyFilter();
        }
    }

    private void ApplyFilter()
    {
        var selected = Selected();
        string query = filter.Text;
        visible = captured.Reverse().Where(row =>
            (!hideSystem.Checked || !(row.Topic == "$SYS" || row.Topic.StartsWith("$SYS/", StringComparison.Ordinal))) &&
            (row.Topic.Contains(query, StringComparison.OrdinalIgnoreCase) || row.PayloadDisplay.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        grid.RowCount = visible.Length;
        grid.Invalidate();
        grid.ClearSelection();
        int index = selected == null ? -1 : Array.IndexOf(visible, selected);
        if (index >= 0)
        {
            grid.CurrentCell = grid.Rows[index].Cells[0];
            grid.Rows[index].Selected = true;
        }
        UpdateSelection();
        count.Text = $"{visible.Length} shown / {captured.Length} captured" + (dropped > 0 ? $" • {dropped} older messages dropped" : "");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
