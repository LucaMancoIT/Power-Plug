using System.Windows.Forms;
using PowerPlug.Modules.QuickSearch;

namespace PowerPlug.App;

/// <summary>
/// Shows and hides the quick search window (see <see cref="SearchForm"/>). The window exists only while it is open.
/// Windows Forms windows may only be touched on the user-interface thread, but the module host can call
/// <see cref="Close"/> from another thread, so those calls are handed over to the UI thread first.
/// </summary>
internal sealed class WinSearchUi : IQuickSearchUi, IDisposable
{
    private readonly Control _uiThread = new(); // invisible helper: lets us run code on the thread that created it
    private SearchForm? _form;

    public WinSearchUi() => _ = _uiThread.Handle; // creating the handle now binds the helper to the UI thread

    public void Toggle(IQuickSearch search)
    {
        if (_form is { IsDisposed: false })
        {
            _form.CloseOnce();
            return;
        }

        var form = new SearchForm(search);
        form.FormClosed += (_, _) => { if (ReferenceEquals(_form, form)) _form = null; form.Dispose(); };
        _form = form;
        form.Show();
    }

    public void Close()
    {
        if (!_uiThread.IsHandleCreated) return;
        try
        {
            if (_uiThread.InvokeRequired) _uiThread.BeginInvoke(new Action(CloseCore));
            else CloseCore();
        }
        catch (InvalidOperationException) { /* the app is shutting down: nothing left to close */ }
    }

    private void CloseCore() => _form?.CloseOnce();

    public void Dispose()
    {
        CloseCore();
        _uiThread.Dispose();
    }
}
