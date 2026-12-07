using System.Windows.Forms;
using PowerPlug.Core.Search;
using PowerPlug.Modules.QuickSearch;

namespace PowerPlug.App;

/// <summary>
/// The quick search window: a text box on top and the best matches below it.
/// Keys: Up/Down choose, Enter opens, Esc (or clicking elsewhere) closes.
/// The window is created each time it is shown and disposed when it closes, so it costs nothing while hidden.
/// </summary>
internal sealed class SearchForm : Form
{
    private const int WindowWidth = 640;
    private const int InputHeight = 56;
    private const int RowHeight = 46;
    private const int StatusHeight = 26;
    private const int WS_EX_TOOLWINDOW = 0x80; // keeps the window out of the Alt+Tab list

    private readonly IQuickSearch _search;
    private readonly TextBox _input = new();
    private readonly ListBox _list = new();
    private readonly Label _status = new();
    private readonly Font _inputFont = new("Segoe UI", 16f);
    private readonly Font _nameFont = new("Segoe UI", 11f, FontStyle.Bold);
    private readonly Font _pathFont = new("Segoe UI", 8.5f);
    private IReadOnlyList<SearchItem> _results = Array.Empty<SearchItem>();
    private bool _closing;

    public SearchForm(IQuickSearch search)
    {
        _search = search;

        // A borderless window that floats above everything else. The 1 pixel padding shows the form's color as a thin frame.
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = SystemColors.ControlDark;
        Padding = new Padding(1);
        KeyPreview = true;

        _input.Dock = DockStyle.Top;
        _input.Height = InputHeight;
        _input.Font = _inputFont;
        _input.BorderStyle = BorderStyle.None;
        _input.BackColor = SystemColors.Window;
        _input.ForeColor = SystemColors.WindowText;
        _input.TextChanged += (_, _) => Refresh_();

        _list.Dock = DockStyle.Top;
        _list.BorderStyle = BorderStyle.None;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = RowHeight;
        _list.IntegralHeight = false;
        _list.DrawItem += DrawResult;
        _list.MouseDoubleClick += (_, _) => OpenSelected();

        _status.Dock = DockStyle.Top;
        _status.Height = StatusHeight;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(12, 0, 0, 0);
        _status.ForeColor = SystemColors.GrayText;
        _status.BackColor = SystemColors.Window;

        // Dock order: the control added last is placed first (top to bottom: input, list, status).
        Controls.Add(_status);
        Controls.Add(_list);
        Controls.Add(_input);

        Deactivate += (_, _) => CloseOnce();   // clicking into another program closes the search
        Shown += (_, _) => { Activate(); _input.Focus(); };
        Layout_();
    }

    // Hides the window from the Alt+Tab list.
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    // Closing must be safe to call several times (Esc, losing focus and "Exit" can overlap).
    public void CloseOnce()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inputFont.Dispose();
            _nameFont.Dispose();
            _pathFont.Dispose();
        }
        base.Dispose(disposing);
    }

    // Looks up the typed text and shows the matches.
    private void Refresh_()
    {
        var query = _input.Text;
        _results = _search.Search(query);

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var item in _results) _list.Items.Add(item.Name);
        if (_results.Count > 0) _list.SelectedIndex = 0;
        _list.EndUpdate();

        _status.Text = query.Trim().Length == 0 ? "" :
            _results.Count > 0 ? (_search.IsIndexing ? "Still indexing - more results may appear" : "") :
            _search.IsIndexing ? "Indexing - try again in a moment" : "No results";
        Layout_();
    }

    // Sizes the window to its content and puts it near the top center of the screen the mouse is on.
    private void Layout_()
    {
        var rows = _results.Count;
        var showStatus = _status.Text.Length > 0;
        _list.Height = rows * RowHeight;
        _list.Visible = rows > 0;
        _status.Visible = showStatus;

        var height = InputHeight + rows * RowHeight + (showStatus ? StatusHeight : 0) + 2; // +2 = the frame
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Bounds = new Rectangle(area.Left + (area.Width - WindowWidth) / 2, area.Top + area.Height / 5, WindowWidth, height);
    }

    // Handles the control keys for the whole window, whichever control currently has the focus
    // (for example the list after a mouse click). Windows offers a key to this method before any
    // control sees it, which makes Esc and the arrow keys reliable. Returning true = "handled".
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                CloseOnce();
                return true;
            case Keys.Enter:
                OpenSelected();
                return true;
            case Keys.Down:
                MoveSelection(+1);
                return true;
            case Keys.Up:
                MoveSelection(-1);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void MoveSelection(int step)
    {
        if (_results.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + step, 0, _results.Count - 1);
    }

    private void OpenSelected()
    {
        if (_results.Count == 0) return;
        var item = _results[Math.Max(0, _list.SelectedIndex)];
        if (_search.TryOpen(item, out var error))
        {
            CloseOnce();
            return;
        }
        _status.Text = $"Could not open: {error}"; // stay open so the user sees what went wrong
        Layout_();
    }

    // Draws one result: name on top, location below, kind on the right.
    private void DrawResult(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _results.Count) return;
        var item = _results[e.Index];
        var selected = (e.State & DrawItemState.Selected) != 0;
        var main = selected ? SystemColors.HighlightText : SystemColors.WindowText;
        var sub = selected ? SystemColors.HighlightText : SystemColors.GrayText;

        using (var back = new SolidBrush(selected ? SystemColors.Highlight : SystemColors.Window))
            e.Graphics.FillRectangle(back, e.Bounds);

        var kind = item.Kind switch { SearchKind.App => "App", SearchKind.Folder => "Folder", _ => "File" };
        var left = e.Bounds.X + 12;
        var textWidth = e.Bounds.Width - 12 - 70;
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        TextRenderer.DrawText(e.Graphics, item.Name, _nameFont, new Rectangle(left, e.Bounds.Y + 3, textWidth, 22), main, flags);
        TextRenderer.DrawText(e.Graphics, item.Path, _pathFont, new Rectangle(left, e.Bounds.Y + 25, textWidth, 16), sub,
            flags | TextFormatFlags.PathEllipsis);
        TextRenderer.DrawText(e.Graphics, kind, _pathFont, new Rectangle(e.Bounds.Right - 70, e.Bounds.Y, 62, e.Bounds.Height), sub,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
