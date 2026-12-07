using PowerPlug.Core.Apps;
using PowerPlug.Core.Hotkeys;
using PowerPlug.Core.Search;
using PowerPlug.Modules.QuickSearch;
using Xunit;

namespace PowerPlug.Tests;

public class FuzzyMatcherTests
{
    [Fact]
    public void Empty_query_matches_everything() => Assert.Equal(0, FuzzyMatcher.Score("", "Anything"));

    [Fact]
    public void Letters_missing_from_the_name_do_not_match() => Assert.Null(FuzzyMatcher.Score("xyz", "Notepad"));

    [Fact]
    public void Letters_in_the_wrong_order_do_not_match() => Assert.Null(FuzzyMatcher.Score("dpn", "Notepad"));

    [Fact]
    public void Case_is_ignored() => Assert.NotNull(FuzzyMatcher.Score("NOTE", "notepad"));

    [Fact]
    public void Scattered_letters_match() => Assert.NotNull(FuzzyMatcher.Score("pwpt", "PowerPoint"));

    [Fact]
    public void Letters_spread_far_apart_are_not_a_match() =>
        Assert.Null(FuzzyMatcher.Score("note", "Windows Defender Firewall with Advanced Security"));

    [Fact]
    public void Initials_of_several_words_match_even_when_spread_out() =>
        Assert.NotNull(FuzzyMatcher.Score("wdf", "Windows Defender Firewall with Advanced Security"));

    [Fact]
    public void Query_longer_than_the_name_does_not_match() => Assert.Null(FuzzyMatcher.Score("notepadplus", "notepad"));

    [Fact]
    public void Start_of_name_beats_middle_of_name() =>
        Assert.True(FuzzyMatcher.Score("note", "Notepad") > FuzzyMatcher.Score("note", "My Notes Backup"));

    [Fact]
    public void Word_start_beats_inside_a_word() =>
        Assert.True(FuzzyMatcher.Score("rep", "Annual Report") > FuzzyMatcher.Score("rep", "Prepaid"));

    [Fact]
    public void Whole_piece_beats_scattered_letters() =>
        Assert.True(FuzzyMatcher.Score("calc", "Calculator") > FuzzyMatcher.Score("calc", "Cat Alcove Cards"));

    [Fact]
    public void Shorter_name_wins_when_otherwise_equal() =>
        Assert.True(FuzzyMatcher.Score("note", "Notepad") > FuzzyMatcher.Score("note", "Notepad Plus Plus Extended"));
}

public class SearchIndexTests
{
    private static SearchIndex IndexOf(params SearchItem[] items)
    {
        var index = new SearchIndex();
        index.Replace(items);
        return index;
    }

    [Fact]
    public void Empty_query_returns_nothing() =>
        Assert.Empty(IndexOf(new SearchItem("a", "a", SearchKind.File)).Search("  ", 5));

    [Fact]
    public void Best_match_comes_first()
    {
        var index = IndexOf(
            new SearchItem("My Notes Backup.txt", @"C:\x\My Notes Backup.txt", SearchKind.File),
            new SearchItem("Notepad", @"C:\x\Notepad.lnk", SearchKind.App));
        Assert.Equal("Notepad", index.Search("note", 5)[0].Name);
    }

    [Fact]
    public void App_beats_file_with_the_same_name()
    {
        var index = IndexOf(
            new SearchItem("calc", @"C:\docs\calc", SearchKind.File),
            new SearchItem("calc", @"C:\start\calc.lnk", SearchKind.App));
        Assert.Equal(SearchKind.App, index.Search("calc", 5)[0].Kind);
    }

    [Fact]
    public void Every_word_of_the_query_must_match()
    {
        var index = IndexOf(
            new SearchItem("Report 2024.pdf", "1", SearchKind.File),
            new SearchItem("Report 2023.pdf", "2", SearchKind.File),
            new SearchItem("Invoice 2024.pdf", "3", SearchKind.File));
        var result = index.Search("report 2024", 5);
        Assert.Single(result);
        Assert.Equal("1", result[0].Path);
    }

    [Fact]
    public void Result_count_is_limited()
    {
        var items = Enumerable.Range(0, 50).Select(i => new SearchItem($"file{i}", $"p{i}", SearchKind.File)).ToArray();
        Assert.Equal(8, IndexOf(items).Search("file", 8).Count);
    }

