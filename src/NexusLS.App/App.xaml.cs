using System.Windows;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Backup;
using NexusLS.Core.Data;

namespace NexusLS.App;

public partial class App : Application
{
    /// <summary>
    /// Antes de qualquer tela existir: o programa fala pt-BR, independente do "Formato regional"
    /// do Windows. Sem isto, num Windows em inglês os números sairiam com ponto ("2.5 metros").
    /// </summary>
    public App() => CulturaBr.Aplicar();

    /// <summary>Opções do banco compartilhadas pelo app (aponta para %LOCALAPPDATA%\NexusLS\nexus.db).</summary>
    public static DbContextOptions<PdvDbContext> OpcoesBanco { get; } =
        new DbContextOptionsBuilder<PdvDbContext>()
            // Conexão central: espera até 30 s se o banco estiver ocupado e liga as chaves estrangeiras em
            // TODAS as conexões (o PRAGMA foreign_keys vale por conexão; o WAL é aplicado em PreparadorBanco).
            .UseSqlite(CaminhoBanco.StringConexao())
            // Todo produto salvo entra na fila de sincronização na mesma transação (o envio é feito à parte).
            .AddInterceptors(new FilaSincronizacaoInterceptor(() => UsuarioUidAtual))
            .Options;

    /// <summary>Uid do Firebase do usuário logado (nulo enquanto não houver tela de login).</summary>
    public static string? UsuarioUidAtual { get; set; }

    private static ContainerDeServicos? _servicos;

    /// <summary>Os serviços do programa, criados uma vez só (raiz de composição). Quem precisa deles os recebe pelo construtor.</summary>
    public static ContainerDeServicos Servicos => _servicos ??= new ContainerDeServicos(OpcoesBanco);

    /// <summary>Ligado só pelos testes de tela, antes de criar o App.</summary>
    public static bool SemInicializacao { get; set; }

    // Trava de instância única: dois Nexus abertos gravariam no mesmo banco ao mesmo tempo.
    private static Mutex? _instanciaUnica;

    // O "Escritório" no Hub abre este mesmo programa com --gestao. Se o balcão já está aberto, só o avisa.
    private const string NomeDoPedidoDeGestao = @"Local\NexusLS.AbrirGestao";
    private static EventWaitHandle? _pedidoDeGestao;

    /// <summary>Este Nexus foi aberto pelo botão da Gestão.</summary>
    public static bool AbrirNaGestao { get; private set; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processo);

    /// <summary>Se já há um Nexus aberto, pede que ele mostre a Gestão (e venha para a frente).</summary>
    private static bool PedirGestaoAoNexusAberto()
    {
        if (!EventWaitHandle.TryOpenExisting(NomeDoPedidoDeGestao, out var pedido)) return false;
        AllowSetForegroundWindow(-1); // quem acabou de ser clicado entrega a vez para a outra janela
        pedido.Set();
        pedido.Dispose();
        return true;
    }

