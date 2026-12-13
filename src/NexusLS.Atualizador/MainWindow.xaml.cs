using NexusLS.Core.Diagnostico;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using NexusLS.Core.Atualizacao;
using NexusLS.Core.Licenciamento;
using NexusLS.Core.Services;

namespace NexusLS.Atualizador;

public partial class MainWindow : Window
{
    private static readonly HttpClient HttpCompartilhado = CriarHttpClient();
    private InfoVersao? _versaoDisponivel;
    private AtualizadorService? _atualizador;
    private InfoVersao? _versaoDisponivelBarTender;
    private AtualizadorService? _atualizadorBarTender;
    private ResultadoLicencaNuvem? _ultimoResultadoLicenca;

    private readonly ServicoLicencaNuvem _licenca = new(
        new FonteLicencaComReserva(
            new FonteLicencaCloudFunction(HttpCompartilhado),
            new FonteLicencaFirestore(HttpCompartilhado)),
        ServicoLicencaNuvem.CaminhoPadrao(),
        fonteConsulta: new FonteLicencaFirestore(HttpCompartilhado));

    private static HttpClient CriarHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NexusLS-Atualizador/1.0");
        return client;
    }

    public MainWindow()
    {
        InitializeComponent();
        CarregarDesempenho();
        var versaoHub = VersaoDoHub();
        TxtHubVersaoRodape.Text = "Nexus Hub v" + versaoHub;
        TxtHubVersaoSobre.Text = "v" + versaoHub;
        TxtSeloHub.Text = "v" + versaoHub;
        PrepararAbertura();
        Loaded += MainWindow_Loaded;
        Loaded += (_, _) => PrepararBandeja();
    }

    private AberturaHub? _abertura;

    /// <summary>
    /// Hub abrindo do zero: a animação fica por cima de tudo desde o primeiro quadro, enquanto o Hub
    /// carrega por baixo, e sai sozinha no fim (ou ao clicar / apertar uma tecla).
    /// </summary>
    private void PrepararAbertura()
    {
        if (!AberturaHub.DeveMostrar(Environment.GetCommandLineArgs())) return;
        _abertura = new AberturaHub();
        Grid.SetColumnSpan(_abertura, 2);
        Panel.SetZIndex(_abertura, 100);
        RootGrid.Children.Add(_abertura);
        _abertura.Concluida += () =>
        {
            RootGrid.Children.Remove(_abertura);
            _abertura = null;
        };
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _abertura?.Iniciar();
        IniciarLauncher();
        TxtCaminhoExe.Text = LocalizarExecutavelPadrao();
        TxtCaminhoBarTenderExe.Text = LocalizarBarTenderPadrao();
        CarregarCodigoMaquinaEDiagnostico();
        CarregarStatusLicenca();
        CarregarStatusVersao();
        CarregarStatusVersaoBarTender();
        CarregarStatusVersaoLojaOnline();
        CarregarStatusVersaoAlinhavo();
        _ = VerificarLojaOnlineNuvemAsync(silencioso: true);
        _ = VerificarAlinhavoNuvemAsync(silencioso: true);
        _ = CarregarCatalogoAsync();
        Dispatcher.BeginInvoke(AvisarPcFracoUmaVez, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        // Faz checagem automática e não bloqueante do Git vs Instalado na inicialização
        _ = VerificarAtualizacoesGitBackgroundAsync();
        LigarVerificacaoAutomatica();
        _ = AutoAtualizarAtualizadorAsync();

        // Processar argumentos de linha de comando se houver
        var args = Environment.GetCommandLineArgs();
        if (args.Any(a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase)))
        {
            var idx = Array.FindIndex(args, a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase));
            var pastaDestino = (idx >= 0 && idx < args.Length - 1 && !args[idx + 1].StartsWith("-"))
                ? args[idx + 1]
                : @"C:\Users\Lucas Emanuel\Desktop\Prints_Nexus";

            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(400);
                CapturarPrintsHub(pastaDestino);
                Application.Current.Shutdown(0);
            });
            return;
        }

        if (args.Contains("--atalho"))
        {
            CriarAtalhoDesktop(silencioso: true);
        }

        if (args.Any(a => a.Equals("--bartender", StringComparison.OrdinalIgnoreCase) || a.Equals("-b", StringComparison.OrdinalIgnoreCase)))
        {
            NavegarPara("atualizacoes");
        }
        else if (args.Any(a => a.Equals("--licenca", StringComparison.OrdinalIgnoreCase) || a.Equals("-l", StringComparison.OrdinalIgnoreCase)))
        {
            NavegarPara("licenca");
        }
        else if (args.Any(a => a.Equals("--sistema", StringComparison.OrdinalIgnoreCase) || a.Equals("-s", StringComparison.OrdinalIgnoreCase)))
        {
            NavegarPara("atualizacoes");
        }
        else if (args.Any(a => a.Equals("--diagnostico", StringComparison.OrdinalIgnoreCase) || a.Equals("-d", StringComparison.OrdinalIgnoreCase)))
        {
            NavegarPara("diagnostico");
        }
        else
        {
            NavegarPara("inicio");
        }
    }

    // ==================== NAVEGAÇÃO ENTRE AMBIENTES ====================

    private void NavegarPara(string pagina)
    {
        PageInicio.Visibility = pagina == "inicio" ? Visibility.Visible : Visibility.Collapsed;
        PageAplicativos.Visibility = pagina == "aplicativos" ? Visibility.Visible : Visibility.Collapsed;
        PageDetalheApp.Visibility = pagina == "detalhe" ? Visibility.Visible : Visibility.Collapsed;
        PageCatalogo.Visibility = pagina == "catalogo" ? Visibility.Visible : Visibility.Collapsed;
        PageAtualizacoes.Visibility = pagina == "atualizacoes" ? Visibility.Visible : Visibility.Collapsed;
        PageLicenca.Visibility = pagina == "licenca" ? Visibility.Visible : Visibility.Collapsed;
        PageDiagnostico.Visibility = pagina == "diagnostico" ? Visibility.Visible : Visibility.Collapsed;
        PageSobre.Visibility = pagina == "sobre" ? Visibility.Visible : Visibility.Collapsed;
        AnimarEntrada(PaginaDe(pagina));

        AtualizarMenu(BtnMenuInicio, pagina == "inicio");
        AtualizarMenu(BtnMenuAplicativos, pagina == "aplicativos");
        AtualizarMenu(BtnMenuCatalogo, pagina == "catalogo");
        AtualizarMenu(BtnMenuAtualizacoes, pagina == "atualizacoes");
        AtualizarMenu(BtnMenuLicenca, pagina == "licenca");
        AtualizarMenu(BtnMenuDiagnostico, pagina == "diagnostico");
        AtualizarMenu(BtnMenuSobre, pagina == "sobre");

        if (pagina != "detalhe")
        {
            AtualizarMenu(BtnRailNexus, false);
            AtualizarMenu(BtnRailGestao, false);
            AtualizarMenu(BtnRailBarTender, false);
            AtualizarMenu(BtnRailCatalogo, false);
            AtualizarMenu(BtnRailAlinhavo, false);
        }

        switch (pagina)
        {
            case "inicio":
                TxtTituloPagina.Text = "Início";
                TxtSubtituloPagina.Text = "Central de aplicativos e atualizações da suíte Nexus";
                break;
            case "aplicativos":
                TxtTituloPagina.Text = "Aplicativos";
                TxtSubtituloPagina.Text = "Todos os aplicativos instalados e disponíveis no ecossistema Nexus";
                break;
            case "catalogo":
                TxtTituloPagina.Text = "Plugins";
                TxtSubtituloPagina.Text = "Ferramentas extras para a sua empresa";
                break;
            case "atualizacoes":
                TxtTituloPagina.Text = "Atualizações";
                TxtSubtituloPagina.Text = "Versões dos apps e novidades da nuvem";
                break;
            case "licenca":
                TxtTituloPagina.Text = "Licença";
                TxtSubtituloPagina.Text = "Situação, plano, validade e computadores autorizados";
                break;
            case "diagnostico":
                TxtTituloPagina.Text = "Diagnóstico";
                TxtSubtituloPagina.Text = "Confere a conexão, a licença e os apps deste computador";
                break;
            case "sobre":
                TxtTituloPagina.Text = "Sobre";
                TxtSubtituloPagina.Text = "Versões instaladas e contato do suporte";
                break;
        }
    }

    private static void AtualizarMenu(Button btn, bool ativo)
    {
        btn.Tag = ativo ? "Ativo" : null;
    }

    private void BtnMenuInicio_Click(object sender, RoutedEventArgs e) => NavegarPara("inicio");
    private void BtnMenuAtualizacoes_Click(object sender, RoutedEventArgs e) => NavegarPara("atualizacoes");
    private void BtnMenuLicenca_Click(object sender, RoutedEventArgs e) => NavegarPara("licenca");
    private void BtnMenuDiagnostico_Click(object sender, RoutedEventArgs e) => NavegarPara("diagnostico");
    private void BtnMenuSobre_Click(object sender, RoutedEventArgs e) => NavegarPara("sobre");

    // ==================== LOCALIZAÇÃO E VERSÕES ====================

    /// <summary>A versão deste Hub (a mesma que o publicar-tudo grava no atualizador.exe), sem o hash do commit.</summary>
    private static string VersaoDoHub()
    {
        try
        {
            var asm = typeof(MainWindow).Assembly;
            var exe = Environment.ProcessPath;
            if (exe is not null && File.Exists(exe) && !exe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                var vi = FileVersionInfo.GetVersionInfo(exe);
                var v = (vi.ProductVersion ?? vi.FileVersion ?? "").Split('+')[0];
                if (!string.IsNullOrWhiteSpace(v) && v != "1.0.0") return v;
            }

            var infoVer = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(asm)?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
            {
                var v = infoVer.Split('+')[0].Trim();
                if (v.Length > 0 && v != "1.0.0") return v;
            }

            var ver = asm.GetName().Version;
            if (ver != null && ver != new Version(1, 0, 0, 0)) return $"{ver.Major}.{ver.Minor}.{ver.Build}";

            return "1.2.29";
        }
        catch (Exception) { return "1.2.29"; }
    }

    private static string LocalizarExecutavelPadrao()
    {
        var candidatos = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "NexusLS.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "NexusLS.exe"),
            @"C:\Nexus\NexusLS.exe",
            @"C:\NexusLS\NexusLS.exe",
            @"C:\NexusLS\publicar\NexusLS.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "NexusLS", "NexusLS.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus", "NexusLS.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS", "NexusLS.exe")
        };

        return candidatos.FirstOrDefault(File.Exists) ?? candidatos[0];
    }

    private static string LocalizarBarTenderPadrao()
    {
        var candidatos = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "NexusBarTender.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "NexusBarTender.exe"),
            @"C:\Nexus\NexusBarTender.exe",
            @"C:\NexusLS\NexusBarTender.exe",
            @"C:\NexusLS\publicar\NexusBarTender.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "NexusLS", "NexusBarTender.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus", "NexusBarTender.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS", "NexusBarTender.exe")
        };

        return candidatos.FirstOrDefault(File.Exists) ?? candidatos[0];
    }

    private void CarregarCodigoMaquinaEDiagnostico()
    {
        try
        {
            var hwid = LicencaService.CodigoDaMaquina();
            TxtCodigoMaquina.Text = hwid;
            TxtNomeComputador.Text = $"Terminal: {Environment.MachineName}";
            TxtSidebarHwid.Text = hwid;

            TxtDiagSO.Text = RuntimeInformation.OSDescription;
            TxtDiagComputador.Text = $"{Environment.MachineName} ({RuntimeInformation.OSArchitecture})";
            TxtDiagDotNet.Text = RuntimeInformation.FrameworkDescription;
            TxtDiagPastaExec.Text = AppContext.BaseDirectory;
        }
        catch (Exception ex)
        {
            TxtCodigoMaquina.Text = "Erro: " + ex.Message;
        }
    }

    private void CarregarStatusVersao()
    {
        var exe = TxtCaminhoExe.Text.Trim();
        if (!File.Exists(exe))
        {
            var detectado = LocalizarExecutavelPadrao();
            if (File.Exists(detectado))
            {
                exe = detectado;
                TxtCaminhoExe.Text = detectado;
            }
        }

        if (File.Exists(exe))
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(exe);
                var fi = new FileInfo(exe);
                var verLimpa = (vi.ProductVersion ?? vi.FileVersion ?? "1.0.0").Split('+')[0];

                TxtVersaoStatus.Text = $"v{verLimpa}";
                TxtVersaoArquivo.Text = $"Versão instalada v{verLimpa} • atualizada em {fi.LastWriteTime:dd/MM/yyyy}";
                TxtStatusGeral.Text = "Nexus LS pronto para uso.";

                TxtVersaoDetalheNexus.Text = $"v{verLimpa}";
                TxtHomeVersaoInstalada.Text = $"v{verLimpa}";
                TxtHomeUltimaAtualizacao.Text = fi.LastWriteTime.ToString("dd/MM/yyyy HH:mm");
                TxtSobreVersaoNexus.Text = $"v{verLimpa}";

                TxtBadgeNexusLS.Text = "● Instalado";
                TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            }
            catch (Exception ex)
            {
                TxtVersaoStatus.Text = "Arquivo presente (ilegível)";
                TxtVersaoArquivo.Text = ex.Message;
                TxtVersaoDetalheNexus.Text = "Presente";
                TxtBadgeNexusLS.Text = "○ Presente";
            }
        }
        else
        {
            TxtVersaoStatus.Text = "Não instalado";
            TxtVersaoArquivo.Text = "Programa não encontrado. Use ⋯ > Escolher onde está o programa.";
            TxtVersaoDetalheNexus.Text = "Não instalado";
            TxtHomeVersaoInstalada.Text = "Não instalado";
            TxtBadgeNexusLS.Text = "○ Não Instalado";
            TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorTextoSuave");
        }
    }

    private void CarregarStatusVersaoBarTender()
    {
        try
        {
            var exe = TxtCaminhoBarTenderExe.Text.Trim();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                var detectado = LocalizarBarTenderPadrao();
                if (File.Exists(detectado))
                {
                    exe = detectado;
                    TxtCaminhoBarTenderExe.Text = detectado;
                }
            }

            if (File.Exists(exe))
            {
                var vi = FileVersionInfo.GetVersionInfo(exe);
                var versao = (vi.ProductVersion ?? vi.FileVersion ?? "1.0.0").Split('+')[0];
                var fi = new FileInfo(exe);

                TxtStatusModuloBarTender.Text = $"v{versao}";
                TxtVersaoBarTenderInstalada.Text = $"Versão instalada v{versao} • atualizada em {fi.LastWriteTime:dd/MM/yyyy}";
                TxtVersaoDetalheBarTender.Text = $"v{versao}";
                TxtSobreVersaoBarTender.Text = $"v{versao}";

                TxtBadgeBarTender.Text = "● Instalado";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            }
            else
            {
                TxtStatusModuloBarTender.Text = "Não instalado";
                TxtVersaoBarTenderInstalada.Text = "Opcional. Não está instalado neste computador.";
                TxtVersaoDetalheBarTender.Text = "Não instalado";
                TxtSobreVersaoBarTender.Text = "Não instalado";

                TxtBadgeBarTender.Text = "○ Opcional";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorTextoSuave");
            }
        }
        catch
        {
            TxtStatusModuloBarTender.Text = "Módulo Nexus Etiquetas opcional.";
            TxtVersaoDetalheBarTender.Text = "Opcional";
            TxtBadgeBarTender.Text = "○ Opcional";
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    private void CardAppNexus_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            BtnIniciarNexus_Click(sender, e);
        }
    }

    private void CardAppGestao_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            BtnIniciarGestao_Click(sender, e);
        }
    }

    private void CardAppBarTender_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            BtnIniciarBarTender_Click(sender, e);
        }
    }

    private void BtnIniciarNexus_Click(object sender, RoutedEventArgs e) => IniciarNexus("", "Nexus LS", sender);

    /// <summary>A Gestão usa o mesmo programa e o mesmo banco, mas é um app à parte, com janela própria.</summary>
    private void BtnIniciarGestao_Click(object sender, RoutedEventArgs e) => IniciarNexus("--gestao", "Nexus Gestão", sender);

    private void IniciarNexus(string argumento, string nome, object? origem = null)
    {
        var avaliacao = _ultimoResultadoLicenca ?? _licenca.AvaliarLocal();
        if (!avaliacao.Ativa)
        {
            JanelaDialogo.Mostrar(
                "Licença Necessária",
                $"Não é possível iniciar o Nexus LS porque a licença não está ativa neste computador.\n\nSituação atual: {TxtLicencaStatus.Text}\nDetalhe: {avaliacao.Mensagem}\n\nAtive ou valide sua chave no menu 'Licença'.",
                TipoDialogo.Aviso,
                this);
            NavegarPara("licenca");
            return;
        }

        var exe = TxtCaminhoExe.Text.Trim();
        if (!File.Exists(exe))
        {
            JanelaDialogo.Mostrar("Executável Não Encontrado", "Executável do Nexus LS não encontrado em:\n" + exe, TipoDialogo.Aviso, this);
            return;
        }

        try
        {
            // Entrega a permissão de foco para o processo iniciado (ou para a Gestão que já está aberta em segundo plano).
            AllowSetForegroundWindow(-1);
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            };
            if (!string.IsNullOrWhiteSpace(argumento))
                psi.ArgumentList.Add(argumento);

            RegistroDeLog.Info($"Hub iniciando {nome}: \"{exe}\" {argumento}".TrimEnd());
            Process.Start(psi);
            TxtStatusGeral.Text = nome + " iniciado com sucesso.";
            SinalizarAbrindo(origem, argumento == "--gestao" ? "gestao" : "pdv", nome);
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro de Inicialização", "Erro ao iniciar o Nexus LS: " + ex.Message, TipoDialogo.Erro, this);
        }
    }

    private void BtnIniciarBarTender_Click(object sender, RoutedEventArgs e)
    {
        var avaliacao = _ultimoResultadoLicenca ?? _licenca.AvaliarLocal();
        if (!avaliacao.Ativa)
        {
            JanelaDialogo.Mostrar(
                "Licença Necessária",
                $"Não é possível iniciar o Nexus Etiquetas porque a licença não está ativa neste computador.\n\nSituação atual: {TxtLicencaStatus.Text}\nDetalhe: {avaliacao.Mensagem}\n\nAtive ou valide sua chave no menu 'Licença'.",
                TipoDialogo.Aviso,
                this);
            NavegarPara("licenca");
            return;
        }

        var candidatos = new[]
        {
            TxtCaminhoBarTenderExe.Text.Trim(),
            Path.Combine(AppContext.BaseDirectory, "NexusBarTender.exe"),
            @"C:\NexusLS\publicar\NexusBarTender.exe",
            Path.Combine(Path.GetDirectoryName(TxtCaminhoExe.Text) ?? "", "NexusBarTender.exe")
        };

        var exe = candidatos.FirstOrDefault(File.Exists);
        if (exe == null)
        {
            JanelaDialogo.Mostrar("Módulo Não Encontrado", "Executável do Nexus Etiquetas (NexusBarTender.exe) não foi localizado neste computador.\nVocê pode instalá-lo ou atualizar pelo menu Atualizações.", TipoDialogo.Aviso, this);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            });
            TxtStatusGeral.Text = "Nexus Etiquetas iniciado com sucesso.";
            SinalizarAbrindo(sender, "etiquetas", "Nexus Etiquetas");
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro de Inicialização", "Erro ao iniciar o Nexus Etiquetas: " + ex.Message, TipoDialogo.Erro, this);
        }
    }

    private void BtnAbrirPastaNexus_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = TxtCaminhoExe.Text.Trim();
            var pasta = File.Exists(exe) ? Path.GetDirectoryName(exe) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus");
            if (Directory.Exists(pasta))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", pasta) { UseShellExecute = true });
            }
            else
            {
                JanelaDialogo.Mostrar("Diretório", $"A pasta de instalação ainda não foi criada:\n{pasta}", TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", $"Não foi possível abrir o diretório: {ex.Message}", TipoDialogo.Erro, this);
        }
    }

    private void BtnAbrirPastaBarTender_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = TxtCaminhoBarTenderExe.Text.Trim();
            var pasta = File.Exists(exe) ? Path.GetDirectoryName(exe) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus");
            if (Directory.Exists(pasta))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", pasta) { UseShellExecute = true });
            }
            else
            {
                JanelaDialogo.Mostrar("Diretório", $"A pasta de instalação ainda não foi criada:\n{pasta}", TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", $"Não foi possível abrir o diretório: {ex.Message}", TipoDialogo.Erro, this);
        }
    }
}
