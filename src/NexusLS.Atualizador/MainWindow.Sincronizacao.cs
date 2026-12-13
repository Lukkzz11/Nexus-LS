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

public partial class MainWindow
{
    // ==================== CHECAGEM E SINCRONIZAÇÃO EM NUVEM ====================

    private async Task VerificarAtualizacoesGitBackgroundAsync()
    {
        try
        {
            TxtRotuloSincronizarGit.Text = "Consultando Nuvem...";
            var repo = ConfiguracaoAtualizacao.Repositorio();

            // 1. Verificar Nexus LS
            // Lê os caminhos ainda na thread da tela: depois do primeiro await
            // (ConfigureAwait(false)) o código segue em outra thread.
            var exeNexus = TxtCaminhoExe.Text.Trim();
            var exeBt = TxtCaminhoBarTenderExe.Text.Trim();
            if (!File.Exists(exeNexus)) exeNexus = LocalizarExecutavelPadrao();
            var fonteNexus = new FonteGitHub(HttpCompartilhado, repo);
            var viNexus = File.Exists(exeNexus) ? FileVersionInfo.GetVersionInfo(exeNexus) : null;
            var versaoNexusStr = viNexus?.ProductVersion?.Split('+')[0] ?? "1.0.0";
            VersaoPrograma.TryParse(versaoNexusStr, out var versaoNexus);
            _atualizador = new AtualizadorService(fonteNexus, AtualizadorService.PastaPadrao(), versaoNexus);
            var resNexus = await _atualizador.VerificarAsync(exeNexus).ConfigureAwait(false);

            // 2. Verificar Nexus BarTender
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
        catch (Exception erro)
        {
            RegistroDeLog.Falha("verificar as atualizações na nuvem", erro);
            Dispatcher.Invoke(() =>
            {
                TxtRotuloSincronizarGit.Text = "Sincronizar Nuvem";
                _falhaVerificacao = true;
                _motivoFalha = erro is RegraDeAtualizacaoException ? erro.Message : null;
                AtualizarResumoAtualizacoes();
            });
        }
    }

    private void AtualizarUiAposChecagemGit(ResultadoVerificacao resNexus, ResultadoVerificacao resBt)
    {
        TxtRotuloSincronizarGit.Text = "Sincronizado";

        // --- Nexus LS ---
        if (resNexus.Estado == EstadoVerificacao.SemNovidade)
        {
            TxtBadgeNexusLS.Text = "● Instalado";
            TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            TxtVersaoDetalheNexus.Text = $"v{resNexus.Atual}";
            TxtVersaoStatus.Text = $"v{resNexus.Atual} • em dia";
            PintarSelo(BrdBadgeStatusNexus, TxtVersaoStatus, temNovidade: false);
            TxtHomeVersaoInstalada.Text = $"v{resNexus.Atual}";
            TxtVersaoArquivo.Text = $"Versão instalada v{resNexus.Atual} • igual à da nuvem";
            BrdNovidade.Visibility = Visibility.Collapsed;
        }
        else if (resNexus.Estado == EstadoVerificacao.Disponivel && resNexus.Nova != null)
        {
            _versaoDisponivel = resNexus.Nova;
            TxtBadgeNexusLS.Text = $"● Atualização v{resNexus.Nova.Versao}";
            TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorAviso");
            TxtVersaoDetalheNexus.Text = $"v{resNexus.Atual} → v{resNexus.Nova.Versao}";
            TxtVersaoStatus.Text = $"v{resNexus.Atual} → v{resNexus.Nova.Versao}";
            PintarSelo(BrdBadgeStatusNexus, TxtVersaoStatus, temNovidade: true);
            BadgeMenuUpdate.Visibility = Visibility.Visible;
            TxtNovidadeTitulo.Text = $"Versão {resNexus.Nova.Versao} disponível";
            TxtNovidadeNotas.Text = ObterNotasNexusLS(resNexus.Nova.Notas, resNexus.Nova.Versao.ToString());
            BrdNovidade.Visibility = Visibility.Visible;
            TxtRotuloSincronizarGit.Text = "Atualizar Agora";
        }

        // --- BarTender ---
        if (resBt.Estado == EstadoVerificacao.SemNovidade)
        {
            TxtBadgeBarTender.Text = "● Instalado";
            TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
            TxtVersaoDetalheBarTender.Text = $"v{resBt.Atual}";
            TxtStatusModuloBarTender.Text = $"v{resBt.Atual} • em dia";
            TxtVersaoBarTenderInstalada.Text = $"Versão instalada v{resBt.Atual} • igual à da nuvem";
            PintarSelo(BrdBadgeStatusBarTender, TxtStatusModuloBarTender, temNovidade: false);
            BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
        }
        else if (resBt.Estado == EstadoVerificacao.Disponivel && resBt.Nova != null)
        {
            _versaoDisponivelBarTender = resBt.Nova;
            TxtBadgeBarTender.Text = $"● Atualização v{resBt.Nova.Versao}";
            TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorAviso");
            TxtVersaoDetalheBarTender.Text = $"v{resBt.Atual} → v{resBt.Nova.Versao}";
            TxtStatusModuloBarTender.Text = $"v{resBt.Atual} → v{resBt.Nova.Versao}";
            PintarSelo(BrdBadgeStatusBarTender, TxtStatusModuloBarTender, temNovidade: true);
            BadgeMenuUpdate.Visibility = Visibility.Visible;
            TxtNovidadeTituloBarTender.Text = $"Versão {resBt.Nova.Versao} disponível";
            TxtNovidadeNotasBarTender.Text = ObterNotasBarTender(resBt.Nova.Notas, resBt.Nova.Versao.ToString());
            BrdNovidadeBarTender.Visibility = Visibility.Visible;
            TxtRotuloSincronizarGit.Text = "Atualizar Agora";
        }

        if (resNexus.Estado == EstadoVerificacao.SemNovidade && resBt.Estado == EstadoVerificacao.SemNovidade)
        {
            BadgeMenuUpdate.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = $"Todos os programas estão atualizados (v{resNexus.Atual}).";
        }

        _ultimaVerificacao = DateTime.Now;
        _falhaVerificacao = false;
        AtualizarDetalheSeAberto();
        // Se as novidades não carregaram ao abrir (sem internet ou GitHub recusando), tenta de novo agora.
        if (_notasRelease.Count == 0) _ = CarregarNotasAsync();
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
        if (idxBt < 0) idxBt = texto.IndexOf("Nexus Etiquetas:", StringComparison.OrdinalIgnoreCase);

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
        if (idxBt < 0) idxBt = texto.IndexOf("Nexus Etiquetas:", StringComparison.OrdinalIgnoreCase);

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

        return $"Atualização oficial do Nexus Etiquetas (v{versao}): Otimização no envio e formatação de etiquetas térmicas, código de barras e sincronização com o banco de dados.";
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
            var linhaLoja = await AtualizarLojaOnlineSeInstaladaAsync(soVerificar: true);
            var catalogoPrecisa = linhaLoja is not null && linhaLoja.Contains("nova versão");

            bool precisaNexus = resNexus.Estado == EstadoVerificacao.Disponivel && resNexus.Nova != null;
            bool precisaBt = resBt.Estado == EstadoVerificacao.Disponivel && resBt.Nova != null;
            bool precisaAlinhavo = _estadoAlinhavo == EstadoAlinhavo.Atualizar;

            if (!precisaNexus && !precisaBt && !precisaAlinhavo && !catalogoPrecisa)
            {
                TxtStatusGeral.Text = $"Todos os programas estão 100% atualizados na nuvem (v{resNexus.Atual}).";
                JanelaDialogo.Mostrar(
                    "Sistemas Atualizados",
                    $"Todos os aplicativos do Nexus já estão na versão mais recente oficial (v{resNexus.Atual}) sincronizada com a nuvem!\n\n" +
                    $"• Nexus LS: Sincronizado e pronto\n" +
                    $"• Nexus Etiquetas: Sincronizado e pronto\n" +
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
                (precisaBt ? $"• Nexus Etiquetas: nova versão v{resBt.Nova!.Versao}\n" : "• Nexus Etiquetas: Atualizado\n") +
                (linhaLoja is null ? "" : linhaLoja + "\n") +
                (precisaAlinhavo ? $"• Alinhavo: nova versão v{_infoAlinhavo?.Versao}\n" : "") +
                "\nDeseja baixar e instalar a atualização agora?",
                this,
                textoConfirmar: "Atualizar Agora",
                textoCancelar: "Agora Não");

            if (!confirm) return;

            NavegarPara("atualizacoes");

            // Um de cada vez (antes todos começavam juntos, brigando por tela e disco). O painel de instalações
            // mostra cada um; só começa o próximo quando o anterior termina.
            if (precisaNexus)
            {
                _versaoDisponivel = resNexus.Nova;
                await BaixarEInstalarNexusAsync();
            }
            if (precisaBt)
            {
                _versaoDisponivelBarTender = resBt.Nova;
                await BaixarEInstalarBarTenderAsync();
            }
            if (catalogoPrecisa) await AtualizarLojaOnlineSeInstaladaAsync();
            if (precisaAlinhavo) await IniciarAlinhavoAsync();
        }
        catch (Exception ex)
        {
            RegistroDeLog.Falha("sincronizar com a nuvem", ex);
            _falhaVerificacao = true;
            _motivoFalha = ex is RegraDeAtualizacaoException ? ex.Message : null;
            TxtRotuloSincronizarGit.Text = "Sincronizar Nuvem";
            AtualizarResumoAtualizacoes();
            TxtStatusGeral.Text = "Erro ao sincronizar com a nuvem: " + ex.Message;
            JanelaDialogo.Mostrar("Erro de Sincronização", "Falha ao sincronizar com a nuvem:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            BtnSincronizarGit.IsEnabled = true;
        }
    }
}
