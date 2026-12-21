using NexusLS.Core.Diagnostico;
using NexusLS.App.ViewModels;
using Wpf.Ui.Controls;

namespace NexusLS.App;

/// <summary>
/// A janela principal usa a FluentWindow da biblioteca WPF-UI: barra de título e fundo (Mica) no estilo do Windows 11.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private bool _semTravaDeCaixa;
    private readonly System.Windows.Threading.DispatcherTimer _fimAvisoCaixa = new() { Interval = TimeSpan.FromSeconds(9) };

    /// <summary>8.9: em vez do popup que travava, um aviso desce no topo da tela e o botão leva à conferência do caixa.</summary>
    private void MostrarAvisoCaixa()
    {
        AvisoCaixa.Visibility = System.Windows.Visibility.Visible;
        if (Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            DeslocaAvisoCaixa.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(-22, 0, TimeSpan.FromMilliseconds(450))
            { EasingFunction = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.4 } });
            DeslocaGaveta.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(2.4), RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                KeyFrames =
                {
                    new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(.35)),
                    new System.Windows.Media.Animation.LinearDoubleKeyFrame(3.2, TimeSpan.FromSeconds(.85)),
                    new System.Windows.Media.Animation.LinearDoubleKeyFrame(3.2, TimeSpan.FromSeconds(1.7)),
                    new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(2.2)),
                }
            });
        }
        _fimAvisoCaixa.Stop();
        _fimAvisoCaixa.Tick -= FimAvisoCaixa;
        _fimAvisoCaixa.Tick += FimAvisoCaixa;
        _fimAvisoCaixa.Start();
    }

    private void FimAvisoCaixa(object? remetente, EventArgs e)
    {
        _fimAvisoCaixa.Stop();
        AvisoCaixa.Visibility = System.Windows.Visibility.Collapsed;
        DeslocaGaveta.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
    }

    private void ConferirCaixa_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        FimAvisoCaixa(null, EventArgs.Empty);
        if (DataContext is MainViewModel vm) vm.IrParaCaixaCommand.Execute(null);
    }

    private DateTime _ultimaAtividade = DateTime.Now;

    /// <summary>
    /// Depois de alguns minutos sem mouse nem teclado (se a preferência estiver ligada), fecha a Gestão e pede o PIN de novo.
    /// Só vale com login ativo; sem funcionários cadastrados não há quem bloquear.
    /// </summary>
    private void IniciarBloqueioPorInatividade(MainViewModel vm)
    {
        System.Windows.Input.InputManager.Current.PreProcessInput += (_, e) =>
        {
            if (e.StagingItem.Input is System.Windows.Input.MouseEventArgs or System.Windows.Input.KeyboardEventArgs)
                _ultimaAtividade = DateTime.Now;
        };
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        var bloqueando = false;
        relogio.Tick += (_, _) =>
        {
            if (bloqueando || !Seguranca.Sessao.LoginAtivo || Seguranca.Sessao.Atual is null) return;
            if (!NexusLS.Core.Seguranca.RegrasSeguranca.Ocioso(_ultimaAtividade, DateTime.Now, App.Servicos.Seguranca.Carregar().MinutosInatividade)) return;

            // A Gestão devolve a sessão do balcão ao fechar; por isso ela fecha antes de bloquear.
            foreach (var g in System.Windows.Application.Current.Windows.OfType<Views.GestaoWindow>().ToList()) g.Close();
            Views.ConfiguracoesWindow.FecharSeAberta();
            // Outra janela aberta (Pix, impressão, diálogo): espera ela terminar em vez de empilhar o PIN por cima.
            if (System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().Any(w => w != this && w.IsVisible)) return;

            bloqueando = true;
            try
            {
                Seguranca.Sessao.Sair();
                do { vm.TrocarUsuarioCommand.Execute(null); } while (Seguranca.Sessao.Atual is null);
            }
            finally
            {
                _ultimaAtividade = DateTime.Now;
                bloqueando = false;
            }
        };
        relogio.Start();
    }

    public MainWindow()
    {
        InitializeComponent();
        // DataContext = "de onde a tela tira os dados do binding". Aqui, o MainViewModel.
        var vm = new MainViewModel(App.Servicos);
        vm.PedirLogin = () => Views.LoginWindow.Pedir(App.Servicos.Funcionarios, this);
        vm.AbrirPerfil = () => _ = Views.PerfilFuncionarioWindow.AbrirMeuAsync(this, App.Servicos, () => vm.TrocarUsuarioCommand.Execute(null));
        DataContext = vm;
        vm.EscolherArquivoDeLicenca = () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Licença do Nexus|*.json", Title = "Escolha o arquivo de licença" };
            return d.ShowDialog(this) == true ? d.FileName : null;
        };
        vm.AbrirJanelaGestao = item => Views.GestaoWindow.Abrir(App.Servicos, this, item, vm.Zoom, z => vm.Zoom = z, () => vm.LicencaTexto);
        vm.AbrirGestaoComoApp = App.EmSimulacao ? null : App.IniciarAppDaGestao; // na simulação a Gestão abre aqui dentro, nos mesmos dados
        vm.AbrirBuscaUniversal = () => Views.BuscaUniversalWindow.Abrir(this, vm.CriarBuscaUniversal(chave =>
        {
            vm.AbrirConfiguracoesCommand.Execute(null);
            if (Views.ConfiguracoesWindow.Aberta is { } cfg)
                cfg.Dispatcher.BeginInvoke(() => Aparencia.Detalhes.Descendentes<Views.ConfiguracoesView>(cfg).FirstOrDefault()?.Ir(chave),
                    System.Windows.Threading.DispatcherPriority.Loaded);
        }));
        vm.AbrirJanelaConfiguracoes = () => Views.ConfiguracoesWindow.Abrir(App.Servicos, this, vm.Zoom, z => vm.Zoom = z, () => vm.LicencaTexto,
            () => !Seguranca.Sessao.LoginAtivo || Seguranca.Sessao.Atual?.Perfil == NexusLS.Core.Models.PerfilFuncionario.Administrador);
        vm.AtualizarLicenca();
        IniciarBloqueioPorInatividade(vm);
        vm.AoDetectarLicencaInvalidaNaNuvem = mensagem =>
        {
            Dispatcher.Invoke(() =>
            {
                CaixaDeMensagem.Mostrar(this,
                    $"Atenção: {mensagem}\n\nO Atualizador / Ativador de Licença será aberto para regularização.",
                    "Licença Nexus LS",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                vm.AbrirAtualizador();
                _semTravaDeCaixa = true;   // licença inválida: sai de qualquer jeito
                Close();
            });
        };
        Loaded += async (_, _) =>
        {
            await vm.VerificarLicencaNuvemAsync();
            var timerLicenca = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            timerLicenca.Tick += async (_, _) =>
            {
                if (Aparencia.GerenciadorDeDesempenho.AdiarTarefaDeFundo("licenca")) return;   // muito leve: espera a venda acabar
                await vm.VerificarLicencaNuvemAsync();
            };
            timerLicenca.Start();
        };
        // Fechar o app com o caixa aberto não é permitido: leva o operador para a conferência do caixa.
        Closing += (_, e) =>
        {
            if (_semTravaDeCaixa || App.SaindoParaAtualizar) return; // atualizando: o Nexus tem de fechar mesmo com o caixa aberto (os dados ficam salvos)
            try
            {
                var aberto = Task.Run(() => App.Servicos.Caixa.ObterAbertoAsync()).GetAwaiter().GetResult();
                if (aberto is null) return;
                e.Cancel = true;
                MostrarAvisoCaixa();
            }
            catch (Exception erro)
            {
                // Sem conseguir consultar o caixa, nunca prende o operador dentro do programa.
                RegistroDeLog.Falha("consultar o caixa ao fechar", erro);
            }
        };
        vm.AbrirNoCelular = () => new Views.AbrirNoCelularWindow(App.Servicos.Celular) { Owner = this }.ShowDialog();
        vm.AbrirConexaoBanco = () => { new Views.ConexaoBancoWindow(App.Servicos.Firebase, App.Servicos.Operacional) { Owner = this }.ShowDialog(); return true; };   // sempre confere de novo: fechar pelo X depois de salvar também vale
        vm.AtualizarBanco();
        // As bolinhas da nuvem no menu seguem o último envio/busca: confere de tempos em tempos (só lê arquivos pequenos).
        var relogioNuvem = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        relogioNuvem.Tick += (_, _) => vm.AtualizarBanco();
        relogioNuvem.Start();
        Closed += (_, _) => relogioNuvem.Stop();

        // Só depois da janela desenhada: no Loaded ela ainda está invisível, e a caixa de avisos (que pertence a ela)
        // ficava escondida, sem ícone na barra, travando o Nexus como se não tivesse aberto.
        ContentRendered += async (_, _) =>
        {
            if (App.EmSimulacao) return; // simulação: sem novidades, atalhos nem avisos de abertura
            MostrarNovidadesSeForPreciso();
            _ = ArrumarAtalhosSeAtualizouAsync();
            await AvisarAoAbrirAsync(vm);
            await Views.SincronizarNuvem.PerguntarAoAbrirAsync(this); // sincronizar por ação: o PC não fica vigiando a nuvem
        };

        // Atualização: as perguntas ficam aqui (janela); a consulta ao abrir é silenciosa e nunca atrapalha o uso.
        vm.Atualizacao.Confirmar = texto =>
            CaixaDeMensagem.Mostrar(this, texto, "Atualizar o Nexus", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) == System.Windows.MessageBoxResult.Yes;
        vm.Atualizacao.MostrarNotas = (titulo, texto) =>
            CaixaDeMensagem.Mostrar(this, texto, titulo, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        Loaded += async (_, _) => { if (!App.EmSimulacao) await vm.Atualizacao.VerificarAoAbrirAsync(); };
        if (App.EmSimulacao) { FaixaSim.Visibility = System.Windows.Visibility.Visible; Title += " — SIMULAÇÃO"; } // 8.11
        // 8.10: o aviso entra subindo e aparecendo, sem empurrar a tela.
        AvisoAtualizacao.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is not true || !NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas) return;
            var sobe = new System.Windows.Media.Animation.DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(350))
            { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            DeslocaAviso.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, sobe);
            AvisoAtualizacao.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
        };

        // Sincronização: o login do Firebase é opcional ("Continuar sem entrar"); a fila espera até alguém entrar.
        vm.Sincronizacao.PedirLogin = () => Views.LoginFirebaseWindow.Pedir(App.Servicos.Login, this);
        Loaded += async (_, _) => await vm.Sincronizacao.IniciarAsync();
    }

    /// <summary>
    /// Ao abrir, junta os avisos ligados (estoque baixo, contas a pagar, backup atrasado) numa janela só, uma vez.
    /// Nunca atrapalha a abertura: se algo falhar, o Nexus abre normalmente.
    /// </summary>
    private async Task AvisarAoAbrirAsync(MainViewModel vm)
    {
        try
        {
            var cfg = App.Servicos.Seguranca.Carregar();
            var linhas = new List<string>();

            var baixos = new List<NexusLS.Core.Models.Produto>();
            if (cfg.AvisarEstoqueBaixoAoAbrir && Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Estoque))
                baixos = await App.Servicos.Estoque.ListarAbaixoDoMinimoAsync();
            if (baixos.Count > 0)
            {
                linhas.Add($"Estoque baixo: {baixos.Count} produto(s) abaixo do mínimo.");
                linhas.AddRange(baixos.Take(5).Select(p => $"    • {p.Nome} (estoque {p.EstoqueAtual}, mínimo {p.EstoqueMinimo})"));
                if (baixos.Count > 5) linhas.Add($"    ... e mais {baixos.Count - 5}.");
            }

            if (cfg.AvisarContasAoAbrir && Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Financeiro))
            {
                var contas = await App.Servicos.Financeiro.ListarContasAPagarProximasAsync(cfg.DiasAvisoContas);
                var frase = NexusLS.Core.Services.AvisosAoAbrir.Contas(contas, cfg.DiasAvisoContas, DateTime.Today);
                if (frase is not null) linhas.Add(frase);
            }

            if (cfg.AvisarCrediarioAoAbrir && Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Clientes))
            {
                var resumo = await App.Servicos.Inicio.ObterAsync();
                var frase = NexusLS.Core.Services.AvisosAoAbrir.Crediario(resumo.ClientesComDividaVencida, resumo.DividaVencidaCentavos);
                if (frase is not null) linhas.Add(frase);
            }

            if (cfg.AvisarAniversariantes && Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Funcionarios))
            {
                var equipe = await App.Servicos.Funcionarios.ListarAsync();
                linhas.AddRange(NexusLS.Core.Services.AvisosAoAbrir.Aniversariantes(equipe, DateTime.Today));
            }

            if (cfg.AvisarAniversariantesClientes && Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Clientes))
            {
                var clientes = await App.Servicos.Clientes.ListarComAniversarioAsync();
                linhas.AddRange(NexusLS.Core.Services.AvisosAoAbrir.AniversariantesClientes(clientes, DateTime.Today));
            }

            if (cfg.AvisarBackupAtrasado)
            {
                var frase = NexusLS.Core.Services.AvisosAoAbrir.Backup(App.Servicos.Backup.Configuracao.UltimoBackup, DateTime.Now, cfg.DiasBackupAtrasado);
                if (frase is not null) linhas.Add(frase);
            }

            if (linhas.Count == 0) return;
            var texto = string.Join("\n", linhas);
            if (baixos.Count > 0)
            {
                var r = CaixaDeMensagem.Mostrar(this, texto + "\n\nAbrir o estoque agora?", "Avisos do Nexus",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Information);
                if (r == System.Windows.MessageBoxResult.Yes) vm.IrParaEstoqueCommand.Execute(null);
            }
            else
            {
                CaixaDeMensagem.Mostrar(this, texto, "Avisos do Nexus", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
        }
        catch (Exception erro)
        {
            // Os avisos são só lembretes: se não der para consultar, o Nexus abre normalmente.
            RegistroDeLog.Falha("montar os avisos de abertura", erro);
        }
    }

    /// <summary>
    /// Seção 7, passo 11: na primeira abertura de cada versão (vale para quem atualizou pelo próprio Nexus, pelo Hub ou pelo
    /// instalador), os atalhos do Nexus ganham o ícone novo e o Windows recarrega os ícones. Uma vez por versão, em segundo plano.
    /// </summary>
    private static async Task ArrumarAtalhosSeAtualizouAsync()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null || !string.Equals(System.IO.Path.GetFileName(exe), "NexusLS.exe", StringComparison.OrdinalIgnoreCase)) return; // desenvolvimento
            var versao = NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString();
            var marca = System.IO.Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "atalhos-arrumados.txt");
            if (System.IO.File.Exists(marca) && (await System.IO.File.ReadAllTextAsync(marca)).Trim() == versao) return;
            var resultado = await Task.Run(() => NexusLS.Core.Atualizacao.ArrumarInstalacao.RefazerAtalhosERecarregar(System.IO.Path.GetDirectoryName(exe)!));
            foreach (var aviso in resultado.Avisos) RegistroDeLog.Info("Atalhos: " + aviso);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(marca)!);
            await System.IO.File.WriteAllTextAsync(marca, versao);
        }
        catch (Exception erro) when (erro is not OutOfMemoryException)
        {
            RegistroDeLog.Falha("arrumar atalhos e ícones depois de atualizar", erro);
        }
    }

    /// <summary>8.8: na primeira abertura depois de atualizar, a tela "Novidades" aparece (uma vez por versão), antes do PDV.</summary>
    private void MostrarNovidadesSeForPreciso()
    {
        try
        {
            var versao = NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString();
            var store = new NexusLS.Core.Novidades.NovidadesVistasStore(NexusLS.Core.Novidades.NovidadesVistasStore.CaminhoPadrao());
            if (NexusLS.Core.Novidades.Novidades.DeveMostrar(store.Ler(), versao)) Views.NovidadesWindow.Abrir(this, versao, store);
        }
        catch (Exception erro) when (erro is not OutOfMemoryException)
        {
            RegistroDeLog.Falha("mostrar as novidades", erro);
        }
    }
}
