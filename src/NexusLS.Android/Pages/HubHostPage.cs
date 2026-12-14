using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;
using NexusLS.Android.Views;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela hospedeira principal do Nexus Mobile (Família Nexus Hub).
/// - Barra inferior FIXA e estável com 5 abas (Início · Vendas · Estoque · Docs · Ajustes)
/// - Bloqueio nativo por digital (BiometricPrompt) ao abrir e ao voltar do segundo plano
/// - Atualização inteligente: só redesenha a aba ativa quando há mudança real (zero travamento)
/// </summary>
public sealed class HubHostPage : ContentPage
{
    private readonly InicioView _inicioView;
    private readonly VendasView _vendasView;
    private readonly EstoqueView _estoqueView;
    private readonly DocsView _docsView;
    private readonly AjustesView _ajustesView;

    private readonly List<(Border Caixa, Microsoft.Maui.Controls.Shapes.Path Icone, Label Rotulo)> _tabItens = [];
    private readonly BoxView _pontoUpdateAba;
    private readonly Border _toast;
    private readonly Label _toastTexto;
    private readonly Label _lblSync;
    private readonly BoxView _syncDot;
    private readonly Border _btnSyncTopo;
    private readonly Microsoft.Maui.Controls.Shapes.Path _icoSyncTopo;
    private readonly BoxView _syncBarraFina;
    private readonly Button _btnFirebase;
    private readonly Grid _telaBloqueio;
    private readonly Label _lblErroDigital;
    private readonly IDispatcherTimer _timerSync;

    private string _abaAtual = "inicio";
    private readonly HashSet<string> _abasSujas = [];
    private bool _verificouAtualizacao;
    private bool _atualizando;
    private bool _sincronizandoVisual;
    private VersaoNova? _versaoDisponivel;
    private bool _travaInicialFeita;
    private bool _mostrouFalhaAnterior;
    private bool _bloqueado;
    private bool _autenticando;
    private CancellationTokenSource? _toastCts;

    private static readonly (string Chave, string Titulo, string Icone)[] Abas =
    [
        ("inicio", "Início", IconesNexus.Inicio),
        ("vendas", "Vendas", IconesNexus.Sacola),
        ("estoque", "Estoque", IconesNexus.Caixa),
        ("docs", "Docs", IconesNexus.Documento),
        ("ajustes", "Ajustes", IconesNexus.Engrenagem)
    ];

    public HubHostPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

        // Topo limpo estilo Nexus Hub
        var logo = new Border
        {
            WidthRequest = 36,
            HeightRequest = 36,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Content = new Label
            {
                Text = "N",
                FontSize = 18,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };

        _lblSync = new Label { Text = "Desconectado · toque em Firebase", FontSize = 11.5, TextColor = TemaNexus.Leve, LineBreakMode = LineBreakMode.TailTruncation };
        _syncDot = new BoxView { WidthRequest = 7, HeightRequest = 7, CornerRadius = 4, Color = TemaNexus.Aviso, VerticalOptions = LayoutOptions.Center };

        _btnFirebase = new Button
        {
            Text = NuvemDaLoja.Entrou ? "ERP ✓" : "Firebase",
            BackgroundColor = NuvemDaLoja.Entrou ? TemaNexus.OkSuave : TemaNexus.Sel,
            TextColor = NuvemDaLoja.Entrou ? TemaNexus.Ok : TemaNexus.Prim,
            BorderColor = NuvemDaLoja.Entrou ? TemaNexus.Ok : TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 34,
            Padding = new Thickness(11, 0),
            VerticalOptions = LayoutOptions.Center
        };
        _btnFirebase.Clicked += async (_, _) => await AbrirConectarErpAsync();

        _icoSyncTopo = IconesNexus.Criar(IconesNexus.Sincronizar, TemaNexus.Suave, 17, 2.0);
        _btnSyncTopo = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            VerticalOptions = LayoutOptions.Center,
            Content = _icoSyncTopo
        };
        var tapSyncTopo = new TapGestureRecognizer();
        tapSyncTopo.Tapped += async (_, _) => await SincronizarManualAsync();
        _btnSyncTopo.GestureRecognizers.Add(tapSyncTopo);

