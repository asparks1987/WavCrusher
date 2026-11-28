namespace WavCrusher.WinForms;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
        if (args.Length != 0 && args[0].Equals("--float-preview", StringComparison.OrdinalIgnoreCase))
        {
            System.Windows.Forms.Application.Run(new IndexedFloatPreviewForm(args.Length > 1 ? args[1] : null));
            return;
        }
        if (args.Length == 1 && Path.GetExtension(args[0]).Equals(".wfblab", StringComparison.OrdinalIgnoreCase))
        {
            System.Windows.Forms.Application.Run(new IndexedFloatPreviewForm(args[0]));
            return;
        }
        System.Windows.Forms.Application.Run(new Form1());
    }
}
