using Robust.Client;
using Robust.Shared;

namespace Content.Client
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            ContentStart.StartLibrary(args, new GameControllerOptions
            {
#if TOOLS // CMU14: a sandboxed engine loads this assembly from memory, next to the copy that is already running,
                // and XAML compiled at runtime then uses the wrong one. Only affects clients started from this project.
                Sandboxing = false,
#endif
                MountOptions = new MountOptions(
                    dirMounts: new List<string> { "../../Content.CMU/Resources" },
                    zipMounts: new List<string>()),
            });
        }
    }
}
