using NexusLS.Core.Diagnostico;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using NexusLS.Core.Pagamentos;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Configurações de Pagamento (Mercado Pago). O token é digitado aqui pelo dono da loja e vai direto para o cofre do Windows:
/// a tela nunca mostra o token salvo (campo em branco = manter o atual).
/// </summary>
public sealed class ConfiguracaoPagamentosWindow : Window
{
    private readonly ConfiguracaoPagamentosStore _store;
    private readonly RepositorioPixSqlite _repo;
    private readonly ServicoPix _pix;
    private List<CobrancaPixRegistro> _lista = new();
    private readonly CheckBox _outroMonitor = new() { Content = "Abrir a tela do Pix no outro monitor (o do cliente)", Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox _porta = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly CheckBox _ativo = new() { Content = "Ativar Pix automático pelo Mercado Pago", Margin = new Thickness(0, 0, 0, 10) };
    private readonly PasswordBox _token = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox _email = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox _percentual = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox _validade = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _mensagem = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ListBox _historico = new() { Height = 150, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _semCobrancas = new() { Text = "Nenhuma cobrança Pix ainda. Elas aparecem aqui quando o PDV gerar o primeiro QR Code.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    private readonly ConfiguracaoPagamentos _config;

    public ConfiguracaoPagamentosWindow(ConfiguracaoPagamentosStore store, RepositorioPixSqlite repo, ServicoPix pix)
    {
        _store = store;
        _repo = repo;
        _pix = pix;
        _config = store.Ler();
        Title = "Nexus LS · Pagamentos (Pix)";
        Width = 640;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 820;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        SetResourceReference(BackgroundProperty, "CorFundo");
        SetResourceReference(ForegroundProperty, "CorTexto");

        _ativo.IsChecked = _config.MercadoPagoAtivo;
        _outroMonitor.IsChecked = _config.PixEmOutroMonitor;
        _porta.Text = _config.WebhookPorta.ToString(CultureInfo.InvariantCulture);
        _email.Text = _config.EmailPagador;
        _percentual.Text = _config.MercadoPagoPercentual.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
        _validade.Text = _config.ValidadeMinutos.ToString(CultureInfo.InvariantCulture);

        _ativo.Margin = new Thickness(0);
        _token.Margin = new Thickness(0, 4, 0, 12);
        _email.Margin = new Thickness(0, 4, 0, 12);
        _percentual.Margin = new Thickness(0, 4, 0, 0);
        _validade.Margin = new Thickness(0, 4, 0, 0);
        _outroMonitor.Margin = new Thickness(0, 12, 0, 12);
        _porta.Margin = new Thickness(0, 4, 0, 4);
        _porta.Width = 140;
        _porta.HorizontalAlignment = HorizontalAlignment.Left;
        _mensagem.Margin = new Thickness(0, 10, 0, 0);
        _mensagem.FontSize = 12.5;
        _mensagem.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _historico.Height = 140;
        _historico.Margin = new Thickness(0, 10, 0, 0);

        TextBlock Rotulo(string texto, Thickness? margem = null)
        {
            var tb = new TextBlock { Text = texto, FontSize = 12.5, Margin = margem ?? new Thickness(0) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
            return tb;
        }

        Border Painel(UIElement conteudo, Thickness? margem = null)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16),
                Margin = margem ?? new Thickness(0, 0, 0, 14),
                Child = conteudo
            };
            b.SetResourceReference(Border.BackgroundProperty, "CorPainel");
            b.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
            return b;
        }

        Button Botao(string texto, string estilo, Thickness? margem = null)
        {
            var b = new Button { Content = texto, Margin = margem ?? new Thickness(0) };
            b.SetResourceReference(StyleProperty, estilo);
            return b;
        }

        // Cabeçalho (padrão C6a)
        var cab = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titulos = new StackPanel();
        var titulo = new TextBlock { Text = "Pagamentos (Pix)", FontSize = 22, FontWeight = FontWeights.SemiBold };
        titulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var subtitulo = new TextBlock { Text = "Pix automático com QR Code no PDV.", FontSize = 13, Margin = new Thickness(0, 2, 0, 0) };
        subtitulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        titulos.Children.Add(titulo);
        titulos.Children.Add(subtitulo);
        cab.Children.Add(titulos);

        var salvar = Botao("Salvar", "BotaoPrimario", new Thickness(0, 0, 8, 0));
        salvar.IsDefault = true;
        salvar.Click += (_, _) => Salvar();
        var fechar = Botao("Fechar", "BotaoSecundario");
        fechar.IsCancel = true;
        var acoesTopo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        acoesTopo.Children.Add(salvar);
        acoesTopo.Children.Add(fechar);
        Grid.SetColumn(acoesTopo, 1);
        cab.Children.Add(acoesTopo);

        // Cartão 1: essencial do Mercado Pago (Pix)
        var corpoMp = new StackPanel();
        var tituloMp = new TextBlock { Text = "Mercado Pago (Pix)", FontSize = 15, FontWeight = FontWeights.SemiBold };
        tituloMp.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        corpoMp.Children.Add(tituloMp);
        corpoMp.Children.Add(Rotulo("O QR Code abre na tela e a venda fecha sozinha quando o pagamento chega.", new Thickness(0, 4, 0, 12)));
        corpoMp.Children.Add(_ativo);

        var divMp = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 12, 0, 12) };
        divMp.SetResourceReference(Border.BorderBrushProperty, "CorLinhaGrade");
        corpoMp.Children.Add(divMp);

