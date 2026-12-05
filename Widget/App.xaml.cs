using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Background;
using Windows.ApplicationModel.AppService;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameShelf.Widget
{
    sealed partial class App : Application
    {
        /// <summary>Il widget Game Bar attivo (null se l'app è aperta come finestra normale).</summary>
        public static XboxGameBarWidget Widget { get; private set; }
        /// <summary>Vista (finestra/thread) del widget: la finestra desktop ha un thread diverso e non deve toccare l'oggetto Widget.</summary>
        public static Windows.ApplicationModel.Core.CoreApplicationView WidgetView { get; private set; }

        public App()
        {
            InitializeComponent();
        }

        // Avvio da menu Start: stessa pagina, in una finestra normale.
        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            if (Window.Current.Content == null)
            {
                var frame = new Frame();
                frame.Navigate(typeof(MainPage));
                Window.Current.Content = frame;
            }
            Window.Current.Activate();
        }

        // Attivazione come widget: protocollo ms-gamebarwidget.
        protected override void OnActivated(IActivatedEventArgs args)
        {
            XboxGameBarWidgetActivatedEventArgs widgetArgs = null;
            if (args.Kind == ActivationKind.Protocol)
            {
                var protocol = args as IProtocolActivatedEventArgs;
                if (protocol != null && protocol.Uri.Scheme == "ms-gamebarwidget")
                    widgetArgs = args as XboxGameBarWidgetActivatedEventArgs;
            }

            if (widgetArgs != null && widgetArgs.IsLaunchActivation)
            {
                var frame = new Frame();
                Window.Current.Content = frame;
                Widget = new XboxGameBarWidget(widgetArgs, Window.Current.CoreWindow, frame);
                WidgetView = Windows.ApplicationModel.Core.CoreApplication.GetCurrentView();
                try
                {
                    Widget.MinWindowSize = new Windows.Foundation.Size(MainPage.MinWinW, MainPage.MinWinH);
                    Widget.MaxWindowSize = new Windows.Foundation.Size(MainPage.MaxWinW, MainPage.MaxWinH);
                }
                catch { } // limiti non accettati: restano quelli del manifest
                Window.Current.Closed += (s, e) => { Widget = null; WidgetView = null; };
                frame.NavigationFailed += (s2, e2) =>
                    frame.Content = new TextBlock { Text = "GameShelf: errore di avvio\n" + e2.Exception, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), FontSize = 11 };
                try { frame.Navigate(typeof(MainPage)); }
                catch (System.Exception ex)
                {
                    // Invece di una finestra vuota, mostro l'errore
                    frame.Content = new TextBlock { Text = "GameShelf: errore di avvio\n" + ex, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), FontSize = 11 };
                }
                Window.Current.Activate();
            }
        }

        // Il helper full-trust si collega qui.
        protected override void OnBackgroundActivated(BackgroundActivatedEventArgs args)
        {
            base.OnBackgroundActivated(args);
            var details = args.TaskInstance.TriggerDetails as AppServiceTriggerDetails;
            if (details != null && details.Name == "GameShelf.Bridge")
                HelperBridge.Accept(args.TaskInstance, details);
        }
    }
}
