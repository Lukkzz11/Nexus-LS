using NexusLS.Core.Diagnostico;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    private readonly GavetaLateral _gaveta = new();
    private readonly TextBlock _situacaoMp = new(), _mensagemGaveta = new(), _mensagemGaveta2 = new();
    private readonly TextBlock _resPagos = new(), _resValor = new(), _resPendentes = new(), _resEstornados = new();
    private StackPanel _corpoMp = null!, _corpoAv = null!;
    private Button _botaoCadastrar = null!;

    private void AbrirCadastroMp() { _mensagemGaveta.Text = ""; _gaveta.Abrir("Mercado Pago (Pix)", _corpoMp); }
    private void AbrirAvancado() { _mensagemGaveta2.Text = ""; _gaveta.Abrir("Ajustes avançados do Pix", _corpoAv); }

    private void AtualizarSituacaoMp()
    {
        var ativo = _config.MercadoPagoAtivo && _config.TemToken;
        var texto = ativo ? "Ativo · chave salva" : _config.TemToken ? "Desligado · chave salva" : "Ainda sem chave";
        _situacaoMp.Text = texto;
        _situacaoMp.SetResourceReference(TextBlock.ForegroundProperty, ativo ? "CorPositivo" : "CorTextoSuave");
        if (_botaoCadastrar is not null)
        {
            _botaoCadastrar.Content = _config.TemToken ? "Editar" : "Cadastrar chave";
        }
    }

    private void Dizer(string texto)
    {
        _mensagem.Text = texto;
        _mensagemGaveta.Text = texto;
        _mensagemGaveta2.Text = texto;
    }

    public ConfiguracaoPagamentosWindow(ConfiguracaoPagamentosStore store, RepositorioPixSqlite repo, ServicoPix pix)
    {
        _store = store;
        _repo = repo;
        _pix = pix;
        _config = store.Ler();
        Title = "Nexus LS · Pagamentos (Pix)";
        Width = 780;
        Height = 700;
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
        _mensagemGaveta.FontSize = _mensagemGaveta2.FontSize = 12.5;
        _mensagemGaveta.Margin = _mensagemGaveta2.Margin = new Thickness(0, 12, 0, 0);
        _mensagemGaveta.TextWrapping = _mensagemGaveta2.TextWrapping = TextWrapping.Wrap;
        _mensagemGaveta.SetResourceReference(TextBlock.ForegroundProperty, "CorNegativo");
        _mensagemGaveta2.SetResourceReference(TextBlock.ForegroundProperty, "CorNegativo");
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

        // Modelo aprovado (08/12/2026): cartão do Mercado Pago com a situação, resumo do mês, histórico e os cadastros em painel lateral.
        var titulos = new StackPanel();
        var titulo = new TextBlock { Text = "Pagamentos (Pix)", FontSize = 22, FontWeight = FontWeights.SemiBold };
        titulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var subtitulo = new TextBlock { Text = "Pix automático com QR Code no PDV. A venda fecha sozinha quando o pagamento chega.", FontSize = 13, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        subtitulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        titulos.Children.Add(titulo);
        titulos.Children.Add(subtitulo);
        var fechar = Botao("Fechar", "BotaoSecundario");
        fechar.IsCancel = true;
        var cab = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(fechar, Dock.Right);
        fechar.VerticalAlignment = VerticalAlignment.Top;
        cab.Children.Add(fechar);
        cab.Children.Add(titulos);

        // Cartão do Mercado Pago
        _situacaoMp.FontWeight = FontWeights.SemiBold;
        _situacaoMp.FontSize = 12;
        var iconeMp = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse("M12,3 L21,12 L12,21 L3,12 Z M9,12 L12,9 L15,12 L12,15 Z"), StrokeThickness = 1.8, Width = 22, Height = 22,
                Stretch = System.Windows.Media.Stretch.Uniform, StrokeLineJoin = System.Windows.Media.PenLineJoin.Round } };
        iconeMp.SetResourceReference(Border.BackgroundProperty, "CorSelecaoSuave");
        ((System.Windows.Shapes.Path)iconeMp.Child).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CorPrimaria");
        var tituloMp = new TextBlock { Text = "Mercado Pago", FontSize = 15, FontWeight = FontWeights.SemiBold };
        tituloMp.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var testar = Botao("Testar conexão", "BotaoSecundario", new Thickness(0, 0, 8, 0));
        testar.Click += async (_, _) => await TestarAsync();
        var cadastrar = Botao("Cadastrar chave", "BotaoPrimario");
        cadastrar.Click += (_, _) => AbrirCadastroMp();
        _botaoCadastrar = cadastrar;
        var botoesMp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { testar, cadastrar } };
        var cartaoMp = new DockPanel();
        DockPanel.SetDock(botoesMp, Dock.Right);
        cartaoMp.Children.Add(botoesMp);
        cartaoMp.Children.Add(iconeMp);
        cartaoMp.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { tituloMp, _situacaoMp } });
        AtualizarSituacaoMp();

        // Resumo dos últimos 30 dias
        var resumo = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (rotulo, valor) in new[] { ("Pagos (30 dias)", _resPagos), ("Valor recebido", _resValor), ("Pendentes", _resPendentes), ("Estornados", _resEstornados) })
        {
            var r = Rotulo(rotulo);
            r.FontSize = 11.5;
            valor.FontSize = 17;
            valor.FontWeight = FontWeights.SemiBold;
            valor.Text = "—";
            valor.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
            var caixa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 8, 0), Child = new StackPanel { Children = { r, valor } } };
            caixa.SetResourceReference(Border.BackgroundProperty, "CorCabecalho");
            caixa.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
            resumo.Children.Add(caixa);
        }

        // Histórico
        var tituloHist = new TextBlock { Text = "Últimas cobranças Pix", FontSize = 15, FontWeight = FontWeights.SemiBold };
        tituloHist.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var dica = Rotulo("Escolha uma cobrança paga na lista para estornar.", new Thickness(0, 2, 0, 0));
        var estornar = Botao("Estornar", "BotaoSecundario", new Thickness(0, 0, 8, 0));
        estornar.Click += async (_, _) => await EstornarAsync();
        var conferir = Botao("Exportar para planilha", "BotaoSecundario", new Thickness(0, 0, 8, 0));
        conferir.Click += async (_, _) => await ConferirAsync();
        var avancadoBtn = Botao("Ajustes avançados", "BotaoSecundario");
        avancadoBtn.Click += (_, _) => AbrirAvancado();
        var linha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { estornar, conferir, avancadoBtn } };
        var corpoHist = new StackPanel { Children = { tituloHist, dica, _historico, _semCobrancas, linha, _mensagem } };

        var p = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        p.Children.Add(cab);
        p.Children.Add(Painel(cartaoMp));
        p.Children.Add(resumo);
        p.Children.Add(Painel(corpoHist, new Thickness(0)));
        _gaveta.AoSalvar = () => { var ok = Salvar(); return ok; };
        _gaveta.FecharComEsc(this);
        Content = new Grid { Children = { new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p }, _gaveta } };

        // Corpos dos dois painéis laterais
        var corpoMpGaveta = new StackPanel();
        corpoMpGaveta.Children.Add(Rotulo("O QR Code abre na tela e a venda fecha sozinha."));
        _ativo.Margin = new Thickness(0, 12, 0, 0);
        corpoMpGaveta.Children.Add(_ativo);
        corpoMpGaveta.Children.Add(Rotulo(_config.TemToken ? "Chave de acesso do Mercado Pago (salva; em branco mantém a atual)" : "Chave de acesso do Mercado Pago (Access Token, no painel do Mercado Pago)", new Thickness(0, 14, 0, 0)));
        corpoMpGaveta.Children.Add(_token);
        corpoMpGaveta.Children.Add(Rotulo("E-mail do pagador (pode ser o da loja)"));
        corpoMpGaveta.Children.Add(_email);
        corpoMpGaveta.Children.Add(_outroMonitor);
        corpoMpGaveta.Children.Add(_mensagemGaveta);
        _corpoMp = corpoMpGaveta;

        var gradeAv = new Grid();
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        gradeAv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colTaxa = new StackPanel { Children = { Rotulo("Taxa do Mercado Pago (%)"), _percentual } };
        var colVal = new StackPanel { Children = { Rotulo("Validade do QR Code (minutos)"), _validade } };
        Grid.SetColumn(colVal, 2);
        gradeAv.Children.Add(colTaxa);
        gradeAv.Children.Add(colVal);
        var corpoAv = new StackPanel();
        corpoAv.Children.Add(gradeAv);
        corpoAv.Children.Add(Rotulo("Porta local dos avisos (webhook)", new Thickness(0, 12, 0, 0)));
        corpoAv.Children.Add(_porta);
        corpoAv.Children.Add(Rotulo("Vale na próxima abertura do Nexus."));
        corpoAv.Children.Add(_mensagemGaveta2);
        _corpoAv = corpoAv;

        _semCobrancas.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _semCobrancas.Visibility = Visibility.Collapsed;
        Loaded += async (_, _) => await CarregarHistoricoAsync();
    }

    private bool Aplicar()
    {
        if (!decimal.TryParse(_percentual.Text.Replace("%", "").Trim(), NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var pct) || pct < 0 || pct > 20)
        { Dizer("Taxa inválida. Digite algo como 0,99."); return false; }
        if (!int.TryParse(_validade.Text.Trim(), out var min) || min < 5 || min > 1440)
        { Dizer("A validade deve ficar entre 5 e 1440 minutos."); return false; }

        _config.MercadoPagoAtivo = _ativo.IsChecked == true;
        _config.EmailPagador = _email.Text.Trim();
        _config.MercadoPagoPercentual = pct;
        _config.ValidadeMinutos = min;
        if (!int.TryParse(_porta.Text.Trim(), out var porta) || porta < 1024 || porta > 65535)
        { Dizer("A porta deve ficar entre 1024 e 65535."); return false; }
        _config.WebhookPorta = porta;
        _config.PixEmOutroMonitor = _outroMonitor.IsChecked == true;
        _store.DefinirToken(_config, _token.Password);
        if (_config.MercadoPagoAtivo && !_config.TemToken) { Dizer("Cadastre o Access Token para ativar."); return false; }
        if (_config.MercadoPagoAtivo && !_config.EmailPagador.Contains('@')) { Dizer("Informe um e-mail válido do pagador."); return false; }
        return true;
    }

    private bool Salvar()
    {
        if (!Aplicar()) return false;
        _store.Salvar(_config);
        _token.Clear();
        _mensagem.Text = "Configurações salvas.";
        _mensagemGaveta.Text = _mensagemGaveta2.Text = "";
        AtualizarSituacaoMp();
        return true;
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
            var r = ConferenciaPix.Resumir(_lista, DateTime.Now);
            _resPagos.Text = r.Aprovados.ToString(CultureInfo.InvariantCulture);
            _resValor.Text = Dinheiro.Formatar(r.AprovadosCentavos);
            _resPendentes.Text = r.Pendentes.ToString(CultureInfo.InvariantCulture);
            _resEstornados.Text = r.Estornados.ToString(CultureInfo.InvariantCulture);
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
