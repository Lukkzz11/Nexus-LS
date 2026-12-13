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
                TxtNovidadeTitulo.Text = $"Versão {_versaoDisponivel.Versao} disponível";
                TxtNovidadeNotas.Text = ObterNotasNexusLS(_versaoDisponivel.Notas, _versaoDisponivel.Versao.ToString());
                TxtStatusGeral.Text = $"Nova versão {_versaoDisponivel.Versao} encontrada na nuvem!";
                BadgeMenuUpdate.Visibility = Visibility.Visible;
                TxtBadgeNexusLS.Text = $"● Atualização v{_versaoDisponivel.Versao}";
                TxtBadgeNexusLS.Foreground = (SolidColorBrush)FindResource("CorAviso");
                TxtVersaoStatus.Text = $"v{res.Atual} → v{_versaoDisponivel.Versao}";
                TxtVersaoDetalheNexus.Text = TxtVersaoStatus.Text;
                PintarSelo(BrdBadgeStatusNexus, TxtVersaoStatus, temNovidade: true);
            }
            else if (res.Estado == EstadoVerificacao.SemNovidade)
            {
                BrdNovidade.Visibility = Visibility.Collapsed;
                BadgeMenuUpdate.Visibility = Visibility.Collapsed;
                _versaoDisponivel = null;
                TxtVersaoStatus.Text = $"v{res.Atual} • em dia";
                TxtVersaoArquivo.Text = $"Versão instalada v{res.Atual} • igual à da nuvem";
                PintarSelo(BrdBadgeStatusNexus, TxtVersaoStatus, temNovidade: false);
                TxtBadgeNexusLS.Text = "● Instalado";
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
            _ultimaVerificacao = DateTime.Now;
            AtualizarDetalheSeAberto();
        }
    }

    private async void BtnBaixarEInstalar_Click(object sender, RoutedEventArgs e) => await BaixarEInstalarNexusAsync();

    private async Task BaixarEInstalarNexusAsync()
    {
        if (_atualizador is null || _versaoDisponivel is null) return;

        BtnBaixarEInstalar.IsEnabled = false;
        PrgAtualizacao.Visibility = Visibility.Visible;
        PrgAtualizacao.IsIndeterminate = true;
        TxtStatusGeral.Text = $"Baixando versão {_versaoDisponivel.Versao}...";
        using var tarefa = NovaTarefa("pdv", "Nexus LS e Gestão");

        try
        {
            var progresso = new Progress<double>(p =>
            {
                tarefa.Progresso(p);
                PrgAtualizacao.IsIndeterminate = false;
                PrgAtualizacao.Value = p * 100;
                TxtStatusGeral.Text = $"Baixando atualização do Nexus LS... {p:P0}";
            });

            var versaoInstaladaNova = _versaoDisponivel.Versao;
            var arquivoBaixado = await _atualizador.BaixarAsync(_versaoDisponivel, progresso, "NexusLS");
            TxtStatusGeral.Text = "Download concluído e conferido com assinatura SHA-256.";
            tarefa.Etapa("Instalando…");

            if (!await FecharProcessoSeguroAsync("NexusLS"))
            {
                AvisarQueNaoFechou("Nexus LS");
                return;
            }

            var exeAlvo = TxtCaminhoExe.Text.Trim();
            if (File.Exists(exeAlvo))
            {
                var backup = Path.Combine(Path.GetDirectoryName(exeAlvo)!, "NexusLS.anterior.exe");
                await Task.Run(() => File.Copy(exeAlvo, backup, overwrite: true)); // centenas de MB: fora da thread da tela
            }

            var conferencia = await Task.Run(() => ArrumarInstalacao.TrocarEConferir(exeAlvo, arquivoBaixado));
            await ArrumarDepoisDeInstalarAsync(tarefa, exeAlvo, conferencia);
            var novidadesNexus = NovidadesDe(_versaoDisponivel?.Notas, "pdv", "gestao");
            CarregarStatusVersao();
            _versaoDisponivel = null;
            BrdNovidade.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = "Nexus LS atualizado com sucesso para a versão " + versaoInstaladaNova;
            tarefa.Concluir("Atualizado para a v" + versaoInstaladaNova, novidadesNexus);
        }
        catch (Exception ex)
        {
            tarefa.Falhar();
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
            Title = "Selecionar Executável do Nexus Etiquetas",
            Filter = "Executável Nexus Etiquetas|NexusBarTender.exe|Executáveis (*.exe)|*.exe|Todos os Arquivos|*.*"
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
        TxtStatusGeral.Text = "Consultando atualizações online para o Nexus Etiquetas...";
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
                TxtNovidadeTituloBarTender.Text = $"Versão {_versaoDisponivelBarTender.Versao} disponível";
                TxtNovidadeNotasBarTender.Text = ObterNotasBarTender(_versaoDisponivelBarTender.Notas, _versaoDisponivelBarTender.Versao.ToString());
                TxtStatusGeral.Text = $"Nova versão {_versaoDisponivelBarTender.Versao} do Nexus Etiquetas encontrada na nuvem!";
                BadgeMenuUpdate.Visibility = Visibility.Visible;
                TxtBadgeBarTender.Text = $"● Atualização v{_versaoDisponivelBarTender.Versao}";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorAviso");
                TxtStatusModuloBarTender.Text = $"v{res.Atual} → v{_versaoDisponivelBarTender.Versao}";
                TxtVersaoDetalheBarTender.Text = TxtStatusModuloBarTender.Text;
                PintarSelo(BrdBadgeStatusBarTender, TxtStatusModuloBarTender, temNovidade: true);
            }
            else if (res.Estado == EstadoVerificacao.SemNovidade)
            {
                BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
                _versaoDisponivelBarTender = null;
                TxtStatusModuloBarTender.Text = $"v{res.Atual} • em dia";
                TxtVersaoBarTenderInstalada.Text = $"Versão instalada v{res.Atual} • igual à da nuvem";
                PintarSelo(BrdBadgeStatusBarTender, TxtStatusModuloBarTender, temNovidade: false);
                TxtBadgeBarTender.Text = "● Instalado";
                TxtBadgeBarTender.Foreground = (SolidColorBrush)FindResource("CorPositivo");
                TxtVersaoDetalheBarTender.Text = $"v{res.Atual}";
                TxtStatusGeral.Text = "O Nexus Etiquetas já está na versão mais recente disponível na nuvem.";
                JanelaDialogo.Mostrar("Módulo Atualizado", $"O Nexus Etiquetas já está totalmente atualizado na versão v{res.Atual}.\nO executável instalado confere com a versão oficial da nuvem.", TipoDialogo.Sucesso, this);
            }
            else
            {
                BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
                TxtStatusGeral.Text = res.Mensagem;
                JanelaDialogo.Mostrar("Verificação Nexus Etiquetas", res.Mensagem, TipoDialogo.Aviso, this);
            }
        }
        catch (Exception ex)
        {
            TxtStatusGeral.Text = "Erro ao verificar Nexus Etiquetas: " + ex.Message;
            JanelaDialogo.Mostrar("Erro", "Falha ao verificar atualizações do Nexus Etiquetas:\n" + ex.Message, TipoDialogo.Erro, this);
        }
        finally
        {
            BtnVerificarAtualizacaoBarTender.IsEnabled = true;
            AtualizarDetalheSeAberto();
        }
    }

    private async void BtnBaixarEInstalarBarTender_Click(object sender, RoutedEventArgs e) => await BaixarEInstalarBarTenderAsync();

    private async Task BaixarEInstalarBarTenderAsync()
    {
        if (_atualizadorBarTender is null || _versaoDisponivelBarTender is null) return;

        BtnBaixarEInstalarBarTender.IsEnabled = false;
        PrgAtualizacaoBarTender.Visibility = Visibility.Visible;
        PrgAtualizacaoBarTender.IsIndeterminate = true;
        var versaoBaixando = _versaoDisponivelBarTender.Versao;
        var novidadesBarTender = NovidadesDe(_versaoDisponivelBarTender.Notas, "bartender");
        TxtStatusGeral.Text = $"Baixando Nexus Etiquetas versão {versaoBaixando}...";
        using var tarefa = NovaTarefa("etiquetas", "Nexus Etiquetas");

        try
        {
            var progresso = new Progress<double>(p =>
            {
                tarefa.Progresso(p);
                PrgAtualizacaoBarTender.IsIndeterminate = false;
                PrgAtualizacaoBarTender.Value = p * 100;
                TxtStatusGeral.Text = $"Baixando atualização do BarTender... {p:P0}";
            });

            var arquivoBaixado = await _atualizadorBarTender.BaixarAsync(_versaoDisponivelBarTender, progresso, "NexusBarTender");
            TxtStatusGeral.Text = "Download do Nexus Etiquetas concluído com verificação SHA-256.";
            tarefa.Etapa("Instalando…");

            if (!await FecharProcessoSeguroAsync("NexusBarTender"))
            {
                AvisarQueNaoFechou("Nexus Etiquetas");
                return;
            }

            var exeAlvo = TxtCaminhoBarTenderExe.Text.Trim();
            if (string.IsNullOrWhiteSpace(exeAlvo)) exeAlvo = @"C:\NexusLS\publicar\NexusBarTender.exe";

            if (File.Exists(exeAlvo))
            {
                var backup = Path.Combine(Path.GetDirectoryName(exeAlvo)!, "NexusBarTender.anterior.exe");
                await Task.Run(() => File.Copy(exeAlvo, backup, overwrite: true));
            }

            var conferencia = await Task.Run(() => ArrumarInstalacao.TrocarEConferir(exeAlvo, arquivoBaixado));
            await ArrumarDepoisDeInstalarAsync(tarefa, exeAlvo, conferencia);
            CarregarStatusVersaoBarTender();
            _versaoDisponivelBarTender = null;
            BrdNovidadeBarTender.Visibility = Visibility.Collapsed;
            TxtStatusGeral.Text = "Nexus Etiquetas atualizado com sucesso para a versão " + versaoBaixando;
            tarefa.Concluir("Atualizado para a v" + versaoBaixando, novidadesBarTender);
        }
        catch (Exception ex)
        {
            tarefa.Falhar();
            TxtStatusGeral.Text = "Erro na atualização do Nexus Etiquetas: " + ex.Message;
            JanelaDialogo.Mostrar("Falha na Atualização", "Falha na atualização do Nexus Etiquetas:\n" + ex.Message, TipoDialogo.Erro, this);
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
            JanelaDialogo.Mostrar("Backup Não Encontrado", "Nenhum arquivo de backup anterior do Nexus Etiquetas encontrado em:\n" + backup, TipoDialogo.Aviso, this);
            return;
        }

        if (JanelaDialogo.Confirmar("Confirmar Restauração", $"Deseja restaurar a versão anterior do Nexus Etiquetas ({backup})?", this))
        {
            try
            {
                if (!FecharProcessoSeguro("NexusBarTender"))
                {
                    AvisarQueNaoFechou("Nexus Etiquetas");
                    return;
                }

                var pastaExe = Path.GetDirectoryName(Path.GetFullPath(exeAlvo)) ?? AppContext.BaseDirectory;
                var intermediario = Path.Combine(pastaExe, "restaurar-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(backup, intermediario, overwrite: true);
                AtualizadorService.TrocarExecutavel(exeAlvo, intermediario);
                CarregarStatusVersaoBarTender();
                JanelaDialogo.Mostrar("Sucesso", "Versão anterior do Nexus Etiquetas restaurada com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao restaurar backup do Nexus Etiquetas: " + ex.Message, TipoDialogo.Erro, this);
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
                    AvisarQueNaoFechou("Nexus Etiquetas");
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
                JanelaDialogo.Mostrar("Atualizado", "Executável do Nexus Etiquetas atualizado com sucesso!", TipoDialogo.Sucesso, this);
            }
            catch (Exception ex)
            {
                JanelaDialogo.Mostrar("Erro", "Erro ao copiar arquivo do Nexus Etiquetas: " + ex.Message, TipoDialogo.Erro, this);
            }
        }
    }

    /// <summary>
    /// Pede para o programa fechar (como clicar no X). Espere até ele sair e NÃO mata o processo:
    /// encerrar o Nexus à força no meio de uma gravação é justamente o que estraga o banco. Se ele não
    /// fechar (por exemplo, com o caixa aberto, que o programa bloqueia de propósito), o chamador avisa e desiste.
    /// </summary>
    /// <summary>
    /// O mesmo que <see cref="FecharProcessoSeguro"/>, mas esperando de verdade (sem girar o laço de mensagens da janela):
    /// durante a atualização nada na tela reage a clique ou timer no meio da troca. Mais: se o programa recusar o
    /// fechamento normal (ex.: caixa aberto), depois de 4 s ele recebe o sinal de "feche para atualizar".
    /// </summary>
    private static async Task<bool> FecharProcessoSeguroAsync(string nomeDoProcesso)
    {
        var processos = Process.GetProcessesByName(nomeDoProcesso);
        if (processos.Length == 0) return true;
        foreach (var p in processos)
        {
            try { p.CloseMainWindow(); }
            catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha($"pedir para fechar {nomeDoProcesso}", ex); }
        }
        var inicio = DateTime.UtcNow;
        var sinalEnviado = false;
        while (DateTime.UtcNow - inicio < TimeSpan.FromSeconds(20))
        {
            if (!sinalEnviado && DateTime.UtcNow - inicio > TimeSpan.FromSeconds(4))
            {
                sinalEnviado = true;
                try { if (EventWaitHandle.TryOpenExisting(@"Local\NexusLS.FecharParaAtualizar", out var sinal)) { sinal.Set(); sinal.Dispose(); } }
                catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("pedir ao Nexus que feche para atualizar", ex); }
            }
            var vivos = 0;
            foreach (var p in processos)
            {
                try { if (!p.HasExited) vivos++; } catch (Exception) { }
            }
            if (vivos == 0) return true;
            await Task.Delay(300);
        }
        foreach (var p in processos)
        {
            try { if (!p.HasExited) return false; } catch (Exception) { }
        }
        return true;
    }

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
        var pediuFecharMesmoAssim = false;
        while (DateTime.UtcNow < limite)
        {
            // O fechamento normal pode ser barrado (caixa aberto). Passados 4 s, manda o sinal de "feche para atualizar".
            if (!pediuFecharMesmoAssim && DateTime.UtcNow > limite.AddSeconds(-16))
            {
                pediuFecharMesmoAssim = true;
                try { if (EventWaitHandle.TryOpenExisting(@"Local\NexusLS.FecharParaAtualizar", out var sinal)) { sinal.Set(); sinal.Dispose(); } }
                catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("pedir ao Nexus que feche para atualizar", ex); }
            }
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

    /// <summary>As linhas das notas da versão que falam deste app (para o "O que mudou" do painel, 8.7).</summary>
    internal static IReadOnlyList<string> NovidadesDe(string? notas, params string[] apps) =>
        string.IsNullOrWhiteSpace(notas) ? Array.Empty<string>()
            : InterpretarNotas(notas).Where(n => apps.Contains(n.Chave)).Select(n => n.Texto).ToList();
}
