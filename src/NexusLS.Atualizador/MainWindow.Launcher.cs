using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusLS.Core.Atualizacao;
using NexusLS.Core.Diagnostico;

namespace NexusLS.Atualizador;

/// <summary>Uma novidade da última versão publicada, já com o app, o ícone e as cores para o cartão do Início.</summary>
public sealed record NotaTela(string Chave, string App, string Texto, Geometry Icone, Brush Cor, Brush Fundo);

/// <summary>
/// Launcher do Hub: barra lateral que recolhe animada, troca de página suave, banner que gira sozinho,
/// "O que há de novo" lido da última versão publicada, página de cada app que acompanha o estado real
/// (abrir, instalar ou atualizar) e filtros da tela Aplicativos pelo estado de cada app.
/// </summary>
public partial class MainWindow
{
    private int _heroSlideAtual;
    private bool _heroMouseDentro;
    private DispatcherTimer? _timerHero;
    private string _appDetalheAtual = "pdv";
    private string _filtroApps = "todos";
    private List<(string Chave, string Texto)> _notasRelease = [];
    private string? _versaoNotas;
    private DateTime? _ultimaVerificacao;
    private bool _verificandoTudo;
    private bool _falhaVerificacao;
    private string? _motivoFalha;

    private static readonly Duration Rapido = new(TimeSpan.FromMilliseconds(220));
    private static readonly IEasingFunction Suave = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>Chamado ao abrir a janela: prepara o banner, o giro automático e as notas.</summary>
    private void IniciarLauncher()
    {
        HeroBanner.Background = new LinearGradientBrush(new GradientStopCollection
        {
            new(Cor("#0D1B3E"), 0), new(Cor("#1E3A8A"), 0.52), new(Cor("#0284C7"), 1)
        }, new Point(0, 0), new Point(1, 1));

        _timerHero = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        _timerHero.Tick += (_, _) =>
        {
            if (!_heroMouseDentro && PageInicio.Visibility == Visibility.Visible && IsActive)
                AplicarHeroSlide((_heroSlideAtual + 1) % 3);
        };
        _timerHero.Start();

        // O texto inicial do banner vem do primeiro slide (o do XAML era outro e mudava ao dar a volta).
        TxtHeroEyebrow.Text = Slides[0].Olho;
        TxtHeroTitulo.Text = Slides[0].Titulo;
        TxtHeroDesc.Text = Slides[0].Descricao;
        TxtHeroBtnLabel.Text = Slides[0].Botao;

        PrepararSidebar();
        PrepararSelosDosCards();
        _ = CarregarNotasAsync();
    }

    // ==================== SELOS DOS CARTÕES (texto escuro + pontinho de cor) ====================

    private static readonly SolidColorBrush TextoSelo = Congelado("#1E293B");

    private static SolidColorBrush Congelado(string hex)
    {
        var b = new SolidColorBrush(Cor(hex));
        b.Freeze();
        return b;
    }

