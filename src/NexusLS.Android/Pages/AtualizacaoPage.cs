using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Core.Atualizacao;

namespace NexusLS.Android.Pages;

/// <summary>
/// Bottom Sheet modal animado de atualização do Nexus Mobile (idêntico ao protótipo web aprovado).
/// Mostra o logo com anel circular animado, "O que mudou nesta versão", progresso real em MB/%,
/// etapas (1. Baixar · 2. Conferir · 3. Instalar) e confirmação verde ao concluir.
/// </summary>
public sealed class AtualizacaoPage : ContentPage
{
    private sealed class AnelAtualizacaoDrawable : IDrawable
    {
        public float Progresso { get; set; }
        public float AnguloGiro { get; set; }
        public bool ModoBuscando { get; set; } = true;
        public bool Concluido { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var cx = dirtyRect.Center.X;
            var cy = dirtyRect.Center.Y;
            var raio = Math.Min(dirtyRect.Width, dirtyRect.Height) / 2f - 5f;
            var rect = new RectF(cx - raio, cy - raio, raio * 2, raio * 2);

            canvas.StrokeSize = 5f;
            canvas.StrokeLineCap = LineCap.Round;

            canvas.StrokeColor = TemaNexus.Borda;
            canvas.DrawEllipse(rect);

            if (Concluido)
            {
                canvas.StrokeColor = TemaNexus.Ok;
                canvas.DrawEllipse(rect);
                return;
            }

            canvas.StrokeColor = TemaNexus.Prim;
            if (ModoBuscando)
            {
                var inicio = AnguloGiro;
                var fim = inicio - 95f;
                canvas.DrawArc(rect.X, rect.Y, rect.Width, rect.Height, inicio, fim, clockwise: true, closed: false);
            }
            else if (Progresso > 0.005f)
            {
                var varredura = Math.Clamp(Progresso, 0f, 1f) * 359.5f;
                canvas.DrawArc(rect.X, rect.Y, rect.Width, rect.Height, 90f, 90f - varredura, clockwise: true, closed: false);
            }
        }
    }

    private readonly AnelAtualizacaoDrawable _anel = new();
    private readonly GraphicsView _anelView;
    private readonly Border _sheet;
    private readonly Border _logoCentro;
    private readonly Label _lblLogoCentro;
    private readonly Border _badgeVersao;
    private readonly Label _lblBadgeVersao;
    private readonly Label _lblTitulo;
    private readonly Label _lblDesc;

    private readonly Border _boxNovidades;
    private readonly VerticalStackLayout _listaNovidades;

    private readonly VerticalStackLayout _boxProgresso;
    private readonly ProgressBar _barraProgresso;
    private readonly Label _lblMb;
    private readonly Label _lblPct;

    private readonly Border _etapa1, _etapa2, _etapa3;
    private readonly Label _lblEtapa1, _lblEtapa2, _lblEtapa3;

    private readonly Border _btnAcao;
    private readonly Label _lblBtnAcao;
    private readonly Microsoft.Maui.Controls.Shapes.Path _icoBtnAcao;

    private readonly IDispatcherTimer _timerAnim;
    private readonly CancellationTokenSource _cts = new();

    private VersaoNova? _versaoEncontrada;
    private string? _arquivoPronto;
    private bool _emDownload;
    private bool _respirarCrescendo;

    public AtualizacaoPage(VersaoNova? versaoJaEncontrada = null)
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = Color.FromRgba(15, 23, 42, 0.52);
        _versaoEncontrada = versaoJaEncontrada;

