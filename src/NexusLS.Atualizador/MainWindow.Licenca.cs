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
        TxtTopoLicencaBadge.Text = r.Ativa ? (r.Offline ? "Licença offline" : "Licença ativa") : "Licença não ativada";
        DotTopoLicenca.Fill = statusCor;
        TxtSidebarConexao.Text = r.Offline ? "Modo Offline" : "Conectado";
        DotStatusConexao.Fill = r.Offline ? (SolidColorBrush)FindResource("CorAviso") : (SolidColorBrush)FindResource("CorPositivo");

        // Informações da Instalação (Página Início)
        TxtHomeCliente.Text = string.IsNullOrWhiteSpace(r.Cliente) ? "—" : r.Cliente;
        TxtHomeEmpresa.Text = string.IsNullOrWhiteSpace(r.Empresa) ? "—" : r.Empresa;
        TxtHomePlano.Text = string.IsNullOrWhiteSpace(r.Plano) ? (r.Ativa ? "COMERCIAL" : "—") : r.Plano.ToUpperInvariant();
        TxtHomeLicencaStatus.Text = r.Estado == EstadoLicencaNuvem.Valida ? (r.Offline ? "Ativa (offline)" : "Ativa") : statusNome;
        DotHomeLicenca.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(r.Estado switch
        {
            EstadoLicencaNuvem.Valida => "#4ADE80",
            EstadoLicencaNuvem.Vencendo or EstadoLicencaNuvem.SemConexao => "#FBBF24",
            EstadoLicencaNuvem.NaoEncontrada => "#94A3B8",
            _ => "#F87171"
        }));
        TxtHomeValidade.Text = r.Validade is { } v ? $"{v:dd/MM/yyyy}" : (r.Ativa ? "Vitalícia" : "—");
        TxtHomeDiasRestantes.Text = r.DiasRestantes is { } d ? $"{d} dia(s)" : (r.Ativa ? "Ilimitado" : "0");

        // Página de Licença
        TxtLicencaStatus.Text = statusNome;
        DotLicencaStatus.Fill = statusCor;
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
}