    [Fact]
    public void Replace_swaps_the_whole_content()
    {
        var index = IndexOf(new SearchItem("old", "1", SearchKind.File));
        index.Replace(new[] { new SearchItem("new", "2", SearchKind.File) });
        Assert.Empty(index.Search("old", 5));
        Assert.Single(index.Search("new", 5));
        Assert.Equal(1, index.Count);
    }
}

public class HotkeyParserTests
{
    [Fact]
    public void Alt_Space_is_understood()
    {
        Assert.True(HotkeyParser.TryParse("Alt+Space", out var h));
        Assert.Equal(HotkeyModifiers.Alt, h.Modifiers);
        Assert.Equal(0x20u, h.VirtualKey);
    }

    [Fact]
    public void Several_modifiers_and_a_letter_are_understood()
    {
        Assert.True(HotkeyParser.TryParse("ctrl + shift + k", out var h));
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, h.Modifiers);
        Assert.Equal((uint)'K', h.VirtualKey);
    }

    [Fact]
    public void Function_keys_are_understood()
    {
        Assert.True(HotkeyParser.TryParse("Win+F12", out var h));
        Assert.Equal(HotkeyModifiers.Win, h.Modifiers);
        Assert.Equal(0x7Bu, h.VirtualKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Space")]          // no modifier: would swallow normal typing
    [InlineData("Alt")]            // no main key
    [InlineData("Alt+K+L")]        // two main keys
    [InlineData("Alt+Banana")]     // unknown key
    [InlineData("Alt+F25")]        // out of range
    public void Invalid_text_is_rejected(string? text) => Assert.False(HotkeyParser.TryParse(text, out _));
}

public class FolderSourceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "powerplug-search-" + Guid.NewGuid().ToString("N"));

    public FolderSourceTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub", "deep"));
        Directory.CreateDirectory(Path.Combine(_root, "node_modules"));
        File.WriteAllText(Path.Combine(_root, "top.txt"), "");
        File.WriteAllText(Path.Combine(_root, "sub", "middle.txt"), "");
        File.WriteAllText(Path.Combine(_root, "sub", "deep", "bottom.txt"), "");
        File.WriteAllText(Path.Combine(_root, "node_modules", "junk.js"), "");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private QuickSearchSettings Settings(int max = 1000) => new() { Folders = { _root }, MaxIndexedFiles = max };

    [Fact]
    public void Finds_files_and_folders_in_all_levels()
    {
        var names = new FolderSource().Enumerate(Settings(), default).Select(i => i.Name).ToList();
        Assert.Contains("top.txt", names);
        Assert.Contains("middle.txt", names);
        Assert.Contains("bottom.txt", names);
        Assert.Contains("sub", names);
    }

    [Fact]
    public void Marks_folders_as_folders()
    {
        var sub = new FolderSource().Enumerate(Settings(), default).Single(i => i.Name == "sub");
        Assert.Equal(SearchKind.Folder, sub.Kind);
    }

    [Fact]
    public void Skips_bulky_folders()
    {
        var names = new FolderSource().Enumerate(Settings(), default).Select(i => i.Name).ToList();
        Assert.DoesNotContain("node_modules", names);
        Assert.DoesNotContain("junk.js", names);
    }

    [Fact]
    public void Stops_at_the_limit_and_keeps_shallow_entries_first()
    {
        // Level 1 holds top.txt, sub and node_modules (skipped): two entries. A limit of 2 must not reach the deeper levels.
        var names = new FolderSource().Enumerate(Settings(max: 2), default).Select(i => i.Name).ToList();
        Assert.Equal(2, names.Count);
        Assert.DoesNotContain("bottom.txt", names);
    }

    [Fact]
    public void Missing_folder_is_ignored() =>
        Assert.Empty(new FolderSource().Enumerate(new QuickSearchSettings { Folders = { Path.Combine(_root, "nope") } }, default));

    [Fact]
    public void Cancellation_stops_the_scan()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => new FolderSource().Enumerate(Settings(), cts.Token).ToList());
    }
}

