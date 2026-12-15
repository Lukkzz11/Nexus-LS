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
            brd.Background = (Brush)Application.Current.FindResource("CorSucessoFundo"); // Verde
            txt.Foreground = (Brush)Application.Current.FindResource("CorPositivo");
            txt.Text = okTexto;
        }
        else if (status == false)
        {
            brd.Background = (Brush)Application.Current.FindResource("CorPerigoFundo"); // Vermelho
            txt.Foreground = (Brush)Application.Current.FindResource("CorNegativo");
            txt.Text = erroTexto;
        }
        else
        {
            brd.Background = (Brush)Application.Current.FindResource("CorAvisoFundo"); // Amarelo
            txt.Foreground = (Brush)Application.Current.FindResource("CorAtencaoTexto");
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
                $"Executável Nexus Etiquetas: {TxtCaminhoBarTenderExe.Text} ({TxtStatusModuloBarTender.Text})\r\n" +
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

    // ==================== ARRUMAR ARQUIVOS E ÍCONES (seção 7, passo 11) ====================

    /// <summary>A pasta onde o Nexus está instalado (a do NexusLS.exe; sem ele, a do exe que acabou de ser instalado).</summary>
    private string PastaDaInstalacao(string? exeInstalado)
    {
        var nexus = TxtCaminhoExe.Text.Trim();
        if (!string.IsNullOrWhiteSpace(nexus) && File.Exists(nexus)) return Path.GetDirectoryName(nexus)!;
        if (!string.IsNullOrWhiteSpace(exeInstalado)) return Path.GetDirectoryName(exeInstalado)!;
        return AppContext.BaseDirectory;
    }

    /// <summary>
    /// Última etapa de toda instalação (o exe já foi trocado e conferido por <see cref="ArrumarInstalacao.TrocarEConferir"/>): refaz os
    /// atalhos com o ícone novo e manda o Windows recarregar os ícones. Nunca derruba a instalação: problema vira aviso.
    /// </summary>
    private async Task ArrumarDepoisDeInstalarAsync(TarefaInstalacao? tarefa, string? exeInstalado, ArrumarInstalacao.Conferencia? conferencia)
    {
        tarefa?.Etapa("Arrumando atalhos e ícones…");
        try
        {
            if (exeInstalado is not null)
            {
                if (conferencia == ArrumarInstalacao.Conferencia.NaoDeu)
                    throw new InvalidOperationException($"O arquivo instalado ({Path.GetFileName(exeInstalado)}) ficou diferente do pacote. Feche o programa e use \"Arrumar arquivos e ícones\" no Diagnóstico.");
                if (conferencia == ArrumarInstalacao.Conferencia.Corrigido)
                    RegistroDeLog.Info($"{Path.GetFileName(exeInstalado)} estava diferente do pacote e foi copiado de novo.");
            }
            var pasta = PastaDaInstalacao(exeInstalado);
            var resultado = await Task.Run(() => ArrumarInstalacao.RefazerAtalhosERecarregar(pasta));
            foreach (var aviso in resultado.Avisos) RegistroDeLog.Info("Atalhos: " + aviso);
        }
        catch (InvalidOperationException) { throw; }
        catch (Exception erro) { RegistroDeLog.Falha("arrumar atalhos e ícones depois de instalar", erro); }
    }

    private async void BtnArrumarIcones_Click(object sender, RoutedEventArgs e)
    {
        BtnArrumarIcones.IsEnabled = false;
        TxtStatusGeral.Text = "Arrumando atalhos e ícones…";
        try
        {
            var pasta = PastaDaInstalacao(null);
            var resultado = await Task.Run(() => ArrumarInstalacao.RefazerAtalhosERecarregar(pasta));
            TxtStatusGeral.Text = "Atalhos e ícones: " + resultado.Resumo;
            var nl = Environment.NewLine;
            var texto = resultado.Resumo + nl + nl
                + "Os ícones da Área de Trabalho, do Menu Iniciar e da barra de tarefas foram recarregados. Se algum ainda estiver com o desenho antigo, ele troca em alguns segundos."
                + (resultado.Avisos.Count > 0 ? nl + nl + "Avisos:" + nl + string.Join(nl, resultado.Avisos.Take(5)) : "")
                + nl + nl + "Para conferir se os programas estão iguais à versão oficial, use \"Verificar atualizações\" de cada app.";
            JanelaDialogo.Mostrar("Arquivos e ícones", texto, resultado.Avisos.Count > 0 ? TipoDialogo.Aviso : TipoDialogo.Sucesso, this);
        }
        catch (Exception ex)
        {
            JanelaDialogo.Mostrar("Erro", "Não deu para arrumar os atalhos: " + ex.Message, TipoDialogo.Erro, this);
        }
        finally { BtnArrumarIcones.IsEnabled = true; }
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

    /// <summary>Deixa a janela desenhar (e as animações andarem) por um tempo, sem travar a thread da tela.</summary>
    private static void EsperarAnimacoes(int milissegundos)
    {
        var quadro = new System.Windows.Threading.DispatcherFrame();
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milissegundos) };
        relogio.Tick += (_, _) => { relogio.Stop(); quadro.Continue = false; };
        relogio.Start();
        System.Windows.Threading.Dispatcher.PushFrame(quadro);
    }

    public void CapturarPrintsHub(string pastaDestino)
    {
        try
        {
            Directory.CreateDirectory(pastaDestino);

            Width = 1340;
            Height = 760;
            // Fora da tela, sem foco e sem ícone na barra: gerar prints não pode aparecer para quem está usando o computador.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = -20000;
            ShowInTaskbar = false;
            ShowActivated = false;
            Show();
            if (Environment.GetCommandLineArgs().Contains("--escuro")) GerenciadorDeTema.Aplicar(true);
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
                    TxtNovidadeTitulo.Text = "Versão 1.2.61 disponível";
                    TxtNovidadeNotas.Text = "Gestão da empresa com sincronização em nuvem por loja, comparativo e tabela de preços individual por filial. Totais legíveis no tema escuro.";

                    BrdNovidadeBarTender.Visibility = Visibility.Visible;
                    TxtNovidadeTituloBarTender.Text = "Versão 1.2.61 disponível";
                    TxtNovidadeNotasBarTender.Text = "Otimização no envio e formatação de etiquetas térmicas, código de barras EAN-13 e sincronização de dados com a retaguarda.";
                }

                UpdateLayout();
                EsperarAnimacoes(700);   // a página entra com um fade: o print só sai depois dele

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
                var diagUpdate = new JanelaDialogo("Atualização Disponível", "Foram encontradas atualizações oficiais na nuvem:\n\n• Nexus LS (ERP & PDV): nova versão v1.2.61\n• Nexus Etiquetas: nova versão v1.2.61\n\nDeseja baixar e instalar a atualização agora?", TipoDialogo.Confirmacao, this);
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
                var diag = new JanelaDialogo("Sistemas Sincronizados", "Todos os aplicativos do Nexus foram verificados e conferem com a versão oficial na nuvem (v" + VersaoDoHub() + ").\n\n• Nexus LS: Pronto para inicialização\n• Nexus Etiquetas: Pronto para inicialização\n• Alinhavo: Pronto para inicialização", TipoDialogo.Sucesso, this);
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

            _saindoDeVez = true;
            Close();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(pastaDestino, "erro_captura_hub.txt"), ex.ToString());
        }
    }
}
