using System.Windows;
using System.Windows.Threading;

namespace Jarvis.Tests;

/// <summary>
/// Un fil STA unique porte les contrôles WPF : xunit exécute ses tests sur des
/// fils du pool (MTA), où aucune fenêtre ne peut être créée. Chaque test envoie
/// donc son corps sur ce fil et attend son résultat ; une exception y est
/// relancée telle quelle.
/// L'application est créée sans jamais être lancée : elle ne sert qu'à fournir
/// les ressources (<c>Ui/Theme.xaml</c>) que les pages cherchent.
/// </summary>
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> Ui = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    public static void Run(Action work) => Ui.Value.Invoke(work);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        Exception? failure = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                var application = new Application
                {
                    // Comme App.xaml : sans cela, la première fenêtre fermée par
                    // un test arrête l'application et tous les suivants échouent
                    // sur « L'objet Application est en cours de fermeture ».
                    ShutdownMode = ShutdownMode.OnExplicitShutdown,
                };
                // Mêmes dictionnaires que App.xaml, dans le même ordre : les
                // jetons de couleur d'abord, les composants ensuite. Sans le
                // premier, FindResource("Ink") lève dans les pages de réglages.
                application.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Jarvis;component/Ui/Theme.Light.xaml", UriKind.Absolute),
                });
                application.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Jarvis;component/Ui/Theme.xaml", UriKind.Absolute),
                });
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                ready.Set();
            }
            if (failure is null)
            {
                Dispatcher.Run();
            }
        })
        {
            IsBackground = true,
            Name = "Réglages (STA)",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        if (failure is not null)
        {
            throw new InvalidOperationException("L'application WPF de test n'a pas pu démarrer.", failure);
        }
        return dispatcher!;
    }
}