public class QuickSearchModuleTests
{
    // A source that returns a fixed list, so the test needs no real folders.
    private sealed class FixedSource(params SearchItem[] items) : ISearchSource
    {
        public IEnumerable<SearchItem> Enumerate(QuickSearchSettings settings, CancellationToken cancellationToken) => items;
    }

    private sealed class FakeUi : IQuickSearchUi
    {
        public int Toggles, Closes;
        public IQuickSearch? Last;
        public void Toggle(IQuickSearch search) { Toggles++; Last = search; }
        public void Close() => Closes++;
    }

    private sealed class FakeLauncher : IProcessLauncher
    {
        public LaunchTarget? Started;
        public bool Fail;
        public void Launch(LaunchTarget target)
        {
            if (Fail) throw new InvalidOperationException("boom");
            Started = target;
        }
    }

    private static QuickSearchModule Create(FakeUi ui, FakeLauncher launcher, QuickSearchSettings? settings = null) =>
        new(ui, launcher, () => settings ?? new QuickSearchSettings(),
            new ISearchSource[] { new FixedSource(new SearchItem("Notepad", @"C:\s\Notepad.lnk", SearchKind.App)) });

    [Fact]
    public async Task Start_claims_the_shortcut_and_builds_the_index()
    {
        var hotkeys = new FakeHotkeys();
        var module = Create(new FakeUi(), new FakeLauncher());
        await module.StartAsync(new FakeContext(hotkeys), default);
        await module.WhenIndexedAsync();

        Assert.NotNull(hotkeys.Callback);
        Assert.Equal("Notepad", module.Search("note").Single().Name);
        await module.DisposeAsync();
    }

    [Fact]
    public async Task Pressing_the_shortcut_toggles_the_window()
    {
        var hotkeys = new FakeHotkeys();
        var ui = new FakeUi();
        var module = Create(ui, new FakeLauncher());
        await module.StartAsync(new FakeContext(hotkeys), default);

        hotkeys.Callback!();

        Assert.Equal(1, ui.Toggles);
        Assert.Same(module, ui.Last);
        await module.DisposeAsync();
    }

    [Fact]
    public async Task Start_fails_with_a_clear_message_when_the_shortcut_is_taken()
    {
        var module = Create(new FakeUi(), new FakeLauncher());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => module.StartAsync(new FakeContext(new FakeHotkeys { Accept = false }), default));
        Assert.Contains("already in use", ex.Message);
    }

    [Fact]
    public async Task Start_fails_with_a_clear_message_when_the_shortcut_text_is_invalid()
    {
        var module = Create(new FakeUi(), new FakeLauncher(), new QuickSearchSettings { Hotkey = "Banana" });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => module.StartAsync(new FakeContext(new FakeHotkeys()), default));
        Assert.Contains("not valid", ex.Message);
    }

    [Fact]
    public async Task Stop_releases_the_shortcut_closes_the_window_and_frees_the_index()
    {
        var hotkeys = new FakeHotkeys();
        var ui = new FakeUi();
        var module = Create(ui, new FakeLauncher());
        await module.StartAsync(new FakeContext(hotkeys), default);
        await module.WhenIndexedAsync();

        await module.StopAsync(default);

        Assert.True(hotkeys.Disposed);
        Assert.Equal(1, ui.Closes);
        Assert.Empty(module.Search("note"));
    }

    [Fact]
    public async Task Opening_an_item_starts_it()
    {
        var launcher = new FakeLauncher();
        var module = Create(new FakeUi(), launcher);
        await module.StartAsync(new FakeContext(new FakeHotkeys()), default);

        var ok = module.TryOpen(new SearchItem("Notepad", @"C:\s\Notepad.lnk", SearchKind.App), out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(@"C:\s\Notepad.lnk", launcher.Started!.Path);
        await module.DisposeAsync();
    }

    [Fact]
    public async Task A_failing_start_is_reported_and_does_not_throw()
    {
        var module = Create(new FakeUi(), new FakeLauncher { Fail = true });
        await module.StartAsync(new FakeContext(new FakeHotkeys()), default);

        var ok = module.TryOpen(new SearchItem("x", "y", SearchKind.File), out var error);

        Assert.False(ok);
        Assert.Equal("boom", error);
        await module.DisposeAsync();
    }
}
