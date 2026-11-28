using System.Globalization;
using System.Runtime.InteropServices;
using WavCrusher.WavPack.IndexedFloat;

namespace WavCrusher.WinForms;

internal sealed class IndexedFloatPreviewForm : Form
{
    private const int SliderRange = 1000;
    private readonly (string WavPackPath, string WvUnpackPath) tools = WavPackToolLocator.Locate();
    private readonly TextBox fileBox = new() { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Current archive" };
    private readonly Label info = new() { AutoSize = true, Text = "Open an indexed archive or compress a stereo float WAV." };
    private readonly Label clock = new() { AutoSize = true, Text = "0:00 / 0:00" };
    private readonly Label status = new() { AutoSize = true, Text = "Ready" };
    private readonly TrackBar timeline = new()
    {
        Dock = DockStyle.Fill, AutoSize = false, Height = 32, Maximum = SliderRange,
        TickStyle = TickStyle.None, AccessibleName = "Playback position"
    };
    private readonly ProgressBar pending = new() { Dock = DockStyle.Fill, Height = 8, Style = ProgressBarStyle.Marquee };
    private readonly Button open = MakeButton("Open archive...");
    private readonly Button encode = MakeButton("Compress WAV...");
    private readonly Button play = MakeButton("Play");
    private readonly Button stop = MakeButton("Stop");
    private readonly Button cancel = MakeButton("Cancel encoding");
    private CancellationTokenSource? operation;
    private string? path;
    private int rate;
    private long frames, position;
    private bool playing, rewind, closeWhenIdle;

    public IndexedFloatPreviewForm(string? initialPath)
    {
        Text = "WavCrusher - Indexed Float Preview";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(680, 292);
        MinimumSize = new Size(570, 305);
        ShowIcon = false;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 14, 18, 12),
            ColumnCount = 1, RowCount = 8
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var title = new Label { Text = "Indexed float preview", AutoSize = true };
        title.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
        var controls = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
        controls.Controls.AddRange([open, encode, play, stop, cancel]);
        layout.Controls.Add(title);
        layout.Controls.Add(info);
        layout.Controls.Add(fileBox);
        layout.Controls.Add(controls);
        layout.Controls.Add(timeline);
        layout.Controls.Add(clock);
        layout.Controls.Add(pending);
        layout.Controls.Add(status);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 13));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        open.Click += (_, _) => ChooseArchive();
        encode.Click += async (_, _) => await CompressAsync();
        play.Click += async (_, _) =>
        {
            if (playing) operation?.Cancel();
            else await PlayAsync();
        };
        stop.Click += (_, _) =>
        {
            if (playing) { rewind = true; operation?.Cancel(); }
            else { ShowPosition(0); status.Text = "Stopped"; }
        };
        cancel.Click += (_, _) => operation?.Cancel();
        timeline.Scroll += (_, _) =>
        {
            if (operation is null && frames > 0)
                ShowPosition(Math.Min(frames - 1, frames * timeline.Value / SliderRange));
        };
        Shown += (_, _) =>
        {
            if (initialPath is not null) OpenArchive(initialPath, "Archive ready");
        };
        RefreshButtons();
    }

    private void ChooseArchive()
    {
        using var choose = new OpenFileDialog
        {
            Filter = "Indexed float preview (*.wfblab)|*.wfblab",
            Title = "Open an indexed float archive"
        };
        if (choose.ShowDialog(this) == DialogResult.OK) OpenArchive(choose.FileName, "Archive ready");
    }

    private void OpenArchive(string filename, string message)
    {
        try
        {
            using var reader = IndexedFloatReader.Open(filename, tools.WvUnpackPath);
            path = Path.GetFullPath(filename);
            rate = reader.SampleRate;
            frames = reader.TotalFrames;
            fileBox.Text = path;
            info.Text = FormattableString.CurrentCulture($"Stereo float32 | {rate / 1000.0:0.##} kHz | WFB2 preview");
            ShowPosition(0);
            status.Text = message;
            RefreshButtons();
        }
        catch (Exception e) when (IsPreviewError(e))
        {
            ShowError("Could not open the archive", e);
        }
    }

    private async Task CompressAsync()
    {
        if (operation is not null) return;
        using var source = new OpenFileDialog
        {
            Filter = "WAV file (*.wav)|*.wav",
            Title = "Choose a stereo 32-bit float WAV"
        };
        if (source.ShowDialog(this) != DialogResult.OK) return;
        using var destination = new SaveFileDialog
        {
            Filter = "Indexed float preview (*.wfblab)|*.wfblab",
            DefaultExt = "wfblab", AddExtension = true, OverwritePrompt = false,
            FileName = Path.GetFileNameWithoutExtension(source.FileName) + ".wfblab",
            Title = "Save the verified indexed archive"
        };
        if (destination.ShowDialog(this) != DialogResult.OK) return;

        using var current = new CancellationTokenSource();
        operation = current;
        RefreshButtons();
        status.Text = "Preparing the verified archive...";
        var progress = new Progress<string>(message =>
        {
            if (operation == current) status.Text = message;
        });
        try
        {
            var codec = new IndexedFloatEncoder(tools.WavPackPath, tools.WvUnpackPath);
            var result = await codec.EncodeAsync(source.FileName, destination.FileName, progress, current.Token);
            double saved = 1 - (double)result.ArchiveBytes / result.OriginalBytes;
            OpenArchive(result.ArchivePath,
                FormattableString.CurrentCulture($"Verified: {saved:P2} smaller, original WAV kept."));
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested)
        {
            status.Text = "Encoding canceled.";
        }
        catch (Exception e) when (IsPreviewError(e))
        {
            ShowError("Could not encode the preview", e);
        }
        finally { EndOperation(); }
    }

    private async Task PlayAsync()
    {
        if (operation is not null || path is null) return;
        if (position == frames) ShowPosition(0);
        using var current = new CancellationTokenSource();
        operation = current;
        rewind = false;
        playing = true;
        RefreshButtons();
        status.Text = "Buffering...";
        var progress = new Progress<long>(frame =>
        {
            if (operation != current) return;
            ShowPosition(frame);
            status.Text = "Playing indexed audio";
        });
        try
        {
            _ = await IndexedFloatPreviewAudio.PlayAsync(path, tools.WvUnpackPath, position, progress, current.Token);
            ShowPosition(frames);
            status.Text = "Playback finished";
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested)
        {
            if (rewind) ShowPosition(0);
            status.Text = rewind ? "Stopped" : "Paused";
        }
        catch (Exception e) when (IsPreviewError(e))
        {
            ShowError("Could not play the archive", e);
        }
        finally { EndOperation(); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (operation is not null)
        {
            closeWhenIdle = true;
            operation.Cancel();
            e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    private void EndOperation()
    {
        operation = null;
        playing = false;
        RefreshButtons();
        if (closeWhenIdle) Close();
    }

    private void ShowPosition(long frame)
    {
        position = Math.Clamp(frame, 0, frames);
        timeline.Value = frames == 0 ? 0 : (int)(position * SliderRange / frames);
        clock.Text = Time(position, rate) + " / " + Time(frames, rate);
    }

    private void RefreshButtons()
    {
        bool idle = operation is null, hasArchive = path is not null;
        open.Enabled = encode.Enabled = idle;
        timeline.Enabled = idle && hasArchive;
        play.Enabled = hasArchive && (idle || playing);
        play.Text = playing ? "Pause" : "Play";
        stop.Enabled = hasArchive && (idle || playing);
        cancel.Visible = !idle && !playing;
        pending.Visible = !idle && !playing;
    }

    private void ShowError(string message, Exception error)
    {
        status.Text = message;
        if (!closeWhenIdle) MessageBox.Show(this, error.GetBaseException().Message, message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static bool IsPreviewError(Exception e) => e.GetBaseException() is IOException or InvalidDataException or
        ArgumentException or InvalidOperationException or UnauthorizedAccessException or TimeoutException or COMException or
        System.ComponentModel.Win32Exception;

    private static string Time(long frame, int rate) =>
        TimeSpan.FromSeconds(rate == 0 ? 0 : frame / rate).ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(76, 30) };
}
