using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using WavCrusher.Application.Archiving;
using WavCrusher.Domain;
using WavCrusher.WavPack.Playback;
using WavCrusher.WinForms.Playback;

namespace WavCrusher.WinForms;

public partial class Form1
{
    private readonly ListView libraryTracks = NewList("Library tracks");
    private readonly ListView playQueue = NewList("Play queue");
    private readonly TextBox librarySearch = new() { PlaceholderText = "Search title, artist, album, or filename", AccessibleName = "Search library", Width = 300 };
    private readonly Label trackDetails = NewLabel("Select a track to see its details.");
    private readonly Label libraryStatus = NewLabel("Add a WAV or WavPack file to get started.");
    private readonly Label nowPlaying = NewLabel("Nothing playing.");
    private readonly Label playbackFormat = NewLabel("Source and output formats will appear here.");
    private readonly Label transportStatus = NewLabel("Ready.");
    private readonly Label queueTitle = NewLabel("PLAY QUEUE");
    private readonly RetroSignalDisplay signalDisplay = new() { Dock = DockStyle.Fill, AccessibleName = "Live playback spectrogram" };
    private readonly RetroSlider seekBar = new() { Minimum = 0, Maximum = 10000, TickStyle = TickStyle.None, Dock = DockStyle.Fill, AccessibleName = "Playback position", Enabled = false };
    private readonly RetroSlider volumeBar = new() { Minimum = 0, Maximum = 100, Value = 80, TickStyle = TickStyle.None, Width = 100, Height = 32, AccessibleName = "Playback volume" };
    private readonly CheckBox mutePlayback = new() { Text = "Mute", AutoSize = true };
    private readonly CheckBox repeatQueue = new() { Text = "Repeat queue", AutoSize = true };
    private readonly CheckBox shuffleQueue = new() { Text = "Shuffle", AutoSize = true };
    private readonly ComboBox playlists = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Saved playlists", Width = 190 };
    private readonly TextBox playlistName = new() { PlaceholderText = "Playlist name", AccessibleName = "Playlist name", Width = 150 };
    private readonly List<string> queuePaths = [];
    private readonly Dictionary<string, string> queueDurations = new(StringComparer.OrdinalIgnoreCase);
    private Button playPause = null!;
    private Button convertTracks = null!;
    private Button replaceTracks = null!;
    private Button restoreTracks = null!;
    private Button cancelLibraryJob = null!;
    private MusicLibrary musicLibrary = new();
    private CancellationTokenSource? playbackCancellation;
    private CancellationTokenSource? detailsCancellation;
    private Task? playbackTask;
    private PlaybackSession? playback;
    private PlaybackInfo? trackInfo;
    private string? currentTrack;
    private bool draggingSeek;
    private bool libraryWritable = true;
    private bool refreshingLibrary;
    private LibraryColumn librarySortColumn = LibraryColumn.Title;
    private bool librarySortDescending;
    private int queueIndex = -1;

    private enum LibraryColumn { Title, Artist, Album, Type, Availability, Location }

    private void InitializePlayer(Control archiveLayout)
    {
        var shell = Rows();
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed, SizeMode = TabSizeMode.Fixed,
            ItemSize = new Size(144, 31)
        };
        tabs.DrawItem += RetroPlayerTheme.DrawTab;
        var libraryTab = new TabPage("Library") { Padding = new Padding(8), BackColor = RetroPlayerTheme.Mist };
        var playerTab = new TabPage("Now Playing") { Padding = new Padding(10), BackColor = RetroPlayerTheme.Deck };
        var archiveTab = new TabPage("Archive & Restore");
        archiveTab.Controls.Add(archiveLayout);
        tabs.TabPages.AddRange([libraryTab, playerTab, archiveTab]);
        shell.Controls.Add(tabs, 0, 0);