    /// <summary>
    /// Os selos dos cartões são escritos em vários lugares ("● Instalado", em verde). Aqui o texto vira escuro
    /// (fácil de ler na faixa clara) e a cor do estado passa para o pontinho ao lado.
    /// </summary>
    private void PrepararSelosDosCards()
    {
        var texto = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        var cor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.ForegroundProperty, typeof(TextBlock));
        foreach (var (selo, ponto) in new[]
                 {
                     (TxtBadgeNexusLS, DotBadgeNexus), (TxtBadgeBarTender, DotBadgeBarTender),
                     (TxtBadgeCatalogo, DotBadgeCatalogo), (TxtBadgeAlinhavo, DotBadgeAlinhavo)
                 })
        {
            texto.AddValueChanged(selo, (_, _) => LimparSelo(selo, ponto));
            cor.AddValueChanged(selo, (_, _) => LimparSelo(selo, ponto));
            LimparSelo(selo, ponto);
        }
    }

    // 8.3: o app que acabou de instalar (ou atualizar) ganha um ✓ no selo até o Hub fechar.
    private static readonly Dictionary<TextBlock, string> SeloAnterior = new();
    private static readonly HashSet<TextBlock> AcabouDeInstalar = new();

    private static void LimparSelo(TextBlock selo, System.Windows.Shapes.Ellipse ponto)
    {
        var t = selo.Text ?? "";
        var limpo = t.TrimStart('●', '○', '✓', ' ');
        ponto.Fill = Congelado(t.Contains("Atualiza") ? "#F59E0B"
            : t.Contains("instalado", StringComparison.OrdinalIgnoreCase) && t.Contains("Não") || t.Contains("Opcional") ? "#94A3B8"
            : "#22C55E");

        var instalado = limpo == "Instalado";
        SeloAnterior.TryGetValue(selo, out var antes);
        SeloAnterior[selo] = limpo;
        if (!instalado) AcabouDeInstalar.Remove(selo);
        else if (antes is not null && antes != "Instalado"
                 && (antes.Contains("Não", StringComparison.OrdinalIgnoreCase) || antes.StartsWith("Atualiza") || antes == "Presente"))
        {
            AcabouDeInstalar.Add(selo);
            PulsarPonto(ponto);
        }
        var final = instalado && AcabouDeInstalar.Contains(selo) ? "✓ Instalado" : limpo;
        if (final != t) selo.Text = final;
        if (!ReferenceEquals(selo.Foreground, TextoSelo)) selo.Foreground = TextoSelo;
    }

    /// <summary>O pontinho do selo cresce e volta uma vez (o ✓ de "acabou de instalar").</summary>
    private static void PulsarPonto(System.Windows.Shapes.Ellipse ponto)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var escala = new ScaleTransform(1, 1);
        ponto.RenderTransformOrigin = new Point(0.5, 0.5);
        ponto.RenderTransform = escala;
        var a = new System.Windows.Media.Animation.DoubleAnimation(1, 1.8, TimeSpan.FromMilliseconds(220))
        {
            AutoReverse = true,
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase()
        };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private static Color Cor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    // ==================== BARRA LATERAL (abre ao encostar, fecha ao clicar fora) ====================

    private const double LarguraFechada = 74;
    private const double LarguraAberta = 228;
    private bool _sidebarAberta;
    private DispatcherTimer? _timerAbrirSidebar;
    private DispatcherTimer? _timerPrevia;
    private Button? _botaoPrevia;

    private static readonly DependencyProperty LarguraSidebarProperty = DependencyProperty.Register(
        nameof(LarguraSidebar), typeof(double), typeof(MainWindow),
        new PropertyMetadata(LarguraFechada, (d, e) => ((MainWindow)d).BrdSidebar.Width = (double)e.NewValue));

    private double LarguraSidebar
    {
        get => (double)GetValue(LarguraSidebarProperty);
        set => SetValue(LarguraSidebarProperty, value);
    }

    private FrameworkElement[] TextosDaBarra => new FrameworkElement[]
    {
        PnlTextoMarca, LblMenuInicio, LblMenuAplicativos, LblMenuCatalogo, LblSecaoApps,
        LblRailNexus, LblRailGestao, LblRailBarTender, LblRailCatalogo, LblRailAlinhavo,
        LblMenuAtualizacoes, LblMenuLicenca, LblMenuDiagnostico, LblMenuSobre, PnlRodapeStatus
    };

    private Button[] BotoesDaBarra => new[]
    {
        BtnMenuInicio, BtnMenuAplicativos, BtnMenuCatalogo, BtnRailNexus, BtnRailGestao, BtnRailBarTender,
        BtnRailCatalogo, BtnRailAlinhavo, BtnMenuAtualizacoes, BtnMenuLicenca, BtnMenuDiagnostico, BtnMenuSobre
    };

    /// <summary>A barra fica fechada (só ícones) e abre por cima do conteúdo; nada da página se mexe.</summary>
    private void PrepararSidebar()
    {
        AplicarVisualSidebar(aberta: false);
        _timerAbrirSidebar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _timerAbrirSidebar.Tick += (_, _) =>
        {
            _timerAbrirSidebar.Stop();
            if (BrdSidebar.IsMouseOver) AbrirSidebar(true);
        };
        _timerPrevia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _timerPrevia.Tick += (_, _) =>
        {
            _timerPrevia.Stop();
            if (_botaoPrevia is { IsMouseOver: true } b && !Equals(b.Tag, "Ativo"))
                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, b));
        };
        // Clicou em qualquer lugar (inclusive num item do menu): a barra fecha quando o clique termina,
        // para o botão clicado ainda receber o clique inteiro.
        PreviewMouseUp += (_, e) =>
        {
            if (!_sidebarAberta || BtnAlternarSidebar.IsMouseOver) return;
            Dispatcher.BeginInvoke(() => AbrirSidebar(false), DispatcherPriority.Input);
        };
        Deactivated += (_, _) => AbrirSidebar(false);
    }

    private void Sidebar_MouseEnter(object sender, MouseEventArgs e)
    {
        if (!_sidebarAberta) { _timerAbrirSidebar?.Stop(); _timerAbrirSidebar?.Start(); }
    }

    private void Sidebar_MouseLeave(object sender, MouseEventArgs e) => _timerAbrirSidebar?.Stop();

    private void BtnAlternarSidebar_Click(object sender, RoutedEventArgs e) => AbrirSidebar(!_sidebarAberta);

    /// <summary>Passar o mouse num item do menu já mostra a tela dele (depois de um instante, para não piscar).</summary>
    private void ItemMenu_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not Button b) return;
        _botaoPrevia = b;
        _timerPrevia?.Stop();
        _timerPrevia?.Start();
    }

    private void ItemMenu_MouseLeave(object sender, MouseEventArgs e)
    {
        if (ReferenceEquals(sender, _botaoPrevia)) _timerPrevia?.Stop();
    }

    private void AbrirSidebar(bool abrir)
    {
        if (abrir == _sidebarAberta) return;
        _sidebarAberta = abrir;
        var anim = new DoubleAnimation(abrir ? LarguraAberta : LarguraFechada, Rapido) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
        SombraSidebar.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty,
            new DoubleAnimation(abrir ? 0.35 : 0, Rapido));

        // Véu sobre o conteúdo e dicas (tooltips) só com a barra fechada, quando os nomes não aparecem.
        VeuSidebar.Visibility = Visibility.Visible;
        var veu = new DoubleAnimation(abrir ? 1 : 0, Rapido);
        if (!abrir) veu.Completed += (_, _) => { if (!_sidebarAberta) VeuSidebar.Visibility = Visibility.Collapsed; };
        VeuSidebar.BeginAnimation(OpacityProperty, veu);
        foreach (var b in BotoesDaBarra) ToolTipService.SetIsEnabled(b, !abrir);

        if (abrir)
        {
            // Abrindo: os textos aparecem quando a barra já tem espaço, com um esmaecer rápido.
            anim.Completed += (_, _) =>
            {
                if (!_sidebarAberta) return;
                AplicarVisualSidebar(aberta: true);
                foreach (var t in TextosDaBarra)
                    t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(160))));
            };
        }
        else
        {
            // Fechando: os textos saem antes, para não serem cortados no meio do movimento.
            AplicarVisualSidebar(aberta: false);
        }
        BeginAnimation(LarguraSidebarProperty, anim);
    }

    private void AplicarVisualSidebar(bool aberta)
    {
        foreach (var t in TextosDaBarra) t.Visibility = aberta ? Visibility.Visible : Visibility.Collapsed;
        SepSecaoApps.Visibility = aberta ? Visibility.Collapsed : Visibility.Visible;
        BrdEmblemaSidebar.Margin = aberta ? new Thickness(0, 0, 10, 0) : new Thickness(0);
        PnlMarcaSidebar.HorizontalAlignment = aberta ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Grid.SetRow(BtnAlternarSidebar, aberta ? 0 : 1);
        Grid.SetColumn(BtnAlternarSidebar, aberta ? 1 : 0);
        Grid.SetColumnSpan(BtnAlternarSidebar, aberta ? 1 : 2);
        BtnAlternarSidebar.HorizontalAlignment = aberta ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        BtnAlternarSidebar.Margin = aberta ? new Thickness(0) : new Thickness(0, 6, 0, 0);
        TxtSetaSidebar.Text = aberta ? "‹" : "›";
        // Fechada não há espaço para o selo "Novo": vira só um ponto ao lado do ícone.
        LblBadgeNovo.Visibility = aberta ? Visibility.Visible : Visibility.Collapsed;
        BadgeMenuUpdate.Padding = aberta ? new Thickness(6, 1, 6, 1) : new Thickness(0);
        BadgeMenuUpdate.Width = BadgeMenuUpdate.Height = aberta ? double.NaN : 7;
    }

    private void MarcaSidebar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            NavegarPara("inicio");
    }

    private void TopoEmpresa_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            NavegarPara("licenca");
    }

    private void BtnMenuAplicativos_Click(object sender, RoutedEventArgs e) => NavegarPara("aplicativos");

    // ==================== TROCA DE PÁGINA ====================

    /// <summary>A página que acabou de aparecer entra esmaecendo e subindo alguns pixels.</summary>
    private void AnimarEntrada(FrameworkElement? pagina)
    {
        if (pagina is null) return;
        var deslocamento = new TranslateTransform(0, 10);
        pagina.RenderTransform = deslocamento;
        pagina.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Rapido) { EasingFunction = Suave });
        deslocamento.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, Rapido) { EasingFunction = Suave });
    }

    private FrameworkElement? PaginaDe(string pagina) => pagina switch
    {
        "inicio" => PageInicio,
        "aplicativos" => PageAplicativos,
        "detalhe" => PageDetalheApp,
        "catalogo" => PageCatalogo,
        "atualizacoes" => PageAtualizacoes,
        "licenca" => PageLicenca,
        "diagnostico" => PageDiagnostico,
        "sobre" => PageSobre,
        _ => null
    };

    // ==================== BANNER DO INÍCIO ====================

    private sealed record SlideHero(string Olho, string Titulo, string Descricao, string Botao, string[] Cores, string Ilustracao);

    private static readonly SlideHero[] Slides =
    [
        new("DESTAQUE • SUÍTE NEXUS", "Nexus Gestão: Meu Dia e estoque juntos",
            "Acompanhe as vendas do dia, o estoque baixo e as contas a vencer, e abra cada operação em um clique.",
            "Abrir Nexus Gestão", ["#0D1B3E", "#1E3A8A", "#0284C7"], "hub-gestao"),
        new("FRENTE DE CAIXA • PDV", "Nexus LS: vendas rápidas no balcão",
            "Leitura de código de barras, recebimento por PIX e fechamento de caixa simples.",
            "Abrir Nexus LS", ["#1E3A8A", "#2563EB", "#38BDF8"], "hub-pdv"),
        new("VITRINE ONLINE", "Nexus Catálogo: sua loja sempre atualizada",
            "Edite produtos, fotos e destaques da vitrine, com o estoque sincronizado sozinho.",
            "Abrir Nexus Catálogo", ["#065F46", "#059669", "#34D399"], "hub-catalogo"),
    ];

    private void BtnHeroSlide_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out var idx))
        {
            AplicarHeroSlide(idx);
            _timerHero?.Stop();
            _timerHero?.Start(); // recomeça a contagem depois de um clique
        }
    }

    private void HeroBanner_MouseEnter(object sender, MouseEventArgs e) => _heroMouseDentro = true;
    private void HeroBanner_MouseLeave(object sender, MouseEventArgs e) => _heroMouseDentro = false;

    /// <summary>Com a janela estreita (banner com menos de ~940 px, janela com menos de ~1100), a ilustração some para não apertar o texto.</summary>
    private void HeroBanner_SizeChanged(object sender, SizeChangedEventArgs e) =>
        GrdHeroIlustracao.Visibility = e.NewSize.Width < 940 ? Visibility.Collapsed : Visibility.Visible;

    private static readonly Dictionary<string, BitmapImage> _ilustracoes = new();

    /// <summary>Imagem de Assets/Ilustracoes, lida uma vez e congelada.</summary>
    private static BitmapImage Ilustracao(string nome)
    {
        if (_ilustracoes.TryGetValue(nome, out var pronta)) return pronta;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri($"pack://application:,,,/Assets/Ilustracoes/{nome}.png");
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return _ilustracoes[nome] = bmp;
    }

    private void AplicarHeroSlide(int idx)
    {
        if (idx == _heroSlideAtual) return;
        _heroSlideAtual = idx;
        var slide = Slides[idx];

        // pontinhos: o atual alonga e fica branco
        var pontos = new[] { BtnSlide0, BtnSlide1, BtnSlide2 };
        for (var i = 0; i < pontos.Length; i++)
        {
            pontos[i].BeginAnimation(WidthProperty, new DoubleAnimation(i == idx ? 34 : 22, Rapido) { EasingFunction = Suave });
            pontos[i].Background = new SolidColorBrush(i == idx ? Colors.White : Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));
        }

        // fundo: cada cor do degradê passa para a do próximo app
        if (HeroBanner.Background is LinearGradientBrush fundo && !fundo.IsFrozen)
            for (var i = 0; i < fundo.GradientStops.Count && i < slide.Cores.Length; i++)
                fundo.GradientStops[i].BeginAnimation(GradientStop.ColorProperty,
                    new ColorAnimation(Cor(slide.Cores[i]), new Duration(TimeSpan.FromMilliseconds(600))) { EasingFunction = Suave });

        // texto: sai esmaecendo, troca e entra subindo
        var saida = new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(140)));
        saida.Completed += (_, _) =>
        {
            TxtHeroEyebrow.Text = slide.Olho;
            TxtHeroTitulo.Text = slide.Titulo;
            TxtHeroDesc.Text = slide.Descricao;
            TxtHeroBtnLabel.Text = slide.Botao;
            ImgHeroIlustracao.Source = Ilustracao(slide.Ilustracao);
            PnlHeroConteudo.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Rapido) { EasingFunction = Suave });
            GrdHeroIlustracao.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Rapido) { EasingFunction = Suave });
            if (GrdHeroIlustracao.RenderTransform is TranslateTransform ti)
                ti.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, Rapido) { EasingFunction = Suave });
            if (PnlHeroConteudo.RenderTransform is TranslateTransform t)
                t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, Rapido) { EasingFunction = Suave });
        };
        PnlHeroConteudo.BeginAnimation(OpacityProperty, saida);
        GrdHeroIlustracao.BeginAnimation(OpacityProperty, new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(140))));
    }

    private void BtnHeroPrincipal_Click(object sender, RoutedEventArgs e)
    {
        switch (_heroSlideAtual)
        {
            case 1: BtnIniciarNexus_Click(sender, e); break;
            case 2: BtnIniciarCatalogo_Click(sender, e); break;
            default: BtnIniciarGestao_Click(sender, e); break;
        }
    }

    // ==================== "ABRINDO…" ====================

    /// <summary>Depois de mandar abrir um app, o botão mostra "Abrindo…" por alguns segundos (e não aceita outro clique).</summary>
    private void SinalizarAbrindo(object? origem, string app, string nome = "")
    {
        AnimarLancamento(origem, app, nome);
        var botao = origem switch
        {
            Button b => b,
            Border c when c == CardAppNexus => BtnIniciarNexus,
            Border c when c == CardAppGestao => BtnIniciarGestao,
            Border c when c == CardAppBarTender => BtnIniciarBarTender,
            Border c when c == CardAppCatalogo => BtnIniciarCatalogo,
            Border c when c == CardAppAlinhavo => BtnIniciarAlinhavo,
            _ => null
        };
        if (botao is null || AcharTexto(botao.Content) is not { } texto) return;

        var antes = texto.Text;
        texto.Text = "Abrindo…";
        botao.IsEnabled = false;
        var volta = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        volta.Tick += (_, _) =>
        {
            volta.Stop();
            if (texto.Text == "Abrindo…") texto.Text = antes;
            botao.IsEnabled = true;
        };
        volta.Start();
    }

    private static TextBlock? AcharTexto(object? conteudo) => conteudo switch
    {
        TextBlock t => t,
        Panel p => p.Children.Cast<object>().Select(AcharTexto).LastOrDefault(t => t is not null),
        _ => null
    };

    // ==================== O QUE HÁ DE NOVO (notas da última versão) ====================

    private async Task CarregarNotasAsync()
    {
        try
        {
            var fonte = new FonteGitHub(HttpCompartilhado, ConfiguracaoAtualizacao.Repositorio());
            var info = await fonte.UltimaAsync();
            if (info is null || string.IsNullOrWhiteSpace(info.Notas)) return;
            _notasRelease = InterpretarNotas(info.Notas);
            _versaoNotas = info.Versao.ToString();
            MostrarNotasInicio();
            AtualizarDetalheSeAberto();
        }
        catch (Exception erro)
        {
            RegistroDeLog.Falha("ler as notas da última versão", erro); // sem internet: o Início só não mostra as novidades
        }
    }

    /// <summary>Cada linha "- App: texto" das notas vira uma novidade ligada ao app certo.</summary>
    public static List<(string Chave, string Texto)> InterpretarNotas(string notas)
    {
        var lista = new List<(string, string)>();
        foreach (var bruta in notas.Replace("\r", "").Split('\n'))
        {
            var linha = bruta.Trim().TrimStart('-', '*', '•').Trim();
            if (linha.Length < 4 || linha.StartsWith('#')) continue;

            var doisPontos = linha.IndexOf(':');
            var prefixo = doisPontos is > 0 and < 40 ? linha[..doisPontos] : "";
            var chave = ChaveDoApp(prefixo.Length > 0 ? prefixo : linha);
            var texto = (prefixo.Length > 0 && ChaveDoApp(prefixo) is not null ? linha[(doisPontos + 1)..] : linha).Trim();
            if (texto.Length == 0) continue;
            lista.Add((chave ?? "pdv", char.ToUpper(texto[0]) + texto[1..]));
        }
        return lista;
    }

    private static string? ChaveDoApp(string texto)
    {
        var t = texto.ToLowerInvariant();
        if (t.Contains("gest")) return "gestao";
        if (t.Contains("bartender") || t.Contains("etiqueta")) return "bartender";
        if (t.Contains("catálogo") || t.Contains("catalogo") || t.Contains("loja online")) return "catalogo";
        if (t.Contains("alinhavo")) return "alinhavo";
        if (t.Contains("móvel") || t.Contains("movel") || t.Contains("celular") || t.Contains("android")) return "movel";
        if (t.Contains("hub")) return "hub";
        if (t.Contains("nexus ls") || t.Contains("pdv") || t.Contains("caixa") || t.Contains("calculadora")
            || t.Contains("cupo") || t.Contains("venda")) return "pdv";
        return null;
    }

    private (string Nome, Geometry Icone, Brush Cor, Brush Fundo) VisualDoApp(string chave) => chave switch
    {
        "gestao" => ("Nexus Gestão", (Geometry)FindResource("IconeEmpresa"), new SolidColorBrush(Cor("#0369A1")), (Brush)FindResource("GradGestao")),
        "bartender" => ("Nexus Etiquetas", (Geometry)FindResource("IconeEtiqueta"), new SolidColorBrush(Cor("#B45309")), (Brush)FindResource("GradBarTender")),
        "catalogo" => ("Nexus Catálogo", (Geometry)FindResource("IconeCatalogo"), new SolidColorBrush(Cor("#047857")), (Brush)FindResource("GradCatalogo")),
        "alinhavo" => ("Alinhavo", (Geometry)FindResource("IconeAlinhavo"), new SolidColorBrush(Cor("#6D28D9")), (Brush)FindResource("GradAlinhavo")),
        "movel" => ("Nexus Móvel", (Geometry)FindResource("IconeNuvem"), new SolidColorBrush(Cor("#003566")),
            new LinearGradientBrush(Cor("#001D3D"), Cor("#003566"), 45)),
        "hub" => ("Nexus Hub", (Geometry)FindResource("IconeInicio"), new SolidColorBrush(Cor("#334155")),
            new LinearGradientBrush(Cor("#0D1526"), Cor("#334155"), 45)),
        _ => ("Nexus LS", (Geometry)FindResource("IconePlay"), new SolidColorBrush(Cor("#2563EB")), (Brush)FindResource("GradNexusLS")),
    };

    private void MostrarNotasInicio()
    {
        if (_notasRelease.Count == 0) return;
        ListaNotas.ItemsSource = _notasRelease.Take(6).Select(n =>
        {
            var (nome, icone, cor, fundo) = VisualDoApp(n.Chave);
            return new NotaTela(n.Chave, nome, n.Texto, icone, cor, fundo);
        }).ToList();
        TxtNotasVersao.Text = "v" + _versaoNotas;
        PnlNotasInicio.Visibility = Visibility.Visible;
        AnimarEntrada(PnlNotasInicio);

        ListaNotasAtualizacoes.ItemsSource = _notasRelease.Select(n =>
        {
            var (nome, icone, cor, fundo) = VisualDoApp(n.Chave);
            return new NotaTela(n.Chave, nome, n.Texto, icone, cor, fundo);
        }).ToList();
        PnlNotasAtualizacoes.Visibility = Visibility.Visible;
    }

    private void NotaInicio_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not NotaTela nota) return;
        if (nota.Chave is "pdv" or "gestao" or "bartender" or "catalogo" or "alinhavo") AbrirDetalheApp(nota.Chave);
        else NavegarPara("atualizacoes");
    }

    // ==================== FILTROS NA ABA APLICATIVOS ====================

    private void BtnFiltroApps_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button clicado) return;
        _filtroApps = clicado == BtnFiltroInstalados ? "instalados"
            : clicado == BtnFiltroAtualizacao ? "atualizacao"
            : clicado == BtnFiltroNaoInstalados ? "naoinstalados"
            : "todos";
        AplicarFiltroApps();
    }

    /// <summary>Filtra pelo estado real de cada app (não pelo texto do selo), e reaplica quando o estado muda.</summary>
    private void AplicarFiltroApps()
    {
        BtnFiltroTodos.Tag = _filtroApps == "todos" ? "Ativo" : null;
        BtnFiltroInstalados.Tag = _filtroApps == "instalados" ? "Ativo" : null;
        BtnFiltroAtualizacao.Tag = _filtroApps == "atualizacao" ? "Ativo" : null;
        BtnFiltroNaoInstalados.Tag = _filtroApps == "naoinstalados" ? "Ativo" : null;

        var cards = new (UIElement Card, string Chave)[]
        {
            (WrapCardNexus, "pdv"), (WrapCardGestao, "gestao"), (WrapCardBarTender, "bartender"),
            (WrapCardCatalogo, "catalogo"), (WrapCardAlinhavo, "alinhavo")
        };
        var visiveis = 0;
        foreach (var (card, chave) in cards)
        {
            var (instalado, atualizacao) = EstadoDoApp(chave);
            var mostra = _filtroApps switch
            {
                "instalados" => instalado,
                "atualizacao" => atualizacao,
                "naoinstalados" => !instalado,
                _ => true
            };
            card.Visibility = mostra ? Visibility.Visible : Visibility.Collapsed;
            if (mostra) visiveis++;
        }
        TxtFiltroVazio.Text = _filtroApps switch
        {
            "atualizacao" => "Tudo em dia: nenhum app com atualização pendente.",
            "naoinstalados" => "Todos os apps já estão instalados neste computador.",
            _ => "Nenhum app instalado neste computador."
        };
        TxtFiltroVazio.Visibility = visiveis == 0 ? Visibility.Visible : Visibility.Collapsed;
        ImgFiltroVazio.Source = Ilustracao(_filtroApps switch { "atualizacao" or "naoinstalados" => "tudo-em-dia", _ => "boas-vindas" });
        ImgFiltroVazio.Visibility = TxtFiltroVazio.Visibility;
    }

    private (bool Instalado, bool Atualizacao) EstadoDoApp(string chave) => chave switch
    {
        "pdv" or "gestao" => (File.Exists(TxtCaminhoExe.Text.Trim()), _versaoDisponivel is not null),
        "bartender" => (File.Exists(TxtCaminhoBarTenderExe.Text.Trim()), _versaoDisponivelBarTender is not null),
        "catalogo" => (_estadoLojaOnline != EstadoLojaOnline.Instalar, _estadoLojaOnline == EstadoLojaOnline.Atualizar),
        "alinhavo" => (_estadoAlinhavo != EstadoAlinhavo.Instalar, _estadoAlinhavo == EstadoAlinhavo.Atualizar),
        _ => (false, false)
    };

    // ==================== PÁGINA INDIVIDUAL DO APP ====================

    private void BtnRailNexus_Click(object sender, RoutedEventArgs e) => AbrirDetalheApp("pdv");
    private void BtnRailGestao_Click(object sender, RoutedEventArgs e) => AbrirDetalheApp("gestao");
    private void BtnRailBarTender_Click(object sender, RoutedEventArgs e) => AbrirDetalheApp("bartender");
    private void BtnRailCatalogo_Click(object sender, RoutedEventArgs e) => AbrirDetalheApp("catalogo");
    private void BtnRailAlinhavo_Click(object sender, RoutedEventArgs e) => AbrirDetalheApp("alinhavo");

    private void AbrirDetalheNexus_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) AbrirDetalheApp("pdv"); }
    private void AbrirDetalheGestao_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) AbrirDetalheApp("gestao"); }
    private void AbrirDetalheBarTender_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) AbrirDetalheApp("bartender"); }
    private void AbrirDetalheCatalogo_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) AbrirDetalheApp("catalogo"); }
    private void AbrirDetalheAlinhavo_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) AbrirDetalheApp("alinhavo"); }

    private void AbrirDetalheApp(string appKey)
    {
        _appDetalheAtual = appKey;
        NavegarPara("detalhe");
        AtualizarMenu(BtnRailNexus, appKey == "pdv");
        AtualizarMenu(BtnRailGestao, appKey == "gestao");
        AtualizarMenu(BtnRailBarTender, appKey == "bartender");
        AtualizarMenu(BtnRailCatalogo, appKey == "catalogo");
        AtualizarMenu(BtnRailAlinhavo, appKey == "alinhavo");
        PreencherDetalhe(appKey);
    }

    /// <summary>Quando o estado de um app muda (verificou a nuvem, instalou, atualizou), a página aberta acompanha.</summary>
    private void AtualizarDetalheSeAberto()
    {
        if (PageDetalheApp.Visibility == Visibility.Visible) PreencherDetalhe(_appDetalheAtual);
        AplicarFiltroApps();
        AtualizarResumoAtualizacoes();
    }

    private void PreencherDetalhe(string appKey)
    {
        var (titulo, subtitulo, descricao, fundo, badge, versao, exe) = appKey switch
        {
            "gestao" => ("Nexus Gestão", "Administração completa da loja, no mesmo banco do Nexus",
                "Meu Dia, estoque, financeiro, clientes, fornecedores e relatórios em um só lugar.",
                "GradGestao", TxtBadgeGestao.Text, TxtVersaoDetalheGestao.Text, TxtCaminhoExe.Text.Trim()),
            "bartender" => ("Nexus Etiquetas", "Etiquetas térmicas e códigos de barras",
                "Imprime etiquetas, códigos de barras e etiquetas de gôndola com o logotipo da loja.",
                "GradBarTender", TxtBadgeBarTender.Text, TxtVersaoDetalheBarTender.Text, TxtCaminhoBarTenderExe.Text.Trim()),
            "catalogo" => ("Nexus Catálogo", "Estúdio de vitrine, campanhas, pedidos e PDF",
                "Monta o visual da vitrine, gerencia campanhas, pedidos recebidos, PDF, cards para WhatsApp e publica os produtos do Nexus LS.",
                "GradCatalogo", TxtBadgeCatalogo.Text, TxtVersaoDetalheCatalogo.Text, LocalizarLojaOnline() ?? ""),
            "alinhavo" => ("Alinhavo", "Moldes de costura e simulação 3D",
                "Cria moldes, simula a peça no manequim 3D e exporta para o corte.",
                "GradAlinhavo", TxtBadgeAlinhavo.Text, TxtVersaoDetalheAlinhavo.Text, _exeAlinhavo ?? ""),
            _ => ("Nexus LS", "Frente de caixa e retaguarda da loja",
                "Vendas rápidas no balcão, leitura de código de barras, PIX e controle diário do caixa.",
                "GradNexusLS", TxtBadgeNexusLS.Text, TxtVersaoDetalheNexus.Text, TxtCaminhoExe.Text.Trim()),
        };

        HeroDetalheApp.Background = (Brush)FindResource(fundo);
        TxtTituloPagina.Text = titulo;
        TxtSubtituloPagina.Text = subtitulo;
        TxtDetalheTitulo.Text = titulo;
        TxtDetalheDesc.Text = descricao;
        TxtDetalheBadge.Text = badge;
        TxtDetalheSituacao.Text = badge;
        TxtDetalheVersao.Text = versao;
        TxtDetalheModulo.Text = File.Exists(exe) ? File.GetLastWriteTime(exe).ToString("dd/MM/yyyy") : "—";

        var (cta, icone) = AcaoDoApp(appKey, titulo);
        TxtDetalheCta.Text = cta;
        IcoDetalheCta.Data = (Geometry)FindResource(icone);

        var novidades = _notasRelease.Where(n => n.Chave == appKey).Select(n => n.Texto).ToList();
        TxtDetalheNovidadesTitulo.Text = _versaoNotas is null ? "O que há de novo" : $"O que há de novo na v{_versaoNotas}";
        ListaDetalheNovidades.ItemsSource = novidades;
        TxtDetalheSemNovidades.Text = _versaoNotas is null
            ? "As novidades aparecem quando o Hub consegue falar com a nuvem."
            : "Nenhuma novidade deste app na última versão.";
        TxtDetalheSemNovidades.Visibility = novidades.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>O botão principal da página segue o estado: instalar, atualizar ou abrir.</summary>
    private (string Texto, string Icone) AcaoDoApp(string appKey, string nome) => appKey switch
    {
        "pdv" or "gestao" when _versaoDisponivel is { } v => ($"Atualizar para v{v.Versao}", "IconeDownload"),
        "bartender" when _versaoDisponivelBarTender is { } v => ($"Atualizar para v{v.Versao}", "IconeDownload"),
        "catalogo" when _estadoLojaOnline == EstadoLojaOnline.Instalar => ("Instalar " + nome, "IconeDownload"),
        "catalogo" when _estadoLojaOnline == EstadoLojaOnline.Atualizar => ("Atualizar " + nome, "IconeAtualizar"),
        "alinhavo" when _estadoAlinhavo == EstadoAlinhavo.Instalar => ("Instalar " + nome, "IconeDownload"),
        "alinhavo" when _estadoAlinhavo == EstadoAlinhavo.Atualizar => ("Atualizar " + nome, "IconeAtualizar"),
        _ => ("Abrir " + nome, "IconePlay")
    };

    private void BtnDetalhePrincipal_Click(object sender, RoutedEventArgs e)
    {
        switch (_appDetalheAtual)
        {
            case "pdv" or "gestao" when _versaoDisponivel is not null:
                NavegarPara("atualizacoes");
                BtnBaixarEInstalar_Click(sender, e);
                break;
            case "bartender" when _versaoDisponivelBarTender is not null:
                NavegarPara("atualizacoes");
                BtnBaixarEInstalarBarTender_Click(sender, e);
                break;
            case "gestao": BtnIniciarGestao_Click(sender, e); break;
            case "bartender": BtnIniciarBarTender_Click(sender, e); break;
            case "catalogo": BtnIniciarCatalogo_Click(sender, e); break;
            case "alinhavo": BtnIniciarAlinhavo_Click(sender, e); break;
            default: BtnIniciarNexus_Click(sender, e); break;
        }
    }

    private void BtnDetalheAbrirPasta_Click(object sender, RoutedEventArgs e)
    {
        switch (_appDetalheAtual)
        {
            case "bartender": BtnAbrirPastaBarTender_Click(sender, e); break;
            case "catalogo": BtnAbrirPastaCatalogo_Click(sender, e); break;
            case "alinhavo": BtnAbrirPastaAlinhavo_Click(sender, e); break;
            default: BtnAbrirPastaNexus_Click(sender, e); break;
        }
    }

    // ==================== TELA DE ATUALIZAÇÕES ====================

    /// <summary>Resumo do topo: "Tudo em dia" ou "N atualizações", e o botão "Atualizar tudo" só quando há o que atualizar.</summary>
    private void AtualizarResumoAtualizacoes()
    {
        if (_verificandoTudo) return;
        AtualizarLinhasOpcionais();
        var pendentes = new List<string>();
        if (_versaoDisponivel is not null) pendentes.Add("Nexus LS");
        if (_versaoDisponivelBarTender is not null) pendentes.Add("Nexus Etiquetas");
        if (_estadoLojaOnline == EstadoLojaOnline.Atualizar) pendentes.Add("Catálogo");
        if (_estadoAlinhavo == EstadoAlinhavo.Atualizar) pendentes.Add("Alinhavo");

        var quando = _ultimaVerificacao is { } q ? $"Última verificação às {q:HH:mm}. " : "";
        if (pendentes.Count == 0 && _falhaVerificacao)
        {
            TxtResumoAtualizacoes.Text = "Não deu para conferir agora";
            TxtResumoDetalhe.Text = _motivoFalha
                ?? "O Hub não conseguiu falar com a nuvem. Confira a internet e clique em Verificar agora.";
            BrdResumoIcone.Background = new SolidColorBrush(Cor("#F1F5F9"));
            IcoResumoAtualizacoes.Data = (Geometry)FindResource("IconeNuvem");
            IcoResumoAtualizacoes.Fill = new SolidColorBrush(Cor("#64748B"));
            BtnAtualizarTudo.Visibility = Visibility.Collapsed;
        }
        else if (pendentes.Count == 0)
        {
            TxtResumoAtualizacoes.Text = _ultimaVerificacao is null ? "Verificando atualizações…" : "Tudo em dia";
            TxtResumoDetalhe.Text = quando + "As atualizações guardam um backup da versão anterior.";
            BrdResumoIcone.Background = new SolidColorBrush(Cor("#DCFCE7"));
            IcoResumoAtualizacoes.Data = (Geometry)FindResource("IconeCheck");
            IcoResumoAtualizacoes.Fill = new SolidColorBrush(Cor("#15803D"));
            BtnAtualizarTudo.Visibility = Visibility.Collapsed;
        }
        else
        {
            TxtResumoAtualizacoes.Text = pendentes.Count == 1 ? "1 atualização disponível" : $"{pendentes.Count} atualizações disponíveis";
            TxtResumoDetalhe.Text = quando + string.Join(", ", pendentes) + ".";
            BrdResumoIcone.Background = new SolidColorBrush(Cor("#FEF3C7"));
            IcoResumoAtualizacoes.Data = (Geometry)FindResource("IconeDownload");
            IcoResumoAtualizacoes.Fill = new SolidColorBrush(Cor("#B45309"));
            BtnAtualizarTudo.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Linhas do Catálogo e do Alinhavo na tela Atualizações: selo e botão seguem o estado de cada um.</summary>
    private void AtualizarLinhasOpcionais()
    {
        var instaladoCat = _estadoLojaOnline != EstadoLojaOnline.Instalar;
        TxtAtuCatalogoSub.Text = !instaladoCat ? "Não instalado neste computador. Instale aqui ou pelo cartão em Aplicativos."
            : _estadoLojaOnline == EstadoLojaOnline.Atualizar ? "Tem versão nova na nuvem."
            : "Versão instalada " + TxtVersaoDetalheCatalogo.Text.Split(' ')[0];
        TxtSeloCatalogo.Text = !instaladoCat ? "Não instalado"
            : _estadoLojaOnline == EstadoLojaOnline.Atualizar ? TxtVersaoDetalheCatalogo.Text
            : TxtVersaoDetalheCatalogo.Text + (_infoLojaOnline is null ? "" : " • em dia");
        if (instaladoCat) PintarSelo(BrdSeloCatalogo, TxtSeloCatalogo, _estadoLojaOnline == EstadoLojaOnline.Atualizar);
        else PintarSeloNeutro(BrdSeloCatalogo, TxtSeloCatalogo);
        BtnAtuCatalogoAcao.Content = instaladoCat ? "Atualizar" : "Instalar";
        BtnAtuCatalogoAcao.Visibility = _estadoLojaOnline == EstadoLojaOnline.Abrir ? Visibility.Collapsed : Visibility.Visible;

        var instaladoAli = _estadoAlinhavo != EstadoAlinhavo.Instalar;
        if (instaladoAli) PintarSelo(BrdSeloAlinhavo, TxtStatusModuloAlinhavo, _estadoAlinhavo == EstadoAlinhavo.Atualizar);
        else PintarSeloNeutro(BrdSeloAlinhavo, TxtStatusModuloAlinhavo);
        BtnAtuAlinhavoAcao.Content = instaladoAli ? "Atualizar" : "Instalar";
        BtnAtuAlinhavoAcao.Visibility = _estadoAlinhavo == EstadoAlinhavo.Abrir ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void BtnVerificarCatalogo_Click(object sender, RoutedEventArgs e)
    {
        TxtStatusGeral.Text = "Consultando a nuvem para o Nexus Catálogo...";
        await VerificarLojaOnlineNuvemAsync(silencioso: false);
    }

    private async void BtnVerificarTudo_Click(object sender, RoutedEventArgs e) => await VerificarTudoAsync();

    private DispatcherTimer? _timerVerificacaoAutomatica;

    /// <summary>Quanto tempo o Hub espera para conferir sozinho de novo (o cache em disco do GitHub evita gastar o limite).</summary>
    private static readonly TimeSpan IntervaloDaVerificacaoAutomatica = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Verificação automática (pedido de 13/12/2026): além da conferência ao abrir, o Hub confere sozinho a cada 15 minutos e
    /// quando a janela volta ao foco depois de um tempo parada. O botão "Verificar agora" continua para forçar.
    /// </summary>
    private void LigarVerificacaoAutomatica()
    {
        _timerVerificacaoAutomatica = new DispatcherTimer { Interval = IntervaloDaVerificacaoAutomatica };
        _timerVerificacaoAutomatica.Tick += async (_, _) => await VerificarTudoAsync();
        _timerVerificacaoAutomatica.Start();
        Activated += async (_, _) =>
        {
            // Sem verificação ainda = o Hub acabou de abrir e a conferência da abertura está rodando: não repete.
            if (_ultimaVerificacao is not { } q || DateTime.Now - q < TimeSpan.FromMinutes(5)) return;
            await VerificarTudoAsync();
        };
    }

    private async Task VerificarTudoAsync()
    {
        if (_verificandoTudo) return;
        _verificandoTudo = true;
        BtnVerificarTudo.IsEnabled = false;
        TxtBtnVerificarTudo.Text = "Verificando…";
        TxtResumoAtualizacoes.Text = "Verificando atualizações…";
        try
        {
            await VerificarAtualizacoesGitBackgroundAsync();
            await VerificarLojaOnlineNuvemAsync(silencioso: true);
            await VerificarAlinhavoNuvemAsync(silencioso: true);
        }
        catch (Exception ex) when (ex is RegraDeAtualizacaoException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            // Limite do GitHub ou sem internet: não derruba o Hub, só avisa no resumo.
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("verificar as atualizações", ex);
            TxtResumoAtualizacoes.Text = "Não deu para verificar agora: " + ex.Message;
        }
        finally
        {
            _verificandoTudo = false;
            _ultimaVerificacao = DateTime.Now;
            BtnVerificarTudo.IsEnabled = true;
            TxtBtnVerificarTudo.Text = "Verificar agora";
            AtualizarDetalheSeAberto();
        }
    }

    /// <summary>O botão "⋯" de cada linha abre o menu com as opções menos usadas.</summary>
    private void BtnMaisOpcoes_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } botao)
        {
            menu.PlacementTarget = botao;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    /// <summary>Pinta o selo de versão de uma linha da tela de Atualizações: verde em dia, âmbar com novidade.</summary>
    private void PintarSelo(Border selo, TextBlock texto, bool temNovidade)
    {
        selo.Background = new SolidColorBrush(Cor(temNovidade ? "#FFFBEB" : "#F0FDF4"));
        selo.BorderBrush = new SolidColorBrush(Cor(temNovidade ? "#FDE68A" : "#BBF7D0"));
        texto.Foreground = new SolidColorBrush(Cor(temNovidade ? "#B45309" : "#15803D"));
    }

    private void PintarSeloNeutro(Border selo, TextBlock texto)
    {
        selo.Background = new SolidColorBrush(Cor("#F1F5F9"));
        selo.BorderBrush = new SolidColorBrush(Cor("#E2E8F0"));
        texto.Foreground = new SolidColorBrush(Cor("#475569"));
    }
}