        _syncBarraFina = new BoxView
        {
            HeightRequest = 2.5,
            Color = TemaNexus.Prim,
            IsVisible = false,
            HorizontalOptions = LayoutOptions.Start,
            WidthRequest = 110
        };

        var topoGrid = new Grid
        {
            Padding = new Thickness(16, 10),
            BackgroundColor = TemaNexus.Painel,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8
        };
        topoGrid.Add(logo, 0, 0);
        topoGrid.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 1,
            Children =
            {
                new Label { Text = "Nexus Mobile", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center, Children = { _syncDot, _lblSync } }
            }
        }, 1, 0);
        topoGrid.Add(_btnSyncTopo, 2, 0);
        topoGrid.Add(_btnFirebase, 3, 0);

        // 5 telas principais (Estoque e Vendas 100% virtualizadas!)
        _inicioView = new InicioView(_ => { }, IrParaAba, AbrirNovaVenda, AbrirDetalhesVendaAsync, () => _ = AbrirTelaAtualizacaoAsync());
        _vendasView = new VendasView(AbrirNovaVenda, AbrirDetalhesVendaAsync) { IsVisible = false };
        _estoqueView = new EstoqueView(
            AbrirDetalhesProdutoAsync,
            LerCodigoBarrasParaEstoqueAsync,
            () => _ = Navigation.PushModalAsync(new ContagemEstoquePage())) { IsVisible = false };
        _docsView = new DocsView(EnviarRelatorioAsync, MostrarToast) { IsVisible = false };
        _ajustesView = new AjustesView(
            AbrirConectarErpAsync,
            SincronizarManualAsync,
            BloquearEPedirDigital,
            AbrirTelaAtualizacaoAsync,
            (titulo, msg, valorAtual) => DisplayPromptAsync(titulo, msg, "Salvar", "Cancelar", initialValue: valorAtual)) { IsVisible = false };

        var conteudoHost = new Grid
        {
            Children = { _inicioView, _vendasView, _estoqueView, _docsView, _ajustesView }
        };

        // Barra inferior FIXA e ESTÁVEL com ícones vetoriais Nexus (Row 3 do Grid raiz)
        var tabGrid = new Grid
        {
            BackgroundColor = TemaNexus.Painel,
            Padding = new Thickness(6, 5, 6, 8),
            ColumnSpacing = 4,
            HeightRequest = 62,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            }
        };

        _pontoUpdateAba = new BoxView
        {
            IsVisible = false,
            WidthRequest = 8,
            HeightRequest = 8,
            CornerRadius = 4,
            Color = TemaNexus.Prim,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 0, -3, 0)
        };

        for (int i = 0; i < Abas.Length; i++)
        {
            var chave = Abas[i].Chave;
            var ativo = i == 0;
            var cor = ativo ? TemaNexus.Prim : TemaNexus.Leve;
            var ico = IconesNexus.Criar(Abas[i].Icone, cor, 19, 1.9);
            var lbl = new Label
            {
                Text = Abas[i].Titulo,
                FontSize = 10.5,
                FontAttributes = FontAttributes.Bold,
                TextColor = cor,
                HorizontalTextAlignment = TextAlignment.Center
            };

            View icoHost = chave == "ajustes"
                ? new Grid { WidthRequest = 24, HeightRequest = 22, HorizontalOptions = LayoutOptions.Center, Children = { ico, _pontoUpdateAba } }
                : ico;

            var caixa = new Border
            {
                BackgroundColor = ativo ? TemaNexus.SelSuave : Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(2, 5),
                Content = new VerticalStackLayout
                {
                    Spacing = 3,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { icoHost, lbl }
                }
            };
            var tapAba = new TapGestureRecognizer();
            tapAba.Tapped += (_, _) => IrParaAba(chave, null);
            caixa.GestureRecognizers.Add(tapAba);

            _tabItens.Add((caixa, ico, lbl));
            tabGrid.Add(caixa, i, 0);
        }

        // Toast
        _toastTexto = new Label { TextColor = Colors.White, FontSize = 13, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        _toast = new Border
        {
            IsVisible = false,
            Opacity = 0,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 10),
            Margin = new Thickness(16, 0, 16, 14),
            VerticalOptions = LayoutOptions.End,
            Content = new HorizontalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Label { Text = "✓", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#4ADE80"), VerticalOptions = LayoutOptions.Center },
                    _toastTexto
                }
            }
        };

        // Overlay de Bloqueio por Digital
        _lblErroDigital = new Label { FontSize = 12.5, TextColor = Color.FromArgb("#FCA5A5"), HorizontalTextAlignment = TextAlignment.Center };
        var btnDesbloquear = new Button
        {
            Text = "Desbloquear com digital",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48,
            Padding = new Thickness(24, 0)
        };
        btnDesbloquear.Clicked += async (_, _) => await TentarDesbloquearAsync();

        _telaBloqueio = new Grid
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.Navy,
            Children =
            {
                new VerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.Center,
                    Padding = 28,
                    Spacing = 14,
                    Children =
                    {
                        new Border
                        {
                            WidthRequest = 72, HeightRequest = 72,
                            HorizontalOptions = LayoutOptions.Center,
                            BackgroundColor = Color.FromArgb("#16233A"),
                            Stroke = Color.FromArgb("#2A3B58"),
                            StrokeThickness = 1,
                            StrokeShape = new RoundRectangle { CornerRadius = 18 },
                            Content = new Label { Text = "N", FontSize = 36, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
                        },
                        new Label { Text = "Nexus Mobile bloqueado", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center },
                        new Label { Text = "Confirme sua digital para acessar os dados da loja.", FontSize = 13, TextColor = Color.FromArgb("#94A3B8"), HorizontalTextAlignment = TextAlignment.Center },
                        btnDesbloquear,
                        _lblErroDigital
                    }
                }
            }
        };

        var appGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(3),
                new RowDefinition(GridLength.Star),
                new RowDefinition(1),
                new RowDefinition(GridLength.Auto)
            }
        };
        appGrid.Add(topoGrid, 0, 0);
        appGrid.Add(new Grid { Children = { new BoxView { HeightRequest = 1, Color = TemaNexus.Borda, VerticalOptions = LayoutOptions.End }, _syncBarraFina } }, 0, 1);
        appGrid.Add(new Grid { Children = { conteudoHost, _toast } }, 0, 2);
        appGrid.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda }, 0, 3);
        appGrid.Add(tabGrid, 0, 4);

        Content = new Grid { Children = { appGrid, _telaBloqueio } };

        // Só marca abas como sujas e redesenha SOMENTE a aba ativa (performance 120 fps!)
        DadosLocais.DadosAlterados += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            foreach (var (chave, _, _) in Abas) _abasSujas.Add(chave);
            AtualizarAbaAtivaSeNecessario();
            AtualizarCabecalhoSync();
        });

        _timerSync = Dispatcher.CreateTimer();
        _timerSync.Interval = TimeSpan.FromSeconds(60); // cada busca gasta leituras do Firebase
        _timerSync.Tick += async (_, _) => await SincronizarEmSegundoPlanoAsync();
        _timerSync.Start();
    }

    public void BloquearAoRetomar()
    {
        if (!AjustesApp.ExigirDigital || _autenticando) return;
        // Voltando da tela do instalador do Android (atualização): não pede a digital de novo.
        if (DateTime.UtcNow < InstaladorDeApk.IgnorarBloqueioAte) return;
        BloquearEPedirDigital();
    }

    private void BloquearEPedirDigital()
    {
        _bloqueado = true;
        _lblErroDigital.Text = "";
        _telaBloqueio.IsVisible = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(180), async () => await TentarDesbloquearAsync());
    }

    private async Task TentarDesbloquearAsync()
    {
        if (!_bloqueado || _autenticando) return;
        _autenticando = true;
        try
        {
            var (ok, msg) = await BiometriaAndroid.AutenticarAsync();
            if (ok)
            {
                _bloqueado = false;
                _telaBloqueio.IsVisible = false;
                _lblErroDigital.Text = "";
            }
            else
            {
                _lblErroDigital.Text = msg ?? "Toque no botão acima para tentar novamente.";
            }
        }
        finally
        {
            _autenticando = false;
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        AtualizarCabecalhoSync();

        if (App.PularTravaProximaAbertura)
        {
            App.PularTravaProximaAbertura = false;
            _travaInicialFeita = true;
        }
        else if (AjustesApp.ExigirDigital && !_bloqueado && !_travaInicialFeita)
        {
            _travaInicialFeita = true;
            BloquearEPedirDigital();
        }

        MostrarFalhaAnterior();

        if (NuvemDaLoja.Entrou)
            _ = SincronizarEmSegundoPlanoAsync();

#if !DEBUG
        _ = VerificarAtualizacaoAsync(manual: false);
#endif
    }

    private void AtualizarAbaAtivaSeNecessario()
    {
        if (!_abasSujas.Remove(_abaAtual)) return;
        switch (_abaAtual)
        {
            case "inicio": _inicioView.Atualizar(animarNumero: false); break;
            case "vendas": _vendasView.Atualizar(); break;
            case "estoque": _estoqueView.Atualizar(); break;
            case "docs": _docsView.Atualizar(); break;
            case "ajustes": _ajustesView.Atualizar(); break;
        }
    }

    private void IrParaAba(string chave, string? filtroEstoque)
    {
        var idx = Array.FindIndex(Abas, a => a.Chave == chave);
        if (idx < 0) return;

        _abaAtual = chave;
        _inicioView.IsVisible = chave == "inicio";
        _vendasView.IsVisible = chave == "vendas";
        _estoqueView.IsVisible = chave == "estoque";
        _docsView.IsVisible = chave == "docs";
        _ajustesView.IsVisible = chave == "ajustes";

        for (int i = 0; i < _tabItens.Count; i++)
        {
            var ativo = i == idx;
            var cor = ativo ? TemaNexus.Prim : TemaNexus.Leve;
            var (caixa, ico, lbl) = _tabItens[i];
            caixa.BackgroundColor = ativo ? TemaNexus.SelSuave : Colors.Transparent;
            ico.Stroke = new SolidColorBrush(cor);
            lbl.TextColor = cor;
            if (ativo) _ = AnimarIconeAbaAsync(ico);
        }

        if (chave == "estoque" && !string.IsNullOrEmpty(filtroEstoque))
        {
            _abasSujas.Remove("estoque");
            _estoqueView.AplicarFiltro(filtroEstoque);
        }
        else
        {
            AtualizarAbaAtivaSeNecessario();
        }
    }

    private void AtualizarCabecalhoSync()
    {
        if (NuvemDaLoja.Entrou)
        {
            _syncDot.Color = TemaNexus.Ok;
            _btnFirebase.Text = "ERP ✓";
            _btnFirebase.BackgroundColor = TemaNexus.OkSuave;
            _btnFirebase.TextColor = TemaNexus.Ok;
            _btnFirebase.BorderColor = TemaNexus.Ok;
            var hora = DadosLocais.UltimaSincronizacao?.ToString("HH:mm") ?? "agora";
            _lblSync.Text = $"ERP PDV Life · atualizado {hora}";
        }
        else
        {
            _syncDot.Color = TemaNexus.Aviso;
            _btnFirebase.Text = "Firebase";
            _btnFirebase.BackgroundColor = TemaNexus.Sel;
            _btnFirebase.TextColor = TemaNexus.Prim;
            _btnFirebase.BorderColor = TemaNexus.Prim;
            _lblSync.Text = "Desconectado · toque em Firebase";
        }
    }

    private async Task AbrirConectarErpAsync()
    {
        var modal = new ConectarErpPage();
        await Navigation.PushModalAsync(modal);
        var conectou = await modal.Conectou;
        await Navigation.PopModalAsync();

        AtualizarCabecalhoSync();
        _ajustesView.Atualizar();
        if (conectou)
            MostrarToast("Conectado ao Firebase do ERP PDV Life!");
    }

    private static async Task AnimarIconeAbaAsync(View icone)
    {
        await icone.ScaleToAsync(1.16, 110, Easing.CubicOut);
        await icone.ScaleToAsync(1.0, 150, Easing.SpringOut);
    }

    private async Task<string?> LerCodigoBarrasParaEstoqueAsync()
    {
        var leitor = new LeitorPage();
        await Navigation.PushModalAsync(leitor);
        var codigo = await leitor.Resultado;
        await Navigation.PopModalAsync();
        return codigo;
    }

    private async Task AnimarSincronizacaoTopoAsync()
    {
        _syncBarraFina.IsVisible = true;
        _syncDot.Color = TemaNexus.Prim;
        while (_sincronizandoVisual)
        {
            var largura = Width > 0 ? Width : 380;
            _syncBarraFina.TranslationX = -110;
            await Task.WhenAll(
                _syncBarraFina.TranslateToAsync(largura + 20, 0, 720, Easing.CubicInOut),
                _icoSyncTopo.RelRotateToAsync(360, 720, Easing.Linear));
        }
        _icoSyncTopo.Rotation = 0;
        _syncBarraFina.IsVisible = false;
    }

    private async Task SincronizarManualAsync()
    {
        if (!NuvemDaLoja.Entrou) { await AbrirConectarErpAsync(); return; }
        if (_sincronizandoVisual) return;
        _sincronizandoVisual = true;
        _lblSync.Text = "Sincronizando com o Firebase...";
        _ = AnimarSincronizacaoTopoAsync();
        try
        {
            var (reenviadas, restantes) = await FilaVendasOffline.ReenviarPendentesAsync();
            var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);
            if (reenviadas > 0)
                MostrarToast($"{reenviadas} venda(s) offline enviada(s)!");
            else if (restantes > 0)
                MostrarToast($"{restantes} venda(s) na fila offline aguardando envio.");
            else
                MostrarToast(res.Sucesso ? res.Mensagem : $"Falha: {res.Mensagem}");
        }
        finally
        {
            _sincronizandoVisual = false;
            AtualizarCabecalhoSync();
        }
    }

    private async Task SincronizarEmSegundoPlanoAsync()
    {
        if (!NuvemDaLoja.Entrou) return;
        var (reenviadas, _) = await FilaVendasOffline.ReenviarPendentesAsync();
        if (reenviadas > 0)
            MostrarToast($"{reenviadas} venda(s) offline enviada(s) automaticamente!");
        var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: true);
        if (res.Sucesso && res.NovasVendas.Count > 0)
        {
            var ultima = res.NovasVendas[0];
            MostrarToast($"Nova venda: {DadosLocais.FormatarMoeda(ultima.Total)} ({ultima.FormaPagamento})");
        }
        AtualizarCabecalhoSync();
    }

    private async void AbrirNovaVenda()
    {
        var modal = new NovaVendaPage();
        await Navigation.PushModalAsync(modal);
        var venda = await modal.Resultado;
        await Navigation.PopModalAsync();

        if (venda is null) return;
        MostrarToast($"Venda #{venda.Id} registrada!");
        var acao = await DisplayActionSheetAsync(
            $"Venda #{venda.Id} · {DadosLocais.FormatarMoeda(venda.Total)}",
            "Fechar",
            null,
            "Enviar comprovante (PDF + mensagem)",
            "Comprovante de presente (sem preços)");

        if (acao == "Enviar comprovante (PDF + mensagem)")
            await EnviarComprovanteVendaAsync(venda);
        else if (acao == "Comprovante de presente (sem preços)")
            await EnviarComprovantePresenteAsync(venda);
    }

    private async Task AbrirDetalhesVendaAsync(VendaMobile venda)
    {
        var msg = DadosLocais.MensagemComprovante(venda);
        var acao = await DisplayActionSheetAsync(
            $"Venda #{venda.Id} · {DadosLocais.FormatarMoeda(venda.Total)}",
            "Fechar",
            null,
            "Enviar comprovante (PDF + mensagem)",
            "Comprovante de presente (sem preços)",
            "Ver mensagem do comprovante",
            "Cancelar venda");

        if (acao == "Enviar comprovante (PDF + mensagem)")
            await EnviarComprovanteVendaAsync(venda);
        else if (acao == "Comprovante de presente (sem preços)")
            await EnviarComprovantePresenteAsync(venda);
        else if (acao == "Ver mensagem do comprovante")
            await DisplayAlertAsync($"Mensagem · Venda #{venda.Id}", msg, "OK");
        else if (acao == "Cancelar venda")
            await CancelarVendaFluxoAsync(venda);
    }

    private async Task CancelarVendaFluxoAsync(VendaMobile venda)
    {
        var motivo = await DisplayPromptAsync(
            $"Cancelar venda #{venda.Id}",
            "Informe o motivo do cancelamento (mínimo 3 letras):",
            "Continuar",
            "Voltar",
            placeholder: "Ex.: Cliente desistiu / erro de lançamento");
        if (string.IsNullOrWhiteSpace(motivo)) return;
        if (motivo.Trim().Length < 3)
        {
            await DisplayAlertAsync("Motivo muito curto", "Digite pelo menos 3 letras no motivo.", "OK");
            return;
        }

        var devolver = await DisplayAlertAsync(
            "Devolver ao estoque?",
            $"Deseja devolver as peças da venda #{venda.Id} ({DadosLocais.FormatarMoeda(venda.Total)}) para o estoque da loja?",
            "Sim, devolver peças",
            "Não devolver");

        var res = await EnviadorDeVenda.CancelarVendaAsync(venda, motivo.Trim(), devolver);
        if (!res.Sucesso)
        {
            await DisplayAlertAsync("Não foi possível cancelar", res.Mensagem, "OK");
            return;
        }

        DadosLocais.RemoverVendaLocal(venda);
        MostrarToast($"Venda #{venda.Id} cancelada!");
    }

    private async Task EnviarComprovantePresenteAsync(VendaMobile venda)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharComprovantePresenteAsync(venda);
            MostrarToast($"Comprovante de presente #{venda.Id} pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    private async Task AbrirDetalhesProdutoAsync(ProdutoMobile p)
    {
        var acao = await DisplayActionSheetAsync(
            $"{p.Nome} · {DadosLocais.FormatarMoeda(p.PrecoVenda)}",
            "Fechar",
            null,
            "Ver ficha e grade de tamanhos",
            "Imprimir etiqueta 50×75 mm (com preço)",
            "Imprimir etiqueta 50×75 mm (sem preço)");

        if (acao == "Ver ficha e grade de tamanhos")
        {
            var grade = string.Join("\n", p.Grade.Select(kv => $"• Tamanho {kv.Key}: {kv.Value} un."));
            var texto = $"Referência: {p.Referencia}\n" +
                        $"Categoria: {p.Categoria}\n" +
                        $"Varejo: {DadosLocais.FormatarMoeda(p.PrecoVenda)}" +
                        (p.PrecoAtacado > 0 ? $" · Atacado: {DadosLocais.FormatarMoeda(p.PrecoAtacado)}" : "") +
                        $"\nCusto: {DadosLocais.FormatarMoeda(p.PrecoCusto)} · Margem: {p.MargemPercentual:0}%\n" +
                        $"Estoque total: {p.EstoqueTotal} un. (Mínimo: {p.EstoqueMinimo})\n" +
                        (string.IsNullOrWhiteSpace(p.CodigoBarras) ? "" : $"Cód. barras: {p.CodigoBarras}\n") +
                        $"\nGrade de tamanhos:\n{grade}";

            await DisplayAlertAsync(p.Nome, texto, "Fechar");
        }
        else if (acao is "Imprimir etiqueta 50×75 mm (com preço)" or "Imprimir etiqueta 50×75 mm (sem preço)")
        {
            var comPreco = acao.Contains("com preço");
            var tam = "ÚN";
            if (p.Grade.Count > 0)
            {
                var tams = p.Grade.Keys.ToArray();
                var esc = tams.Length == 1 ? tams[0] : await DisplayActionSheetAsync("Escolha o tamanho da etiqueta", "Cancelar", null, tams);
                if (string.IsNullOrEmpty(esc) || esc == "Cancelar") return;
                tam = esc;
            }
            var qtdTxt = await DisplayPromptAsync("Quantas etiquetas?", "Quantidade de cópias (1 a 30):", "Gerar PDF", "Cancelar", initialValue: "1", keyboard: Keyboard.Numeric);
            if (string.IsNullOrWhiteSpace(qtdTxt)) return;
            var copias = int.TryParse(qtdTxt.Trim(), out var n) ? Math.Clamp(n, 1, 30) : 1;
            try
            {
                await GeradorPdfAndroid.CompartilharEtiquetaAsync(p, tam, copias, comPreco);
                MostrarToast($"Etiqueta de {p.Nome} pronta!");
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Erro ao gerar etiqueta", ex.Message, "OK");
            }
        }
    }

    private async Task EnviarComprovanteVendaAsync(VendaMobile venda)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharComprovanteAsync(venda);
            MostrarToast($"PDF oficial #{venda.Id} pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    private async Task EnviarRelatorioAsync(RelatorioMobile relatorio)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharRelatorioAsync(relatorio);
            MostrarToast($"PDF \"{relatorio.Titulo}\" pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    /// <summary>Se o app fechou sozinho da última vez, mostra o que foi anotado (para o Lucas mandar para a gente).</summary>
    private async void MostrarFalhaAnterior()
    {
        if (_mostrouFalhaAnterior) return;
        _mostrouFalhaAnterior = true;
        var falha = RegistroDeFalhas.LerELimpar();
        if (falha is null) return;
        try
        {
            var resumo = falha.Length > 700 ? falha[..700] + "…" : falha;
            if (await DisplayAlertAsync("O app fechou sozinho da última vez", resumo, "Copiar", "Fechar"))
                await Clipboard.Default.SetTextAsync(falha);
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("falha anterior: " + erro.Message);
        }
    }

    private async Task AbrirTelaAtualizacaoAsync()
    {
        var modal = new AtualizacaoPage(_versaoDisponivel);
        await Navigation.PushModalAsync(modal, animated: false);
    }

    private async Task VerificarAtualizacaoAsync(bool manual)
    {
        if (manual)
        {
            await AbrirTelaAtualizacaoAsync();
            return;
        }

        if (_atualizando || _verificouAtualizacao) return;
        _verificouAtualizacao = true;
        _atualizando = true;
        InstaladorDeApk.Falhou -= AoFalharInstalacao;
        InstaladorDeApk.Falhou += AoFalharInstalacao;
        try
        {
            // Deixa o app abrir, sincronizar e desbloquear antes de checar em segundo plano.
            await Task.Delay(3000);
            while (_bloqueado || _autenticando) await Task.Delay(1000);

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var atual = NexusLS.Core.Atualizacao.VersaoPrograma.TryParse(AppInfo.Current.VersionString, out var v) ? v : default;
            var nova = await AtualizadorDoApp.VerificarAsync(http, atual);
            if (nova is null) return;

            _versaoDisponivel = nova;
            _inicioView.MostrarBannerAtualizacao(nova.Versao.ToString());
            _ajustesView.MarcarAtualizacaoDisponivel(nova.Versao.ToString());
            _pontoUpdateAba.IsVisible = true;
            await AbrirTelaAtualizacaoAsync();
        }
        catch (Exception erro)
        {
            RegistroDeFalhas.Gravar("Atualização", erro);
            System.Diagnostics.Debug.WriteLine("atualização: " + erro.Message);
        }
        finally
        {
            _atualizando = false;
        }
    }

    private async void AoFalharInstalacao(string mensagem)
    {
        try { await DisplayAlertAsync("Atualização", mensagem, "OK"); }
        catch (Exception erro) { System.Diagnostics.Debug.WriteLine("aviso de falha: " + erro.Message); }
    }

    private async void MostrarToast(string texto)
    {
        _toastCts?.Cancel();
        _toastCts = new CancellationTokenSource();
        var ct = _toastCts.Token;

        _toastTexto.Text = texto;
        _toast.IsVisible = true;
        await _toast.FadeToAsync(1, 160, Easing.CubicOut);

        try { await Task.Delay(2300, ct); } catch (TaskCanceledException) { return; }

        await _toast.FadeToAsync(0, 160, Easing.CubicOut);
        _toast.IsVisible = false;
    }
}
