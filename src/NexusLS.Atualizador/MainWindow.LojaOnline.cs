using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NexusLS.Core.Atualizacao;
using NexusLS.Core.Diagnostico;

namespace NexusLS.Atualizador;

/// <summary>
/// Cartão "Nexus Catálogo" (programa NexusLojaOnline.exe) no Hub:
/// abre, mostra versão e estado, instala ou atualiza pela nuvem (mesma release do GitHub do Nexus LS e BarTender).
/// </summary>
public partial class MainWindow
{
    public const string ExeLojaOnline = "NexusLojaOnline.exe";

    private enum EstadoLojaOnline { Instalar, Abrir, Atualizar }
    private EstadoLojaOnline _estadoLojaOnline = EstadoLojaOnline.Abrir;
    private InfoVersao? _infoLojaOnline;
    private bool _ocupadoLojaOnline;

    /// <summary>Lugares onde o Nexus Catálogo (NexusLojaOnline.exe) pode estar.</summary>
    public static IReadOnlyList<string> CandidatosLojaOnline(string pastaDoHub, string pastaLocalAppData, string? pastaBarTender = null, string? pastaNexus = null)
    {
        var pastas = new List<string>();
        if (!string.IsNullOrWhiteSpace(pastaDoHub)) pastas.Add(pastaDoHub);
        if (!string.IsNullOrWhiteSpace(pastaBarTender)) pastas.Add(pastaBarTender);
        if (!string.IsNullOrWhiteSpace(pastaNexus)) pastas.Add(pastaNexus);
        if (!string.IsNullOrWhiteSpace(pastaLocalAppData))
        {
            pastas.Add(Path.Combine(pastaLocalAppData, "Programs", "Nexus"));
            pastas.Add(Path.Combine(pastaLocalAppData, "Programs", "NexusLS"));
        }
        pastas.Add(@"C:\NexusLS\publicar");

        return pastas
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => Path.Combine(p, ExeLojaOnline))
            .ToList();
    }

    private string? LocalizarLojaOnline()
    {
        var bt = TxtCaminhoBarTenderExe?.Text.Trim();
        var nexus = TxtCaminhoExe?.Text.Trim();
        var candidatos = CandidatosLojaOnline(
            AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            string.IsNullOrWhiteSpace(bt) ? null : Path.GetDirectoryName(bt),
            string.IsNullOrWhiteSpace(nexus) ? null : Path.GetDirectoryName(nexus));
        return candidatos.FirstOrDefault(File.Exists);
    }

    private string PastaInstalacaoLojaOnline()
    {
        var existente = LocalizarLojaOnline();
        if (existente is not null) return Path.GetDirectoryName(existente)!;

        var nexus = TxtCaminhoExe?.Text.Trim();
        if (!string.IsNullOrWhiteSpace(nexus) && File.Exists(nexus))
            return Path.GetDirectoryName(nexus)!;

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus");
    }

    public static string LerVersaoLojaOnline(string exe)
    {
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(exe);
            var v = (vi.ProductVersion ?? vi.FileVersion ?? "").Split('+')[0].Trim();
            if (v.Length > 0 && v != "0.0.0.0") return v;
        }
        catch (IOException erro) { RegistroDeLog.Falha("ler a versão do Nexus Catálogo", erro); }
        catch (UnauthorizedAccessException erro) { RegistroDeLog.Falha("ler a versão do Nexus Catálogo", erro); }
        return "1.0.0";
    }

    private void CarregarStatusVersaoLojaOnline()
    {
        try
        {
            var exe = LocalizarLojaOnline();
            if (exe is null || !File.Exists(exe))
            {
                _estadoLojaOnline = EstadoLojaOnline.Instalar;
                TxtVersaoDetalheCatalogo.Text = _infoLojaOnline is null
                    ? "Não instalado"
                    : $"Não instalado • disponível v{_infoLojaOnline.Versao}";
                TxtBadgeCatalogo.Text = "○ Não instalado";
                TxtBadgeCatalogo.Foreground = (SolidColorBrush)FindResource("CorTextoSuave");
                AplicarBotaoLojaOnline();
                return;
            }

            var versaoStr = LerVersaoLojaOnline(exe);
            var fi = new FileInfo(exe);
            var mb = fi.Length / (1024.0 * 1024.0);
            VersaoPrograma.TryParse(versaoStr, out var instalada);

            var haNova = _infoLojaOnline is { } nuvem && nuvem.Versao.CompareTo(instalada) > 0;
            _estadoLojaOnline = haNova ? EstadoLojaOnline.Atualizar : EstadoLojaOnline.Abrir;

            if (haNova)
            {
                TxtVersaoDetalheCatalogo.Text = $"v{versaoStr} → v{_infoLojaOnline!.Versao}";
                TxtBadgeCatalogo.Text = $"● Atualização v{_infoLojaOnline.Versao}";
                TxtBadgeCatalogo.Foreground = (SolidColorBrush)FindResource("CorAviso");
            }
            else
            {
                TxtVersaoDetalheCatalogo.Text = $"v{versaoStr}";
                TxtBadgeCatalogo.Text = "● Instalado";
                TxtBadgeCatalogo.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            }
            AplicarBotaoLojaOnline();
        }
        catch (Exception erro)
        {
            RegistroDeLog.Falha("carregar o status do Nexus Catálogo", erro);
            TxtVersaoDetalheCatalogo.Text = "Opcional";
            TxtBadgeCatalogo.Text = "○ Opcional";
        }
    }

    private void AplicarBotaoLojaOnline()
    {
        (string texto, string icone) = _estadoLojaOnline switch
        {
            EstadoLojaOnline.Instalar => ("Instalar", "IconeDownload"),
            EstadoLojaOnline.Atualizar => ("Atualizar", "IconeAtualizar"),
            _ => ("Abrir", "IconePlay")
        };
        TxtBtnCatalogo.Text = texto;
        IcoBtnCatalogo.Data = (Geometry)FindResource(icone);
        BtnIniciarCatalogo.IsEnabled = !_ocupadoLojaOnline;
        AtualizarDetalheSeAberto();
    }

    private async Task VerificarLojaOnlineNuvemAsync(bool silencioso)
    {
        try
        {
            var fonte = new FonteGitHub(HttpCompartilhado, ConfiguracaoAtualizacao.Repositorio(), ExeLojaOnline, ExeLojaOnline + ".sha256");
            var info = await fonte.UltimaAsync().ConfigureAwait(false);
            Dispatcher.Invoke(() =>
            {
                _infoLojaOnline = info;
                CarregarStatusVersaoLojaOnline();
                if (!silencioso && info is null)
                    JanelaDialogo.Mostrar("Nexus Catálogo", "O Nexus Catálogo ainda não foi publicado na nuvem.", TipoDialogo.Informacao, this);
            });
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException or RegraDeAtualizacaoException)
        {
            RegistroDeLog.Falha("consultar a versão do Nexus Catálogo na nuvem", ex);
            if (!silencioso)
                Dispatcher.Invoke(() => JanelaDialogo.Mostrar("Nexus Catálogo", "Não foi possível consultar a nuvem: " + ex.Message, TipoDialogo.Aviso, this));
        }
    }

    private void CardAppCatalogo_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && !_ocupadoLojaOnline)
        {
            BtnIniciarCatalogo_Click(sender, e);
        }
    }

    private async void BtnIniciarCatalogo_Click(object sender, RoutedEventArgs e)
    {
        if (_ocupadoLojaOnline) return;

        var avaliacao = _ultimoResultadoLicenca ?? _licenca.AvaliarLocal();
        if (!avaliacao.Ativa)
        {
            JanelaDialogo.Mostrar(
                "Licença Necessária",
                $"Não é possível usar o Nexus Catálogo porque a licença não está ativa neste computador.\n\nSituação atual: {TxtLicencaStatus.Text}\nDetalhe: {avaliacao.Mensagem}\n\nAtive ou valide sua chave no menu 'Licença'.",
                TipoDialogo.Aviso,
                this);
            NavegarPara("licenca");
            return;
        }

        if (_estadoLojaOnline != EstadoLojaOnline.Abrir)
        {
            await InstalarOuAtualizarLojaOnlineAsync();
            return;
        }

        var exe = LocalizarLojaOnline();
        if (exe is null || !File.Exists(exe))
        {
            CarregarStatusVersaoLojaOnline();
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            });
            TxtStatusGeral.Text = "Nexus Catálogo iniciado com sucesso.";
            SinalizarAbrindo(sender, "catalogo", "Nexus Catálogo");
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro de Inicialização", "Erro ao iniciar o Nexus Catálogo: " + ex.Message, TipoDialogo.Erro, this);
        }
    }

    private async Task InstalarOuAtualizarLojaOnlineAsync()
    {
        var atualizando = _estadoLojaOnline == EstadoLojaOnline.Atualizar;
        _ocupadoLojaOnline = true;
        BtnIniciarCatalogo.IsEnabled = false;
        PrgCatalogo.Visibility = Visibility.Visible;
        PrgCatalogo.IsIndeterminate = true;
        TxtBtnCatalogo.Text = "Consultando…";
        using var tarefa = NovaTarefa("catalogo", "Nexus Catálogo");
        try
        {
            var fonte = new FonteGitHub(HttpCompartilhado, ConfiguracaoAtualizacao.Repositorio(), ExeLojaOnline, ExeLojaOnline + ".sha256");
            var info = _infoLojaOnline ?? await fonte.UltimaAsync();
            if (info is null)
            {
                JanelaDialogo.Mostrar("Nexus Catálogo", "O Nexus Catálogo ainda não foi publicado na nuvem. Tente de novo mais tarde.", TipoDialogo.Aviso, this);
                return;
            }
            _infoLojaOnline = info;

            var servico = new AtualizadorService(fonte, AtualizadorService.PastaPadrao(), new VersaoPrograma(0, 0, 0));
            TxtStatusGeral.Text = $"Baixando o Nexus Catálogo v{info.Versao}...";
            var progresso = new Progress<double>(p =>
            {
                tarefa.Progresso(p);
                PrgCatalogo.IsIndeterminate = false;
                PrgCatalogo.Value = p * 100;
                TxtBtnCatalogo.Text = $"Baixando… {p:P0}";
                TxtStatusGeral.Text = $"Baixando o Nexus Catálogo v{info.Versao}... {p:P0}";
            });

            var baixado = await servico.BaixarAsync(info, progresso, "NexusLojaOnline");

            TxtBtnCatalogo.Text = "Instalando…";
            tarefa.Etapa("Instalando…");
            PrgCatalogo.IsIndeterminate = true;
            if (!FecharProcessoSeguro("NexusLojaOnline"))
            {
                AvisarQueNaoFechou("Nexus Catálogo");
                return;
            }

            var pasta = PastaInstalacaoLojaOnline();
            Directory.CreateDirectory(pasta);
            var destino = Path.Combine(pasta, ExeLojaOnline);
            if (File.Exists(destino))
                File.Copy(destino, Path.Combine(pasta, "NexusLojaOnline.anterior.exe"), overwrite: true);

            var conferencia = await Task.Run(() => ArrumarInstalacao.TrocarEConferir(destino, baixado));
            CriarAtalhosLojaOnline(destino);
            await ArrumarDepoisDeInstalarAsync(tarefa, destino, conferencia);

            TxtStatusGeral.Text = $"Nexus Catálogo v{info.Versao} {(atualizando ? "atualizado" : "instalado")} com sucesso.";
            tarefa.Concluir(atualizando ? $"Atualizado para a v{info.Versao}" : $"v{info.Versao} instalado • atalho na Área de Trabalho");
        }
        catch (Exception ex)
        {
            tarefa.Falhar();
            TxtStatusGeral.Text = "Nexus Catálogo: " + ex.Message;
            JanelaDialogo.Mostrar(atualizando ? "Falha na Atualização" : "Falha na Instalação", "Não foi possível instalar o Nexus Catálogo:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            _ocupadoLojaOnline = false;
            PrgCatalogo.Visibility = Visibility.Collapsed;
            CarregarStatusVersaoLojaOnline();
        }
    }

    private static void CriarAtalhosLojaOnline(string exe)
    {
        try
        {
            var tipo = Type.GetTypeFromProgID("WScript.Shell");
            if (tipo is null) return;
            dynamic shell = Activator.CreateInstance(tipo)!;
            var menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nexus");
            Directory.CreateDirectory(menu);
            foreach (var pasta in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), menu })
            {
                dynamic s = shell.CreateShortcut(Path.Combine(pasta, "Nexus Catálogo.lnk"));
                s.TargetPath = exe;
                s.WorkingDirectory = Path.GetDirectoryName(exe);
                s.IconLocation = exe + ",0";
                s.Save();
            }
        }
        catch (Exception erro) { RegistroDeLog.Falha("criar o atalho do Nexus Catálogo", erro); }
    }

    private void BtnAbrirPastaCatalogo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = LocalizarLojaOnline();
            var pasta = exe is not null ? Path.GetDirectoryName(exe)! : PastaInstalacaoLojaOnline();
            if (Directory.Exists(pasta))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", pasta) { UseShellExecute = true });
            }
            else
            {
                JanelaDialogo.Mostrar("Diretório", $"O Nexus Catálogo ainda não está instalado (a pasta {pasta} ainda não existe).", TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", $"Não foi possível abrir o diretório: {ex.Message}", TipoDialogo.Erro, this);
        }
    }

    /// <summary>
    /// Chamado na sincronização geral: se o Nexus Catálogo já estiver instalado, verifica e atualiza.
    /// Devolve uma linha para o resumo, ou null quando não está instalado neste computador.
    /// </summary>
    private async Task<string?> AtualizarLojaOnlineSeInstaladaAsync(bool soVerificar = false)
    {
        var exe = LocalizarLojaOnline();
        if (exe is null) return null;

        try
        {
            var versaoStr = LerVersaoLojaOnline(exe);
            VersaoPrograma.TryParse(versaoStr, out var atual);
            var fonte = new FonteGitHub(HttpCompartilhado, ConfiguracaoAtualizacao.Repositorio(), ExeLojaOnline, ExeLojaOnline + ".sha256");
            var servico = new AtualizadorService(fonte, AtualizadorService.PastaPadrao(), atual);
            var res = await servico.VerificarAsync(exe);
            if (res.Estado != EstadoVerificacao.Disponivel || res.Nova is null)
                return $"• Nexus Catálogo: atualizado (v{res.Atual})";
            // Só olhar: nada é baixado nem instalado sem o usuário confirmar (antes o Catálogo se atualizava sozinho nesta consulta).
            if (soVerificar) return $"• Nexus Catálogo: nova versão v{res.Nova.Versao}";

            using var tarefa = NovaTarefa("catalogo", "Nexus Catálogo");
            var baixado = await servico.BaixarAsync(res.Nova, new Progress<double>(tarefa.Progresso), "NexusLojaOnline");
            if (!await FecharProcessoSeguroAsync("NexusLojaOnline"))
                return "• Nexus Catálogo: feche o programa e verifique de novo para atualizar";

            tarefa.Etapa("Instalando…");
            await Task.Run(() => File.Copy(exe, Path.Combine(Path.GetDirectoryName(exe)!, "NexusLojaOnline.anterior.exe"), overwrite: true));
            var conferencia = await Task.Run(() => ArrumarInstalacao.TrocarEConferir(exe, baixado));
            await ArrumarDepoisDeInstalarAsync(tarefa, exe, conferencia);
            tarefa.Concluir($"Atualizado para a v{res.Nova.Versao}");
            _infoLojaOnline = res.Nova;
            CarregarStatusVersaoLojaOnline();
            return $"• Nexus Catálogo: atualizado para v{res.Nova.Versao}";
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException or UnauthorizedAccessException or RegraDeAtualizacaoException)
        {
            return "• Nexus Catálogo: não foi possível atualizar (" + ex.Message + ")";
        }
    }
}