        corpoMp.Children.Add(Rotulo(_config.TemToken ? "Chave de acesso do Mercado Pago (salva; em branco mantém a atual)" : "Chave de acesso do Mercado Pago (Access Token, no painel do Mercado Pago)"));
        corpoMp.Children.Add(_token);
        corpoMp.Children.Add(Rotulo("E-mail do pagador (pode ser o da loja)"));
        corpoMp.Children.Add(_email);

        var testar = Botao("Testar conexão", "BotaoSecundario");
        testar.HorizontalAlignment = HorizontalAlignment.Left;
        testar.Click += async (_, _) => await TestarAsync();
        corpoMp.Children.Add(testar);
        corpoMp.Children.Add(_mensagem);

        // Expander Avançado (taxa, validade, outro monitor e porta webhook)
        var cabAv = new TextBlock { Text = "Avançado · Taxa, validade, segunda tela e porta", FontSize = 13.5, FontWeight = FontWeights.SemiBold };
        cabAv.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");

        var gradeAv = new Grid();
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colTaxa = new StackPanel();
        colTaxa.Children.Add(Rotulo("Taxa do Mercado Pago (%)"));
        colTaxa.Children.Add(_percentual);
        var colVal = new StackPanel();
        colVal.Children.Add(Rotulo("Validade do QR Code (minutos)"));
        colVal.Children.Add(_validade);
        Grid.SetColumn(colVal, 2);
        gradeAv.Children.Add(colTaxa);
        gradeAv.Children.Add(colVal);

        var corpoAv = new StackPanel();
        corpoAv.Children.Add(gradeAv);
        corpoAv.Children.Add(_outroMonitor);
        corpoAv.Children.Add(Rotulo("Porta local dos avisos (webhook)"));
        corpoAv.Children.Add(_porta);
        corpoAv.Children.Add(Rotulo("Vale na próxima abertura do Nexus.", new Thickness(0, 2, 0, 0)));

        var avancado = new Expander
        {
            Header = cabAv,
            IsExpanded = false,
            Margin = new Thickness(0, 0, 0, 14),
            Content = Painel(corpoAv, new Thickness(0, 8, 0, 0))
        };

        // Cartão 2: últimas cobranças Pix
        var corpoHist = new StackPanel();
        var cabHist = new Grid();
        cabHist.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cabHist.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tituloHist = new TextBlock { Text = "Últimas cobranças Pix", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        tituloHist.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        cabHist.Children.Add(tituloHist);

        var estornar = Botao("Estornar", "BotaoSecundario", new Thickness(0, 0, 8, 0));
        estornar.Click += async (_, _) => await EstornarAsync();
        var conferir = Botao("Conferência (CSV)", "BotaoSecundario");
        conferir.Click += async (_, _) => await ConferirAsync();
        var linha = new StackPanel { Orientation = Orientation.Horizontal };
        linha.Children.Add(estornar);
        linha.Children.Add(conferir);
        Grid.SetColumn(linha, 1);
        cabHist.Children.Add(linha);

        corpoHist.Children.Add(cabHist);
        corpoHist.Children.Add(_historico);
        corpoHist.Children.Add(_semCobrancas);

        var p = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        p.Children.Add(cab);
        p.Children.Add(Painel(corpoMp));
        p.Children.Add(avancado);
        p.Children.Add(Painel(corpoHist, new Thickness(0)));
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p };

