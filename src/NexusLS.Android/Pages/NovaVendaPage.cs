using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Pages;

/// <summary>
/// PDV completo do Nexus Mobile (alinhado ao PC — seção 14 do NEXUS_MOBILE.md):
/// - Carrinho com várias linhas (busca por nome/ref/código + leitor de câmera)
/// - Tabela Varejo / Atacado e recusa de venda sem estoque (exceto VenderSemBaixa)
/// - Cliente real do Firebase (com telefone e atacado padrão)
/// - Desconto em R$ ou %
/// - Pagamento único (Pix com QR Code, Crédito 1x-4x com 5/7/9/10%, Débito, Dinheiro com troco)
///   ou Pagamento dividido em 2 partes
/// - Idempotência pelo mesmo Guid em caso de queda de internet
/// </summary>
public sealed class NovaVendaPage : ContentPage
{
    private readonly TaskCompletionSource<VendaMobile?> _tcs = new();
    public Task<VendaMobile?> Resultado => _tcs.Task;

    private Guid _vendaGuid = Guid.NewGuid();
    // Última tentativa de envio: o que foi mandado e se ficou a dúvida de ter entrado (internet caiu no meio).
    private string? _assinaturaTentada;
    private bool _tentativaIncerta;
    private string? _pixConfirmadoPara;
    private readonly List<ItemCarrinho> _carrinho = [];

    private bool _atacado;
    private ClienteMobile? _clienteSelecionado;
    private List<ProdutoMobile> _produtosFiltrados = [];
    private string _forma1 = "Pix";
    private int _parcelasCredito = 1;
    private int _parcelasPrazo = 1;
    private bool _descontoPercentual;
    private bool _dividido;
    private readonly List<(string Forma, decimal Valor)> _partesExtras = [("Dinheiro", 0m)];

    // Controles dinâmicos
    private readonly Entry _entryCliente;
    private readonly Button _btnVarejo;
    private readonly Button _btnAtacado;
    private readonly Entry _entryBuscaProd;
    private readonly Picker _pickerProduto;
    private readonly Picker _pickerTamanho;
    private readonly Border _borderTamanho;
    private readonly Entry _entryQtd;
    private readonly VerticalStackLayout _carrinhoStack;
    private readonly Entry _entryDesconto;
    private readonly Button _btnDescReais;
    private readonly Button _btnDescPct;
    private readonly List<Button> _formaBtns = [];
    private readonly VerticalStackLayout _blocoCredito;
    private readonly List<Button> _parcelasBtns = [];
    private readonly VerticalStackLayout _blocoPrazo;
    private readonly Picker _pickerParcelasPrazo;
    private readonly Label _lblInfoPrazo;
    private readonly VerticalStackLayout _blocoDinheiro;
    private readonly Entry _entryRecebido;
    private readonly Label _lblTroco;
    private readonly Switch _swDividido;
    private readonly VerticalStackLayout _blocoDividido;
    private readonly Entry _entryValorParte1;
    private readonly VerticalStackLayout _partesExtrasStack;
    private readonly Button _btnAddParte;
    private readonly Label _lblResumoValores;
    private readonly Button _btnFinalizar;

    private static readonly string[] FormasUnicas = ["Pix", "Cartão crédito", "Cartão débito", "Dinheiro", "A prazo", "Cheque", "Vale-troca"];
    private static readonly string[] FormasDivididas = ["Pix", "Cartão crédito", "Cartão débito", "Dinheiro", "A prazo"];

