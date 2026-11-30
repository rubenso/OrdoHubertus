using OrdoHuberti.Services;

namespace OrdoHuberti
{
    public partial class App : Application
    {
        private readonly SyncCoordinator _sync;

        public App(SyncCoordinator sync)
        {
            InitializeComponent();
            _sync = sync;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new MainPage()) { Title = "OrdoHuberti" };
            // Po návratu do aplikace se data hned srovnají se serverem.
            window.Resumed += (_, _) => _ = _sync.SyncIfSignedInAsync();
            return window;
        }
    }
}
