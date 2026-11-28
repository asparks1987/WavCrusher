using System.Diagnostics;
using WavCrusher.WinForms.Playback;

namespace WavCrusher.WinForms;

public partial class Form1
{
    private static readonly string LibraryInboxPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WavCrusher", "AutomaticallyAddToWavCrusher");

    private bool inboxScanRunning;
    private HashSet<string> unavailableLibraryPaths = new(StringComparer.OrdinalIgnoreCase);

    private void StartLibraryInbox()
    {
        var timer = new System.Windows.Forms.Timer(components!) { Interval = 4000 };
        timer.Tick += async (_, _) => await ScanLibraryInboxAsync();
        Shown += async (_, _) =>
        {
            timer.Start();
            await ScanLibraryInboxAsync();
        };
    }

    private void OpenLibraryInbox()
    {
        try
        {
            EnsureLibraryInbox();
            using var explorer = Process.Start(new ProcessStartInfo(LibraryInboxPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (IsPlayerError(ex))
        {
            libraryStatus.Text = $"Could not open the auto-add folder: {ex.Message}";
        }
    }

    private async Task ScanLibraryInboxAsync()
    {
        if (inboxScanRunning || _operationCancellation is not null || !libraryWritable || IsDisposed || Disposing)
            return;

        inboxScanRunning = true;
        try
        {
            var paths = musicLibrary.Tracks.Select(t => t.Path).ToArray();
            var known = paths.Concat(musicLibrary.IgnoredInboxPaths).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var (missing, discovered, inboxIssue) = await Task.Run(() =>
            {
                var missingPaths = paths.Where(path => !File.Exists(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                try { return (missingPaths, ReadLibraryInbox(known), (string?)null); }
                catch (Exception ex) when (IsPlayerError(ex)) { return (missingPaths, new List<LibraryTrack>(), ex.Message); }
            });
            if (_operationCancellation is not null || IsDisposed || Disposing)
                return;

            known = musicLibrary.Tracks.Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            missing.IntersectWith(known);
            bool availabilityChanged = !unavailableLibraryPaths.SetEquals(missing);
            unavailableLibraryPaths = missing;
            known.UnionWith(musicLibrary.IgnoredInboxPaths);
            var added = discovered.Where(t => known.Add(t.Path)).ToArray();

            if (availabilityChanged || added.Length != 0)
            {
                musicLibrary.Tracks.AddRange(added);
                RefreshLibrary();
                libraryStatus.Text = added.Length != 0
                    ? FormattableString.CurrentCulture($"Auto-added {added.Length:N0} WAV track(s). Missing: {missing.Count:N0}.")
                    : FormattableString.CurrentCulture($"Library availability updated. Missing: {missing.Count:N0}.");
                if (added.Length != 0)
                    SaveMusicLibrary();
            }
            if (inboxIssue is not null)
                libraryStatus.Text = $"Could not scan the auto-add folder: {inboxIssue}";
        }
        catch (Exception ex) when (IsPlayerError(ex))
        {
            if (!IsDisposed && !Disposing)
                libraryStatus.Text = $"Could not scan the auto-add folder: {ex.Message}";
        }
        finally
        {
            inboxScanRunning = false;
        }
    }

    private bool IsLibraryTrackAvailable(LibraryTrack track) => !unavailableLibraryPaths.Contains(track.Path);

    private static void EnsureLibraryInbox()
    {
        var directory = Directory.CreateDirectory(LibraryInboxPath);
        for (DirectoryInfo? current = directory; current is not null; current = current.Parent)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The auto-add folder must not be reached through a link or junction.");
        }
    }

    private static List<LibraryTrack> ReadLibraryInbox(HashSet<string> known)
    {
        EnsureLibraryInbox();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive
        };
        var discovered = new List<LibraryTrack>();
        Span<byte> header = stackalloc byte[12];
        foreach (var path in Directory.EnumerateFiles(LibraryInboxPath, "*.wav", options))
        {
            if (!IsExtension(path, ".wav") || !known.Add(path))
                continue;
            try
            {
                using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length < header.Length)
                    continue;
                file.ReadExactly(header);
                if (header[8..].SequenceEqual("WAVE"u8) &&
                    (header[..4].SequenceEqual("RIFF"u8) || header[..4].SequenceEqual("RF64"u8)))
                    discovered.Add(LibraryTrack.Import(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A copy may still be in progress. Try again on the next scan.
            }
        }
        return discovered;
    }

    private static bool IsLibraryInboxPath(string path) => path.StartsWith(
        LibraryInboxPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