    public NovaVendaPage()
    {
        Title = "Nova venda";
        BackgroundColor = TemaNexus.Fundo;

        // 1. Tabela Varejo / Atacado
        _btnVarejo = CriarBotaoToggle("Varejo", true);
        _btnAtacado = CriarBotaoToggle("Atacado", false);
        _btnVarejo.Clicked += (_, _) => DefinirAtacado(false);
        _btnAtacado.Clicked += (_, _) => DefinirAtacado(true);
        var tabelaGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        tabelaGrid.Add(_btnVarejo, 0, 0);
        tabelaGrid.Add(_btnAtacado, 1, 0);

        // 2. Cliente (real do Firebase, cadastro rápido ou digitado)
        _entryCliente = CriarEntry("Consumidor Final", "Nome do cliente");
        _entryCliente.TextChanged += (_, _) => SalvarRascunhoAtual();
        var btnEscolherCliente = new Button
        {
            Text = DadosLocais.Clientes.Count > 0 ? $"Clientes ({DadosLocais.Clientes.Count})" : "Clientes",
            BackgroundColor = TemaNexus.SelSuave,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44,
            Padding = new Thickness(9, 0)
        };
        btnEscolherCliente.Clicked += async (_, _) => await EscolherClienteAsync();

        var btnNovoCliente = new Button
        {
            Text = "+ Novo",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44,
            Padding = new Thickness(9, 0)
        };
        btnNovoCliente.Clicked += async (_, _) => await CadastrarClienteRapidoAsync();

        var clienteGrid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            }
        };
        clienteGrid.Add(Caixa(_entryCliente), 0, 0);
        clienteGrid.Add(btnEscolherCliente, 1, 0);
        clienteGrid.Add(btnNovoCliente, 2, 0);

        // 3. Buscar produto + Leitor de código de barras pela câmera
        _entryBuscaProd = CriarEntry("", "Buscar por nome, ref. ou código...");
        _entryBuscaProd.TextChanged += (_, _) => FiltrarProdutos();

        var btnCamera = new Button
        {
            Text = "Ler código",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44,
            Padding = new Thickness(10, 0)
        };
        btnCamera.Clicked += async (_, _) => await LerCodigoDeBarrasAsync();

        var buscaGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        buscaGrid.Add(Caixa(_entryBuscaProd), 0, 0);
        buscaGrid.Add(btnCamera, 1, 0);

        _pickerProduto = new Picker
        {
            Title = DadosLocais.Produtos.Count > 0 ? "Escolha o produto" : "Conecte ao Firebase para carregar produtos",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto
        };
        _pickerProduto.SelectedIndexChanged += (_, _) => CarregarTamanhos();

        _pickerTamanho = new Picker
        {
            Title = "Tamanho",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto
        };
        _borderTamanho = Caixa(_pickerTamanho);

        _entryQtd = CriarEntry("1", "Qtd", Keyboard.Numeric);
        var btnAddItem = new Button
        {
            Text = "+ Adicionar ao carrinho",
            BackgroundColor = TemaNexus.Sel,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnAddItem.Clicked += async (_, _) => await AdicionarItemAoCarrinhoAsync();

        var qtdAddGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(86), new ColumnDefinition(GridLength.Star) }
        };
        qtdAddGrid.Add(Caixa(_entryQtd), 0, 0);
        qtdAddGrid.Add(btnAddItem, 1, 0);

        // 4. Carrinho
        _carrinhoStack = new VerticalStackLayout { Spacing = 8 };

        // 5. Desconto (R$ ou %)
        _entryDesconto = CriarEntry("0", "0,00", Keyboard.Numeric);
        _entryDesconto.TextChanged += (_, _) => RecalcularResumo();
        _btnDescReais = CriarBotaoToggle("R$", true);
        _btnDescPct = CriarBotaoToggle("%", false);
        _btnDescReais.Clicked += (_, _) => { _descontoPercentual = false; AtualizarBotoesDesconto(); RecalcularResumo(); };
        _btnDescPct.Clicked += (_, _) => { _descontoPercentual = true; AtualizarBotoesDesconto(); RecalcularResumo(); };

        var descGrid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(56), new ColumnDefinition(56) }
        };
        descGrid.Add(Caixa(_entryDesconto), 0, 0);
        descGrid.Add(_btnDescReais, 1, 0);
        descGrid.Add(_btnDescPct, 2, 0);

        // 6. Formas de pagamento (Pix, Crédito, Débito, Dinheiro, A prazo, Cheque, Vale-troca)
        var formasGrid = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row
        };
        for (int i = 0; i < FormasUnicas.Length; i++)
        {
            var f = FormasUnicas[i];
            var rot = f == "Cartão crédito" ? "Crédito" : f == "Cartão débito" ? "Débito" : f;
            var b = CriarBotaoToggle(rot, f == _forma1);
            b.HeightRequest = 36;
            b.Padding = new Thickness(12, 0);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.Clicked += (_, _) => { _forma1 = f; AtualizarBotoesForma(); RecalcularResumo(); };
            _formaBtns.Add(b);
            formasGrid.Children.Add(b);
        }

        // Parcelas do crediário a prazo (1x a 12x)
        _pickerParcelasPrazo = new Picker
        {
            Title = "Parcelas no crediário",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            ItemsSource = Enumerable.Range(1, 12).Select(n => $"{n}x (venc. a cada 30 dias)").ToList(),
            SelectedIndex = 0
        };
        _pickerParcelasPrazo.SelectedIndexChanged += (_, _) =>
        {
            _parcelasPrazo = Math.Max(1, _pickerParcelasPrazo.SelectedIndex + 1);
            RecalcularResumo();
        };
        _lblInfoPrazo = new Label { FontSize = 12, TextColor = TemaNexus.Suave };
        _blocoPrazo = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 6,
            Children =
            {
                Rotulo("Parcelas no crediário a prazo (1x a 12x)"),
                Caixa(_pickerParcelasPrazo),
                _lblInfoPrazo
            }
        };

        // Parcelas do crédito (1x 5%, 2x 7%, 3x 9%, 4x 10%)
        var parcGrid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)
            }
        };
        var labelsParc = new[] { "1x (5%)", "2x (7%)", "3x (9%)", "4x (10%)" };
        for (int p = 1; p <= 4; p++)
        {
            var parc = p;
            var bp = CriarBotaoToggle(labelsParc[p - 1], p == 1);
            bp.FontSize = 11.5;
            bp.Clicked += (_, _) => { _parcelasCredito = parc; AtualizarBotoesParcelas(); RecalcularResumo(); };
            _parcelasBtns.Add(bp);
            parcGrid.Add(bp, p - 1, 0);
        }
        _blocoCredito = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 6,
            Children =
            {
                Rotulo("Parcelas no cartão de crédito (acréscimo automático)"),
                parcGrid
            }
        };

        // Dinheiro (valor recebido + troco)
        _entryRecebido = CriarEntry("", "Valor entregue pelo cliente", Keyboard.Numeric);
        _entryRecebido.TextChanged += (_, _) => RecalcularResumo();
        _lblTroco = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Ok };
        _blocoDinheiro = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 6,
            Children =
            {
                Rotulo("Valor recebido em dinheiro"),
                Caixa(_entryRecebido),
                _lblTroco
            }
        };

        // Pagamento dividido (2 a 4 partes)
        _swDividido = new Switch { IsToggled = false, OnColor = TemaNexus.Prim };
        _swDividido.Toggled += (_, e) =>
        {
            _dividido = e.Value;
            _blocoDividido.IsVisible = _dividido;
            if (_dividido) RenderizarPartesExtras();
            RecalcularResumo();
        };

        _entryValorParte1 = CriarEntry("", "Valor na 1ª forma (R$)", Keyboard.Numeric);
        _entryValorParte1.TextChanged += (_, _) => RecalcularResumo();

        _partesExtrasStack = new VerticalStackLayout { Spacing = 8 };
        _btnAddParte = new Button
        {
            Text = "+ Adicionar forma (até 4)",
            BackgroundColor = TemaNexus.SelSuave,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36
        };
        _btnAddParte.Clicked += (_, _) =>
        {
            if (_partesExtras.Count >= 3) return; // 1ª + até 3 extras = 4 formas
            var usadas = new HashSet<string> { _forma1 };
            foreach (var p in _partesExtras) usadas.Add(p.Forma);
            var proxima = FormasDivididas.FirstOrDefault(f => !usadas.Contains(f)) ?? "Dinheiro";
            _partesExtras.Add((proxima, 0m));
            RenderizarPartesExtras();
            RecalcularResumo();
        };

        _blocoDividido = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 8,
            Children =
            {
                Rotulo("Valor na 1ª forma (a última parte recebe o restante automaticamente)"),
                Caixa(_entryValorParte1),
                _partesExtrasStack,
                _btnAddParte
            }
        };

        var divRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        divRow.Add(new Label { Text = "Dividir pagamento (2 a 4 formas)", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, VerticalOptions = LayoutOptions.Center }, 0, 0);
        divRow.Add(_swDividido, 1, 0);

        // Resumo final
        _lblResumoValores = new Label { FontSize = 14, TextColor = TemaNexus.Texto };
        var boxResumo = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Prim,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 12),
            Content = _lblResumoValores
        };

        _btnFinalizar = new Button
        {
            Text = "Finalizar venda",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 8,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 50
        };
        _btnFinalizar.Clicked += async (_, _) => await FinalizarVendaAsync();

        var btnCancelar = new Button
        {
            Text = "Cancelar",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Suave,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 44
        };
        btnCancelar.Clicked += (_, _) =>
        {
            FilaVendasOffline.LimparRascunho();
            _tcs.TrySetResult(null);
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 18, 16, 28),
                Spacing = 12,
                Children =
                {
                    new Label { Text = "Nova venda", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    Rotulo("Tabela de preço"),
                    tabelaGrid,
                    Rotulo("Cliente"),
                    clienteGrid,
                    Rotulo("Adicionar produto"),
                    buscaGrid,
                    Caixa(_pickerProduto),
                    _borderTamanho,
                    qtdAddGrid,
                    Rotulo("Carrinho"),
                    _carrinhoStack,
                    Rotulo("Desconto"),
                    descGrid,
                    Rotulo("Forma de pagamento"),
                    formasGrid,
                    divRow,
                    _blocoDividido,
                    _blocoCredito,
                    _blocoPrazo,
                    _blocoDinheiro,
                    boxResumo,
                    _btnFinalizar,
                    btnCancelar
                }
            }
        };

        FiltrarProdutos();
        RestaurarRascunho();
        RenderizarCarrinho();
        RecalcularResumo();
    }

    private void DefinirAtacado(bool atacado)
    {
        _atacado = atacado;
        AtualizarToggle(_btnVarejo, !_atacado);
        AtualizarToggle(_btnAtacado, _atacado);
        FiltrarProdutos();

        // Atualiza preços das linhas já no carrinho conforme nova tabela
        for (int i = 0; i < _carrinho.Count; i++)
        {
            var it = _carrinho[i];
            _carrinho[i] = it with { PrecoUnitario = it.Produto.PrecoPara(_atacado) };
        }
        RenderizarCarrinho();
        RecalcularResumo();
    }

    private async Task EscolherClienteAsync()
    {
        if (DadosLocais.Clientes.Count == 0)
        {
            await DisplayAlertAsync("Clientes", "Nenhum cliente carregado do Firebase ainda. Você pode digitar o nome direto no campo.", "OK");
            return;
        }

        var busca = await DisplayPromptAsync("Buscar cliente", "Digite parte do nome (ou deixe vazio para ver os primeiros):", "Buscar", "Cancelar");
        if (busca is null) return;

        var termo = busca.Trim();
        var lista = (termo.Length == 0
                ? DadosLocais.Clientes
                : DadosLocais.Clientes.Where(c => c.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) || c.Telefone.Contains(termo)))
            .Take(20)
            .ToList();

        if (lista.Count == 0)
        {
            await DisplayAlertAsync("Clientes", "Nenhum cliente encontrado com esse nome.", "OK");
            return;
        }

        var opcoes = lista.Select(c => string.IsNullOrWhiteSpace(c.Telefone) ? c.Nome : $"{c.Nome} ({c.Telefone})").ToArray();
        var escolhido = await DisplayActionSheetAsync("Escolha o cliente", "Cancelar", null, opcoes);
        if (string.IsNullOrEmpty(escolhido) || escolhido == "Cancelar") return;

        var idx = Array.IndexOf(opcoes, escolhido);
        if (idx >= 0 && idx < lista.Count)
        {
            _clienteSelecionado = lista[idx];
            _entryCliente.Text = _clienteSelecionado.Nome;
            if (_clienteSelecionado.AtacadoPadrao && !_atacado)
                DefinirAtacado(true);
            RecalcularResumo();
            SalvarRascunhoAtual();
        }
    }

    private async Task CadastrarClienteRapidoAsync()
    {
        var nome = await DisplayPromptAsync("Novo cliente rápido", "Nome do cliente:", "Próximo", "Cancelar", placeholder: "Ex.: Maria Souza");
        if (string.IsNullOrWhiteSpace(nome)) return;

        var tel = await DisplayPromptAsync("Telefone / WhatsApp", $"WhatsApp de {nome.Trim()} (opcional):", "Salvar", "Pular", keyboard: Keyboard.Telephone, placeholder: "Ex.: 81999998888");
        var (ok, msg, cli) = await EnviadorDeVenda.CadastrarClienteRapidoAsync(nome, tel ?? "");
        if (!ok || cli is null)
        {
            await DisplayAlertAsync("Cadastro de cliente", msg, "OK");
            return;
        }

        _clienteSelecionado = cli;
        _entryCliente.Text = cli.Nome;
        RecalcularResumo();
        SalvarRascunhoAtual();
    }

    private void SalvarRascunhoAtual()
    {
        FilaVendasOffline.SalvarRascunho(new FilaVendasOffline.RascunhoSalvo(
            _entryCliente.Text ?? "",
            _clienteSelecionado?.Id,
            _atacado,
            _entryDesconto.Text ?? "",
            _descontoPercentual,
            _carrinho.Select(i => new FilaVendasOffline.ItemSalvo(i.Produto.Id, i.Tamanho, i.Quantidade, i.PrecoUnitario, i.TotalEditado)).ToList()));
    }

    private void RestaurarRascunho()
    {
        var rasc = FilaVendasOffline.LerRascunho();
        if (rasc is null || rasc.Itens.Count == 0) return;

        _atacado = rasc.Atacado;
        AtualizarToggle(_btnVarejo, !_atacado);
        AtualizarToggle(_btnAtacado, _atacado);
        if (!string.IsNullOrWhiteSpace(rasc.ClienteNome)) _entryCliente.Text = rasc.ClienteNome;
        if (!string.IsNullOrWhiteSpace(rasc.ClienteId))
            _clienteSelecionado = DadosLocais.Clientes.FirstOrDefault(c => c.Id == rasc.ClienteId);
        _descontoPercentual = rasc.DescontoPercentual;
        _entryDesconto.Text = rasc.DescontoTexto;
        AtualizarBotoesDesconto();

        foreach (var it in rasc.Itens)
        {
            var prod = DadosLocais.Produtos.FirstOrDefault(p => p.Id == it.ProdutoId);
            if (prod is not null)
                _carrinho.Add(new ItemCarrinho(prod, it.Tamanho, it.Quantidade, it.PrecoUnitario, it.TotalEditado));
        }
    }

    private void RenderizarPartesExtras()
    {
        _partesExtrasStack.Children.Clear();
        _btnAddParte.IsVisible = _partesExtras.Count < 3;

        for (int idx = 0; idx < _partesExtras.Count; idx++)
        {
            var i = idx;
            var numeroParte = i + 2;
            var ehUltima = i == _partesExtras.Count - 1;
            var atual = _partesExtras[i];

            var picker = new Picker
            {
                Title = $"{numeroParte}ª forma",
                BackgroundColor = TemaNexus.Painel,
                TextColor = TemaNexus.Texto,
                ItemsSource = FormasDivididas.ToList(),
                SelectedIndex = Math.Max(0, Array.IndexOf(FormasDivididas, atual.Forma))
            };
            picker.SelectedIndexChanged += (_, _) =>
            {
                if (picker.SelectedItem is string f)
                {
                    _partesExtras[i] = (f, _partesExtras[i].Valor);
                    RecalcularResumo();
                }
            };

            var linha = new Grid
            {
                ColumnSpacing = 6,
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(ehUltima ? GridLength.Auto : new GridLength(105)),
                    new ColumnDefinition(GridLength.Auto)
                }
            };
            linha.Add(Caixa(picker), 0, 0);

            if (ehUltima)
            {
                linha.Add(new Label
                {
                    Text = "Restante",
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = TemaNexus.Prim,
                    VerticalOptions = LayoutOptions.Center,
                    Padding = new Thickness(4, 0)
                }, 1, 0);
            }
            else
            {
                var entryVal = CriarEntry(atual.Valor > 0 ? atual.Valor.ToString("0.00", DadosLocais.CulturaBr) : "", "R$", Keyboard.Numeric);
                entryVal.TextChanged += (_, _) =>
                {
                    _partesExtras[i] = (_partesExtras[i].Forma, LerDecimal(entryVal.Text));
                    RecalcularResumo();
                };
                linha.Add(Caixa(entryVal), 1, 0);
            }

            if (_partesExtras.Count > 1)
            {
                var btnRem = new Button
                {
                    Text = "×",
                    WidthRequest = 34,
                    HeightRequest = 44,
                    Padding = 0,
                    CornerRadius = 8,
                    BackgroundColor = TemaNexus.PerigoSuave,
                    TextColor = TemaNexus.Perigo
                };
                btnRem.Clicked += (_, _) =>
                {
                    _partesExtras.RemoveAt(i);
                    RenderizarPartesExtras();
                    RecalcularResumo();
                };
                linha.Add(btnRem, 2, 0);
            }

            _partesExtrasStack.Children.Add(linha);
        }
    }

    private async Task LerCodigoDeBarrasAsync()
    {
        var leitor = new LeitorPage();
        await Navigation.PushModalAsync(leitor);
        var codigo = await leitor.Resultado;
        await Navigation.PopModalAsync();
        if (string.IsNullOrWhiteSpace(codigo)) return;

        _entryBuscaProd.Text = codigo.Trim();
        if (_produtosFiltrados.Count == 0)
            await DisplayAlertAsync("Código não encontrado", $"Nenhum produto encontrado com \"{codigo.Trim()}\".", "OK");
    }

    private void FiltrarProdutos()
    {
        var termo = (_entryBuscaProd.Text ?? "").Trim();
        _produtosFiltrados = (termo.Length == 0
                ? DadosLocais.Produtos
                : DadosLocais.Produtos.Where(p =>
                    p.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) ||
                    p.Referencia.Contains(termo, StringComparison.OrdinalIgnoreCase) ||
                    p.CodigoBarras.Contains(termo, StringComparison.OrdinalIgnoreCase)))
            .Take(80)
            .ToList();

        _pickerProduto.ItemsSource = _produtosFiltrados
            .Select(p => $"{p.Nome} ({p.Referencia}) — {DadosLocais.FormatarMoeda(p.PrecoPara(_atacado))}")
            .ToList();
        _pickerProduto.SelectedIndex = _produtosFiltrados.Count > 0 ? 0 : -1;
        CarregarTamanhos();
    }

    private void CarregarTamanhos()
    {
        var i = _pickerProduto.SelectedIndex;
        if (i < 0 || i >= _produtosFiltrados.Count)
        {
            _borderTamanho.IsVisible = false;
            _pickerTamanho.ItemsSource = null;
            return;
        }
        var p = _produtosFiltrados[i];
        var tem = p.Grade.Keys.Any(k => k != "U");
        _borderTamanho.IsVisible = tem;
        if (tem)
        {
            _pickerTamanho.ItemsSource = p.Grade
                .Where(kv => kv.Key != "U")
                .Select(kv => $"{kv.Key} ({kv.Value} no estoque)")
                .ToList();
            _pickerTamanho.SelectedIndex = 0;
        }
    }

    private int EstoqueDisponivelRestante(ProdutoMobile prod, string tamanho)
    {
        if (prod.VenderSemBaixa) return int.MaxValue;
        var estoque = string.IsNullOrEmpty(tamanho) ? prod.EstoqueTotal : prod.Grade.GetValueOrDefault(tamanho);
        var jaNoCarrinho = _carrinho
            .Where(c => c.Produto.Id == prod.Id && c.Tamanho == tamanho)
            .Sum(c => c.Quantidade);
        return Math.Max(0, estoque - jaNoCarrinho);
    }

    private async Task AdicionarItemAoCarrinhoAsync()
    {
        var i = _pickerProduto.SelectedIndex;
        if (i < 0 || i >= _produtosFiltrados.Count)
        {
            await DisplayAlertAsync("Produto", "Escolha um produto para adicionar.", "OK");
            return;
        }
        if (!int.TryParse(_entryQtd.Text, out var qtd) || qtd <= 0)
        {
            await DisplayAlertAsync("Quantidade", "Digite uma quantidade maior que zero.", "OK");
            return;
        }

        var prod = _produtosFiltrados[i];
        var tamanho = "";
        if (_borderTamanho.IsVisible && _pickerTamanho.SelectedItem is string t)
        {
            var idx = t.IndexOf(" (", StringComparison.Ordinal);
            tamanho = idx > 0 ? t[..idx] : t;
        }

        // Regra 14.5.7: recusa sem estoque suficiente (exceto VenderSemBaixa), igual ao PC!
        var restante = EstoqueDisponivelRestante(prod, tamanho);
        if (!prod.VenderSemBaixa && qtd > restante)
        {
            await DisplayAlertAsync("Sem estoque suficiente",
                $"Restam apenas {restante} unidade(s) disponíveis desse produto{(tamanho.Length > 0 ? $" no tamanho {tamanho}" : "")}.",
                "OK");
            return;
        }

        var preco = prod.PrecoPara(_atacado);
        var existenteIdx = _carrinho.FindIndex(c => c.Produto.Id == prod.Id && c.Tamanho == tamanho && c.PrecoUnitario == preco && !c.TotalEditado.HasValue);
        if (existenteIdx >= 0)
            _carrinho[existenteIdx] = _carrinho[existenteIdx] with { Quantidade = _carrinho[existenteIdx].Quantidade + qtd };
        else
            _carrinho.Add(new ItemCarrinho(prod, tamanho, qtd, preco));

        _entryQtd.Text = "1";
        RenderizarCarrinho();
        RecalcularResumo();
        SalvarRascunhoAtual();
    }

    private async Task EditarPrecoItemAsync(int idx)
    {
        if (idx < 0 || idx >= _carrinho.Count) return;
        var item = _carrinho[idx];
        var modo = await DisplayActionSheetAsync($"Alterar preço · {item.NomeExibicao}", "Cancelar", null,
            "Alterar preço unitário (R$)",
            "Alterar total da linha (R$)");
        if (string.IsNullOrEmpty(modo) || modo == "Cancelar") return;

        var inicial = modo.Contains("unitário")
            ? item.PrecoUnitario.ToString("0.00", DadosLocais.CulturaBr)
            : item.Subtotal.ToString("0.00", DadosLocais.CulturaBr);
        var txt = await DisplayPromptAsync(modo, "Digite o novo valor:", "Aplicar", "Cancelar", initialValue: inicial, keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(txt)) return;

        var val = LerDecimal(txt);
        if (val <= 0m) { await DisplayAlertAsync("Preço inválido", "Informe um valor maior que zero.", "OK"); return; }

        _carrinho[idx] = modo.Contains("unitário")
            ? item with { PrecoUnitario = Math.Round(val, 2, MidpointRounding.AwayFromZero), TotalEditado = null }
            : item with { TotalEditado = Math.Round(val, 2, MidpointRounding.AwayFromZero) };

        RenderizarCarrinho();
        RecalcularResumo();
        SalvarRascunhoAtual();
    }

    private void RenderizarCarrinho()
    {
        _carrinhoStack.Children.Clear();
        if (_carrinho.Count == 0)
        {
            _carrinhoStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(12, 14),
                Content = new Label { Text = "Carrinho vazio. Escolha um produto acima e toque em Adicionar.", FontSize = 12.5, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center }
            });
            return;
        }

        for (int idx = 0; idx < _carrinho.Count; idx++)
        {
            var i = idx;
            var it = _carrinho[i];

            var btnMenos = new Button { Text = "−", WidthRequest = 32, HeightRequest = 32, Padding = 0, CornerRadius = 6, BackgroundColor = TemaNexus.Cab, TextColor = TemaNexus.Texto };
            btnMenos.Clicked += (_, _) =>
            {
                if (_carrinho[i].Quantidade <= 1) _carrinho.RemoveAt(i);
                else _carrinho[i] = _carrinho[i] with { Quantidade = _carrinho[i].Quantidade - 1 };
                RenderizarCarrinho();
                RecalcularResumo();
            };

            var btnMais = new Button { Text = "+", WidthRequest = 32, HeightRequest = 32, Padding = 0, CornerRadius = 6, BackgroundColor = TemaNexus.Cab, TextColor = TemaNexus.Texto };
            btnMais.Clicked += async (_, _) =>
            {
                var itemAtual = _carrinho[i];
                if (!itemAtual.Produto.VenderSemBaixa && EstoqueDisponivelRestante(itemAtual.Produto, itemAtual.Tamanho) < 1)
                {
                    await DisplayAlertAsync("Estoque", "Não há mais unidades disponíveis desse tamanho.", "OK");
                    return;
                }
                _carrinho[i] = itemAtual with { Quantidade = itemAtual.Quantidade + 1 };
                RenderizarCarrinho();
                RecalcularResumo();
            };

            var btnPreco = new Button { Text = "R$", WidthRequest = 34, HeightRequest = 32, Padding = 0, CornerRadius = 6, FontSize = 11.5, FontAttributes = FontAttributes.Bold, BackgroundColor = TemaNexus.SelSuave, TextColor = TemaNexus.Prim };
            btnPreco.Clicked += async (_, _) => await EditarPrecoItemAsync(i);

            var btnRemover = new Button { Text = "×", WidthRequest = 32, HeightRequest = 32, Padding = 0, CornerRadius = 6, BackgroundColor = TemaNexus.PerigoSuave, TextColor = TemaNexus.Perigo };
            btnRemover.Clicked += (_, _) =>
            {
                _carrinho.RemoveAt(i);
                RenderizarCarrinho();
                RecalcularResumo();
                SalvarRascunhoAtual();
            };

            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 8
            };
            var descPreco = it.TotalEditado.HasValue
                ? $"{it.Quantidade} un. · Total editado = {DadosLocais.FormatarMoeda(it.Subtotal)}"
                : $"{it.Quantidade} × {DadosLocais.FormatarMoeda(it.PrecoUnitario)} = {DadosLocais.FormatarMoeda(it.Subtotal)}";
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = it.NomeExibicao, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = descPreco, FontSize = 12, TextColor = it.TotalEditado.HasValue ? TemaNexus.Prim : TemaNexus.Suave }
                }
            }, 0, 0);
            row.Add(new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { btnPreco, btnMenos, btnMais, btnRemover } }, 1, 0);

            _carrinhoStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(12, 9),
                Content = row
            });
        }
    }

    private static decimal LerDecimal(string? txt)
    {
        if (string.IsNullOrWhiteSpace(txt)) return 0m;
        var limpo = txt.Trim().Replace("R$", "").Replace("%", "").Replace(" ", "");
        if (decimal.TryParse(limpo, NumberStyles.Any, DadosLocais.CulturaBr, out var br)) return br;
        if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out var inv)) return inv;
        return 0m;
    }

    private ResumoCalculoVenda CalcularAtual()
    {
        var desc = LerDecimal(_entryDesconto.Text);
        var recebido = LerDecimal(_entryRecebido.Text);

        if (!_dividido)
            return CalculadoraVenda.CalcularUnica(_carrinho, desc, _descontoPercentual, _forma1, _parcelasCredito, recebido, _parcelasPrazo, _clienteSelecionado);

        var subtotal = _carrinho.Sum(i => i.Subtotal);
        var descVal = CalculadoraVenda.CalcularDesconto(subtotal, desc, _descontoPercentual);
        var baseVal = Math.Max(0m, subtotal - descVal);

        var v1 = LerDecimal(_entryValorParte1.Text);
        var partes = new List<PartePagamento>
        {
            new(_forma1, v1, _forma1 == "Cartão crédito" ? _parcelasCredito : _forma1 == "A prazo" ? _parcelasPrazo : 1, _forma1 == "Dinheiro" ? recebido : 0m)
        };

        decimal acumulado = v1;
        for (int i = 0; i < _partesExtras.Count; i++)
        {
            var (forma, val) = _partesExtras[i];
            var ehUltima = i == _partesExtras.Count - 1;
            var valorParte = ehUltima
                ? Math.Max(0m, Math.Round(baseVal - acumulado, 2, MidpointRounding.AwayFromZero))
                : val;
            acumulado += valorParte;
            partes.Add(new PartePagamento(
                forma,
                valorParte,
                forma == "Cartão crédito" ? _parcelasCredito : forma == "A prazo" ? _parcelasPrazo : 1,
                forma == "Dinheiro" ? recebido : 0m));
        }

        return CalculadoraVenda.CalcularDividida(_carrinho, desc, _descontoPercentual, partes, _clienteSelecionado);
    }

    private void RecalcularResumo()
    {
        var formasAtivas = _dividido ? _partesExtras.Select(p => p.Forma).Append(_forma1).ToList() : [_forma1];
        var usaCredito = formasAtivas.Contains("Cartão crédito");
        var usaDinheiro = formasAtivas.Contains("Dinheiro");
        var usaPrazo = formasAtivas.Contains("A prazo");

        _blocoCredito.IsVisible = usaCredito;
        _blocoDinheiro.IsVisible = usaDinheiro;
        _blocoPrazo.IsVisible = usaPrazo;

        var calc = CalcularAtual();

        if (usaPrazo)
        {
            if (_clienteSelecionado is null)
            {
                _lblInfoPrazo.TextColor = TemaNexus.Aviso;
                _lblInfoPrazo.Text = "Escolha ou cadastre um cliente acima para vender a prazo.";
            }
            else if (_clienteSelecionado.LimiteCredito > 0m)
            {
                var disp = Math.Max(0m, _clienteSelecionado.LimiteCredito - _clienteSelecionado.SaldoDevedor);
                _lblInfoPrazo.TextColor = TemaNexus.Suave;
                _lblInfoPrazo.Text = $"Cliente: {_clienteSelecionado.Nome} · Limite disponível: {DadosLocais.FormatarMoeda(disp)}";
            }
            else
            {
                _lblInfoPrazo.TextColor = TemaNexus.Ok;
                _lblInfoPrazo.Text = $"Cliente: {_clienteSelecionado.Nome} · Sem limite travado";
            }
        }

        if (usaDinheiro)
        {
            _lblTroco.TextColor = calc.ErroValidacao is not null && _entryRecebido.Text?.Length > 0 ? TemaNexus.Perigo : TemaNexus.Ok;
            _lblTroco.Text = calc.Troco > 0m ? $"Troco: {DadosLocais.FormatarMoeda(calc.Troco)}" : "Troco: R$ 0,00";
        }

        var linhas = new List<string> { $"Subtotal: {DadosLocais.FormatarMoeda(calc.Subtotal)}" };
        if (calc.Desconto > 0m) linhas.Add($"Desconto: - {DadosLocais.FormatarMoeda(calc.Desconto)}");
        if (calc.Acrescimo > 0m) linhas.Add($"Acréscimo crédito ({calc.Parcelas}x · {calc.TaxaPercentual:0}%): + {DadosLocais.FormatarMoeda(calc.Acrescimo)}");
        if (calc.EhDividida)
            linhas.Add("Partes: " + string.Join(" + ", calc.Partes.Select(p => $"{p.Forma} {DadosLocais.FormatarMoeda(p.ValorBase)}")));
        linhas.Add($"TOTAL A COBRAR: {DadosLocais.FormatarMoeda(calc.Total)}");
        if (calc.Troco > 0m) linhas.Add($"Troco: {DadosLocais.FormatarMoeda(calc.Troco)}");
        _lblResumoValores.Text = string.Join("\n", linhas);
    }

    /// <summary>O que identifica a venda que vai para a loja (itens, valores, forma e cliente).</summary>
    private string AssinaturaDoPedido(ResumoCalculoVenda calc) => string.Join("|",
        string.Join(";", _carrinho.Select(i => $"{i.Produto.Id}:{i.Tamanho}:{i.Quantidade}:{i.Subtotal}")),
        calc.Total, calc.FormaPrincipal, calc.Parcelas,
        string.Join(";", calc.Partes.Select(p => $"{p.Forma}:{p.ValorBase}:{p.Parcelas}")),
        _clienteSelecionado?.Id ?? _entryCliente.Text ?? "", _atacado);

    private async Task FinalizarVendaAsync()
    {
        // Usa a versão mais nova de cada produto (estoque e versão do Firebase) e confere o estoque de novo antes de enviar.
        for (var i = 0; i < _carrinho.Count; i++)
        {
            var item = _carrinho[i];
            if (DadosLocais.Produtos.FirstOrDefault(p => p.Id == item.Produto.Id) is { } atual && !ReferenceEquals(atual, item.Produto))
                _carrinho[i] = item with { Produto = atual };
        }
        foreach (var grupo in _carrinho.Where(i => !i.Produto.VenderSemBaixa).GroupBy(i => (i.Produto.Id, i.Tamanho)))
        {
            var prod = grupo.First().Produto;
            var tam = grupo.Key.Tamanho;
            var noEstoque = string.IsNullOrEmpty(tam) ? prod.EstoqueTotal : prod.Grade.GetValueOrDefault(tam); // mesma conta de EstoqueDisponivelRestante
            var noCarrinho = grupo.Sum(i => i.Quantidade);
            if (noCarrinho > noEstoque)
            {
                await DisplayAlertAsync("Sem estoque suficiente",
                    $"{prod.Nome}{(string.IsNullOrEmpty(tam) || tam == "U" ? "" : " · " + tam)}: no carrinho {noCarrinho}, no estoque agora {noEstoque}. Ajuste o carrinho.", "OK");
                return;
            }
        }

        var calc = CalcularAtual();
        if (!string.IsNullOrEmpty(calc.ErroValidacao))
        {
            await DisplayAlertAsync("Confira a venda", calc.ErroValidacao, "OK");
            return;
        }

        // Mesmo Guid só com o mesmo conteúdo: se a venda mudou depois de uma tentativa que com certeza não entrou, vira outra venda;
        // se a tentativa anterior PODE ter entrado (internet caiu no meio), não deixa mandar outra coisa com o mesmo número.
        var assinatura = AssinaturaDoPedido(calc);
        if (_assinaturaTentada is not null && assinatura != _assinaturaTentada)
        {
            if (_tentativaIncerta)
            {
                await DisplayAlertAsync("Confira antes",
                    "A tentativa anterior pode ter entrado na loja (a internet caiu no meio). Volte a venda como estava e toque em Finalizar, " +
                    "ou feche esta tela e confira em Vendas antes de fazer de novo.", "OK");
                return;
            }
            _vendaGuid = Guid.NewGuid();
            _pixConfirmadoPara = null;
        }

        // Se envolver Pix, abre a tela de QR Code do Pix antes de gravar no Firebase (uma vez por venda: no reenvio não cobra de novo).
        var partePix = calc.Partes.FirstOrDefault(p => p.Forma == "Pix");
        if (partePix is not null && _pixConfirmadoPara != assinatura)
        {
            var chave = AjustesApp.ChavePix;
            if (string.IsNullOrWhiteSpace(chave))
            {
                await DisplayAlertAsync("Chave Pix", "Cadastre a chave Pix da loja na aba Ajustes antes de receber por Pix.", "OK");
                return;
            }
            var qrPage = new PixQrPage(partePix.ValorBase, chave, DadosLocais.NomeLoja, AjustesApp.CidadeLoja);
            await Navigation.PushModalAsync(qrPage);
            var recebeu = await qrPage.Confirmado;
            await Navigation.PopModalAsync();
            if (!recebeu) return; // Só grava no Firebase após confirmação manual "Recebi o Pix"!
            _pixConfirmadoPara = assinatura;
        }

        _btnFinalizar.IsEnabled = false;
        _btnFinalizar.Text = "Enviando para a loja…";

        var agora = DateTime.Now;
        var pedido = new EnviadorDeVenda.PedidoEnvioVenda(
            _vendaGuid,
            _entryCliente.Text ?? "",
            _clienteSelecionado,
            [.. _carrinho],
            calc,
            _atacado,
            agora,
            ConferirEstoque: true);

        _assinaturaTentada = assinatura;
        var envio = await EnviadorDeVenda.EnviarAsync(pedido);
        _tentativaIncerta = !envio.Sucesso && envio.Incerto;
        if (!envio.Sucesso && envio.EstoqueMudou)
        {
            // Nada foi gravado: atualiza os produtos e deixa o vendedor conferir (não oferece a fila: na fila iria sem conferir).
            _btnFinalizar.IsEnabled = true;
            _btnFinalizar.Text = "Finalizar venda";
            _ = LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);
            await DisplayAlertAsync("Estoque mudou", envio.Mensagem, "OK");
            return;
        }
        if (!envio.Sucesso)
        {
            _btnFinalizar.IsEnabled = true;
            _btnFinalizar.Text = "Finalizar venda";
            var salvarFila = await DisplayAlertAsync(
                "Venda não enviada",
                envio.Mensagem + "\n\nDeseja guardar esta venda na fila offline para reenviar assim que a internet voltar? (Nunca duplica!)",
                "Guardar na fila",
                "Ficar aqui");
            if (salvarFila)
            {
                FilaVendasOffline.GuardarPendente(pedido, envio.Mensagem);
                FilaVendasOffline.LimparRascunho();
                _tcs.TrySetResult(null);
            }
            return;
        }

        FilaVendasOffline.RemoverPendente(_vendaGuid);
        FilaVendasOffline.LimparRascunho();

        if (!string.IsNullOrEmpty(envio.DocId))
            LeitorErpFirebase.MarcarVendaPropria(envio.DocId);
        // Estoque e versão dos produtos mudaram com esta venda: busca já, para a próxima venda conferir com o valor novo.
        _ = LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);

        var formaRotulo = calc.EhDividida
            ? "Dividido: " + string.Join(" + ", calc.Partes.Select(p => p.Forma))
            : calc.FormaPrincipal;

        var itensVenda = _carrinho.Select(c => new ItemVendaMobile(c.NomeExibicao, c.Quantidade,
            c.TotalEditado.HasValue ? Math.Round(c.Subtotal / c.Quantidade, 2) : c.PrecoUnitario,
            c.TotalEditado.HasValue ? c.Subtotal : null, c.Produto.Id, c.Tamanho)).ToList();
        var venda = DadosLocais.RegistrarVendaCompleta(
            _clienteSelecionado?.Nome ?? _entryCliente.Text ?? "Consumidor Final",
            itensVenda,
            formaRotulo,
            calc.Desconto,
            calc.Acrescimo,
            calc.Parcelas,
            _clienteSelecionado?.Telefone,
            agora,
            envio.DocId);

        _btnFinalizar.BackgroundColor = TemaNexus.Ok;
        _btnFinalizar.Text = "✓ Venda enviada para a loja!";
        await TemaNexus.AnimarToqueAsync(_btnFinalizar);
        await Task.Delay(200);
        _tcs.TrySetResult(venda);
    }

    private void AtualizarBotoesDesconto()
    {
        AtualizarToggle(_btnDescReais, !_descontoPercentual);
        AtualizarToggle(_btnDescPct, _descontoPercentual);
    }

    private void AtualizarBotoesForma()
    {
        for (int i = 0; i < _formaBtns.Count; i++)
            AtualizarToggle(_formaBtns[i], FormasUnicas[i] == _forma1);
    }

    private void AtualizarBotoesParcelas()
    {
        for (int i = 0; i < _parcelasBtns.Count; i++)
            AtualizarToggle(_parcelasBtns[i], i + 1 == _parcelasCredito);
    }

    private static Button CriarBotaoToggle(string texto, bool ativo)
    {
        var b = new Button
        {
            Text = texto,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40,
            Padding = new Thickness(6, 0)
        };
        AtualizarToggle(b, ativo);
        return b;
    }

    private static void AtualizarToggle(Button b, bool ativo)
    {
        b.BackgroundColor = ativo ? TemaNexus.Sel : TemaNexus.Painel;
        b.TextColor = ativo ? TemaNexus.Prim : TemaNexus.Suave;
        b.BorderColor = ativo ? TemaNexus.Prim : TemaNexus.BordaCampo;
    }

    private static Label Rotulo(string txt) => new() { Text = txt, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave };

    private static Entry CriarEntry(string texto, string placeholder, Keyboard? kb = null) => new()
    {
        Text = texto,
        Placeholder = placeholder,
        Keyboard = kb ?? Keyboard.Default,
        BackgroundColor = TemaNexus.Painel,
        TextColor = TemaNexus.Texto,
        PlaceholderColor = TemaNexus.Leve,
        HeightRequest = 44
    };

    private static Border Caixa(View inner) => new()
    {
        BackgroundColor = TemaNexus.Painel,
        Stroke = TemaNexus.BordaCampo,
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        Padding = new Thickness(10, 0),
        Content = inner
    };

    protected override bool OnBackButtonPressed()
    {
        _tcs.TrySetResult(null);
        return base.OnBackButtonPressed();
    }
}