    /// <summary>Atende os pedidos de Gestão que chegam de fora enquanto o programa está aberto.</summary>
    private void OuvirPedidosDeGestao()
    {
        if (_pedidoDeGestao is null) return;
        ThreadPool.RegisterWaitForSingleObject(_pedidoDeGestao,
            (_, _) => Dispatcher.BeginInvoke(() =>
            {
                // Com o balcão aberto, ele mostra o Escritório; só o Escritório aberto, traz a janela para a frente.
                if (Windows.OfType<NexusLS.App.MainWindow>().FirstOrDefault() is { } balcao) balcao.MostrarGestao();
                else Windows.OfType<Window>().LastOrDefault(w => w.IsVisible)?.Activate();
            }),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// Só um Nexus por usuário do Windows. Espera até 15 s porque, numa atualização, o programa novo abre
    /// enquanto o antigo ainda está terminando de fechar.
    /// </summary>
    private static bool ObterInstanciaUnica()
    {
        _instanciaUnica = new Mutex(false, @"Local\NexusLS.InstanciaUnica");
        try
        {
            return _instanciaUnica.WaitOne(TimeSpan.FromSeconds(15));
        }
        catch (AbandonedMutexException)
        {
            return true; // a instância anterior caiu sem soltar a trava: seguimos normalmente
        }
    }

    /// <summary>
    /// OnStartup roda uma vez quando o programa abre. Migrate() cria o arquivo do banco
    /// se não existir e aplica as migrations pendentes (as "versões" da estrutura das tabelas).
    /// Precisa vir ANTES do base.OnStartup, que é quem abre a janela principal.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        // Nos testes de tela o App existe só para carregar os estilos: não abre o banco real, não pega a trava de
        // instância única (o Nexus pode estar aberto neste computador) e não fecha o Application.
        if (SemInicializacao) return;

        // Antes de qualquer coisa que possa falhar: erros não tratados passam a ir para o log local.
        ConfigurarDiagnostico();
        NexusLS.Core.Diagnostico.RegistroDeLog.Info("Nexus iniciando.");

        AbrirNaGestao = e.Args.Any(a => a.Equals("--gestao", StringComparison.OrdinalIgnoreCase));
        if (AbrirNaGestao && PedirGestaoAoNexusAberto())
        {
            Shutdown();
            return;
        }

        // Com o Escritório aberto sozinho, pedir o balcão faz o próprio programa abri-lo.
        if (!AbrirNaGestao && PedirBalcaoAoEscritorioAberto())
        {
            Shutdown();
            return;
        }

        if (!ObterInstanciaUnica())
        {
            MessageBox.Show("O Nexus já está aberto neste computador. Use a janela que já existe.", "Nexus",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // Criado já aqui: um pedido que chegue antes de a janela aparecer fica guardado.
        _pedidoDeGestao = new EventWaitHandle(false, EventResetMode.AutoReset, NomeDoPedidoDeGestao);

        if (!PrepararBanco()) return; // falhou e o usuário escolheu sair: nada de abrir a janela

        // Cor de destaque da biblioteca WPF-UI (foco dos campos, seleção, abas...) igual ao azul do Nexus.
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(
            System.Windows.Media.Color.FromRgb(0x25, 0x63, 0xEB), Wpf.Ui.Appearance.ApplicationTheme.Light);

        // Tema Claro / Escuro / Automático (segue o Windows): aplica o que está guardado nas preferências deste computador.
        Aparencia.GerenciadorDeTema.Iniciar(NexusLS.Core.Services.RegrasDeTema.Ler(Servicos.Preferencias.Carregar().Tema));

        // Ao entrar em qualquer campo de texto pelo teclado (Tab), seleciona tudo:
        // quem digita por cima não precisa apagar o "0" que já estava lá.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.TextBox),
            UIElement.GotKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler((s, _) => ((System.Windows.Controls.TextBox)s).SelectAll()));

        // O Escritório sozinho pede o PIN na própria abertura dele.
        if (!AbrirNaGestao && !EntrarNoSistema()) { Shutdown(); return; }

        // Depois de uma atualização, o programa antigo e o arquivo baixado ficaram ao lado: apaga os restos.
        try
        {
            if (Environment.ProcessPath is { } exe)
                NexusLS.Core.Atualizacao.AtualizadorService.LimparRestos(exe, NexusLS.Core.Atualizacao.AtualizadorService.PastaPadrao());
        }
        catch (Exception) { /* limpeza é só higiene: nunca impede de abrir */ }

        base.OnStartup(e);
        OuvirPedidosDeGestao();
        if (AbrirNaGestao)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = Dispatcher.BeginInvoke(AbrirSoOEscritorio);
        }
        else
        {
            AbrirBalcao();
            _ = Dispatcher.BeginInvoke(MostrarPrimeiroUsoAsync, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        IniciarBackupAutomatico();
        IniciarRetencao();
    }

    /// <summary>Loja nova (sem nome, produtos nem vendas): pergunta os dados uma vez ao abrir.</summary>
    private async void MostrarPrimeiroUsoAsync()
    {
        try
        {
            if (!await NexusLS.Core.Services.PrimeiroUso.PrecisaAsync(Servicos.FabricaBanco)) return;
            new Views.PrimeiroUsoWindow(Servicos.Configuracao) { Owner = MainWindow }.ShowDialog();
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha nos primeiros passos.", ex);
        }
    }

    /// <summary>
    /// Limpeza diária dos controles de sincronização e dos logs antigos. Roda em segundo plano, depois da
    /// janela abrir, e nunca atrapalha a venda: se falhar, fica registrado e tenta de novo na próxima abertura.
    /// </summary>
    private static void IniciarRetencao()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var resultado = await Servicos.Retencao.AplicarAsync();
                if (resultado.FilaApagada + resultado.LogsApagados > 0)
                    NexusLS.Core.Diagnostico.RegistroDeLog.Info(
                        $"Retenção: {resultado.FilaApagada} item(ns) de fila e {resultado.LogsApagados} log(s) antigo(s) removido(s).");
            }
            catch (Exception ex)
            {
                NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao aplicar a retenção de dados antigos.", ex);
            }
        });
    }

    /// <summary>
    /// Se há funcionários cadastrados, pede o PIN antes de abrir a janela principal. Sem funcionários, abre direto.
    /// Devolve false se a pessoa desistiu (o programa fecha).
    /// </summary>
    private bool EntrarNoSistema()
    {
        try
        {
            var exige = Task.Run(() => Servicos.Funcionarios.ExigeLoginAsync()).GetAwaiter().GetResult();
            Seguranca.Sessao.DefinirLoginAtivo(exige);
            if (!exige) return true;

            // Enquanto só a janela de entrada existe, fechá-la não pode encerrar o programa por conta própria.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var funcionario = Views.LoginWindow.Pedir(Servicos.Funcionarios, null);
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            if (funcionario is null) return false;
            Seguranca.Sessao.Entrar(funcionario);
            return true;
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir a tela de entrada.", ex);
            MessageBox.Show("Não foi possível abrir a tela de entrada: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>
    /// Antes de mudar a estrutura do banco (versão nova do programa), guarda um backup. Se a mudança falhar,
    /// volta o banco para esse backup e avisa. Devolve false se o programa não deve abrir.
    /// </summary>
    private static bool PrepararBanco()
    {
        InfoBackup? seguranca = null;
        try
        {
            // WAL, timeout e chaves estrangeiras precisam existir ANTES de abrir o banco/migrar.
            // É idempotente: pode rodar a cada abertura. Se o SQLite disser que a imagem está corrompida (o que
            // acontece depois de um fechamento abrupto), os diários -wal/-shm são postos de lado em vez de apagados.
            var caminhoDoBanco = CaminhoBanco.Padrao();
            var postosDeLado = PreparadorBanco.AplicarComRecuperacao(caminhoDoBanco);
            if (postosDeLado is not null)
                NexusLS.Core.Diagnostico.RegistroDeLog.Aviso(
                    "Banco aberto após recuperação: diário inválido posto de lado em " + postosDeLado);

            using var db = new PdvDbContext(OpcoesBanco);
            var temDados = db.Database.GetAppliedMigrations().Any();
            if (temDados && db.Database.GetPendingMigrations().Any())
            {
                try
                {
                    // Versão síncrona de propósito: esperar uma tarefa async aqui, na thread da tela, travava o programa
                    // (a continuação da tarefa precisava da própria thread que estava esperando).
                    seguranca = Servicos.Backup.Servico.Fazer(Servicos.Backup.Configuracao.Pasta, MotivoBackup.PreAtualizacao);
                }
                catch (Exception ex)
                {
                    var seguir = MessageBox.Show(
                        "Não foi possível fazer o backup antes de atualizar o banco:" + Environment.NewLine + ex.Message +
                        Environment.NewLine + Environment.NewLine + "Continuar mesmo assim? (Não é recomendado.)", "Nexus",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (seguir != MessageBoxResult.Yes)
                    {
                        Current.Shutdown();
                        return false;
                    }
                }
            }
            db.Database.Migrate();
            return true;
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao preparar/atualizar o banco de dados.", ex);
            var texto = "Não foi possível atualizar o banco de dados:" + Environment.NewLine + ex.Message;
            if (seguranca is not null)
            {
                try
                {
                    Servicos.Backup.Servico.Restaurar(seguranca.Caminho, Servicos.Backup.Configuracao.Pasta);
                    texto += Environment.NewLine + Environment.NewLine + "Seus dados foram devolvidos ao estado de antes da atualização.";
                }
                catch (Exception ex2)
                {
                    texto += Environment.NewLine + Environment.NewLine + "Não foi possível devolver o backup sozinho: " + ex2.Message +
                             Environment.NewLine + "O backup está em: " + seguranca.Caminho;
                }
            }
            MessageBox.Show(texto, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
            Current.Shutdown();
            return false;
        }
    }

    private static bool _avisouFalhaBackup;

    /// <summary>Faz o backup automático ao abrir (se já passou o intervalo) e confere de novo a cada 15 minutos.</summary>
    private void IniciarBackupAutomatico()
    {
        _ = VerificarBackupAutomaticoAsync();
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        relogio.Tick += async (_, _) => await VerificarBackupAutomaticoAsync();
        relogio.Start();
    }

    /// <summary>Cópia fora do computador: se o Drive está conectado, manda o backup automático recém-feito. Falha aqui nunca atrapalha a venda.</summary>
    private static async Task EnviarAoDriveSeConfiguradoAsync(NexusLS.Core.Backup.InfoBackup? feito)
    {
        try
        {
            if (feito is null || !Servicos.Backup.Configuracao.EnviarAoDrive || !Servicos.Google.Configuracao.Conectado) return;
            await Servicos.Google.EnviarBackupAsync(feito.Caminho);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Backup feito, mas o envio ao Google Drive falhou.", ex);
        }
    }

    private static async Task VerificarBackupAutomaticoAsync()
    {
        try
        {
            var feito = await Servicos.Backup.FazerSeEstiverNaHoraAsync();
            await EnviarAoDriveSeConfiguradoAsync(feito);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha no backup automático.", ex);
            // Erro de backup nunca fica em silêncio; avisa uma vez por sessão para não atrapalhar a venda.
            if (_avisouFalhaBackup) return;
            _avisouFalhaBackup = true;
            MessageBox.Show("O backup automático falhou:" + Environment.NewLine + ex.Message +
                            Environment.NewLine + Environment.NewLine + "Verifique a pasta de backup em Configurações.", "Nexus",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
