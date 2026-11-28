using WavCrusher.WinForms.Playback;

namespace WavCrusher.WinForms;

public partial class Form1
{
    private void InitializeLibraryContextMenu()
    {
        var menu = new ContextMenuStrip(components!);
        var play = new ToolStripMenuItem("Play selected", null, (_, _) => PlayLibrarySelection(onlySelected: true));
        var queue = new ToolStripMenuItem("Queue selected", null, (_, _) => AddSelectionToQueue());
        var copy = new ToolStripMenuItem("Compress a copy...", null, async (_, _) => await RunLibraryJobAsync(restore: false));
        var replace = new ToolStripMenuItem("Compress && replace WAV...", null, async (_, _) => await RunLibraryJobAsync(restore: false, replace: true));
        var restore = new ToolStripMenuItem("Restore original WAV...", null, async (_, _) => await RunLibraryJobAsync(restore: true));
        var remove = new ToolStripMenuItem("Remove from library", null, (_, _) => RemoveLibrarySelection());
        menu.Items.AddRange([play, queue, new ToolStripSeparator(), copy, replace, restore, new ToolStripSeparator(), remove]);

        menu.Opening += (_, e) =>
        {
            var selected = SelectedTracks();
            if (selected.Length == 0)
            {
                e.Cancel = true;
                return;
            }

            var available = selected.Where(IsLibraryTrackAvailable).ToArray();
            bool idle = _operationCancellation is null;
            play.Enabled = queue.Enabled = available.Length != 0;
            copy.Enabled = idle && available.Any(t => IsExtension(t.Path, ".wav"));
            replace.Enabled = copy.Enabled && libraryWritable;
            restore.Enabled = idle && available.Any(t => IsExtension(t.Path, ".wv"));
            remove.Enabled = idle;
        };

        HashSet<string>? rightClickPaths = null;
        libraryTracks.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right)
                return;
            // Capture the selection before the native list processes the right mouse button.
            rightClickPaths = libraryTracks.GetItemAt(e.X, e.Y) is { Selected: true }
                ? SelectedLibraryPaths()
                : null;
        };
        libraryTracks.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || libraryTracks.GetItemAt(e.X, e.Y)?.Tag is not LibraryTrack clicked)
                return;

            var targets = rightClickPaths is not null && rightClickPaths.Contains(clicked.Path)
                ? rightClickPaths
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { clicked.Path };
            rightClickPaths = null;
            libraryTracks.BeginInvoke((MethodInvoker)(() =>
            {
                if (libraryTracks.IsDisposed || !ApplyLibraryContextSelection(targets, clicked.Path))
                    return;
                menu.Show(libraryTracks, e.Location);
            }));
        };

        libraryTracks.PreviewKeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Apps || e.KeyData == (Keys.Shift | Keys.F10))
                e.IsInputKey = true;
        };
        libraryTracks.KeyDown += (_, e) =>
        {
            if (e.KeyData != Keys.Apps && e.KeyData != (Keys.Shift | Keys.F10))
                return;
            e.SuppressKeyPress = true;
            if (libraryTracks.SelectedItems.Count == 0)
                return;
            var item = libraryTracks.FocusedItem is { Selected: true } focused ? focused : libraryTracks.SelectedItems[0];
            item.EnsureVisible();
            menu.Show(libraryTracks, new Point(Math.Max(0, item.Bounds.Left), item.Bounds.Bottom));
        };
    }

    private HashSet<string> SelectedLibraryPaths() => SelectedTracks().Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private bool ApplyLibraryContextSelection(HashSet<string> targets, string clickedPath)
    {
        bool changed = !SelectedLibraryPaths().SetEquals(targets);
        ListViewItem? clicked = null;
        refreshingLibrary = true;
        try
        {
            foreach (ListViewItem item in libraryTracks.Items)
            {
                if (item.Tag is not LibraryTrack track)
                    continue;
                if (changed)
                    item.Selected = targets.Contains(track.Path);
                if (string.Equals(track.Path, clickedPath, StringComparison.OrdinalIgnoreCase))
                    clicked = item;
            }
            if (clicked is not null)
                clicked.Focused = true;
        }
        finally { refreshingLibrary = false; }

        if (changed)
            _ = ShowTrackDetailsAsync();
        return clicked is not null;
    }
}
