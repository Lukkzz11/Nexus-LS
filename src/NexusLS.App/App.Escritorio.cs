using System.Windows;
using NexusLS.App.ViewModels;

namespace NexusLS.App;

/// <summary>
/// O Escritório aberto sozinho (botão do Hub com o balcão fechado): é o mesmo programa e o mesmo banco, mas só a
/// janela do Escritório aparece. Fechou, o programa termina. Se durante isso pedirem o balcão, ele abre no lugar.
/// </summary>
public partial class App
{
    // Só existe enquanto o programa está aberto apenas com o Escritório.
    private const string NomeDoPedidoDeBalcao = @"Local\NexusLS.AbrirBalcao";
    private EventWaitHandle? _pedidoDeBalcao;
    private bool _querBalcao;

    /// <summary>Há um Escritório aberto sozinho: pede que ele dê lugar ao balcão.</summary>
    private static bool PedirBalcaoAoEscritorioAberto()
    {
        if (!EventWaitHandle.TryOpenExisting(NomeDoPedidoDeBalcao, out var pedido)) return false;
        AllowSetForegroundWindow(-1);
        pedido.Set();
        pedido.Dispose();
        return true;
    }

    private async void AbrirSoOEscritorio()
    {
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        RegisteredWaitHandle? espera = null;
        try
        {
            _pedidoDeBalcao = new EventWaitHandle(false, EventResetMode.AutoReset, NomeDoPedidoDeBalcao);
            espera = ThreadPool.RegisterWaitForSingleObject(_pedidoDeBalcao, (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _querBalcao = true;
                FecharEscritorio();
            }), null, Timeout.Infinite, executeOnlyOnce: true);

            Seguranca.Sessao.DefinirLoginAtivo(await Task.Run(() => Servicos.Funcionarios.ExigeLoginAsync()));

            var vm = new MainViewModel(Servicos);
            vm.AtualizarLicenca();
            vm.AoDetectarLicencaInvalidaNaNuvem = mensagem => Dispatcher.Invoke(() =>
            {
                MessageBox.Show($"Atenção: {mensagem}\n\nAbra o Nexus Hub para regularizar a licença.", "Licença Nexus LS",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                _querBalcao = false;
                FecharEscritorio();
            });

            // Parado além do tempo configurado: o Escritório fecha sozinho, como quando está sobre o balcão.
            var ultimaAtividade = DateTime.Now;
            System.Windows.Input.InputManager.Current.PreProcessInput += (_, e) =>
            {
                if (e.StagingItem.Input is System.Windows.Input.MouseEventArgs or System.Windows.Input.KeyboardEventArgs)
                    ultimaAtividade = DateTime.Now;
            };
            relogio.Tick += (_, _) =>
            {
                if (Seguranca.Sessao.LoginAtivo &&
                    NexusLS.Core.Seguranca.RegrasSeguranca.Ocioso(ultimaAtividade, DateTime.Now, Servicos.Seguranca.Carregar().MinutosInatividade))
                    FecharEscritorio();
            };
            relogio.Start();

            _ = Dispatcher.BeginInvoke(async () => await vm.VerificarLicencaNuvemAsync(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Views.GestaoWindow.Abrir(Servicos, null, ItemMenu.Agenda, vm.Zoom, z => vm.Zoom = z, () => vm.LicencaTexto);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir o Escritório.", ex);
            MessageBox.Show("Não foi possível abrir o Escritório: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            relogio.Stop();
            espera?.Unregister(null);
            _pedidoDeBalcao?.Dispose();
            _pedidoDeBalcao = null;
        }

        if (!_querBalcao) { Shutdown(); return; }

        // O balcão pede o PIN de quem vai vender, como numa abertura normal.
        AbrirNaGestao = false;
        Seguranca.Sessao.Sair();
        if (!EntrarNoSistema()) { Shutdown(); return; }
        AbrirBalcao();
    }

    private void AbrirBalcao()
    {
        var janela = new MainWindow();
        MainWindow = janela;
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        janela.Show();
    }

    private void FecharEscritorio()
    {
        foreach (var janela in Windows.OfType<Views.GestaoWindow>().ToList()) janela.Close();
    }
}