        // Cabeçalho do Bottom Sheet (alça + título + botão X redondo)
        var alca = new BoxView
        {
            WidthRequest = 40,
            HeightRequest = 4,
            CornerRadius = 2,
            Color = TemaNexus.BordaCampo,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 10, 0, 6)
        };

        var btnX = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 17 },
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "×",
                FontSize = 20,
                TextColor = TemaNexus.Suave,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0)
            }
        };
        var tapX = new TapGestureRecognizer();
        tapX.Tapped += async (_, _) => await FecharAsync();
        btnX.GestureRecognizers.Add(tapX);

        var cabGrid = new Grid
        {
            Padding = new Thickness(20, 4, 18, 12),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        cabGrid.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Atualização do Nexus", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = "Atualização direta sem Play Store", FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        cabGrid.Add(btnX, 1, 0);

        // Anel circular + Logo oficial do Nexus no centro
        _anelView = new GraphicsView
        {
            Drawable = _anel,
            WidthRequest = 112,
            HeightRequest = 112,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        _lblLogoCentro = new Label
        {
            Text = "N",
            FontSize = 32,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };

        _logoCentro = new Border
        {
            WidthRequest = 70,
            HeightRequest = 70,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = _lblLogoCentro
        };

        var palcoAnel = new Grid
        {
            WidthRequest = 116,
            HeightRequest = 116,
            HorizontalOptions = LayoutOptions.Center,
            Children = { _anelView, _logoCentro }
        };

        _lblBadgeVersao = new Label
        {
            Text = $"Versão atual v{AppInfo.Current.VersionString}",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Prim
        };

        _badgeVersao = new Border
        {
            BackgroundColor = TemaNexus.Sel,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 99 },
            Padding = new Thickness(12, 4),
            HorizontalOptions = LayoutOptions.Center,
            Content = _lblBadgeVersao
        };

        _lblTitulo = new Label
        {
            Text = "Procurando atualização...",
            FontSize = 19,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Texto,
            HorizontalTextAlignment = TextAlignment.Center
        };

        _lblDesc = new Label
        {
            Text = "Verificando se há uma versão mais nova do Nexus Mobile pronta para baixar.",
            FontSize = 13,
            TextColor = TemaNexus.Suave,
            HorizontalTextAlignment = TextAlignment.Center
        };

        // Caixa "O QUE MUDOU NESTA VERSÃO" (igual ao protótipo web!)
        _listaNovidades = new VerticalStackLayout { Spacing = 5 };
        _boxNovidades = new Border
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new Label
                    {
                        Text = "O QUE MUDOU NESTA VERSÃO",
                        FontSize = 11,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = TemaNexus.Leve
                    },
                    _listaNovidades
                }
            }
        };

        // Progresso real + 3 etapas
        _barraProgresso = new ProgressBar
        {
            Progress = 0,
            ProgressColor = TemaNexus.Prim,
            BackgroundColor = TemaNexus.Hover,
            HeightRequest = 8
        };

        _lblMb = new Label { Text = "0,0 MB", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve };
        _lblPct = new Label { Text = "0%", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim, HorizontalTextAlignment = TextAlignment.End };

        var metaGrid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        metaGrid.Add(_lblMb, 0, 0);
        metaGrid.Add(_lblPct, 1, 0);

        (_etapa1, _lblEtapa1) = CriarEtapa("1. Baixar");
        (_etapa2, _lblEtapa2) = CriarEtapa("2. Conferir");
        (_etapa3, _lblEtapa3) = CriarEtapa("3. Instalar");

        var etapasGrid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            }
        };
        etapasGrid.Add(_etapa1, 0, 0);
        etapasGrid.Add(_etapa2, 1, 0);
        etapasGrid.Add(_etapa3, 2, 0);

        _boxProgresso = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 10,
            Children = { _barraProgresso, metaGrid, etapasGrid }
        };

        // Botão principal com ícone de download
        _icoBtnAcao = IconesNexus.Criar(IconesNexus.Baixar, Colors.White, 18, 2.2);
        _lblBtnAcao = new Label
        {
            Text = "Baixar e atualizar agora",
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            VerticalOptions = LayoutOptions.Center
        };
        _btnAcao = new Border
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.Prim,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            HeightRequest = 48,
            Content = new HorizontalStackLayout
            {
                Spacing = 8,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children = { _icoBtnAcao, _lblBtnAcao }
            }
        };
        var tapAcao = new TapGestureRecognizer();
        tapAcao.Tapped += async (_, _) => await AoTocarAcaoAsync();
        _btnAcao.GestureRecognizers.Add(tapAcao);

        var corpoScroll = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 18, 20, 24),
                Spacing = 13,
                Children =
                {
                    palcoAnel,
                    _badgeVersao,
                    _lblTitulo,
                    _lblDesc,
                    _boxNovidades,
                    _boxProgresso,
                    _btnAcao
                }
            }
        };

        _sheet = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) },
            VerticalOptions = LayoutOptions.End,
            MaximumHeightRequest = 680,
            Content = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(1),
                    new RowDefinition(GridLength.Star)
                },
                Children =
                {
                    alca,
                    cabGrid,
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    corpoScroll
                }
            }
        };
        var sheetGrid = (Grid)_sheet.Content;
        Grid.SetRow(sheetGrid.Children[1] as BindableObject, 1);
        Grid.SetRow(sheetGrid.Children[2] as BindableObject, 2);
        Grid.SetRow(sheetGrid.Children[3] as BindableObject, 3);

        var fundoToque = new BoxView { Color = Colors.Transparent };
        var tapFundo = new TapGestureRecognizer();
        tapFundo.Tapped += async (_, _) => { if (!_emDownload) await FecharAsync(); };
        fundoToque.GestureRecognizers.Add(tapFundo);

        Content = new Grid { Children = { fundoToque, _sheet } };

        _timerAnim = Dispatcher.CreateTimer();
        _timerAnim.Interval = TimeSpan.FromMilliseconds(28);
        _timerAnim.Tick += (_, _) =>
        {
            if (_anel.ModoBuscando)
            {
                _anel.AnguloGiro = (_anel.AnguloGiro - 9f) % 360f;
                _anelView.Invalidate();
            }
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _sheet.TranslationY = 140;
        _sheet.Opacity = 0.6;
        _ = Task.WhenAll(
            _sheet.TranslateToAsync(0, 0, 260, Easing.SpringOut),
            _sheet.FadeToAsync(1, 180, Easing.CubicOut));

        _timerAnim.Start();
        _ = PulsarLogoEnquantoBuscaAsync();

        if (_versaoEncontrada is not null)
            MostrarNovaVersao(_versaoEncontrada);
        else
            _ = VerificarAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _timerAnim.Stop();
    }

    private async Task FecharAsync()
    {
        _cts.Cancel();
        await _sheet.TranslateToAsync(0, 120, 160, Easing.CubicIn);
        await Navigation.PopModalAsync(animated: false);
    }

    private async Task PulsarLogoEnquantoBuscaAsync()
    {
        while (_anel.ModoBuscando && !_cts.IsCancellationRequested)
        {
            _respirarCrescendo = !_respirarCrescendo;
            await _logoCentro.ScaleToAsync(_respirarCrescendo ? 0.93 : 1.0, 520, Easing.SinInOut);
        }
        await _logoCentro.ScaleToAsync(1.0, 140, Easing.CubicOut);
    }

    private async Task VerificarAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var atual = VersaoPrograma.TryParse(AppInfo.Current.VersionString, out var v) ? v : default;
            var buscaTask = AtualizadorDoApp.VerificarAsync(http, atual, _cts.Token);
            await Task.WhenAll(buscaTask, Task.Delay(700, _cts.Token));
            var nova = await buscaTask;

            if (nova is null)
            {
                MostrarJaAtualizado();
                return;
            }

            _versaoEncontrada = nova;
            MostrarNovaVersao(nova);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            RegistroDeFalhas.Gravar("Atualização", ex);
            _anel.ModoBuscando = false;
            _anelView.Invalidate();
            _lblTitulo.Text = "Não consegui verificar agora";
            _lblDesc.Text = "Confira a internet do celular e tente novamente em alguns instantes.";
            _icoBtnAcao.IsVisible = false;
            _lblBtnAcao.Text = "Tentar novamente";
            _btnAcao.BackgroundColor = TemaNexus.Prim;
            _btnAcao.IsVisible = true;
        }
    }

    private void MostrarJaAtualizado()
    {
        _anel.ModoBuscando = false;
        _anel.Concluido = true;
        _anelView.Invalidate();

        _logoCentro.BackgroundColor = TemaNexus.Ok;
        _lblLogoCentro.Text = "✓";
        _ = AnimarConfirmacaoLogoAsync();

        _lblBadgeVersao.Text = $"v{AppInfo.Current.VersionString} · Atualizado";
        _lblBadgeVersao.TextColor = TemaNexus.Ok;
        _badgeVersao.BackgroundColor = TemaNexus.OkSuave;
        _lblTitulo.Text = "Tudo em dia!";
        _lblDesc.Text = "Você já está usando a versão mais recente do Nexus Mobile.";
        _boxNovidades.IsVisible = false;
        _btnAcao.IsVisible = false;
    }

    private void MostrarNovaVersao(VersaoNova nova)
    {
        _anel.ModoBuscando = false;
        _anel.Progresso = 0f;
        _anelView.Invalidate();

        var mb = nova.Tamanho > 0 ? $" ({nova.Tamanho / (1024d * 1024d):0.0} MB)" : "";
        _lblBadgeVersao.Text = $"v{AppInfo.Current.VersionString} → v{nova.Versao}";
        _lblTitulo.Text = "Nova versão pronta!";
        _lblDesc.Text = $"Uma atualização do Nexus Mobile está disponível{mb}.";

        PreencherNovidades(nova.Novidades);
        _boxNovidades.IsVisible = true;

        _icoBtnAcao.IsVisible = true;
        _lblBtnAcao.Text = "Baixar e atualizar agora";
        _btnAcao.BackgroundColor = TemaNexus.Prim;
        _btnAcao.IsVisible = true;
    }

    private void PreencherNovidades(string? corpoRelease)
    {
        _listaNovidades.Children.Clear();
        var linhas = (corpoRelease ?? "")
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim().TrimStart('-', '*', '•', '#').Trim())
            .Where(l => l.Length >= 6 && !l.StartsWith("SHA", StringComparison.OrdinalIgnoreCase))
            .Take(4)
            .ToList();

        if (linhas.Count == 0)
        {
            linhas =
            [
                "Melhorias de desempenho e estabilidade no celular",
                "Atualizações visuais no padrão Nexus Hub",
                "Correções gerais na sincronização e vendas"
            ];
        }

        foreach (var item in linhas)
        {
            _listaNovidades.Children.Add(new Label
            {
                Text = $"•  {item}",
                FontSize = 12.5,
                TextColor = TemaNexus.Texto
            });
        }
    }

    private async Task AoTocarAcaoAsync()
    {
        await TemaNexus.AnimarToqueAsync(_btnAcao);

        if (_arquivoPronto is not null && File.Exists(_arquivoPronto))
        {
            TentarInstalar(_arquivoPronto);
            return;
        }

        if (_versaoEncontrada is null)
        {
            _anel.ModoBuscando = true;
            _anel.Concluido = false;
            _btnAcao.IsVisible = false;
            _lblTitulo.Text = "Procurando atualização...";
            _lblDesc.Text = "Verificando novamente no servidor...";
            _ = PulsarLogoEnquantoBuscaAsync();
            await VerificarAsync();
            return;
        }

        if (_emDownload) return;
        _emDownload = true;
        _btnAcao.IsVisible = false;
        _boxNovidades.IsVisible = false;
        _boxProgresso.IsVisible = true;
        _lblTitulo.Text = "Baixando atualização...";
        _lblDesc.Text = "Não precisa fechar o app — já está quase pronto.";
        DefinirEstadoEtapa(_etapa1, _lblEtapa1, "1. Baixar", ativa: true, feita: false);
        DefinirEstadoEtapa(_etapa2, _lblEtapa2, "2. Conferir", ativa: false, feita: false);
        DefinirEstadoEtapa(_etapa3, _lblEtapa3, "3. Instalar", ativa: false, feita: false);

        try
        {
            using var longo = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var arquivo = System.IO.Path.Combine(InstaladorDeApk.PastaDoDownload, AtualizadorDoApp.NomeDoApk);

            var progresso = new Progress<(long Baixados, long Total)>(p =>
            {
                var frac = p.Total > 0 ? Math.Clamp((double)p.Baixados / p.Total, 0, 1) : 0;
                _anel.Progresso = (float)frac;
                _anelView.Invalidate();
                _barraProgresso.Progress = frac;
                var mbAtual = p.Baixados / (1024d * 1024d);
                var mbTotal = p.Total > 0 ? p.Total / (1024d * 1024d) : mbAtual;
                _lblMb.Text = $"{mbAtual:0.0} / {mbTotal:0.0} MB";
                _lblPct.Text = $"{Math.Round(frac * 100)}%";
            });

            await AtualizadorDoApp.BaixarAsync(
                longo,
                _versaoEncontrada,
                arquivo,
                _cts.Token,
                progresso,
                aoIniciarConferencia: () => MainThread.BeginInvokeOnMainThread(() =>
                {
                    _lblTitulo.Text = "Conferindo arquivo...";
                    _lblDesc.Text = "Verificando a assinatura e integridade da atualização.";
                    DefinirEstadoEtapa(_etapa1, _lblEtapa1, "✓ Baixado", ativa: false, feita: true);
                    DefinirEstadoEtapa(_etapa2, _lblEtapa2, "2. Conferir", ativa: true, feita: false);
                }));

            var problema = InstaladorDeApk.Validar(arquivo);
            if (problema is not null)
            {
                File.Delete(arquivo);
                throw new InvalidDataException(problema);
            }

            _arquivoPronto = arquivo;
            _anel.Progresso = 1f;
            _anel.Concluido = true;
            _anelView.Invalidate();
            _barraProgresso.Progress = 1;
            _barraProgresso.ProgressColor = TemaNexus.Ok;

            _logoCentro.BackgroundColor = TemaNexus.Ok;
            _lblLogoCentro.Text = "✓";
            await AnimarConfirmacaoLogoAsync();

            DefinirEstadoEtapa(_etapa2, _lblEtapa2, "✓ Conferido", ativa: false, feita: true);
            DefinirEstadoEtapa(_etapa3, _lblEtapa3, "✓ Pronto", ativa: false, feita: true);

            _lblTitulo.Text = "Pronto para instalar!";
            _lblDesc.Text = "Arquivo verificado com segurança. Toque abaixo para concluir.";
            _icoBtnAcao.IsVisible = false;
            _lblBtnAcao.Text = $"Instalar v{_versaoEncontrada.Versao} agora";
            _btnAcao.BackgroundColor = TemaNexus.Ok;
            _btnAcao.IsVisible = true;

            TentarInstalar(arquivo);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            RegistroDeFalhas.Gravar("Atualização", ex);
            _lblTitulo.Text = "Falha ao baixar";
            _lblDesc.Text = ex.Message;
            _icoBtnAcao.IsVisible = false;
            _lblBtnAcao.Text = "Tentar baixar de novo";
            _btnAcao.BackgroundColor = TemaNexus.Prim;
            _btnAcao.IsVisible = true;
        }
        finally
        {
            _emDownload = false;
        }
    }

    private async void TentarInstalar(string arquivo)
    {
        if (!InstaladorDeApk.Instalar(arquivo))
        {
            await DisplayAlertAsync(
                "Falta uma permissão",
                "Libere \"Instalar apps desconhecidos\" para o Nexus Mobile na tela que abriu, volte e toque em Instalar agora.",
                "OK");
        }
    }

    private async Task AnimarConfirmacaoLogoAsync()
    {
        await _logoCentro.ScaleToAsync(1.12, 160, Easing.CubicOut);
        await _logoCentro.ScaleToAsync(1.0, 180, Easing.SpringOut);
    }

    private static (Border, Label) CriarEtapa(string texto)
    {
        var lbl = new Label
        {
            Text = texto,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Leve,
            HorizontalTextAlignment = TextAlignment.Center
        };
        var b = new Border
        {
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(6, 7),
            Content = lbl
        };
        return (b, lbl);
    }

    private static void DefinirEstadoEtapa(Border b, Label l, string texto, bool ativa, bool feita)
    {
        l.Text = texto;
        if (feita)
        {
            b.BackgroundColor = TemaNexus.OkSuave;
            b.Stroke = Colors.Transparent;
            l.TextColor = TemaNexus.Ok;
        }
        else if (ativa)
        {
            b.BackgroundColor = TemaNexus.SelSuave;
            b.Stroke = TemaNexus.Prim;
            l.TextColor = TemaNexus.Prim;
        }
        else
        {
            b.BackgroundColor = TemaNexus.Cab;
            b.Stroke = TemaNexus.Borda;
            l.TextColor = TemaNexus.Leve;
        }
    }
}
