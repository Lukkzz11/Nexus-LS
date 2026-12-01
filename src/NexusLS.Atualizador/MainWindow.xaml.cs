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
        var versaoHub = VersaoDoHub();
        TxtHubVersaoRodape.Text = "Nexus Hub v" + versaoHub;
        TxtHubVersaoSobre.Text = "v" + versaoHub + " (Oficial)";
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        TxtCaminhoExe.Text = LocalizarExecutavelPadrao();
        TxtCaminhoBarTenderExe.Text = LocalizarBarTenderPadrao();
        CarregarCodigoMaquinaEDiagnostico();
        CarregarStatusLicenca();
        CarregarStatusVersao();
        CarregarStatusVersaoBarTender();
        CarregarStatusVersaoAlinhavo();
        _ = VerificarAlinhavoNuvemAsync(silencioso: true);
        _ = CarregarCatalogoAsync();

        // Faz checagem automática e não bloqueante do Git vs Instalado na inicialização
        _ = VerificarAtualizacoesGitBackgroundAsync();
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
                var pastaArtefatos = @"C:\Users\Lucas Emanuel\.gemini\antigravity\brain\975d27ab-5c9a-4609-bb4c-9e018d33ea89\prints";
                CapturarPrintsHub(pastaArtefatos);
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
        PageCatalogo.Visibility = pagina == "catalogo" ? Visibility.Visible : Visibility.Collapsed;
        PageAtualizacoes.Visibility = pagina == "atualizacoes" ? Visibility.Visible : Visibility.Collapsed;
        PageLicenca.Visibility = pagina == "licenca" ? Visibility.Visible : Visibility.Collapsed;
        PageDiagnostico.Visibility = pagina == "diagnostico" ? Visibility.Visible : Visibility.Collapsed;
        PageSobre.Visibility = pagina == "sobre" ? Visibility.Visible : Visibility.Collapsed;

        AtualizarMenu(BtnMenuInicio, pagina == "inicio");
        AtualizarMenu(BtnMenuCatalogo, pagina == "catalogo");
        AtualizarMenu(BtnMenuAtualizacoes, pagina == "atualizacoes");
        AtualizarMenu(BtnMenuLicenca, pagina == "licenca");
        AtualizarMenu(BtnMenuDiagnostico, pagina == "diagnostico");
        AtualizarMenu(BtnMenuSobre, pagina == "sobre");

        switch (pagina)
        {
            case "inicio":
                TxtTituloPagina.Text = "Início — Central de Aplicativos";
                TxtSubtituloPagina.Text = "Gerenciamento e inicialização rápida do ecossistema Nexus";
                break;
            case "catalogo":
                TxtTituloPagina.Text = "Mais apps";
                TxtSubtituloPagina.Text = "Outros aplicativos Nexus disponíveis para a sua empresa";
                break;
            case "atualizacoes":
                TxtTituloPagina.Text = "Atualizações do Sistema";
                TxtSubtituloPagina.Text = "Gerenciamento de versões e pacotes de atualização para o Nexus LS e BarTender";
                break;
            case "licenca":
                TxtTituloPagina.Text = "Licenciamento Comercial";
                TxtSubtituloPagina.Text = "Controle de ativação, plano contratado, validade e dispositivos autorizados";
                break;
            case "diagnostico":
                TxtTituloPagina.Text = "Diagnóstico e Suporte Técnico";
                TxtSubtituloPagina.Text = "Verificações automáticas de integridade, comunicação em nuvem e ambiente";
                break;
            case "sobre":
                TxtTituloPagina.Text = "Sobre o Nexus Hub";
                TxtSubtituloPagina.Text = "Informações da plataforma, versão dos aplicativos e suporte oficial";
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

    // ==================== CHECAGEM E SINCRONIZAÇÃO EM NUVEM ====================

    private async Task VerificarAtualizacoesGitBackgroundAsync()
    {
        try
        {
            TxtRotuloSincronizarGit.Text = "Consultando Nuvem...";
            var repo = ConfiguracaoAtualizacao.Repositorio();

            // 1. Verificar Nexus LS
            var exeNexus = TxtCaminhoExe.Text.Trim();
            if (!File.Exists(exeNexus)) exeNexus = LocalizarExecutavelPadrao();
            var fonteNexus = new FonteGitHub(HttpCompartilhado, repo);
            var viNexus = File.Exists(exeNexus) ? FileVersionInfo.GetVersionInfo(exeNexus) : null;
            var versaoNexusStr = viNexus?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            VersaoPrograma.TryParse(versaoNexusStr, out var versaoNexus);
            _atualizador = new AtualizadorService(fonteNexus, AtualizadorService.PastaPadrao(), versaoNexus);
            var resNexus = await _atualizador.VerificarAsync(exeNexus).ConfigureAwait(false);

            // 2. Verificar Nexus BarTender
            var exeBt = TxtCaminhoBarTenderExe.Text.Trim();
            if (!File.Exists(exeBt)) exeBt = LocalizarBarTenderPadrao();
            var fonteBt = new FonteGitHub(HttpCompartilhado, repo, "NexusBarTender.exe", "NexusBarTender.exe.sha256");
            var viBt = File.Exists(exeBt) ? FileVersionInfo.GetVersionInfo(exeBt) : null;
            var versaoBtStr = viBt?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            VersaoPrograma.TryParse(versaoBtStr, out var versaoBt);
            _atualizadorBarTender = new AtualizadorService(fonteBt, AtualizadorService.PastaPadrao(), versaoBt);
            var resBt = await _atualizadorBarTender.VerificarAsync(exeBt).ConfigureAwait(false);

            Dispatcher.Invoke(() =>
            {
                AtualizarUiAposChecagemGit(resNexus, resBt);
            });
        }
        catch
        {
            Dispatcher.Invoke(() =>
            {
                TxtRotuloSincronizarGit.Text = "Sincronizar Nuvem";
            });
        }
    }

    private void AtualizarUiAposChecagemGit(ResultadoVerificacao resNexus, ResultadoVerificacao resBt)
    {
        TxtRotuloSincronizarGit.Text = "Sincronizado";

        // --- Nexus LS ---
        if (resNexus.Estado == EstadoVerificacao.SemNovidade)
        {
            TxtBadgeNexusLS.Text = $"● Atualizado v{resNexus.Atual}";
            TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            TxtVersaoDetalheNexus.Text = $"v{resNexus.Atual}";
            TxtVersaoStatus.Text = $"v{resNexus.Atual} (Nuvem)";
            TxtHomeVersaoInstalada.Text = $"v{resNexus.Atual}";
            TxtVersaoArquivo.Text = $"Versão oficial verificada na nuvem ({resNexus.Atual})";
            BrdNovidade.Visibility = Visibility.Collapsed;
        }
        else if (resNexus.Estado == EstadoVerificacao.Disponivel && resNexus.Nova != null)
        {
            _versaoDisponivel = resNexus.Nova;
            TxtBadgeNexusLS.Text = $"⚠️ Nova versão v{resNexus.Nova.Versao}!";
            TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorAviso");
            TxtVersaoDetalheNexus.Text = $"Instalada: v{resNexus.Atual} • Nova v{resNexus.Nova.Versao} na nuvem";
            TxtVersaoStatus.Text = $"v{resNexus.Atual} (v{resNexus.Nova.Versao} disponível)";
            BadgeMenuUpdate.Visibility = Visibility.Visible;
            TxtNovidadeTitulo.Text = $"🎉 Nova Versão {resNexus.Nova.Versao} do Nexus LS (ERP & PDV)!";
            TxtNovidadeNotas.Text = ObterNotasNexusLS(resNexus.Nova.Notas, resNexus.Nova.Versao.ToString());
            BrdNovidade.Visibility = Visibility.Visible;
            TxtRotuloSincronizarGit.Text = "Atualizar Agora";
        }

        // --- BarTender ---
        if (resBt.Estado == EstadoVerificacao.SemNovidade)
        {
            TxtBadgeBarTender.Text = $"● Atualizado v{resBt.Atual}";
            TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            TxtVersaoDetalheBarTender.Text = $"v{resBt.Atual}";
            TxtStatusModuloBarTender.Text = $"v{resBt.Atual} (Nuvem)";
            TxtVersaoBarTenderInstalada.Text = $"Versão oficial verificada na nuvem ({resBt.Atual})";
            BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
        }
        else if (resBt.Estado == EstadoVerificacao.Disponivel && resBt.Nova != null)
        {
            _versaoDisponivelBarTender = resBt.Nova;
            TxtBadgeBarTender.Text = $"⚠️ Nova versão v{resBt.Nova.Versao}!";
            TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorAviso");
            TxtVersaoDetalheBarTender.Text = $"Instalada: v{resBt.Atual} • Nova v{resBt.Nova.Versao} na nuvem";
            BadgeMenuUpdate.Visibility = Visibility.Visible;
            TxtNovidadeTituloBarTender.Text = $"🎉 Nova Versão {resBt.Nova.Versao} do Nexus BarTender (Etiquetas)!";
            TxtNovidadeNotasBarTender.Text = ObterNotasBarTender(resBt.Nova.Notas, resBt.Nova.Versao.ToString());
            BrdNovidadeBarTender.Visibility = Visibility.Visible;
            TxtRotuloSincronizarGit.Text = "Atualizar Agora";
        }

        if (resNexus.Estado == EstadoVerificacao.SemNovidade && resBt.Estado == EstadoVerificacao.SemNovidade)
        {
            BadgeMenuUpdate.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = $"Todos os programas estão 100% atualizados na nuvem (v{resNexus.Atual}).";
        }
    }

    private static bool ContemTermosBarTender(string texto)
    {
        return texto.Contains("bartender", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("etiqueta", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("bobina", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("gôndola", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("gondola", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("térmica", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("termica", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("impressão", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("impressao", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("código de barras", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("codigo de barras", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContemTermosNexusERP(string texto)
    {
        return texto.Contains("gestao", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("gestão", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("empresa", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("pdv", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("venda", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("caixa", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("estoque", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("financeiro", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("loja", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("fiscal", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("nfc-e", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("nf-e", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("compra", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("fornecedor", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("relatorio", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("relatório", StringComparison.OrdinalIgnoreCase) ||
               texto.Contains("consultor nexus", StringComparison.OrdinalIgnoreCase);
    }

    public static string ObterNotasNexusLS(string? notas, string versao)
    {
        if (string.IsNullOrWhiteSpace(notas))
            return "Atualização oficial do Nexus LS com otimizações no sistema ERP, retaguarda e frente de caixa.";

        var texto = notas.Trim();

        int idxBt = texto.IndexOf("BarTender:", StringComparison.OrdinalIgnoreCase);
        if (idxBt < 0) idxBt = texto.IndexOf("[BarTender]", StringComparison.OrdinalIgnoreCase);
        if (idxBt < 0) idxBt = texto.IndexOf("Nexus BarTender:", StringComparison.OrdinalIgnoreCase);

        if (idxBt >= 0)
        {
            int idxNexus = texto.IndexOf("Nexus LS:", StringComparison.OrdinalIgnoreCase);
            if (idxNexus < 0) idxNexus = texto.IndexOf("Nexus:", StringComparison.OrdinalIgnoreCase);
            if (idxNexus < 0) idxNexus = texto.IndexOf("[Nexus LS]", StringComparison.OrdinalIgnoreCase);
            if (idxNexus < 0) idxNexus = texto.IndexOf("[Nexus]", StringComparison.OrdinalIgnoreCase);

            string parteNexus;
            if (idxNexus >= 0 && idxNexus < idxBt)
            {
                int doisPontos = texto.IndexOf(':', idxNexus);
                int fechaColch = texto.IndexOf(']', idxNexus);
                int inicio = doisPontos >= 0 ? doisPontos + 1 : (fechaColch >= 0 ? fechaColch + 1 : idxNexus);
                parteNexus = texto.Substring(inicio, idxBt - inicio).Trim();
            }
            else if (idxBt > 0)
            {
                parteNexus = texto.Substring(0, idxBt).Trim();
            }
            else
            {
                parteNexus = "";
            }

            parteNexus = parteNexus.TrimEnd('.', ';', ',', '-', ' ');
            if (!string.IsNullOrWhiteSpace(parteNexus))
                return parteNexus + ".";
        }

        if (ContemTermosBarTender(texto) && !ContemTermosNexusERP(texto))
        {
            return $"Atualização oficial do Nexus LS (v{versao}) com melhorias contínuas de compatibilidade e estabilidade geral.";
        }

        var linhas = texto.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var linhasFiltradas = linhas.Where(l => !ContemTermosBarTender(l)).ToList();
        if (linhasFiltradas.Count > 0 && linhasFiltradas.Count < linhas.Length)
        {
            return string.Join(" ", linhasFiltradas).Trim();
        }

        return texto.Trim();
    }

    public static string ObterNotasBarTender(string? notas, string versao)
    {
        if (string.IsNullOrWhiteSpace(notas))
            return "Otimização no motor de renderização de etiquetas térmicas e envio de comandos de impressão.";

        var texto = notas.Trim();

        int idxBt = texto.IndexOf("BarTender:", StringComparison.OrdinalIgnoreCase);
        if (idxBt < 0) idxBt = texto.IndexOf("[BarTender]", StringComparison.OrdinalIgnoreCase);
        if (idxBt < 0) idxBt = texto.IndexOf("Nexus BarTender:", StringComparison.OrdinalIgnoreCase);

        if (idxBt >= 0)
        {
            int doisPontos = texto.IndexOf(':', idxBt);
            int fechaColch = texto.IndexOf(']', idxBt);
            int inicio = doisPontos >= 0 ? doisPontos + 1 : (fechaColch >= 0 ? fechaColch + 1 : idxBt);
            string parteBt = texto.Substring(inicio).Trim();

            int prox = parteBt.IndexOf("\n[", StringComparison.Ordinal);
            if (prox < 0) prox = parteBt.IndexOf("Nexus:", StringComparison.OrdinalIgnoreCase);
            if (prox < 0) prox = parteBt.IndexOf("Nexus LS:", StringComparison.OrdinalIgnoreCase);
            if (prox > 0) parteBt = parteBt.Substring(0, prox).Trim();

            parteBt = parteBt.TrimEnd('.', ';', ',', '-', ' ');
            if (!string.IsNullOrWhiteSpace(parteBt))
                return parteBt + ".";
        }

        var separadores = new[] { '\r', '\n', ';' };
        var partes = texto.Split(separadores, StringSplitOptions.RemoveEmptyEntries);
        var partesBt = partes.Where(p => ContemTermosBarTender(p)).Select(p => p.Trim().TrimEnd('.', ';', ',', '-', ' ')).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();

        if (partesBt.Count > 0)
        {
            return string.Join(". ", partesBt) + ".";
        }

        return $"Atualização oficial do BarTender (v{versao}): Otimização no envio e formatação de etiquetas térmicas, código de barras e sincronização com o banco de dados.";
    }

    private async void BtnSincronizarTudo_Click(object sender, RoutedEventArgs e)
    {
        BtnSincronizarGit.IsEnabled = false;
        TxtStatusGeral.Text = "Consultando e sincronizando com a nuvem...";
        try
        {
            var repo = ConfiguracaoAtualizacao.Repositorio();
            var exeNexus = TxtCaminhoExe.Text.Trim();
            if (!File.Exists(exeNexus)) exeNexus = LocalizarExecutavelPadrao();
            var exeBt = TxtCaminhoBarTenderExe.Text.Trim();
            if (!File.Exists(exeBt)) exeBt = LocalizarBarTenderPadrao();

            var fonteNexus = new FonteGitHub(HttpCompartilhado, repo);
            var viNexus = File.Exists(exeNexus) ? FileVersionInfo.GetVersionInfo(exeNexus) : null;
            var versaoNexusStr = viNexus?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            VersaoPrograma.TryParse(versaoNexusStr, out var versaoNexus);
            _atualizador = new AtualizadorService(fonteNexus, AtualizadorService.PastaPadrao(), versaoNexus);
            var resNexus = await _atualizador.VerificarAsync(exeNexus);

            var fonteBt = new FonteGitHub(HttpCompartilhado, repo, "NexusBarTender.exe", "NexusBarTender.exe.sha256");
            var viBt = File.Exists(exeBt) ? FileVersionInfo.GetVersionInfo(exeBt) : null;
            var versaoBtStr = viBt?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            VersaoPrograma.TryParse(versaoBtStr, out var versaoBt);
            _atualizadorBarTender = new AtualizadorService(fonteBt, AtualizadorService.PastaPadrao(), versaoBt);
            var resBt = await _atualizadorBarTender.VerificarAsync(exeBt);

            AtualizarUiAposChecagemGit(resNexus, resBt);
            var linhaLoja = await AtualizarLojaOnlineSeInstaladaAsync();

            bool precisaNexus = resNexus.Estado == EstadoVerificacao.Disponivel && resNexus.Nova != null;
            bool precisaBt = resBt.Estado == EstadoVerificacao.Disponivel && resBt.Nova != null;

            if (!precisaNexus && !precisaBt)
            {
                TxtStatusGeral.Text = $"Todos os programas estão 100% atualizados na nuvem (v{resNexus.Atual}).";
                JanelaDialogo.Mostrar(
                    "Sistemas Atualizados",
                    $"Todos os aplicativos do Nexus já estão na versão mais recente oficial (v{resNexus.Atual}) sincronizada com a nuvem!\n\n" +
                    $"• Nexus LS: Sincronizado e pronto\n" +
                    $"• Nexus BarTender: Sincronizado e pronto\n" +
                    (linhaLoja is null ? "" : linhaLoja + "\n") + "\n" +
                    "O programa está pronto e nenhuma atualização é necessária.",
                    TipoDialogo.Sucesso,
                    this);
                return;
            }

            var confirm = JanelaDialogo.Confirmar(
                "Atualização do Sistema",
                $"Uma nova versão oficial foi encontrada na nuvem:\n\n" +
                (precisaNexus ? $"• Nexus LS: nova versão v{resNexus.Nova!.Versao}\n" : "• Nexus LS: Atualizado\n") +
                (precisaBt ? $"• Nexus BarTender: nova versão v{resBt.Nova!.Versao}\n" : "• Nexus BarTender: Atualizado\n") +
                (linhaLoja is null ? "" : linhaLoja + "\n") +
                "\nDeseja baixar e instalar a atualização agora?",
                this,
                textoConfirmar: "Atualizar Agora",
                textoCancelar: "Agora Não");

            if (!confirm) return;

            NavegarPara("atualizacoes");

            if (precisaNexus)
            {
                _versaoDisponivel = resNexus.Nova;
                BtnBaixarEInstalar_Click(sender, e);
            }
            if (precisaBt)
            {
                _versaoDisponivelBarTender = resBt.Nova;
                BtnBaixarEInstalarBarTender_Click(sender, e);
            }
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro ao sincronizar com a nuvem: " + ex.Message;
            JanelaDialogo.Mostrar("Erro de Sincronização", "Falha ao sincronizar com a nuvem:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            BtnSincronizarGit.IsEnabled = true;
        }
    }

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
                var tamMb = Math.Max(1, fi.Length / (1024 * 1024));

                TxtVersaoStatus.Text = $"Versão v{verLimpa} ({tamMb} MB)";
                TxtVersaoArquivo.Text = $"v{verLimpa} ({tamMb} MB) — Atualizado em {fi.LastWriteTime:dd/MM/yyyy HH:mm}";
                TxtStatusGeral.Text = $"Nexus LS pronto em: {exe}";

                TxtVersaoDetalheNexus.Text = $"v{verLimpa} ({tamMb} MB)";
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
            TxtVersaoStatus.Text = "Não localizado";
            TxtVersaoArquivo.Text = "Selecione o arquivo NexusLS.exe na página Atualizações";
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
                var mb = fi.Length / (1024.0 * 1024.0);

                TxtStatusModuloBarTender.Text = $"Módulo instalado: v{versao} ({mb:F0} MB)";
                TxtVersaoBarTenderInstalada.Text = $"v{versao} ({mb:F0} MB) — Modificado em: {fi.LastWriteTime:dd/MM/yyyy HH:mm}";
                TxtVersaoDetalheBarTender.Text = $"v{versao} ({mb:F0} MB)";
                TxtSobreVersaoBarTender.Text = $"v{versao}";

                TxtBadgeBarTender.Text = "● Instalado";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            }
            else
            {
                TxtStatusModuloBarTender.Text = "Executável do BarTender não encontrado no caminho informado.";
                TxtVersaoBarTenderInstalada.Text = "Módulo BarTender não localizado neste computador.";
                TxtVersaoDetalheBarTender.Text = "Não instalado";
                TxtSobreVersaoBarTender.Text = "Não instalado";

                TxtBadgeBarTender.Text = "○ Opcional";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorTextoSuave");
            }
        }
        catch
        {
            TxtStatusModuloBarTender.Text = "Módulo BarTender opcional.";
            TxtVersaoDetalheBarTender.Text = "Opcional";
            TxtBadgeBarTender.Text = "○ Opcional";
        }
    }

    // ==================== LICENCIAMENTO ====================

    private async void CarregarStatusLicenca()
    {
        var chaveSalva = _licenca.ChaveSalva;
        if (!string.IsNullOrWhiteSpace(chaveSalva) && string.IsNullOrWhiteSpace(TxtChaveLicenca.Text))
        {
            TxtChaveLicenca.Text = chaveSalva;
        }

        MostrarLicenca(_licenca.AvaliarLocal());
        try
        {
            var online = await _licenca.VerificarAsync();
            MostrarLicenca(online);
        }
        catch (Exception ex)
        {
            TxtLicencaDetalhe.Text = ex.Message;
            TxtSidebarConexao.Text = "Offline";
            DotStatusConexao.Fill = (SolidColorBrush)FindResource("CorAviso");
        }
    }

    private void MostrarLicenca(ResultadoLicencaNuvem r)
    {
        _ultimoResultadoLicenca = r;

        if (!string.IsNullOrWhiteSpace(r.Chave) && string.IsNullOrWhiteSpace(TxtChaveLicenca.Text))
        {
            TxtChaveLicenca.Text = r.Chave;
        }

        var statusNome = r.Estado switch
        {
            EstadoLicencaNuvem.Valida => r.Offline ? "Válida (Modo Offline)" : "Ativa e Autorizada",
            EstadoLicencaNuvem.Vencendo => "Vencendo em breve",
            EstadoLicencaNuvem.Vencida => "Licença Vencida",
            EstadoLicencaNuvem.Bloqueada => "Suspensa / Bloqueada",
            EstadoLicencaNuvem.OutraMaquina => "Limite de Computadores",
            EstadoLicencaNuvem.SemConexao => "Sem Conexão",
            EstadoLicencaNuvem.NaoEncontrada => "Sem Licença Ativa",
            _ => "Chave Inválida"
        };

        var statusCor = r.Estado switch
        {
            EstadoLicencaNuvem.Valida => (SolidColorBrush)FindResource("CorPositivo"),
            EstadoLicencaNuvem.Vencendo or EstadoLicencaNuvem.SemConexao => (SolidColorBrush)FindResource("CorAviso"),
            EstadoLicencaNuvem.NaoEncontrada => (SolidColorBrush)FindResource("CorTextoSuave"),
            _ => (SolidColorBrush)FindResource("CorPerigo")
        };

        // Header e Sidebar
        TxtTopoEmpresa.Text = string.IsNullOrWhiteSpace(r.Empresa) ? "NEXUS HUB" : r.Empresa.ToUpperInvariant();
        TxtTopoLicencaBadge.Text = r.Ativa ? (r.Offline ? "● Licença Offline" : "● Licença Ativa") : "● Licença Não Ativada";
        TxtTopoLicencaBadge.Foreground = statusCor;
        TxtSidebarConexao.Text = r.Offline ? "Modo Offline" : "Conectado";
        DotStatusConexao.Fill = r.Offline ? (SolidColorBrush)FindResource("CorAviso") : (SolidColorBrush)FindResource("CorPositivo");

        // Informações da Instalação (Página Início)
        TxtHomeCliente.Text = string.IsNullOrWhiteSpace(r.Cliente) ? "—" : r.Cliente;
        TxtHomeEmpresa.Text = string.IsNullOrWhiteSpace(r.Empresa) ? "—" : r.Empresa;
        TxtHomePlano.Text = string.IsNullOrWhiteSpace(r.Plano) ? (r.Ativa ? "COMERCIAL" : "—") : r.Plano.ToUpperInvariant();
        TxtHomeLicencaStatus.Text = statusNome;
        TxtHomeLicencaStatus.Foreground = statusCor;
        TxtHomeValidade.Text = r.Validade is { } v ? $"{v:dd/MM/yyyy}" : (r.Ativa ? "Vitalícia" : "—");
        TxtHomeDiasRestantes.Text = r.DiasRestantes is { } d ? $"{d} dia(s)" : (r.Ativa ? "Ilimitado" : "0");

        // Página de Licença
        TxtLicencaStatus.Text = statusNome;
        TxtLicencaStatus.Foreground = statusCor;
        TxtLicencaDetalhe.Text = r.Mensagem;
        TxtLicencaCliente.Text = string.IsNullOrWhiteSpace(r.Cliente) ? "—" : r.Cliente;
        TxtLicencaEmpresa.Text = string.IsNullOrWhiteSpace(r.Empresa) ? "—" : r.Empresa;
        TxtLicencaPlano.Text = string.IsNullOrWhiteSpace(r.Plano) ? (r.Ativa ? "COMERCIAL" : "—") : r.Plano.ToUpperInvariant();

        TxtLicencaValidade.Text = r.Validade is { } v2
            ? $"{v2:dd/MM/yyyy}" + (r.DiasRestantes is { } d2 ? $" ({d2} dia(s) restantes)" : "")
            : "—";

        if (r.DispositivosUsados.HasValue && r.LimiteDispositivos.HasValue)
        {
            TxtLicencaDispositivos.Text = $"{r.DispositivosUsados} de {r.LimiteDispositivos} computador(es)";
        }
        else if (r.Ativa)
        {
            TxtLicencaDispositivos.Text = $"Autorizado ({LicencaService.CodigoDaMaquina()})";
        }
        else
        {
            TxtLicencaDispositivos.Text = "—";
        }

        TxtLicencaVerificacao.Text = r.VerificadaEm is { } ver
            ? $"{ver:dd/MM/yyyy HH:mm}" + (r.Offline ? " (Cache)" : " (Online)")
            : (r.Ativa ? $"{DateTime.Now:dd/MM/yyyy HH:mm}" : "—");

        BtnRemoverLicenca.IsEnabled = !string.IsNullOrWhiteSpace(_licenca.ChaveSalva) || r.Ativa;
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

    private void BtnIniciarNexus_Click(object sender, RoutedEventArgs e) => IniciarNexus("", "Nexus LS");

    /// <summary>A Gestão usa o mesmo programa e o mesmo banco, mas é um app à parte, com janela própria.</summary>
    private void BtnIniciarGestao_Click(object sender, RoutedEventArgs e) => IniciarNexus("--gestao", "Nexus Gestão");

    private void IniciarNexus(string argumento, string nome)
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
                $"Não é possível iniciar o Nexus BarTender porque a licença não está ativa neste computador.\n\nSituação atual: {TxtLicencaStatus.Text}\nDetalhe: {avaliacao.Mensagem}\n\nAtive ou valide sua chave no menu 'Licença'.",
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
            JanelaDialogo.Mostrar("Módulo Não Encontrado", "Executável do Nexus BarTender (NexusBarTender.exe) não foi localizado neste computador.\nVocê pode instalá-lo ou atualizar pelo menu Atualizações.", TipoDialogo.Aviso, this);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            });
            TxtStatusGeral.Text = "Nexus BarTender iniciado com sucesso.";
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro de Inicialização", "Erro ao iniciar o Nexus BarTender: " + ex.Message, TipoDialogo.Erro, this);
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

    // ==================== EVENTOS DE LICENÇA ====================

    private void BtnCopiarHwid_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwid = LicencaService.CodigoDaMaquina();
            Clipboard.SetText(hwid);
            TxtStatusGeral.Text = $"Código deste computador ({hwid}) copiado para a área de transferência!";
            JanelaDialogo.Mostrar("HWID Copiado", $"Código identificador deste computador copiado:\n\n{hwid}", TipoDialogo.Informacao, this);
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Aviso", "Não foi possível copiar o código: " + ex.Message, TipoDialogo.Aviso, this);
        }
    }

    private void BtnCopiarDadosLicenca_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwid = LicencaService.CodigoDaMaquina();
            var chave = string.IsNullOrWhiteSpace(TxtChaveLicenca.Text) ? "—" : TxtChaveLicenca.Text.Trim();
            var relatorio =
                "=== INFORMAÇÕES DA LICENÇA NEXUS ===\r\n" +
                $"Cliente: {TxtLicencaCliente.Text}\r\n" +
                $"Empresa: {TxtLicencaEmpresa.Text}\r\n" +
                $"Plano: {TxtLicencaPlano.Text}\r\n" +
                $"Validade: {TxtLicencaValidade.Text}\r\n" +
                $"Dispositivos Autorizados: {TxtLicencaDispositivos.Text}\r\n" +
                $"HWID deste Computador: {hwid}\r\n" +
                $"Chave da Licença: {chave}\r\n" +
                $"Status: {TxtStatusGeral.Text}\r\n" +
                "=====================================";

            Clipboard.SetText(relatorio);
            TxtStatusGeral.Text = "Dados completos da licença copiados para a área de transferência!";
            JanelaDialogo.Mostrar("Licença Copiada", "As informações completas da licença foram copiadas para a área de transferência.", TipoDialogo.Sucesso, this);
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Aviso", "Não foi possível copiar as informações: " + ex.Message, TipoDialogo.Aviso, this);
        }
    }

    private void BtnColarChave_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                TxtChaveLicenca.Text = Clipboard.GetText().Trim().ToUpperInvariant();
                TxtStatusGeral.Text = "Chave colada da área de transferência.";
            }
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("colar a chave da área de transferência", ex);
        }
    }

    private async void BtnAtivarChave_Click(object sender, RoutedEventArgs e)
    {
        var chave = TxtChaveLicenca.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(chave))
        {
            JanelaDialogo.Mostrar("Chave Obrigatória", "Digite ou cole a chave da licença antes de validar.", TipoDialogo.Aviso, this);
            TxtChaveLicenca.Focus();
            return;
        }

        BtnAtivarChave.IsEnabled = false;
        BtnRevalidarLicenca.IsEnabled = false;
        TxtStatusGeral.Text = "Validando chave de licença no servidor central Nexus LS...";
        try
        {
            var r = await _licenca.AtivarAsync(chave);
            MostrarLicenca(r);
            TxtResultadoLicenca.Text = r.Mensagem;
            TxtResultadoLicenca.Foreground = r.Ativa ? (SolidColorBrush)FindResource("CorPositivo") : (SolidColorBrush)FindResource("CorPerigo");
            TxtStatusGeral.Text = r.Ativa ? "Licença validada e vinculada a este computador com sucesso!" : "Não foi possível ativar a licença: " + r.Mensagem;
        }
        finally
        {
            BtnAtivarChave.IsEnabled = true;
            BtnRevalidarLicenca.IsEnabled = true;
        }
    }

    private async void BtnConsultarChave_Click(object sender, RoutedEventArgs e)
    {
        var chave = TxtChaveLicenca.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(chave))
        {
            JanelaDialogo.Mostrar("Chave Obrigatória", "Digite ou cole a chave da licença antes de consultar.", TipoDialogo.Aviso, this);
            TxtChaveLicenca.Focus();
            return;
        }

        BtnConsultarChave.IsEnabled = false;
        BtnAtivarChave.IsEnabled = false;
        BtnRevalidarLicenca.IsEnabled = false;
        TxtStatusGeral.Text = "Consultando a chave no servidor central Nexus LS (somente leitura)...";
        try
        {
            var r = await _licenca.ConsultarAsync(chave);

            TxtResultadoLicenca.Text = r.Mensagem;
            TxtResultadoLicenca.Foreground = r.Estado switch
            {
                EstadoLicencaNuvem.Valida or EstadoLicencaNuvem.Vencendo => (SolidColorBrush)FindResource("CorPositivo"),
                EstadoLicencaNuvem.SemConexao => (SolidColorBrush)FindResource("CorAviso"),
                _ => (SolidColorBrush)FindResource("CorPerigo")
            };

            // Atualiza apenas o bloco de detalhes: o estado da licença ativa/header continua o mesmo.
            TxtLicencaCliente.Text = string.IsNullOrWhiteSpace(r.Cliente) ? "—" : r.Cliente;
            TxtLicencaEmpresa.Text = string.IsNullOrWhiteSpace(r.Empresa) ? "—" : r.Empresa;
            TxtLicencaPlano.Text = string.IsNullOrWhiteSpace(r.Plano) ? "—" : r.Plano.ToUpperInvariant();
            TxtLicencaValidade.Text = r.Validade is { } v
                ? $"{v:dd/MM/yyyy}" + (r.DiasRestantes is { } d ? $" ({d} dia(s) restantes)" : "")
                : "—";

            if (r.DispositivosUsados.HasValue && r.LimiteDispositivos.HasValue)
            {
                var vinculo = r.EsteComputadorVinculado == true
                    ? " • este computador vinculado"
                    : r.TemVagaNesteComputador == true
                        ? " • há vaga neste computador"
                        : " • limite atingido";
                TxtLicencaDispositivos.Text = $"{r.DispositivosUsados} de {r.LimiteDispositivos} computador(es){vinculo}";
            }
            else
            {
                TxtLicencaDispositivos.Text = "—";
            }

            TxtLicencaVerificacao.Text = r.VerificadaEm is { } ver ? $"{ver:dd/MM/yyyy HH:mm} (Consulta)" : "—";

            if (r.MaquinasVinculadas is { } maquinas)
            {
                var lista = maquinas.Count > 0 ? string.Join(", ", maquinas) : "nenhum computador vinculado";
                TxtLicencaDetalhe.Text = $"{r.Mensagem}\nComputadores vinculados: {lista}.";
            }
            else
            {
                TxtLicencaDetalhe.Text = r.Mensagem;
            }

            TxtStatusGeral.Text = "Consulta concluída (somente leitura, nada foi vinculado).";
        }
        finally
        {
            BtnConsultarChave.IsEnabled = true;
            BtnAtivarChave.IsEnabled = true;
            BtnRevalidarLicenca.IsEnabled = true;
        }
    }

    private async void BtnTestarConexao_Click(object sender, RoutedEventArgs e)
    {
        BtnTestarConexao.IsEnabled = false;
        TxtStatusGeral.Text = "Testando a conexão com o serviço de licenças...";
        try
        {
            var r = await _licenca.TestarConexaoAsync();
            if (r.Online)
            {
                TxtResultadoLicenca.Text = $"Servidor online em {r.LatenciaMs} ms.";
                TxtResultadoLicenca.Foreground = (SolidColorBrush)FindResource("CorPositivo");
                TxtSidebarConexao.Text = "Conectado";
                DotStatusConexao.Fill = (SolidColorBrush)FindResource("CorPositivo");
                TxtStatusGeral.Text = "Serviço de licenças acessível.";
            }
            else
            {
                TxtResultadoLicenca.Text = $"Sem conexão: {r.Mensagem}";
                TxtResultadoLicenca.Foreground = (SolidColorBrush)FindResource("CorPerigo");
                TxtSidebarConexao.Text = "Offline";
                DotStatusConexao.Fill = (SolidColorBrush)FindResource("CorAviso");
                TxtStatusGeral.Text = "Não foi possível falar com o serviço de licenças.";
            }
        }
        finally
        {
            BtnTestarConexao.IsEnabled = true;
        }
    }

    private async void BtnRevalidarLicenca_Click(object sender, RoutedEventArgs e)
    {
        BtnRevalidarLicenca.IsEnabled = false;
        TxtStatusGeral.Text = "Sincronizando situação da licença com o servidor...";
        try
        {
            var r = await _licenca.VerificarAsync();
            MostrarLicenca(r);
            TxtResultadoLicenca.Text = r.Mensagem;
            TxtResultadoLicenca.Foreground = r.Ativa ? (SolidColorBrush)FindResource("CorPositivo") : (SolidColorBrush)FindResource("CorPerigo");
            TxtStatusGeral.Text = "Sincronização de licença concluída.";
        }
        finally
        {
            BtnRevalidarLicenca.IsEnabled = true;
        }
    }

    private async void BtnRemoverLicenca_Click(object sender, RoutedEventArgs e)
    {
        if (!JanelaDialogo.Confirmar(
            "Confirmar Desvinculação",
            "Deseja desvincular e remover a licença deste computador?\n\nIsso liberará a vaga deste computador no servidor e você precisará informar a chave novamente para usar o Nexus LS aqui.",
            this))
            return;

        BtnRemoverLicenca.IsEnabled = false;
        TxtStatusGeral.Text = "Desvinculando computador no servidor e removendo licença local...";
        try
        {
            await _licenca.RemoverAsync();
            TxtChaveLicenca.Text = "";
            MostrarLicenca(_licenca.AvaliarLocal());
            TxtResultadoLicenca.Text = "Licença desvinculada e removida deste computador.";
            TxtResultadoLicenca.Foreground = (SolidColorBrush)FindResource("CorTextoSuave");
            TxtStatusGeral.Text = "Computador desvinculado com sucesso.";
        }
        finally
        {
            BtnRemoverLicenca.IsEnabled = true;
        }
    }

    // ==================== ATUALIZAÇÕES DO NEXUS LS ====================

    private void BtnSelecionarExe_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog
        {
            Filter = "Nexus Executável (NexusLS.exe)|NexusLS.exe|Executáveis (*.exe)|*.exe",
            Title = "Selecionar Executável do Nexus LS"
        };
        if (ofd.ShowDialog(this) == true)
        {
            TxtCaminhoExe.Text = ofd.FileName;
            CarregarStatusVersao();
        }
    }

    private async void BtnVerificarAtualizacao_Click(object sender, RoutedEventArgs e)
    {
        BtnVerificarAtualizacao.IsEnabled = false;
        TxtStatusGeral.Text = "Consultando atualizações online no repositório oficial...";
        try
        {
            var repo = ConfiguracaoAtualizacao.Repositorio();
            var fonte = new FonteGitHub(HttpCompartilhado, repo);
            var exeAlvo = TxtCaminhoExe.Text.Trim();
            if (!File.Exists(exeAlvo)) exeAlvo = LocalizarExecutavelPadrao();

            var vi = File.Exists(exeAlvo) ? FileVersionInfo.GetVersionInfo(exeAlvo) : null;
            var versaoStr = vi?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            if (!VersaoPrograma.TryParse(versaoStr, out var versaoAtual))
            {
                versaoAtual = new VersaoPrograma(1, 0, 0);
            }

            _atualizador = new AtualizadorService(fonte, AtualizadorService.PastaPadrao(), versaoAtual);
            var res = await _atualizador.VerificarAsync(exeAlvo);

            if (res.Estado == EstadoVerificacao.Disponivel && res.Nova != null)
            {
                _versaoDisponivel = res.Nova;
                BrdNovidade.Visibility = Visibility.Visible;
                TxtNovidadeTitulo.Text = $"🎉 Nova Versão {_versaoDisponivel.Versao} do Nexus LS (ERP & PDV)!";
                TxtNovidadeNotas.Text = ObterNotasNexusLS(_versaoDisponivel.Notas, _versaoDisponivel.Versao.ToString());
                TxtStatusGeral.Text = $"Nova versão {_versaoDisponivel.Versao} encontrada na nuvem!";
                BadgeMenuUpdate.Visibility = Visibility.Visible;
                TxtBadgeNexusLS.Text = $"⚠️ Nova v{_versaoDisponivel.Versao}!";
                TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorAviso");
            }
            else if (res.Estado == EstadoVerificacao.SemNovidade)
            {
                BrdNovidade.Visibility = Visibility.Collapsed;
                BadgeMenuUpdate.Visibility = Visibility.Collapsed;
                TxtVersaoStatus.Text = $"v{res.Atual} (Nuvem)";
                TxtVersaoArquivo.Text = $"Versão verificada na nuvem ({res.Atual})";
                TxtBadgeNexusLS.Text = $"● Atualizado v{res.Atual}";
                TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorPositivo");
                TxtVersaoDetalheNexus.Text = $"v{res.Atual}";
                TxtStatusGeral.Text = "O Nexus LS já está atualizado com a versão oficial na nuvem.";
                JanelaDialogo.Mostrar("Sistema Atualizado", $"O Nexus LS já está totalmente atualizado na versão v{res.Atual}.\nO executável instalado confere com a versão oficial da nuvem.", TipoDialogo.Sucesso, this);
            }
            else
            {
                BrdNovidade.Visibility = Visibility.Collapsed;
                TxtStatusGeral.Text = res.Mensagem;
                JanelaDialogo.Mostrar("Verificação Online", res.Mensagem, TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro ao verificar: " + ex.Message;
            JanelaDialogo.Mostrar("Erro", "Falha ao verificar atualizações:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            BtnVerificarAtualizacao.IsEnabled = true;
        }
    }

    private async void BtnBaixarEInstalar_Click(object sender, RoutedEventArgs e)
    {
        if (_atualizador is null || _versaoDisponivel is null) return;

        BtnBaixarEInstalar.IsEnabled = false;
        PrgAtualizacao.Visibility = Visibility.Visible;
        PrgAtualizacao.IsIndeterminate = true;
        TxtStatusGeral.Text = $"Baixando versão {_versaoDisponivel.Versao}...";

        try
        {
            var progresso = new Progress<double>(p =>
            {
                PrgAtualizacao.IsIndeterminate = false;
                PrgAtualizacao.Value = p * 100;
                TxtStatusGeral.Text = $"Baixando atualização do Nexus LS... {p:P0}";
            });

            var versaoInstaladaNova = _versaoDisponivel.Versao;
            var arquivoBaixado = await _atualizador.BaixarAsync(_versaoDisponivel, progresso, "NexusLS");
            TxtStatusGeral.Text = "Download concluído e conferido com assinatura SHA-256.";

            if (!FecharProcessoSeguro("NexusLS"))
            {
                AvisarQueNaoFechou("Nexus LS");
                return;
            }

            var exeAlvo = TxtCaminhoExe.Text.Trim();
            if (File.Exists(exeAlvo))
            {
                var backup = Path.Combine(Path.GetDirectoryName(exeAlvo)!, "NexusLS.anterior.exe");
                File.Copy(exeAlvo, backup, overwrite: true);
            }

            AtualizadorService.TrocarExecutavel(exeAlvo, arquivoBaixado);
            CarregarStatusVersao();
            _versaoDisponivel = null;
            BrdNovidade.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = "Nexus LS atualizado com sucesso para a versão " + versaoInstaladaNova;
            JanelaDialogo.Mostrar("Atualização Concluída", "Nexus LS atualizado com sucesso para a versão " + versaoInstaladaNova + "!", TipoDialogo.Sucesso, this);
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro na atualização: " + ex.Message;
            JanelaDialogo.Mostrar("Falha na Atualização", "Falha na atualização:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            PrgAtualizacao.Visibility = Visibility.Collapsed;
            BtnBaixarEInstalar.IsEnabled = true;
        }
    }

    private void BtnRestaurarBackup_Click(object sender, RoutedEventArgs e)
    {
        var exeAlvo = TxtCaminhoExe.Text.Trim();
        var pasta = Path.GetDirectoryName(exeAlvo) ?? AppContext.BaseDirectory;
        var backup = Path.Combine(pasta, "NexusLS.anterior.exe");

        if (!File.Exists(backup))
        {
            JanelaDialogo.Mostrar("Backup Não Encontrado", "Nenhum arquivo de backup anterior encontrado em:\n" + backup, TipoDialogo.Aviso, this);
            return;
        }

        if (JanelaDialogo.Confirmar("Restaurar Versão Anterior", $"Deseja restaurar a versão anterior ({backup}) sobre o executável atual?", this))
        {
            try
            {
                if (!FecharProcessoSeguro("NexusLS"))
                {
                    AvisarQueNaoFechou("Nexus LS");
                    return;
                }

                var pastaExe = Path.GetDirectoryName(Path.GetFullPath(exeAlvo)) ?? AppContext.BaseDirectory;
                var intermediario = Path.Combine(pastaExe, "restaurar-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(backup, intermediario, overwrite: true);
                AtualizadorService.TrocarExecutavel(exeAlvo, intermediario);
                CarregarStatusVersao();
                TxtStatusGeral.Text = "Versão anterior restaurada com sucesso.";
                JanelaDialogo.Mostrar("Sucesso", "Versão anterior restaurada com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao restaurar backup: " + ex.Message, TipoDialogo.Erro, this);
            }
        }
    }

    private void BtnCopiarCompilado_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog
        {
            Filter = "Executável Nexus (*.exe)|NexusLS.exe;*.exe",
            Title = "Selecionar Pacote Executável para Atualizar"
        };

        if (ofd.ShowDialog(this) == true)
        {
            try
            {
                if (!FecharProcessoSeguro("NexusLS"))
                {
                    AvisarQueNaoFechou("Nexus LS");
                    return;
                }

                var exeAlvo = TxtCaminhoExe.Text.Trim();
                if (File.Exists(exeAlvo))
                {
                    var backup = Path.Combine(Path.GetDirectoryName(exeAlvo)!, "NexusLS.anterior.exe");
                    File.Copy(exeAlvo, backup, overwrite: true);
                }

                var pastaExe = Path.GetDirectoryName(Path.GetFullPath(exeAlvo)) ?? AppContext.BaseDirectory;
                var intermediario = Path.Combine(pastaExe, "novo-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(ofd.FileName, intermediario, overwrite: true);
                AtualizadorService.TrocarExecutavel(exeAlvo, intermediario);
                CarregarStatusVersao();
                TxtStatusGeral.Text = "Executável atualizado com sucesso a partir de: " + ofd.FileName;
                JanelaDialogo.Mostrar("Atualizado", "Executável atualizado com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao copiar arquivo: " + ex.Message, TipoDialogo.Erro, this);
            }
        }
    }

    // ==================== ATUALIZAÇÕES DO BARTENDER ====================

    private void BtnSelecionarBarTenderExe_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog
        {
            Title = "Selecionar Executável do Nexus BarTender",
            Filter = "Executável Nexus BarTender|NexusBarTender.exe|Executáveis (*.exe)|*.exe|Todos os Arquivos|*.*"
        };

        if (d.ShowDialog(this) == true)
        {
            TxtCaminhoBarTenderExe.Text = d.FileName;
            CarregarStatusVersaoBarTender();
        }
    }

    private async void BtnVerificarAtualizacaoBarTender_Click(object sender, RoutedEventArgs e)
    {
        BtnVerificarAtualizacaoBarTender.IsEnabled = false;
        TxtStatusGeral.Text = "Consultando atualizações online para o Nexus BarTender...";
        try
        {
            var repo = ConfiguracaoAtualizacao.Repositorio();
            var fonte = new FonteGitHub(HttpCompartilhado, repo, "NexusBarTender.exe", "NexusBarTender.exe.sha256");
            var exeAlvoBt = TxtCaminhoBarTenderExe.Text.Trim();
            if (!File.Exists(exeAlvoBt)) exeAlvoBt = LocalizarBarTenderPadrao();

            var vi = File.Exists(exeAlvoBt) ? FileVersionInfo.GetVersionInfo(exeAlvoBt) : null;
            var versaoStr = vi?.ProductVersion?.Split('+')[0] ?? vi?.FileVersion ?? "1.0.0";
            if (!VersaoPrograma.TryParse(versaoStr, out var versaoAtual))
            {
                versaoAtual = new VersaoPrograma(1, 0, 0);
            }

            _atualizadorBarTender = new AtualizadorService(fonte, AtualizadorService.PastaPadrao(), versaoAtual);
            var res = await _atualizadorBarTender.VerificarAsync(exeAlvoBt);

            if (res.Estado == EstadoVerificacao.Disponivel && res.Nova != null)
            {
                _versaoDisponivelBarTender = res.Nova;
                BrdNovidadeBarTender.Visibility = Visibility.Visible;
                TxtNovidadeTituloBarTender.Text = $"🎉 Nova Versão {_versaoDisponivelBarTender.Versao} do Nexus BarTender (Etiquetas)!";
                TxtNovidadeNotasBarTender.Text = ObterNotasBarTender(_versaoDisponivelBarTender.Notas, _versaoDisponivelBarTender.Versao.ToString());
                TxtStatusGeral.Text = $"Nova versão {_versaoDisponivelBarTender.Versao} do BarTender encontrada na nuvem!";
                BadgeMenuUpdate.Visibility = Visibility.Visible;
                TxtBadgeBarTender.Text = $"⚠️ Nova v{_versaoDisponivelBarTender.Versao}!";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorAviso");
            }
            else if (res.Estado == EstadoVerificacao.SemNovidade)
            {
                BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
                TxtStatusModuloBarTender.Text = $"v{res.Atual} (Nuvem)";
                TxtVersaoBarTenderInstalada.Text = $"Versão verificada na nuvem ({res.Atual})";
                TxtBadgeBarTender.Text = $"● Atualizado v{res.Atual}";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
                TxtVersaoDetalheBarTender.Text = $"v{res.Atual}";
                TxtStatusGeral.Text = "O Nexus BarTender já está na versão mais recente disponível na nuvem.";
                JanelaDialogo.Mostrar("Módulo Atualizado", $"O Nexus BarTender já está totalmente atualizado na versão v{res.Atual}.\nO executável instalado confere com a versão oficial da nuvem.", TipoDialogo.Sucesso, this);
            }
            else
            {
                BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
                TxtStatusGeral.Text = res.Mensagem;
                JanelaDialogo.Mostrar("Verificação BarTender", res.Mensagem, TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro ao verificar BarTender: " + ex.Message;
            JanelaDialogo.Mostrar("Erro", "Falha ao verificar atualizações do BarTender:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            BtnVerificarAtualizacaoBarTender.IsEnabled = true;
        }
    }

    private async void BtnBaixarEInstalarBarTender_Click(object sender, RoutedEventArgs e)
    {
        if (_atualizadorBarTender is null || _versaoDisponivelBarTender is null) return;

        BtnBaixarEInstalarBarTender.IsEnabled = false;
        PrgAtualizacaoBarTender.Visibility = Visibility.Visible;
        PrgAtualizacaoBarTender.IsIndeterminate = true;
        var versaoBaixando = _versaoDisponivelBarTender.Versao;
        TxtStatusGeral.Text = $"Baixando BarTender versão {versaoBaixando}...";

        try
        {
            var progresso = new Progress<double>(p =>
            {
                PrgAtualizacaoBarTender.IsIndeterminate = false;
                PrgAtualizacaoBarTender.Value = p * 100;
                TxtStatusGeral.Text = $"Baixando atualização do BarTender... {p:P0}";
            });

            var arquivoBaixado = await _atualizadorBarTender.BaixarAsync(_versaoDisponivelBarTender, progresso, "NexusBarTender");
            TxtStatusGeral.Text = "Download do BarTender concluído com verificação SHA-256.";

            if (!FecharProcessoSeguro("NexusBarTender"))
            {
                AvisarQueNaoFechou("Nexus BarTender");
                return;
            }

            var exeAlvo = TxtCaminhoBarTenderExe.Text.Trim();
            if (string.IsNullOrWhiteSpace(exeAlvo)) exeAlvo = @"C:\NexusLS\publicar\NexusBarTender.exe";

            if (File.Exists(exeAlvo))
            {
                var backup = Path.Combine(Path.GetDirectoryName(exeAlvo)!, "NexusBarTender.anterior.exe");
                File.Copy(exeAlvo, backup, overwrite: true);
            }

            AtualizadorService.TrocarExecutavel(exeAlvo, arquivoBaixado);
            CarregarStatusVersaoBarTender();
            _versaoDisponivelBarTender = null;
            BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = "Nexus BarTender atualizado com sucesso para a versão " + versaoBaixando;
            JanelaDialogo.Mostrar("Atualização Concluída", "Nexus BarTender atualizado com sucesso!", TipoDialogo.Sucesso, this);
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro na atualização do BarTender: " + ex.Message;
            JanelaDialogo.Mostrar("Falha na Atualização", "Falha na atualização do BarTender:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            PrgAtualizacaoBarTender.Visibility = Visibility.Collapsed;
            BtnBaixarEInstalarBarTender.IsEnabled = true;
        }
    }

    private void BtnRestaurarBackupBarTender_Click(object sender, RoutedEventArgs e)
    {
        var exeAlvo = TxtCaminhoBarTenderExe.Text.Trim();
        var pasta = Path.GetDirectoryName(exeAlvo) ?? AppContext.BaseDirectory;
        var backup = Path.Combine(pasta, "NexusBarTender.anterior.exe");

        if (!File.Exists(backup))
        {
            JanelaDialogo.Mostrar("Backup Não Encontrado", "Nenhum arquivo de backup anterior do BarTender encontrado em:\n" + backup, TipoDialogo.Aviso, this);
            return;
        }

        if (JanelaDialogo.Confirmar("Confirmar Restauração", $"Deseja restaurar a versão anterior do BarTender ({backup})?", this))
        {
            try
            {
                if (!FecharProcessoSeguro("NexusBarTender"))
                {
                    AvisarQueNaoFechou("Nexus BarTender");
                    return;
                }

                var pastaExe = Path.GetDirectoryName(Path.GetFullPath(exeAlvo)) ?? AppContext.BaseDirectory;
                var intermediario = Path.Combine(pastaExe, "restaurar-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(backup, intermediario, overwrite: true);
                AtualizadorService.TrocarExecutavel(exeAlvo, intermediario);
                CarregarStatusVersaoBarTender();
                JanelaDialogo.Mostrar("Sucesso", "Versão anterior do BarTender restaurada com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao restaurar backup do BarTender: " + ex.Message, TipoDialogo.Erro, this);
            }
        }
    }

    private void BtnCopiarCompiladoBarTender_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog
        {
            Title = "Selecionar Novo Executável NexusBarTender.exe",
            Filter = "Executável NexusBarTender.exe|NexusBarTender.exe|Executáveis (*.exe)|*.exe"
        };

        if (d.ShowDialog(this) == true)
        {
            try
            {
                var destino = TxtCaminhoBarTenderExe.Text.Trim();
                if (string.IsNullOrWhiteSpace(destino)) destino = @"C:\NexusLS\publicar\NexusBarTender.exe";

                if (!FecharProcessoSeguro("NexusBarTender"))
                {
                    AvisarQueNaoFechou("Nexus BarTender");
                    return;
                }

                if (File.Exists(destino))
                {
                    var backup = Path.Combine(Path.GetDirectoryName(destino)!, "NexusBarTender.anterior.exe");
                    File.Copy(destino, backup, overwrite: true);
                }

                var pastaExe = Path.GetDirectoryName(Path.GetFullPath(destino)) ?? AppContext.BaseDirectory;
                var intermediario = Path.Combine(pastaExe, "novo-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(d.FileName, intermediario, overwrite: true);
                AtualizadorService.TrocarExecutavel(destino, intermediario);
                CarregarStatusVersaoBarTender();
                JanelaDialogo.Mostrar("Atualizado", "Executável do BarTender atualizado com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao copiar arquivo do BarTender: " + ex.Message, TipoDialogo.Erro, this);
            }
        }
    }

    /// <summary>
    /// Pede para o programa fechar (como clicar no X). Espere até ele sair e NÃO mata o processo:
    /// encerrar o Nexus à força no meio de uma gravação é justamente o que estraga o banco. Se ele não
    /// fechar (por exemplo, com o caixa aberto, que o programa bloqueia de propósito), o chamador avisa e desiste.
    /// </summary>
    private static bool FecharProcessoSeguro(string nomeDoProcesso)
    {
        var processos = Process.GetProcessesByName(nomeDoProcesso);
        if (processos.Length == 0) return true;

        foreach (var p in processos)
        {
            try { p.CloseMainWindow(); }
            catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha($"pedir para fechar {nomeDoProcesso}", ex); }
        }

        var limite = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < limite)
        {
            var vivos = 0;
            foreach (var p in processos)
            {
                try { if (!p.HasExited) vivos++; }
                catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha($"conferir se {nomeDoProcesso} fechou", ex); }
            }
            if (vivos == 0) return true;
            EsperarSemTravar(500);
        }

        foreach (var p in processos)
        {
            try { if (!p.HasExited) return false; }
            catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha($"conferir o encerramento de {nomeDoProcesso}", ex); }
        }
        return true;
    }

    /// <summary>Espera sem congelar a janela: segue atendendo cliques e redesenhando enquanto aguarda.</summary>
    private static void EsperarSemTravar(int milissegundos)
    {
        var fim = DateTime.UtcNow.AddMilliseconds(milissegundos);
        while (DateTime.UtcNow < fim)
        {
            Application.Current?.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Thread.Sleep(20);
        }
    }

    /// <summary>Avisa que o programa não fechou e que nada foi trocado.</summary>
    private void AvisarQueNaoFechou(string nomeAmigavel)
    {
        TxtStatusGeral.Text = $"Atualização cancelada: feche o {nomeAmigavel} e tente de novo.";
        JanelaDialogo.Mostrar(
            "Nexus Atualizador",
            $"O {nomeAmigavel} não fechou, então nada foi trocado.\n\n" +
            "Feche o programa (confira se há uma tela com o caixa aberto pedindo para fechar) e clique em instalar de novo.\n\n" +
            "O atualizador não encerra o programa à força para não corromper o banco de dados.",
            TipoDialogo.Aviso,
            this);
    }

    // ==================== DIAGNÓSTICO E SUPORTE ====================

    private async void BtnExecutarDiagnostico_Click(object sender, RoutedEventArgs e)
    {
        BtnExecutarDiagnostico.IsEnabled = false;
        TxtStatusGeral.Text = "Executando bateria de diagnósticos reais do Nexus...";

        try
        {
            // 1. Internet
            TxtDiagInternetStatus.Text = "Testando...";
            bool internetOk = false;
            try
            {
                using var pingHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var resp = await pingHttp.GetAsync("https://www.google.com");
                internetOk = resp.IsSuccessStatusCode;
            }
            catch
            {
                internetOk = false;
            }
            SetBadgeStatus(BrdDiagInternet, TxtDiagInternetStatus, internetOk, "Conectado", "Falha de Conexão");

            // 2. Firebase
            TxtDiagFirebaseStatus.Text = "Verificando...";
            bool firebaseOk = false;
            try
            {
                var r = await _licenca.VerificarAsync();
                MostrarLicenca(r);
                firebaseOk = !r.Offline && r.Estado != EstadoLicencaNuvem.SemConexao;
            }
            catch
            {
                firebaseOk = false;
            }
            SetBadgeStatus(BrdDiagFirebase, TxtDiagFirebaseStatus, firebaseOk, "Online (nexus-ls)", "Serviço Inacessível");

            // 3. Licença
            var lic = _ultimoResultadoLicenca ?? _licenca.AvaliarLocal();
            SetBadgeStatus(BrdDiagLicenca, TxtDiagLicencaStatus, lic.Ativa, "Ativa e Autorizada", "Não Ativada", "Vencendo");

            // 4. Arquivos e Dados
            var pastaDados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS");
            bool arquivosOk = false;
            try
            {
                Directory.CreateDirectory(pastaDados);
                var teste = Path.Combine(pastaDados, ".test_diag");
                File.WriteAllText(teste, "ok");
                File.Delete(teste);
                arquivosOk = true;
            }
            catch
            {
                arquivosOk = false;
            }
            SetBadgeStatus(BrdDiagArquivos, TxtDiagArquivosStatus, arquivosOk, "Íntegro e Acessível", "Erro de Permissão");

            // 5. Nexus LS
            var exeLS = TxtCaminhoExe.Text.Trim();
            bool nexusOk = File.Exists(exeLS);
            SetBadgeStatus(BrdDiagNexus, TxtDiagNexusStatus, nexusOk, "Instalado e Pronto", "Executável Ausente");

            // 6. BarTender
            var exeBT = TxtCaminhoBarTenderExe.Text.Trim();
            bool btOk = File.Exists(exeBT);
            SetBadgeStatus(BrdDiagBarTender, TxtDiagBarTenderStatus, btOk ? true : (bool?)null, "Instalado e Pronto", "Não Instalado", "Módulo Opcional");

            // 6b. Alinhavo
            CarregarStatusVersaoAlinhavo();
            var exeAl = _exeAlinhavo;
            bool alExiste = File.Exists(exeAl);
            bool alManequim = alExiste && ManequimAlinhavoPresente(exeAl);
            TxtDiagAlinhavoDesc.Text = alExiste
                ? (alManequim ? "Executável alinhavo.exe e manequim 3D localizados" : "alinhavo.exe localizado, mas falta assets\\manequim")
                : "alinhavo.exe não localizado";
            SetBadgeStatus(BrdDiagAlinhavo, TxtDiagAlinhavoStatus, alExiste ? alManequim : (bool?)null, "Instalado e Pronto", "Manequim Ausente", "Módulo Opcional");

            // 7. Sistema de Updates
            TxtDiagUpdatesStatus.Text = "Checando...";
            bool updateOk = false;
            try
            {
                var repo = ConfiguracaoAtualizacao.Repositorio();
                using var req = new HttpRequestMessage(HttpMethod.Head, $"https://api.github.com/repos/{repo}/releases/latest");
                req.Headers.UserAgent.ParseAdd("NexusLS-Diag/1.0");
                var rResp = await HttpCompartilhado.SendAsync(req);
                updateOk = rResp.IsSuccessStatusCode;
            }
            catch
            {
                updateOk = false;
            }
            SetBadgeStatus(BrdDiagUpdates, TxtDiagUpdatesStatus, updateOk, "Nuvem Operacional", "Servidor Offline");

            TxtStatusGeral.Text = "Diagnóstico do Nexus concluído.";
        }
        finally
        {
            BtnExecutarDiagnostico.IsEnabled = true;
        }
    }

    private static void SetBadgeStatus(Border brd, TextBlock txt, bool? status, string okTexto, string erroTexto, string? neutroTexto = null)
    {
        if (status == true)
        {
            brd.Background = new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7)); // Verde
            txt.Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34));
            txt.Text = okTexto;
        }
        else if (status == false)
        {
            brd.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2)); // Vermelho
            txt.Foreground = new SolidColorBrush(Color.FromRgb(0x99, 0x1B, 0x1B));
            txt.Text = erroTexto;
        }
        else
        {
            brd.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7)); // Amarelo
            txt.Foreground = new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E));
            txt.Text = neutroTexto ?? "Opcional";
        }
    }

    private void BtnCopiarDiagnostico_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var r = _ultimoResultadoLicenca ?? _licenca.AvaliarLocal();
            var relatorio =
                $"=== RELATÓRIO TÉCNICO NEXUS HUB ===\r\n" +
                $"Data e Hora: {DateTime.Now:dd/MM/yyyy HH:mm:ss}\r\n" +
                $"Computador: {Environment.MachineName}\r\n" +
                $"HWID: {LicencaService.CodigoDaMaquina()}\r\n" +
                $"Sistema Operacional: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})\r\n" +
                $"Ambiente .NET: {RuntimeInformation.FrameworkDescription}\r\n" +
                $"Status da Licença: {TxtLicencaStatus.Text}\r\n" +
                $"Cliente: {TxtLicencaCliente.Text} | Empresa: {TxtLicencaEmpresa.Text}\r\n" +
                $"Plano: {TxtLicencaPlano.Text} | Validade: {TxtLicencaValidade.Text}\r\n" +
                $"Executável Nexus LS: {TxtCaminhoExe.Text} ({TxtVersaoStatus.Text})\r\n" +
                $"Executável BarTender: {TxtCaminhoBarTenderExe.Text} ({TxtStatusModuloBarTender.Text})\r\n" +
                $"Executável Alinhavo: {_exeAlinhavo} ({TxtStatusModuloAlinhavo.Text})";

            Clipboard.SetText(relatorio);
            TxtStatusGeral.Text = "Relatório de diagnóstico copiado para a área de transferência!";
            JanelaDialogo.Mostrar("Relatório Copiado", "O relatório de diagnóstico foi copiado para a área de transferência!\nBasta colar (Ctrl+V) no atendimento ao cliente.", TipoDialogo.Sucesso, this);
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", "Não foi possível copiar o relatório: " + ex.Message, TipoDialogo.Aviso, this);
        }
    }

    private void BtnAbrirPastaDados_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS");
            Directory.CreateDirectory(pasta);
            Process.Start(new ProcessStartInfo(pasta) { UseShellExecute = true });
            TxtStatusGeral.Text = "Pasta de dados locais aberta: " + pasta;
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", "Não foi possível abrir a pasta de dados: " + ex.Message, TipoDialogo.Erro, this);
        }
    }

    // ==================== ATALHO DO WINDOWS ====================

    private void BtnCriarAtalhoDesktop_Click(object sender, RoutedEventArgs e)
    {
        CriarAtalhoDesktop(silencioso: false);
    }

    public static void CriarAtalhoDesktop(bool silencioso)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var caminhoAtalho = Path.Combine(desktop, "Nexus Hub — Central de Aplicativos.lnk");
            var alvoExe = Process.GetCurrentProcess().MainModule?.FileName ?? @"C:\NexusLS\publicar\atualizador.exe";

            if (!File.Exists(alvoExe) || alvoExe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                alvoExe = @"C:\NexusLS\publicar\atualizador.exe";
            }

            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type != null)
            {
                dynamic? shell = Activator.CreateInstance(type);
                if (shell != null)
                {
                    dynamic shortcut = shell.CreateShortcut(caminhoAtalho);
                    shortcut.TargetPath = alvoExe;
                    shortcut.WorkingDirectory = Path.GetDirectoryName(alvoExe);
                    shortcut.Description = "Nexus Hub — Central de Aplicativos Nexus";
                    shortcut.Save();

                    if (!silencioso)
                    {
                        JanelaDialogo.Mostrar("Atalho Criado", $"Atalho criado com sucesso na Área de Trabalho:\n{caminhoAtalho}", TipoDialogo.Sucesso);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (!silencioso)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao criar atalho: " + ex.Message, TipoDialogo.Erro);
            }
        }
    }

    private void BtnSuporteWhatsApp_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://wa.me/5581998805031") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("WhatsApp de Suporte", "Abra seu navegador e acerte o contato via WhatsApp:\n+55 81 99880-5031\n\nErro: " + ex.Message, TipoDialogo.Aviso, this);
        }
    }

    private void BtnSuporteEmail_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("mailto:lucasesilva438@gmail.com?subject=Suporte%20Nexus%20Hub") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("E-mail de Suporte", "Envie uma mensagem para:\nlucasesilva438@gmail.com\n\nErro: " + ex.Message, TipoDialogo.Aviso, this);
        }
    }

    public void CapturarPrintsHub(string pastaDestino)
    {
        try
        {
            Directory.CreateDirectory(pastaDestino);

            Width = 1340;
            Height = 760;
            Show();
            UpdateLayout();

            var telas = new (string rota, string arquivo)[]
            {
                ("inicio", "Nexus_Hub_01_Inicio.png"),
                ("catalogo", "Nexus_Hub_08_Mais_Apps.png"),
                ("atualizacoes", "Nexus_Hub_02_Atualizacoes.png"),
                ("licenca", "Nexus_Hub_03_Licenca.png"),
                ("diagnostico", "Nexus_Hub_04_Diagnostico.png"),
                ("sobre", "Nexus_Hub_05_Sobre.png")
            };

            foreach (var (rota, arquivo) in telas)
            {
                NavegarPara(rota);

                if (rota == "atualizacoes")
                {
                    BrdNovidade.Visibility = Visibility.Visible;
                    TxtNovidadeTitulo.Text = "🎉 Nova Versão 1.2.61 do Nexus LS (ERP & PDV)!";
                    TxtNovidadeNotas.Text = "Gestão da empresa com sincronização em nuvem por loja, comparativo e tabela de preços individual por filial. Totais legíveis no tema escuro.";

                    BrdNovidadeBarTender.Visibility = Visibility.Visible;
                    TxtNovidadeTituloBarTender.Text = "🎉 Nova Versão 1.2.61 do Nexus BarTender (Etiquetas)!";
                    TxtNovidadeNotasBarTender.Text = "Otimização no envio e formatação de etiquetas térmicas, código de barras EAN-13 e sincronização de dados com a retaguarda.";
                }

                UpdateLayout();
                Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);

                int w = (int)RootGrid.ActualWidth;
                int h = (int)RootGrid.ActualHeight;
                if (w <= 0) w = 1104;
                if (h <= 0) h = 721;

                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(RootGrid);

                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));

                var caminho = Path.Combine(pastaDestino, arquivo);
                using var fs = File.Create(caminho);
                encoder.Save(fs);
            }

            // Captura dos Popups Customizados no Nexus Hub
            try
            {
                // 1. Popup de Atualização Oficial Disponível (Confirmação com botão largo sem cortes)
                var diagUpdate = new JanelaDialogo("Atualização Disponível", "Foram encontradas atualizações oficiais na nuvem:\n\n• Nexus LS (ERP & PDV): nova versão v1.2.61\n• Nexus BarTender (Etiquetas): nova versão v1.2.61\n\nDeseja baixar e instalar a atualização agora?", TipoDialogo.Confirmacao, this);
                diagUpdate.BtnConfirmar.Content = "Atualizar Agora";
                diagUpdate.BtnCancelar.Content = "Agora Não";
                diagUpdate.Show();
                diagUpdate.UpdateLayout();
                Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);

                int wUp = (int)Math.Max(460, diagUpdate.ActualWidth);
                int hUp = (int)Math.Max(280, diagUpdate.ActualHeight);
                var rtbUpdate = new System.Windows.Media.Imaging.RenderTargetBitmap(wUp, hUp, 96, 96, PixelFormats.Pbgra32);
                rtbUpdate.Render(diagUpdate);
                var encUpdate = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encUpdate.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtbUpdate));
                using var fsUpdate = File.Create(Path.Combine(pastaDestino, "Nexus_Hub_06_Popup_Atualizacao.png"));
                encUpdate.Save(fsUpdate);
                diagUpdate.Close();

                // 2. Popup de Sucesso / Mensagem do Sistema
                var diag = new JanelaDialogo("Sistemas Sincronizados", "Todos os aplicativos do Nexus foram verificados e conferem com a versão oficial na nuvem (v" + VersaoDoHub() + ").\n\n• Nexus LS: Pronto para inicialização\n• Nexus BarTender: Pronto para inicialização\n• Alinhavo: Pronto para inicialização", TipoDialogo.Sucesso, this);
                diag.Show();
                diag.UpdateLayout();
                Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);

                int wDg = (int)Math.Max(460, diag.ActualWidth);
                int hDg = (int)Math.Max(240, diag.ActualHeight);
                var rtbDiag = new System.Windows.Media.Imaging.RenderTargetBitmap(wDg, hDg, 96, 96, PixelFormats.Pbgra32);
                rtbDiag.Render(diag);
                var encDiag = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encDiag.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtbDiag));
                using var fsDiag = File.Create(Path.Combine(pastaDestino, "Nexus_Hub_07_Popup_Customizado.png"));
                encDiag.Save(fsDiag);
                diag.Close();
            }
            catch (Exception erro) { RegistroDeLog.Falha("mostrar o aviso de atualização", erro); }

            Close();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(pastaDestino, "erro_captura_hub.txt"), ex.ToString());
        }
    }
}
