using NexusLS.Core.Diagnostico;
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
    private static NexusLS.Core.Diagnostico.InstanciaUnica? _instanciaUnica;

    /// <summary>Verdadeiro enquanto o Nexus fecha para o programa novo abrir: nada (como a trava do caixa) pode segurar o fechamento.</summary>
    public static bool SaindoParaAtualizar { get; private set; }

    /// <summary>
    /// Prepara a saída da atualização: libera a vez de "instância única" (o programa novo entra na hora, sem esperar) e
    /// marca que o fechamento não pode ser barrado. Se por algum motivo o programa ainda estiver vivo depois de 12 s,
    /// encerra à força: melhor fechar do que deixar o antigo aberto parecendo que a atualização não fez nada.
    /// </summary>
    /// <summary>Nome do sinal que o Nexus Hub manda quando precisa fechar o Nexus para atualizar (o fechamento normal pode ser barrado pelo caixa aberto).</summary>
    public const string SinalFecharParaAtualizar = @"Local\NexusLS.FecharParaAtualizar";
    private static EventWaitHandle? _pedidoDeFechar;

    private void EscutarPedidoDeFechar()
    {
        try
        {
            _pedidoDeFechar = new EventWaitHandle(false, EventResetMode.AutoReset, SinalFecharParaAtualizar);
            ThreadPool.RegisterWaitForSingleObject(_pedidoDeFechar, (_, _) => Dispatcher.BeginInvoke(() =>
            {
                PrepararSaidaParaAtualizar();
                Shutdown();
            }), null, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch (Exception erro) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("escutar o pedido de fechar para atualizar", erro); }
    }

    public static void PrepararSaidaParaAtualizar()
    {
        SaindoParaAtualizar = true;
        try { _instanciaUnica?.Dispose(); _instanciaUnica = null; } catch (Exception) { }
        var vigia = new System.Threading.Timer(_ => Environment.Exit(0), null, TimeSpan.FromSeconds(12), Timeout.InfiniteTimeSpan);
        GC.KeepAlive(vigia);
    }

    /// <summary>
    /// Só um Nexus por usuário do Windows: abrir de novo traz o que já está aberto para a frente.
    /// Espera até 15 s porque, numa atualização, o programa novo abre enquanto o antigo ainda está terminando de fechar.
    /// </summary>
    private bool ObterInstanciaUnica()
    {
        // A simulação tem a sua própria vez: pode abrir ao lado do Nexus de verdade.
        _instanciaUnica = EmSimulacao
            ? NexusLS.Core.Diagnostico.InstanciaUnica.Assumir("NexusLS.Simulacao", TimeSpan.FromSeconds(3), @"Local\NexusLS.Simulacao")
            : NexusLS.Core.Diagnostico.InstanciaUnica.Assumir("NexusLS", TimeSpan.FromSeconds(15), NomeDoBalcao);
        if (!EmSimulacao) EscutarPedidoDeFechar();
        _instanciaUnica?.AoSerChamado(() => Dispatcher.BeginInvoke(() =>
        {
            if (Windows.OfType<Window>().LastOrDefault(w => w.IsVisible) is not { } janela) return;
            janela.Activate();
            NexusLS.Core.Diagnostico.InstanciaUnica.TrazerParaFrente(new System.Windows.Interop.WindowInteropHelper(janela).Handle);
        }));
        return _instanciaUnica is not null;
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

        NexusLS.App.Aparencia.EnterAvanca.Registrar();
        NexusLS.App.Views.BolinhasDoCampo.LigarEmTodos(); // bolinhas animadas em todo campo de PIN e senha (8.9)

        // Modo Simulação (8.11): trabalha numa cópia temporária dos dados. Tem de vir antes de qualquer coisa que abra o banco ou os arquivos.
        if (PediuSimulacao(e.Args.Concat(Environment.GetCommandLineArgs().Skip(1))) && !PediuGestao(e.Args))
        {
            try
            {
                _raizSimulacao = NexusLS.Core.Simulacao.PreparadorDeSimulacao.Preparar();
                NexusLS.Core.Data.PastasDoUsuario.RaizSubstituta = _raizSimulacao;
                EmSimulacao = true;
                ViewModels.ConfiguracoesViewModel.EmSimulacao = true;
            }
            catch (Exception ex)
            {
                CaixaDeMensagem.Mostrar("Não foi possível preparar a simulação: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
        }

        // Antes de qualquer coisa que possa falhar: erros não tratados passam a ir para o log local.
        ConfigurarDiagnostico();

        // Conferência visual sem abrir janela: desenha a abertura e a tela de entrada em PNG e sai.
        if (CapturarVisual(e.Args)) { Shutdown(0); return; }

        // A Gestão é um app à parte (mesmo arquivo, processo próprio): abre junto com o balcão ou sozinha.
        EhGestao = PediuGestao(e.Args.Concat(Environment.GetCommandLineArgs().Skip(1)));
        NexusLS.Core.Diagnostico.RegistroDeLog.Info(EhGestao ? "Nexus Gestão iniciando." : "Nexus iniciando.");
        if (EhGestao)
        {
            if (!ReservarGestao()) { Shutdown(); return; } // já está aberta: só vem para a frente
        }
        else if (!ObterInstanciaUnica())
        {
            Shutdown(); // já está aberto: a janela que existe veio para a frente
            return;
        }

        ViewModels.ConfiguracoesViewModel.OutraParteAberta = OutraParte;

        if (!PrepararBanco()) return; // falhou e o usuário escolheu sair: nada de abrir a janela

        // Cor de destaque da biblioteca WPF-UI (foco dos campos, seleção, abas...) igual ao azul do Nexus.
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(
            System.Windows.Media.Color.FromRgb(0x00, 0x67, 0xB8), Wpf.Ui.Appearance.ApplicationTheme.Light);

        // Tema Claro / Escuro / Automático (segue o Windows): aplica o que está guardado nas preferências deste computador.
        Aparencia.GerenciadorDeTema.Iniciar(NexusLS.Core.Services.RegrasDeTema.Ler(Servicos.Preferencias.Carregar().Tema), Servicos.Preferencias.Carregar().Cores);

        // Modo leve: Automático olha o computador (vídeo, memória, núcleos); a pessoa pode fixar Leve ou Completo nas Configurações.
        Aparencia.GerenciadorDeDesempenho.Aplicar(NexusLS.Core.Services.RegrasDeDesempenho.Ler(Servicos.Preferencias.Carregar().Desempenho));

        // O Nexus Hub também pode trocar o desempenho (mesmo arquivo de preferências): o modo novo vale na hora.
        Aparencia.GerenciadorDeDesempenho.Vigiar(NexusLS.Core.Services.PreferenciasStore.CaminhoPadrao(),
            () => NexusLS.Core.Services.RegrasDeDesempenho.Ler(Servicos.Preferencias.Carregar().Desempenho));

        // Ao entrar em qualquer campo de texto pelo teclado (Tab), seleciona tudo:
        // quem digita por cima não precisa apagar o "0" que já estava lá.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.TextBox),
            UIElement.GotKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler((s, _) => ((System.Windows.Controls.TextBox)s).SelectAll()));

        // Abertura animada do balcão (clique pula), antes de pedir o PIN.
        if (!EhGestao && Views.AberturaPdv.DeveMostrar(e.Args)) MostrarAbertura();

        // A Gestão pede o PIN na própria abertura dela.
        if (!EhGestao && !EntrarNoSistema()) { Shutdown(); return; }

        // Depois de uma atualização, o programa antigo e o arquivo baixado ficaram ao lado: apaga os restos.
        try
        {
            if (!EmSimulacao && Environment.ProcessPath is { } exe)
                NexusLS.Core.Atualizacao.AtualizadorService.LimparRestos(exe, NexusLS.Core.Atualizacao.AtualizadorService.PastaPadrao());
        }
        catch (Exception erro) { /* limpeza é só higiene: nunca impede de abrir */ RegistroDeLog.Falha("limpar restos da atualização", erro); }

        NexusLS.App.Aparencia.Movimentos.LigarLeitorDeCodigo(); // flash verde quando o leitor de código lê (8.3)
        NexusLS.App.Aparencia.Movimentos.LigarJanelasDeDialogo(); // diálogos entram crescendo e o fundo escurece (8.3)
        NexusLS.App.Aparencia.Detalhes.LigarBotoes(); // apertar encolhe e o foco do teclado ganha anel (8.7)
        NexusLS.App.Aparencia.Detalhes.LigarConfirmacoes(); // "Salvar" vira "✓ Salvo" e "Copiar" vira "✓ Copiado" (8.7)
        NexusLS.App.Aparencia.Detalhes.LigarMenusEDicas(); // menus crescem do botão e as dicas entram com fade (8.7)
        NexusLS.App.Aparencia.Detalhes.LigarTabelas(); // sombra no cabeçalho ao rolar, seta que gira, fade ao filtrar (8.7)
        global::NexusLS.Aparencia.AjusteDeTela.Ligar(); // tela se ajusta ao monitor (8.32)
        base.OnStartup(e);
        if (EhGestao)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = Dispatcher.BeginInvoke(AbrirAGestao);
            // Com o balcão aberto, o backup e a limpeza já são dele.
            if (BalcaoAberto()) return;
        }
        else
        {
            AbrirBalcao();
            _ = Dispatcher.BeginInvoke(MostrarPrimeiroUsoAsync, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        if (EmSimulacao) return; // simulação: sem backup automático nem limpeza do banco
        IniciarBackupAutomatico();
        IniciarRetencao();
        IniciarConexaoPelaLicenca();
    }

    /// <summary>
    /// 8.24: o Firebase da loja vem guardado na licença (cifrado). Ao abrir, e depois a cada 30 minutos, o Nexus confere se este
    /// computador está conectado e, se não estiver, se conecta sozinho com o que o License Manager gravou na licença.
    /// </summary>
    private void IniciarConexaoPelaLicenca()
    {
        var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        async Task Conferir()
        {
            try
            {
                var arquivo = System.IO.Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "licenca-nuvem.json");
                if (!System.IO.File.Exists(arquivo)) return;
                var licenca = System.Text.Json.JsonSerializer.Deserialize<NexusLS.Core.Licenciamento.LicencaNuvemSalva>(System.IO.File.ReadAllText(arquivo));
                if (string.IsNullOrWhiteSpace(licenca?.Chave)) return;
                await NexusLS.Core.Licenciamento.ConexaoDaLicenca.AplicarAsync(http, licenca.Chave, Servicos.Firebase);
            }
            catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("conferir o Firebase pela licença", ex); }
        }
        _ = Task.Run(Conferir);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        timer.Tick += (_, _) => _ = Task.Run(Conferir);
        timer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);
        _servicos?.EncerrarCelular();
        // Fim da simulação: tudo o que foi feito nela é descartado.
        if (EmSimulacao) NexusLS.Core.Simulacao.PreparadorDeSimulacao.Limpar(_raizSimulacao);
    }

    /// <summary>Mostra a abertura animada. Se der qualquer problema, só registra e segue abrindo o programa.</summary>
    private void MostrarAbertura()
    {
        var modo = ShutdownMode;
        try
        {
            // Enquanto só a abertura existe, fechá-la não pode encerrar o programa.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Views.AberturaPdv.Mostrar();
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao mostrar a abertura.", ex);
        }
        finally
        {
            ShutdownMode = modo;
        }
    }

    /// <summary>--capturar-abertura [pasta]: salva os quadros da abertura e a tela de entrada em PNG.</summary>
    private static bool CapturarVisual(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--capturar-abertura", StringComparison.OrdinalIgnoreCase));
        if (i < 0) return false;
        try
        {
            var pasta = i < args.Length - 1 ? args[i + 1] : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NexusAbertura");
            Views.AberturaPdv.SalvarQuadros(pasta);
            Views.LoginWindow.SalvarPrint(System.IO.Path.Combine(pasta, "entrada.png"));
            Views.LoginWindow.SalvarPrint(System.IO.Path.Combine(pasta, "entrada-recuperar.png"), recuperacao: true);
            Views.LoginWindow.SalvarPrint(System.IO.Path.Combine(pasta, "entrada-gestao.png"), gestao: true);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao gerar os quadros da abertura.", ex);
        }
        return true;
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
            // "Ao entrar, abrir = Nexus Etiquetas": abre o aplicativo de etiquetas e nem mostra a janela principal.
            if (Seguranca.EntradaDoFuncionario.AbrirEtiquetasDireto(funcionario)) return false;
            return true;
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir a tela de entrada.", ex);
            CaixaDeMensagem.Mostrar("Não foi possível abrir a tela de entrada: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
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

            ConferirSaudeNaAbertura(caminhoDoBanco);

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
                    var seguir = CaixaDeMensagem.Mostrar(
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
            CaixaDeMensagem.Mostrar(texto, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
            Current.Shutdown();
            return false;
        }
    }

    private static bool _avisouFalhaBackup;
    private static bool _avisouBancoComDefeito;

    /// <summary>
    /// Ao abrir: se o banco está com defeito (páginas trocadas, tabelas sumidas), oferece restaurar o último backup bom.
    /// O banco com defeito fica guardado ao lado. Nunca impede o programa de abrir.
    /// </summary>
    private static void ConferirSaudeNaAbertura(string caminhoDoBanco)
    {
        var (ok, detalhe) = NexusLS.Core.Backup.BackupService.ConferirRapido(caminhoDoBanco);
        if (ok) return;
        NexusLS.Core.Diagnostico.RegistroDeLog.Aviso("Banco com defeito ao abrir: " + detalhe);
        try
        {
            var pasta = Servicos.Backup.Configuracao.Pasta;
            var bom = Servicos.Backup.Servico.UltimoBackupBom(pasta);
            if (bom is null)
            {
                CaixaDeMensagem.Mostrar("O banco de dados deste computador está com defeito e não achei backup bom para restaurar." +
                    Environment.NewLine + Environment.NewLine + "Detalhe: " + detalhe, "Nexus", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var resposta = CaixaDeMensagem.Mostrar(
                "O banco de dados deste computador está com defeito." + Environment.NewLine + Environment.NewLine +
                $"O último backup bom é de {bom.Data:dd/MM/yyyy 'às' HH:mm}. Restaurar agora?" + Environment.NewLine +
                "O banco com defeito fica guardado ao lado; nada é apagado." + Environment.NewLine + Environment.NewLine +
                "Detalhe: " + detalhe, "Nexus", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (resposta != MessageBoxResult.Yes) return;
            Servicos.Backup.Servico.Restaurar(bom.Caminho, pasta);
            CaixaDeMensagem.Mostrar($"Banco restaurado do backup de {bom.Data:dd/MM/yyyy 'às' HH:mm}." + Environment.NewLine +
                "O que foi lançado depois disso precisa ser conferido.", "Nexus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Não deu para restaurar o banco com defeito.", ex);
            CaixaDeMensagem.Mostrar("Não consegui restaurar o backup: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>A cada 15 minutos: se o banco estragar com o programa aberto, avisa uma vez para fechar e abrir de novo (aí ele oferece o backup).</summary>
    private static async Task ConferirSaudeDuranteUsoAsync()
    {
        if (_avisouBancoComDefeito) return;
        var (ok, detalhe) = await Task.Run(() => NexusLS.Core.Backup.BackupService.ConferirRapido(NexusLS.Core.Data.CaminhoBanco.Padrao()));
        if (ok) return;
        _avisouBancoComDefeito = true;
        NexusLS.Core.Diagnostico.RegistroDeLog.Aviso("Banco com defeito durante o uso: " + detalhe);
        CaixaDeMensagem.Mostrar("O banco de dados deste computador apresentou defeito." + Environment.NewLine + Environment.NewLine +
            "Feche o Nexus e abra de novo: ele vai oferecer restaurar o último backup bom." + Environment.NewLine + Environment.NewLine +
            "Detalhe: " + detalhe, "Nexus", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private static bool _avisouFalhaSegundaCopia;

    /// <summary>Faz o backup automático ao abrir (se já passou o intervalo) e confere de novo a cada 15 minutos.</summary>
    private void IniciarBackupAutomatico()
    {
        _ = VerificarBackupAutomaticoAsync();
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        relogio.Tick += async (_, _) =>
        {
            if (Aparencia.GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup")) return;   // muito leve: espera a venda acabar
            await VerificarBackupAutomaticoAsync();
        };
        relogio.Start();
    }

    /// <summary>Cópia fora do computador: se o Drive está conectado, manda o backup automático recém-feito. Falha aqui nunca atrapalha a venda.</summary>
    private static async Task EnviarAoDriveSeConfiguradoAsync(NexusLS.Core.Backup.InfoBackup? feito)
    {
        try
        {
            if (feito is null || !Servicos.Backup.Configuracao.EnviarAoDrive || !Servicos.Google.Configuracao.Conectado) return;
            await Servicos.Google.EnviarBackupAsync(feito.Caminho);
            Servicos.Backup.AnotarEnvioDrive(null);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Backup feito, mas o envio ao Google Drive falhou.", ex);
            try { Servicos.Backup.AnotarEnvioDrive(ex.Message); }
            catch (Exception outro) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("anotar a falha do Drive", outro); }
        }
    }

    /// <summary>A segunda cópia falhou: avisa uma vez por sessão (o aviso continua no Início até dar certo).</summary>
    private static void AvisarSegundaCopia(NexusLS.Core.Backup.InfoBackup? feito)
    {
        if (feito is null || _avisouFalhaSegundaCopia) return;
        var falha = Servicos.Backup.Configuracao.FalhaSegundaCopia;
        if (string.IsNullOrEmpty(falha)) return;
        _avisouFalhaSegundaCopia = true;
        CaixaDeMensagem.Mostrar("O backup foi feito, mas a segunda cópia não saiu:" + Environment.NewLine + falha +
                        Environment.NewLine + Environment.NewLine + "Confira se o disco ou pen drive está ligado (Configurações > Backup).",
            "Nexus", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static async Task VerificarBackupAutomaticoAsync()
    {
        try
        {
            await ConferirSaudeDuranteUsoAsync();
            var feito = await Servicos.Backup.FazerSeEstiverNaHoraAsync();
            await EnviarAoDriveSeConfiguradoAsync(feito);
            AvisarSegundaCopia(feito);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha no backup automático.", ex);
            // Erro de backup nunca fica em silêncio; avisa uma vez por sessão para não atrapalhar a venda.
            if (_avisouFalhaBackup) return;
            _avisouFalhaBackup = true;
            CaixaDeMensagem.Mostrar("O backup automático falhou:" + Environment.NewLine + ex.Message +
                            Environment.NewLine + Environment.NewLine + "Verifique a pasta de backup em Configurações.", "Nexus",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