        _semCobrancas.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _semCobrancas.Visibility = Visibility.Collapsed;
        Loaded += async (_, _) => await CarregarHistoricoAsync();
    }

    private bool Aplicar()
    {
        if (!decimal.TryParse(_percentual.Text.Replace("%", "").Trim(), NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var pct) || pct < 0 || pct > 20)
        { _mensagem.Text = "Taxa inválida. Digite algo como 0,99."; return false; }
        if (!int.TryParse(_validade.Text.Trim(), out var min) || min < 5 || min > 1440)
        { _mensagem.Text = "A validade deve ficar entre 5 e 1440 minutos."; return false; }

        _config.MercadoPagoAtivo = _ativo.IsChecked == true;
        _config.EmailPagador = _email.Text.Trim();
        _config.MercadoPagoPercentual = pct;
        _config.ValidadeMinutos = min;
        if (!int.TryParse(_porta.Text.Trim(), out var porta) || porta < 1024 || porta > 65535)
        { _mensagem.Text = "A porta deve ficar entre 1024 e 65535."; return false; }
        _config.WebhookPorta = porta;
        _config.PixEmOutroMonitor = _outroMonitor.IsChecked == true;
        _store.DefinirToken(_config, _token.Password);
        if (_config.MercadoPagoAtivo && !_config.TemToken) { _mensagem.Text = "Cadastre o Access Token para ativar."; return false; }
        if (_config.MercadoPagoAtivo && !_config.EmailPagador.Contains('@')) { _mensagem.Text = "Informe um e-mail válido do pagador."; return false; }
        return true;
    }

    private void Salvar()
    {
        if (!Aplicar()) return;
        _store.Salvar(_config);
        _token.Clear();
        _mensagem.Text = "Configurações salvas.";
    }

    private async Task TestarAsync()
    {
        if (!Aplicar()) return;
        _store.Salvar(_config);
        _token.Clear();
        _mensagem.Text = "Testando...";
        using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var gateway = new MercadoPagoGateway(http, () => _store.Token(), () => _config.EmailPagador);
        var (_, mensagem) = await gateway.TestarAsync();
        _mensagem.Text = mensagem;
    }

    private async Task CarregarHistoricoAsync()
    {
        try
        {
            _historico.Items.Clear();
            _lista = (await _repo.HistoricoAsync(30)).ToList();
            foreach (var c in _lista)
                _historico.Items.Add($"{c.CriadaEm:dd/MM HH:mm} · {Dinheiro.Formatar(c.ValorCentavos)} · {c.Status}" + (c.VendaId is int v ? $" · venda #{v}" : ""));
            // lista vazia: uma frase no lugar da caixa em branco
            _historico.Visibility = _lista.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            _semCobrancas.Visibility = _lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception erro) { /* histórico é só informativo */ RegistroDeLog.Falha("ler o histórico do Pix", erro); }
    }

    private async Task EstornarAsync()
    {
        if (_historico.SelectedIndex < 0 || _historico.SelectedIndex >= _lista.Count) { _mensagem.Text = "Selecione uma cobrança na lista."; return; }
        var c = _lista[_historico.SelectedIndex];
        if (c.Status != StatusPix.Aprovado) { _mensagem.Text = "Só dá para estornar um Pix já pago."; return; }
        if (CaixaDeMensagem.Mostrar(this, $"Devolver {Dinheiro.Formatar(c.ValorCentavos)} ao cliente (estorno total)?\nIsso não pode ser desfeito. Depois, cancele a venda no Nexus.",
                "Estornar Pix", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            await _pix.EstornarAsync(c.ChaveVenda);
            _mensagem.Text = "Estorno feito. Lembre de cancelar a venda no Nexus.";
        }
        catch (Exception e) when (e is InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException)
        { _mensagem.Text = e.Message; }
        await CarregarHistoricoAsync();
    }

    private async Task ConferirAsync()
    {
        try
        {
            var todas = await _repo.HistoricoAsync(5000);
            var r = ConferenciaPix.Resumir(todas, DateTime.Now);
            var pasta = NexusLS.Core.Data.PastasDoUsuario.Documentos;
            var arquivo = System.IO.Path.Combine(pasta, $"Conferencia-Pix-{DateTime.Now:yyyy-MM-dd-HHmm}.csv");
            await System.IO.File.WriteAllTextAsync(arquivo, ConferenciaPix.Csv(todas), new System.Text.UTF8Encoding(true));
            _mensagem.Text = $"{r.Aprovados} pagos ({Dinheiro.Formatar(r.AprovadosCentavos)}), {r.Estornados} estornados ({Dinheiro.Formatar(r.EstornadosCentavos)}), {r.Pendentes} pendentes, {r.Expirados} expirados. "
                + (r.PagosSemVenda.Count > 0 ? $"ATENÇÃO: {r.PagosSemVenda.Count} Pix pago(s) sem venda ligada. " : "Nenhum pago sem venda. ")
                + (r.PendentesAntigos.Count > 0 ? $"{r.PendentesAntigos.Count} pendente(s) com mais de 2 h. " : "") + "Arquivo salvo em Documentos.";
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { _mensagem.Text = "Não foi possível salvar o arquivo: " + e.Message; }
    }
}