        var libraryLayout = Rows();
        libraryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        libraryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        libraryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        libraryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        libraryTab.Controls.Add(libraryLayout);
        var libraryActions = Actions();
        libraryLayout.Controls.Add(libraryActions, 0, 0);
        libraryActions.Controls.Add(librarySearch);
        libraryActions.Controls.Add(MakeButton("Add files...", async () => await AddFilesAsync()));
        libraryActions.Controls.Add(MakeButton("Add folder...", async () => await AddFolderAsync()));
        libraryActions.Controls.Add(MakeButton("Open auto-add folder", OpenLibraryInbox));
        libraryActions.Controls.Add(MakeButton("Queue selected", () => AddSelectionToQueue()));
        libraryActions.Controls.Add(MakeButton("Remove from library", RemoveLibrarySelection));
        replaceTracks = MakeButton("Compress & replace WAV...", async () => await RunLibraryJobAsync(restore: false, replace: true));
        convertTracks = MakeButton("Compress a copy...", async () => await RunLibraryJobAsync(restore: false));
        restoreTracks = MakeButton("Restore original WAV...", async () => await RunLibraryJobAsync(restore: true));
        cancelLibraryJob = MakeButton("Cancel job", () => _operationCancellation?.Cancel());
        libraryActions.Controls.AddRange([replaceTracks, convertTracks, restoreTracks, cancelLibraryJob]);
        libraryTracks.Columns.Add("Title \u25B2", 230);
        libraryTracks.Columns.Add("Artist", 120);
        libraryTracks.Columns.Add("Album", 120);
        libraryTracks.Columns.Add("Type", 60);
        libraryTracks.Columns.Add("Availability", 100);
        libraryTracks.Columns.Add("Location", 430);
        libraryTracks.ColumnClick += (_, e) => SortLibraryByColumn(e.Column);
        libraryLayout.Controls.Add(libraryTracks, 0, 1);
        libraryLayout.Controls.Add(trackDetails, 0, 2);
        libraryLayout.Controls.Add(libraryStatus, 0, 3);
        libraryTracks.AllowDrop = true;
        libraryTracks.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        libraryTracks.DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
                await ImportTracksAsync(paths);
        };
        librarySearch.TextChanged += (_, _) => RefreshLibrary();
        libraryTracks.DoubleClick += (_, _) => PlayLibrarySelection();
        libraryTracks.SelectedIndexChanged += async (_, _) =>
        {
            if (!refreshingLibrary)
                await ShowTrackDetailsAsync();
        };
        InitializeLibraryContextMenu();
        libraryTracks.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                PlayLibrarySelection();
                e.SuppressKeyPress = true;
            }
        };

        var deck = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        deck.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
        deck.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        playerTab.Controls.Add(deck);

        var monitorFrame = new RetroCabinet { Dock = DockStyle.Fill, Padding = new Padding(13), Margin = new Padding(0, 0, 6, 0) };
        deck.Controls.Add(monitorFrame, 0, 0);
        var monitor = Rows();
        monitor.Padding = new Padding(12, 6, 12, 6);
        monitor.BackColor = RetroPlayerTheme.Screen;
        monitor.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        monitor.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        monitor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        monitor.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        monitorFrame.Controls.Add(monitor);
        var deckName = NewLabel("WAVCRUSHER  /  SIGNAL VIEW");
        RetroPlayerTheme.StyleReadout(deckName, accent: true);
        RetroPlayerTheme.StyleReadout(nowPlaying);
        nowPlaying.Font = RetroPlayerTheme.TrackFont;
        nowPlaying.TextAlign = ContentAlignment.MiddleLeft;
        RetroPlayerTheme.StyleReadout(playbackFormat);
        monitor.Controls.Add(deckName, 0, 0);
        monitor.Controls.Add(nowPlaying, 0, 1);
        monitor.Controls.Add(signalDisplay, 0, 2);
        monitor.Controls.Add(playbackFormat, 0, 3);

        var queueFrame = new RetroCabinet { Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(3, 0, 0, 0) };
        deck.Controls.Add(queueFrame, 1, 0);
        var queueLayout = Rows();
        queueLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        queueLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        queueLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        queueFrame.Controls.Add(queueLayout);
        RetroPlayerTheme.StyleReadout(queueTitle, accent: true);
        queueTitle.Padding = new Padding(6, 0, 0, 0);
        queueTitle.TextAlign = ContentAlignment.MiddleLeft;
        queueLayout.Controls.Add(queueTitle, 0, 0);
        var queueActions = Actions();
        queueLayout.Controls.Add(queueActions, 0, 2);
        queueActions.Controls.Add(MakeButton("Open tracks...", async () =>
        {
            await AddFilesAsync();
            tabs.SelectedTab = libraryTab;
        }));
        queueActions.Controls.Add(MakeButton("Move up", () => MoveQueueEntry(-1)));
        queueActions.Controls.Add(MakeButton("Move down", () => MoveQueueEntry(1)));
        queueActions.Controls.Add(MakeButton("Remove from queue", RemoveQueueEntry));
        queueActions.Controls.AddRange([shuffleQueue, repeatQueue, playlistName,
            MakeButton("Save queue", SavePlaylist), playlists, MakeButton("Load playlist", LoadPlaylist)]);
        playQueue.MultiSelect = false;
        playQueue.BackColor = RetroPlayerTheme.Screen;
        playQueue.ForeColor = RetroPlayerTheme.Readout;
        playQueue.Font = RetroPlayerTheme.QueueFont;
        playQueue.HeaderStyle = ColumnHeaderStyle.None;
        playQueue.ShowItemToolTips = true;
        playQueue.Columns.Add("Track", 190);
        playQueue.Columns.Add("Time", 53, HorizontalAlignment.Right);
        playQueue.SizeChanged += (_, _) =>
            playQueue.Columns[0].Width = Math.Max(80, playQueue.ClientSize.Width - 54 - SystemInformation.VerticalScrollBarWidth);
        playQueue.DoubleClick += (_, _) =>
        {
            if (playQueue.SelectedIndices.Count > 0)
                PlayQueueEntry(playQueue.SelectedIndices[0]);
        };
        shuffleQueue.CheckedChanged += (_, _) =>
        {
            if (shuffleQueue.Checked)
                ShuffleUpcoming();
        };
        queueLayout.Controls.Add(playQueue, 0, 1);

        var transportFrame = new RetroCabinet
        {
            AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 7),
            Margin = new Padding(10, 4, 10, 8)
        };
        shell.BackColor = RetroPlayerTheme.Deck;
        var transport = Rows();
        transport.AutoSize = true;
        transport.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        transport.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        transport.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        transportFrame.Controls.Add(transport);
        shell.Controls.Add(transportFrame, 0, 1);
        RetroPlayerTheme.StyleReadout(transportStatus, accent: true);
        transportStatus.TextAlign = ContentAlignment.MiddleCenter;
        transport.Controls.Add(transportStatus, 0, 0);
        transport.Controls.Add(seekBar, 0, 1);
        var transportActions = Actions();
        transport.Controls.Add(transportActions, 0, 2);
        playPause = MakeTransportButton("Play", TogglePlayback, primary: true);
        transportActions.Controls.AddRange([
            playPause, MakeTransportButton("Stop", () => StopPlayback("Stopped.")),
            MakeTransportButton("Previous", PreviousTrack), MakeTransportButton("Next", () => AdvanceQueue(manual: true)),
            new Label { Text = "Volume", AutoSize = true, Margin = new Padding(16, 17, 3, 3) }, volumeBar, mutePlayback
        ]);
        volumeBar.Margin = new Padding(3, 9, 3, 3);
        mutePlayback.Margin = new Padding(6, 16, 3, 3);
        volumeBar.ValueChanged += (_, _) => SetPlaybackVolume();
        mutePlayback.CheckedChanged += (_, _) => SetPlaybackVolume();
        seekBar.MouseDown += (_, _) => draggingSeek = true;
        seekBar.MouseUp += (_, _) => { draggingSeek = false; SeekPlayback(); };
        seekBar.Scroll += (_, _) => { if (!draggingSeek) SeekPlayback(); };
        var timer = new System.Windows.Forms.Timer(components!) { Interval = 125 };
        timer.Tick += (_, _) => UpdatePlaybackUi();
        timer.Start();
        StartLibraryInbox();
        tabs.SelectedTab = playerTab;
        Controls.Add(shell);
    }

    private static TableLayoutPanel Rows() => new() { Dock = DockStyle.Fill, ColumnCount = 1 };
    private static FlowLayoutPanel Actions() => new() { Dock = DockStyle.Fill, AutoSize = true };
    private static Label NewLabel(string text) => new() { Text = text, Dock = DockStyle.Fill, AutoEllipsis = true };
    private static ListView NewList(string name) => new() { View = View.Details, Dock = DockStyle.Fill, FullRowSelect = true, AccessibleName = name };
    private static Button MakeButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button MakeTransportButton(string text, Action action, bool primary = false)
    {
        var button = new RetroTransportButton(primary) { Text = text };
        button.Click += (_, _) => action();
        return button;
    }

    private void LoadMusicLibrary()
    {
        try
        {
            musicLibrary = MusicLibrary.Load();
            RefreshLibrary();
            RefreshPlaylists();
        }
        catch (Exception ex) when (IsPlayerError(ex))
        {
            libraryWritable = false;
            libraryStatus.Text = $"Could not load the saved library. Your existing catalog will not be overwritten: {ex.Message}";
        }
    }

    private void SaveMusicLibrary()
    {
        if (!libraryWritable)
        {
            libraryStatus.Text = "Changes are temporary because the saved library could not be opened.";
            return;
        }
        try { musicLibrary.Save(); }
        catch (Exception ex) when (IsPlayerError(ex)) { libraryStatus.Text = $"Could not save library: {ex.Message}"; }
    }

    private void SortLibraryByColumn(int column)
    {
        libraryTracks.Columns[(int)librarySortColumn].Text = librarySortColumn.ToString();
        var next = (LibraryColumn)column;
        librarySortDescending = next == librarySortColumn && !librarySortDescending;
        librarySortColumn = next;
        var indicator = librarySortDescending ? "\u25BC" : "\u25B2";
        libraryTracks.Columns[column].Text = $"{next} {indicator}";
        RefreshLibrary(preserveScroll: false);
    }

    private IOrderedEnumerable<LibraryTrack> OrderLibraryTracks(IEnumerable<LibraryTrack> tracks)
    {
        IOrderedEnumerable<LibraryTrack> ordered;
        if (librarySortColumn == LibraryColumn.Availability)
        {
            ordered = librarySortDescending
                ? tracks.OrderByDescending(IsLibraryTrackAvailable)
                : tracks.OrderBy(IsLibraryTrackAvailable);
        }
        else
        {
            Func<LibraryTrack, string> key = librarySortColumn switch
            {
                LibraryColumn.Artist => track => track.Artist,
                LibraryColumn.Album => track => track.Album,
                LibraryColumn.Type => track => Path.GetExtension(track.Path),
                LibraryColumn.Location => track => track.Path,
                _ => track => track.Title
            };
            var comparer = librarySortColumn == LibraryColumn.Location
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.CurrentCultureIgnoreCase;
            ordered = librarySortDescending ? tracks.OrderByDescending(key, comparer) : tracks.OrderBy(key, comparer);
        }
        return ordered.ThenBy(track => track.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(track => track.Path, StringComparer.OrdinalIgnoreCase);
    }

    private void RefreshLibrary(bool preserveScroll = true)
    {
        var filter = librarySearch.Text.Trim();
        var selected = SelectedLibraryPaths();
        var focused = (libraryTracks.FocusedItem?.Tag as LibraryTrack)?.Path;
        var top = preserveScroll && libraryTracks.Items.Count != 0 ? (libraryTracks.TopItem?.Tag as LibraryTrack)?.Path : null;
        ListViewItem? topRow = null;
        refreshingLibrary = true;
        libraryTracks.BeginUpdate();
        try
        {
            libraryTracks.Items.Clear();
            foreach (var track in OrderLibraryTracks(musicLibrary.Tracks.Where(t => Matches(t, filter))))
            {
                bool available = IsLibraryTrackAvailable(track);
                var row = new ListViewItem([track.Title, track.Artist, track.Album,
                    Path.GetExtension(track.Path).ToUpperInvariant(), available ? "Available" : "Missing", track.Path]) { Tag = track };
                if (!available)
                    row.ForeColor = SystemColors.GrayText;
                libraryTracks.Items.Add(row);
                row.Selected = selected.Contains(track.Path);
                if (string.Equals(track.Path, focused, StringComparison.OrdinalIgnoreCase))
                    row.Focused = true;
                if (string.Equals(track.Path, top, StringComparison.OrdinalIgnoreCase))
                    topRow = row;
            }
        }
        finally
        {
            libraryTracks.EndUpdate();
            refreshingLibrary = false;
        }
        if (topRow is not null)
            libraryTracks.TopItem = topRow;
        else if (!preserveScroll && libraryTracks.Items.Count != 0)
            libraryTracks.TopItem = libraryTracks.Items[0];
        _ = ShowTrackDetailsAsync();
    }

    private static bool Matches(LibraryTrack track, string filter) =>
        track.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
        track.Artist.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
        track.Album.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
        Path.GetFileName(track.Path).Contains(filter, StringComparison.CurrentCultureIgnoreCase);

    private async Task AddFilesAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Lossless audio (*.wav;*.wv)|*.wav;*.wv", Multiselect = true, Title = "Add tracks to the library"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await ImportTracksAsync(dialog.FileNames);
    }

    private async Task AddFolderAsync()
    {
        using var dialog = new FolderBrowserDialog { Description = "Add WAV and WavPack tracks from a folder and its subfolders" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await ImportTracksAsync([dialog.SelectedPath]);
    }

    private async Task ImportTracksAsync(string[] paths)
    {
        try
        {
            libraryStatus.Text = "Looking for WAV and WavPack files...";
            var (tracks, issues) = await Task.Run(() => ReadImportedTracks(paths));
            if (IsDisposed)
                return;
            int added = 0;
            var existing = musicLibrary.Tracks.Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var track in tracks)
            {
                if (existing.Add(track.Path))
                {
                    musicLibrary.Tracks.Add(track);
                    musicLibrary.IgnoredInboxPaths.RemoveAll(path => path.Equals(track.Path, StringComparison.OrdinalIgnoreCase));
                    added++;
                }
            }
            RefreshLibrary();
            libraryStatus.Text = FormattableString.CurrentCulture($"Added {added:N0} track(s). Unreadable files: {issues:N0}.");
            if (added > 0)
                SaveMusicLibrary();
        }
        catch (Exception ex) when (IsPlayerError(ex)) { libraryStatus.Text = ex.Message; }
    }

    private static (List<LibraryTrack> Tracks, int Issues) ReadImportedTracks(string[] paths)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
        };
        var tracks = new List<LibraryTrack>();
        int issues = 0;
        foreach (var root in paths)
        {
            IEnumerable<string> candidates = Directory.Exists(root) ? Directory.EnumerateFiles(root, "*", options) : [root];
            foreach (var path in candidates)
            {
                if (!IsExtension(path, ".wav") && !IsExtension(path, ".wv"))
                    continue;
                try { tracks.Add(LibraryTrack.Import(Path.GetFullPath(path))); }
                catch (Exception ex) when (IsPlayerError(ex)) { issues++; }
            }
        }
        return (tracks, issues);
    }

    private LibraryTrack[] SelectedTracks() => libraryTracks.SelectedItems.Cast<ListViewItem>().Select(i => (LibraryTrack)i.Tag!).ToArray();

    private async Task ShowTrackDetailsAsync()
    {
        detailsCancellation?.Cancel();
        var track = SelectedTracks().FirstOrDefault();
        if (track is null)
        {
            trackDetails.Text = "Select a track to see its details.";
            return;
        }
        if (!IsLibraryTrackAvailable(track))
        {
            trackDetails.Text = $"File missing or unavailable. The library entry is still saved.{Environment.NewLine}{track.Path}";
            return;
        }

        using var probe = new CancellationTokenSource();
        detailsCancellation = probe;
        trackDetails.Text = track.Path;
        var evidence = track.Evidence;
        string savings = evidence is { OriginalBytes: > 0 }
            ? FormattableString.CurrentCulture($" | {evidence.OriginalBytes:N0} original bytes -> {evidence.CompressedBytes:N0} compressed bytes | {1 - (double)evidence.CompressedBytes / evidence.OriginalBytes:P1} saved")
            : "";
        try
        {
            string audio = await Task.Run(() =>
            {
                using var source = PcmSource.Open(track.Path, _wvunpackPath, 0, null, probe.Token);
                return $"{source.Format.Describe()} | {Clock(source.TotalFrames, source.Format.SampleRate)}";
            }, probe.Token);
            if (!probe.IsCancellationRequested && !IsDisposed)
                trackDetails.Text = $"{audio}{savings}{Environment.NewLine}{track.Path}";
        }
        catch (Exception ex) when (IsPlayerError(ex) || ex is OperationCanceledException)
        {
            if (!probe.IsCancellationRequested && !IsDisposed)
                trackDetails.Text = $"{ex.Message}{savings}{Environment.NewLine}{track.Path}";
        }
        finally
        {
            if (ReferenceEquals(detailsCancellation, probe))
                detailsCancellation = null;
        }
    }

    private void RemoveLibrarySelection()
    {
        var selected = SelectedTracks();
        foreach (var track in selected)
        {
            musicLibrary.Tracks.Remove(track);
            if (IsLibraryInboxPath(track.Path) && !musicLibrary.IgnoredInboxPaths.Contains(track.Path, StringComparer.OrdinalIgnoreCase))
                musicLibrary.IgnoredInboxPaths.Add(track.Path);
        }
        RefreshLibrary();
        libraryStatus.Text = "Removed from the library only. No files were deleted.";
        SaveMusicLibrary();
    }

    private void AddSelectionToQueue()
    {
        var paths = SelectedTracks().Where(IsLibraryTrackAvailable).Select(t => t.Path).ToArray();
        if (paths.Length == 0)
        {
            libraryStatus.Text = "Select an available track to queue.";
            return;
        }
        queuePaths.AddRange(paths);
        if (shuffleQueue.Checked)
            ShuffleUpcoming();
        else
            RefreshQueue();
    }

    private void PlayLibrarySelection(bool onlySelected = false)
    {
        var selected = SelectedTracks().Where(IsLibraryTrackAvailable).ToArray();
        if (selected.Length == 0)
            return;
        var tracks = onlySelected
            ? selected
            : libraryTracks.Items.Cast<ListViewItem>().Select(i => (LibraryTrack)i.Tag!).Where(IsLibraryTrackAvailable);
        queuePaths.Clear();
        queuePaths.AddRange(tracks.Select(t => t.Path));
        PlayQueueEntry(queuePaths.IndexOf(selected[0].Path));
        if (shuffleQueue.Checked)
            ShuffleUpcoming();
    }

    private void RefreshQueue()
    {
        queueTitle.Text = FormattableString.Invariant($"PLAY QUEUE  /  {queuePaths.Count:00}");
        playQueue.BeginUpdate();
        try
        {
            playQueue.Items.Clear();
            for (int index = 0; index < queuePaths.Count; index++)
            {
                var path = queuePaths[index];
                string marker = index == queueIndex ? "> " : "";
                playQueue.Items.Add(new ListViewItem([marker + TrackTitle(path), queueDurations.GetValueOrDefault(path, "--:--")])
                {
                    ToolTipText = path,
                    ForeColor = index == queueIndex ? RetroPlayerTheme.Phosphor : RetroPlayerTheme.Readout
                });
            }
        }
        finally { playQueue.EndUpdate(); }
    }

    private void MoveQueueEntry(int amount)
    {
        if (playQueue.SelectedIndices.Count == 0)
            return;
        int from = playQueue.SelectedIndices[0];
        int to = from + amount;
        if (to < 0 || to >= queuePaths.Count)
            return;
        (queuePaths[from], queuePaths[to]) = (queuePaths[to], queuePaths[from]);
        if (queueIndex == from)
            queueIndex = to;
        else if (queueIndex == to)
            queueIndex = from;
        RefreshQueue();
        playQueue.Items[to].Selected = true;
    }

    private void RemoveQueueEntry()
    {
        if (playQueue.SelectedIndices.Count == 0)
            return;
        int index = playQueue.SelectedIndices[0];
        queuePaths.RemoveAt(index);
        if (queueIndex >= index)
            queueIndex--;
        RefreshQueue();
    }

    private void SavePlaylist()
    {
        string name = playlistName.Text.Trim();
        if (name.Length == 0 || queuePaths.Count == 0)
            return;
        var previous = musicLibrary.Playlists.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var playlist = new SavedPlaylist(name, queuePaths.ToArray());
        if (previous >= 0)
            musicLibrary.Playlists[previous] = playlist;
        else
            musicLibrary.Playlists.Add(playlist);
        RefreshPlaylists();
        playlists.SelectedItem = name;
        SaveMusicLibrary();
    }

    private void RefreshPlaylists()
    {
        playlists.Items.Clear();
        playlists.Items.AddRange(musicLibrary.Playlists.Select(p => p.Name).ToArray());
        if (playlists.Items.Count > 0)
            playlists.SelectedIndex = 0;
    }

    private void LoadPlaylist()
    {
        var playlist = musicLibrary.Playlists.Find(p => p.Name == playlists.SelectedItem as string);
        if (playlist is null)
            return;
        StopPlayback("Playlist loaded.");
        currentTrack = null;
        queueIndex = -1;
        queuePaths.Clear();
        queuePaths.AddRange(playlist.Tracks);
        if (shuffleQueue.Checked)
            ShuffleUpcoming();
        else
            RefreshQueue();
    }

    private void ShuffleUpcoming()
    {
        for (int index = queuePaths.Count - 1; index > queueIndex + 1; index--)
        {
            int other = Random.Shared.Next(queueIndex + 1, index + 1);
            (queuePaths[index], queuePaths[other]) = (queuePaths[other], queuePaths[index]);
        }
        RefreshQueue();
    }

    private void PlayQueueEntry(int index)
    {
        if (index < 0 || index >= queuePaths.Count)
            return;
        queueIndex = index;
        RefreshQueue();
        _ = StartTrackAsync(queuePaths[index]);
    }

    private void PreviousTrack()
    {
        if (queueIndex > 0)
            PlayQueueEntry(queueIndex - 1);
        else if (currentTrack is not null)
            _ = StartTrackAsync(currentTrack);
    }

    private void AdvanceQueue(bool manual)
    {
        if (queueIndex + 1 < queuePaths.Count)
            PlayQueueEntry(queueIndex + 1);
        else if (repeatQueue.Checked && queuePaths.Count > 0)
        {
            queueIndex = -1;
            if (shuffleQueue.Checked)
                ShuffleUpcoming();
            PlayQueueEntry(0);
        }
        else if (!manual)
            transportStatus.Text += " | End of queue.";
    }

    private void TogglePlayback()
    {
        if (playback is not null)
        {
            playback.Paused = !playback.Paused;
            UpdatePlaybackUi();
        }
        else if (currentTrack is not null)
            _ = StartTrackAsync(currentTrack);
        else if (queuePaths.Count > 0)
            PlayQueueEntry(0);
        else
            PlayLibrarySelection();
    }

    private async Task StartTrackAsync(string path, long offset = 0, long? total = null, bool paused = false)
    {
        var previous = playbackTask;
        playbackCancellation?.Cancel();
        using var cancellation = new CancellationTokenSource();
        playbackCancellation = cancellation;
        currentTrack = path;
        trackInfo = null;
        seekBar.Enabled = false;
        var session = new PlaybackSession { Paused = paused, Volume = volumeBar.Value, Muted = mutePlayback.Checked };
        playback = session;
        playPause.Text = paused ? "Play" : "Pause";
        nowPlaying.Text = TrackTitle(path);
        playbackFormat.Text = path;
        transportStatus.Text = $"Opening {nowPlaying.Text}...";
        try
        {
            if (previous is not null)
            {
                try { await previous; }
                catch (Exception ex) when (IsPlayerError(ex) || ex is OperationCanceledException) { }
            }
            cancellation.Token.ThrowIfCancellationRequested();
            playbackTask = session.PlayAsync(path, _wvunpackPath, offset, total, cancellation.Token);
            await playbackTask;
            if (!ReferenceEquals(playbackCancellation, cancellation))
                return;

            playback = null;
            playbackCancellation = null;
            playPause.Text = "Play";
            seekBar.Enabled = false;
            transportStatus.Text = FormattableString.CurrentCulture($"Finished {nowPlaying.Text}. Buffer underruns: {session.Underruns:N0}");
            AdvanceQueue(manual: false);
        }
        catch (Exception ex) when (IsPlayerError(ex) || ex is OperationCanceledException)
        {
            if (!ReferenceEquals(playbackCancellation, cancellation))
                return;
            playback = null;
            playbackCancellation = null;
            playPause.Text = "Play";
            seekBar.Enabled = false;
            transportStatus.Text = cancellation.IsCancellationRequested ? "Stopped." : $"Playback failed: {ex.Message}";
        }
    }

    private void StopPlayback(string message)
    {
        playbackCancellation?.Cancel();
        playbackCancellation = null;
        playback = null;
        trackInfo = null;
        playPause.Text = "Play";
        seekBar.Enabled = false;
        seekBar.Value = 0;
        transportStatus.Text = message;
    }

    private void UpdatePlaybackUi()
    {
        if (playback is not { } session)
            return;
        playPause.Text = session.Paused ? "Play" : "Pause";
        if (session.Info is not { } info)
            return;
        trackInfo = info;
        if (currentTrack is { } path && queueDurations.TryAdd(path, Clock(info.TotalFrames, info.Format.SampleRate)))
        {
            for (int i = 0; i < playQueue.Items.Count; i++)
            {
                if (string.Equals(queuePaths[i], path, StringComparison.OrdinalIgnoreCase))
                    playQueue.Items[i].SubItems[1].Text = queueDurations[path];
            }
        }
        if (!session.Paused)
            signalDisplay.UpdateSignal(session, info.Format);
        seekBar.Enabled = true;
        long position = Math.Clamp(session.Position, 0, info.TotalFrames);
        if (!draggingSeek)
            seekBar.Value = (int)(seekBar.Maximum * (double)position / info.TotalFrames);
        playbackFormat.Text = $"Source: {info.Format.Describe()} | {info.Output}{Environment.NewLine}{currentTrack}";
        transportStatus.Text = FormattableString.CurrentCulture(
            $"{(session.Paused ? "Paused" : "Playing")} | {nowPlaying.Text} | {Clock(position, info.Format.SampleRate)} / {Clock(info.TotalFrames, info.Format.SampleRate)} | Underruns: {session.Underruns:N0}");
    }

    private void SetPlaybackVolume()
    {
        if (playback is { } session)
        {
            session.Volume = volumeBar.Value;
            session.Muted = mutePlayback.Checked;
        }
    }

    private void SeekPlayback()
    {
        if (currentTrack is null || trackInfo is not { } info || playback is not { } session)
            return;
        long offset = Math.Min(info.TotalFrames - 1, (long)((double)seekBar.Value / seekBar.Maximum * info.TotalFrames));
        _ = StartTrackAsync(currentTrack, offset, info.TotalFrames, session.Paused);
    }

    private string TrackTitle(string path) => musicLibrary.Tracks.Find(t =>
        t.Path.Equals(path, StringComparison.OrdinalIgnoreCase))?.Title ?? Path.GetFileNameWithoutExtension(path);

    private static string Clock(long frames, int rate)
    {
        long seconds = frames / rate;
        return seconds >= 3600
            ? FormattableString.Invariant($"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : FormattableString.Invariant($"{seconds / 60}:{seconds % 60:00}");
    }

    private void SetLibraryJobBusy(bool busy)
    {
        convertTracks.Enabled = !busy;
        replaceTracks.Enabled = !busy;
        restoreTracks.Enabled = !busy;
        cancelLibraryJob.Enabled = busy;
    }

    private async Task RunLibraryJobAsync(bool restore, bool replace = false)
    {
        if (_operationCancellation is not null)
            return;
        var tracks = SelectedTracks().Where(t => IsLibraryTrackAvailable(t) && IsExtension(t.Path, restore ? ".wv" : ".wav")).ToArray();
        if (tracks.Length == 0)
        {
            libraryStatus.Text = restore ? "Select available WavPack tracks to restore." : "Select available WAV tracks to compress.";
            return;
        }

        string? chosenFolder = null;
        if (replace)
        {
            if (!libraryWritable)
            {
                libraryStatus.Text = "WAV replacement requires a writable library so verification evidence can be saved.";
                return;
            }
            if (MessageBox.Show(this,
                    "WavCrusher will save a verified WavPack file beside each selected WAV, then permanently remove the original WAV. " +
                    "This does not create a backup package. Keep a separate backup before continuing. Replace the selected WAV files?",
                    "Permanently replace WAV files?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
        }
        else
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = restore ? "Choose where to save the restored WAV files" : "Choose where to save the verified WavPack tracks"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            chosenFolder = dialog.SelectedPath;
        }

        using var job = new CancellationTokenSource();
        _operationCancellation = job;
        SetBusy(true);
        int succeeded = 0;
        int replaced = 0;
        var issues = new List<string>();
        try
        {
            for (int i = 0; i < tracks.Length; i++)
            {
                job.Token.ThrowIfCancellationRequested();
                var track = tracks[i];
                int item = i + 1;
                libraryStatus.Text = FormattableString.CurrentCulture($"{item}/{tracks.Length} | {track.Title}");
                bool pendingReplacement = false;
                try
                {
                    var output = ChooseLibraryDestination(track.Path, chosenFolder ?? Path.GetDirectoryName(track.Path)!, restore ? ".wav" : ".wv");
                    if (replace && (File.GetAttributes(track.Path) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("A linked WAV cannot be replaced.");
                    var progress = new Progress<ArchiveItemProgress>(p =>
                    {
                        if (ReferenceEquals(_operationCancellation, job))
                            libraryStatus.Text = FormattableString.CurrentCulture($"{item}/{tracks.Length} | {p.Stage}: {track.Title}");
                    });
                    var result = await Task.Run(() => restore
                        ? RestoreLibraryTrackAsync(track, output, job.Token)
                        : CompressLibraryTrackAsync(track, output, progress, job.Token), job.Token);
                    if (IsDisposed || Disposing)
                        return;
                    musicLibrary.Tracks.RemoveAll(t => t.Path.Equals(result.Path, StringComparison.OrdinalIgnoreCase));
                    musicLibrary.Tracks.Add(result);
                    succeeded++;
                    if (replace)
                    {
                        pendingReplacement = true;
                        var evidence = result.Evidence ?? throw new InvalidDataException("No verified track evidence was available.");
                        job.Token.ThrowIfCancellationRequested();
                        // Persist the verified replacement before beginning permanent WAV removal.
                        musicLibrary.Save();
                        await Task.Run(() => VerifiedLibraryReplacement.RemoveVerifiedSource(track.Path, result.Path, evidence, job.Token), job.Token);
                        pendingReplacement = false;
                        replaced++;
                        if (IsDisposed || Disposing)
                            return;
                        ReplaceLibraryReferences(track.Path, result.Path);
                        musicLibrary.Save();
                    }
                }
                catch (Exception ex) when (IsPlayerError(ex))
                {
                    var detail = pendingReplacement ? $"Verified WavPack saved; WAV removal did not complete. {ex.Message}" : ex.Message;
                    issues.Add($"{Path.GetFileName(track.Path)}: {detail}");
                }
            }
        }
        catch (OperationCanceledException) { issues.Add("Cancelled by user."); }
        finally
        {
            _operationCancellation = null;
            if (!IsDisposed)
                SetBusy(false);
        }
        if (IsDisposed)
            return;
        RefreshLibrary();
        if (replaced > 0)
            RefreshQueue();
        var label = restore ? "Restored" : "Compressed and verified";
        var sourceStatus = replace ? FormattableString.CurrentCulture($"WAVs replaced: {replaced:N0}/{tracks.Length:N0}.") : "Sources were kept.";
        libraryStatus.Text = FormattableString.CurrentCulture($"{label}: {succeeded:N0}/{tracks.Length:N0}. {sourceStatus}");
        if (succeeded > 0)
            SaveMusicLibrary();
        if (issues.Count > 0)
            MessageBox.Show(this, string.Join(Environment.NewLine, issues.Take(12)),
                "Library job completed with issues", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void ReplaceLibraryReferences(string sourcePath, string archivePath)
    {
        string ReplacePath(string path) => path.Equals(sourcePath, StringComparison.OrdinalIgnoreCase) ? archivePath : path;

        musicLibrary.Tracks.RemoveAll(track => track.Path.Equals(sourcePath, StringComparison.OrdinalIgnoreCase));
        for (int i = 0; i < musicLibrary.Playlists.Count; i++)
        {
            var playlist = musicLibrary.Playlists[i];
            musicLibrary.Playlists[i] = playlist with { Tracks = playlist.Tracks.Select(ReplacePath).ToArray() };
        }
        for (int i = 0; i < queuePaths.Count; i++)
            queuePaths[i] = ReplacePath(queuePaths[i]);
        if (queueDurations.Remove(sourcePath, out var duration))
            queueDurations[archivePath] = duration;
        if (currentTrack is not null)
            currentTrack = ReplacePath(currentTrack);
    }

    private static string ChooseLibraryDestination(string source, string folder, string extension)
    {
        var sourcePath = NormalizedAbsolutePath.Create(source);
        var outputFolder = new DirectoryInfo(NormalizedAbsolutePath.Create(folder).Value);
        if (!outputFolder.Exists)
            throw new DirectoryNotFoundException("Choose an existing output folder.");

        for (DirectoryInfo? directory = outputFolder; directory is not null; directory = directory.Parent)
        {
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Choose an output folder that is not a link or junction.");
        }
        // Library jobs write individual files and do not scan the destination.
        var destination = NormalizedAbsolutePath.Create(
            Path.Combine(outputFolder.FullName, Path.GetFileNameWithoutExtension(sourcePath.Value) + extension));
        if (destination.Equals(sourcePath))
            throw new IOException("The destination cannot be the source file.");
        if (Path.Exists(destination.Value))
            throw new IOException($"The destination already exists: {destination.Value}. Choose another folder to keep both files.");
        return destination.Value;
    }

    private async Task<LibraryTrack> CompressLibraryTrackAsync(LibraryTrack track, string output, IProgress<ArchiveItemProgress> progress, CancellationToken token)
    {
        using var stable = File.Open(track.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long originalBytes = stable.Length;
        var result = await _compressor.CompressAsync(new ArchiveRequest(Guid.NewGuid(), track.Path, output), progress, token).ConfigureAwait(false);
        if (!result.Succeeded || result.SourceSha256 is null || result.ArchiveSha256 is null ||
            !string.Equals(result.SourceSha256, result.RestoredSha256, StringComparison.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidDataException(result.Message);
        }
        return track with
        {
            Path = output,
            Evidence = new TrackEvidence(originalBytes, new FileInfo(output).Length, result.SourceSha256, result.ArchiveSha256)
        };
    }

    private async Task<LibraryTrack> RestoreLibraryTrackAsync(LibraryTrack track, string output, CancellationToken token)
    {
        using var stable = File.Open(track.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        PcmSource.EnsurePureLosslessWavPack(track.Path);
        if (track.Evidence is { } evidence &&
            !string.Equals(await ComputeSha256Async(track.Path, token).ConfigureAwait(false), evidence.ArchiveSha256, StringComparison.Ordinal))
            throw new InvalidDataException("The WavPack file no longer matches its verified archive hash.");

        string work = Path.Combine(Path.GetDirectoryName(output)!, $".wavcrusher-restore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        string temporary = Path.Combine(work, "restore.wav");
        try
        {
            var outcome = await RunWvUnpackAsync(track.Path, temporary, token).ConfigureAwait(false);
            if (!outcome.Succeeded)
                throw new InvalidDataException($"WavPack restore failed: {outcome.Diagnostics}");
            using (var restored = File.OpenRead(temporary))
            {
                var header = new byte[12];
                restored.ReadExactly(header);
                if ((!header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && !header.AsSpan(0, 4).SequenceEqual("RF64"u8)) ||
                    !header.AsSpan(8).SequenceEqual("WAVE"u8))
                    throw new InvalidDataException("This WavPack file does not contain an original WAV wrapper.");
                if (track.Evidence is { } expected && (restored.Length != expected.OriginalBytes ||
                    !string.Equals(await ComputeSha256Async(temporary, token).ConfigureAwait(false), expected.OriginalSha256, StringComparison.Ordinal)))
                    throw new InvalidDataException("Restored WAV does not match the original file length and SHA-256.");
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, output, overwrite: false);
            return track with { Path = output, Evidence = null };
        }
        finally
        {
            File.Delete(temporary);
            Directory.Delete(work);
        }
    }

    private static bool IsExtension(string path, string extension) =>
        Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase);

    private static bool IsPlayerError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or Win32Exception or COMException or NotSupportedException or JsonException;

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        detailsCancellation?.Cancel();
        _operationCancellation?.Cancel();
        StopPlayback("Stopped.");
        base.OnFormClosed(e);
    }
}
