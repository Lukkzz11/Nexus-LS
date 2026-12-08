using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Pequenos efeitos da seção 8.3 do VISUAL_NOVO, reaproveitáveis em qualquer tela:
/// <list type="bullet">
/// <item><c>Movimentos.EntradaDeItens</c> (lista): o item novo entra deslizando e pisca verde de leve.</item>
/// <item><c>Movimentos.Surgir</c> / <c>Movimentos.SurgirFilhos</c>: ao aparecer, entra com fade e escala 0,98 → 1 (150 ms).</item>
/// <item><see cref="Tremer"/>: o campo treme e fica vermelho por um instante (ex.: produto não encontrado).</item>
/// <item><see cref="Piscar"/>: um brilho rápido por cima do elemento (verde da leitura do código de barras).</item>
/// </list>
/// No modo leve nada disso anima.
/// </summary>
public static class Movimentos
{
    public static readonly Color Verde = Color.FromRgb(0x16, 0xA3, 0x4A);
    public static readonly Color Vermelho = Color.FromRgb(0xDC, 0x26, 0x26);

    // ===================== item novo na lista =====================

    public static readonly DependencyProperty EntradaDeItensProperty = DependencyProperty.RegisterAttached(
        "EntradaDeItens", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarEntrada));

    public static bool GetEntradaDeItens(DependencyObject o) => (bool)o.GetValue(EntradaDeItensProperty);
    public static void SetEntradaDeItens(DependencyObject o, bool v) => o.SetValue(EntradaDeItensProperty, v);

    private static void AoLigarEntrada(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl lista || e.NewValue is not true) return;
        ((INotifyCollectionChanged)lista.Items).CollectionChanged += (_, args) =>
        {
            if (args.Action != NotifyCollectionChangedAction.Add || args.NewItems is not { Count: > 0 } novos) return;
            if (!GerenciadorDeDesempenho.AnimacoesAtivas || !lista.IsVisible) return;
            var itens = novos.Cast<object>().ToList();
            lista.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                foreach (var item in itens)
                    if (lista.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement linha) EntrarItem(linha);
            });
        };
    }

    /// <summary>A linha entra da esquerda (16 px, 250 ms) e pisca verde de leve.</summary>
    public static void EntrarItem(FrameworkElement linha)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var desloc = new TranslateTransform(-16, 0);
        linha.RenderTransform = desloc;
        var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
        var entra = new DoubleAnimation(-16, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = suave };
        entra.Completed += (_, _) => linha.ClearValue(UIElement.RenderTransformProperty);
        desloc.BeginAnimation(TranslateTransform.XProperty, entra);
        linha.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { EasingFunction = suave, FillBehavior = FillBehavior.Stop });
        Piscar(linha, Verde, TimeSpan.FromMilliseconds(700), forte: false);
    }

    // ===================== resultados em cascata =====================

    /// <summary>Resultados de busca: os 10 primeiros entram um depois do outro (30 ms), subindo 6 px com fade.</summary>
    public static readonly DependencyProperty CascataProperty = DependencyProperty.RegisterAttached(
        "Cascata", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarCascata));

    public static bool GetCascata(DependencyObject o) => (bool)o.GetValue(CascataProperty);
    public static void SetCascata(DependencyObject o, bool v) => o.SetValue(CascataProperty, v);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemsControl, object> CascataMarcada = new();

    private static void AoLigarCascata(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl lista || e.NewValue is not true) return;
        ((INotifyCollectionChanged)lista.Items).CollectionChanged += (_, _) =>
        {
            // Várias mudanças seguidas (limpa e enche) viram uma cascata só, depois que a lista se monta.
            if (CascataMarcada.TryGetValue(lista, out _)) return;
            CascataMarcada.Add(lista, new object());
            lista.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                CascataMarcada.Remove(lista);
                Cascata(lista);
            });
        };
    }

    public static int Cascata(ItemsControl lista, int maximo = 10)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !lista.IsVisible) return 0;
        var n = 0;
        for (var i = 0; i < Math.Min(maximo, lista.Items.Count); i++)
        {
            if (lista.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement item) continue;
            var atraso = TimeSpan.FromMilliseconds(30 * i);
            var tempo = TimeSpan.FromMilliseconds(180);
            var desloc = new TranslateTransform(0, 6);
            item.RenderTransform = desloc;
            var sobe = new DoubleAnimation(6, 0, tempo) { BeginTime = atraso, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            sobe.Completed += (_, _) => { if (ReferenceEquals(item.RenderTransform, desloc)) item.ClearValue(UIElement.RenderTransformProperty); };
            desloc.BeginAnimation(TranslateTransform.YProperty, sobe);
            var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(atraso)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(atraso + tempo)));
            item.BeginAnimation(UIElement.OpacityProperty, fade);
            n++;
        }
        return n;
    }

    // ===================== janelas de diálogo =====================

    private static bool _janelasLigadas;

    /// <summary>
    /// Liga em todo o programa (8.3, janelas de diálogo): uma janela aberta com ShowDialog entra crescendo de 0,97 a 1
    /// com fade (160 ms) e a janela de trás escurece suave; ao fechar, o escuro sai rápido (120 ms).
    /// </summary>
    public static void LigarJanelasDeDialogo()
    {
        if (_janelasLigadas) return;
        _janelasLigadas = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window janela && janela.Owner is { } dono && EhDialogo(janela))
                AbrirDialogo(janela, dono);
        }));
    }

    private static readonly System.Reflection.FieldInfo? CampoDialogo =
        typeof(Window).GetField("_showingAsDialog", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    /// <summary>Se a janela foi aberta com ShowDialog (a janela de trás fica travada).</summary>
    private static bool EhDialogo(Window janela) =>
        CampoDialogo?.GetValue(janela) is true || System.Windows.Interop.ComponentDispatcher.IsThreadModal;

    private static void AbrirDialogo(Window janela, Window dono)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || janela.Content is not FrameworkElement conteudo) return;
        var tempo = TimeSpan.FromMilliseconds(160);
        var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
        var s = new ScaleTransform(0.97, 0.97);
        conteudo.RenderTransformOrigin = new Point(0.5, 0.5);
        var antes = conteudo.RenderTransform;
        conteudo.RenderTransform = s;
        var cresce = new DoubleAnimation(0.97, 1, tempo) { EasingFunction = suave };
        cresce.Completed += (_, _) => { if (ReferenceEquals(conteudo.RenderTransform, s)) conteudo.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        conteudo.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, tempo) { EasingFunction = suave, FillBehavior = FillBehavior.Stop });

        // Saída rápida (120 ms): segura o fechamento, some e fecha de novo com a mesma resposta (DialogResult).
        var saindo = false;
        janela.Closing += (_, e) =>
        {
            if (e.Cancel || saindo || !GerenciadorDeDesempenho.AnimacoesAtivas || !janela.IsVisible || janela.Dispatcher.HasShutdownStarted) return;
            saindo = true;
            bool? resposta;
            try { resposta = janela.DialogResult; } catch (InvalidOperationException) { resposta = null; }
            e.Cancel = true;
            var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            some.Completed += (_, _) =>
            {
                try
                {
                    if (resposta is not null && EhDialogo(janela)) janela.DialogResult = resposta;
                    else janela.Close();
                }
                catch (InvalidOperationException) { janela.Close(); }
            };
            conteudo.BeginAnimation(UIElement.OpacityProperty, some);
        };

        // O fundo (a janela de trás) escurece enquanto o diálogo está aberto.
        if (dono.Content is not UIElement fundo || AdornerLayer.GetAdornerLayer(fundo) is not { } camada) return;
        var escuro = new Escurecer(fundo);
        camada.Add(escuro);
        escuro.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        janela.Closed += (_, _) =>
        {
            var sai = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            sai.Completed += (_, _) => camada.Remove(escuro);
            escuro.BeginAnimation(UIElement.OpacityProperty, sai);
        };
    }

    private sealed class Escurecer : Adorner
    {
        private static readonly Brush Fundo = Congelado(Color.FromArgb(0x38, 0, 0, 0));
        public Escurecer(UIElement alvo) : base(alvo) => IsHitTestVisible = false;
        protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Fundo, null, new Rect(AdornedElement.RenderSize));
        private static Brush Congelado(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    }

    // ===================== troca de tema =====================

    /// <summary>
    /// Antes de trocar as cores: tira uma foto de cada janela e põe por cima; depois da troca a foto some em 200 ms.
    /// Assim a tela passa suave do claro para o escuro, sem piscar.
    /// </summary>
    public static void FadeDeTroca(IEnumerable<Window> janelas)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        foreach (var janela in janelas)
        {
            if (janela.Content is not UIElement raiz || raiz.RenderSize.Width < 1 || raiz.RenderSize.Height < 1) continue;
            if (AdornerLayer.GetAdornerLayer(raiz) is not { } camada) continue;
            try
            {
                var dpi = VisualTreeHelper.GetDpi(raiz);
                var foto = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)Math.Ceiling(raiz.RenderSize.Width * dpi.DpiScaleX), (int)Math.Ceiling(raiz.RenderSize.Height * dpi.DpiScaleY),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                foto.Render(raiz);
                foto.Freeze();
                var cobre = new Foto(raiz, foto);
                camada.Add(cobre);
                var some = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(30) };
                some.Completed += (_, _) => camada.Remove(cobre);
                cobre.BeginAnimation(UIElement.OpacityProperty, some);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException)
            {
                // sem a foto a troca acontece na hora, como antes
            }
        }
    }

    private sealed class Foto : Adorner
    {
        private readonly ImageSource _imagem;
        public Foto(UIElement alvo, ImageSource imagem) : base(alvo) { _imagem = imagem; IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc) => dc.DrawImage(_imagem, new Rect(AdornedElement.RenderSize));
    }

    // ===================== aparecer =====================

    public static readonly DependencyProperty SurgirProperty = DependencyProperty.RegisterAttached(
        "Surgir", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarSurgir));

    public static bool GetSurgir(DependencyObject o) => (bool)o.GetValue(SurgirProperty);
    public static void SetSurgir(DependencyObject o, bool v) => o.SetValue(SurgirProperty, v);

    /// <summary>Num painel de modais: o fundo escurece suave e cada modal filho entra com fade e escala.</summary>
    public static readonly DependencyProperty SurgirFilhosProperty = DependencyProperty.RegisterAttached(
        "SurgirFilhos", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarSurgirFilhos));

    public static bool GetSurgirFilhos(DependencyObject o) => (bool)o.GetValue(SurgirFilhosProperty);
    public static void SetSurgirFilhos(DependencyObject o, bool v) => o.SetValue(SurgirFilhosProperty, v);

    private static void AoLigarSurgir(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement fe && e.NewValue is true) LigarSurgir(fe, escala: true);
    }

    private static void AoLigarSurgirFilhos(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Panel painel || e.NewValue is not true) return;
        LigarSurgir(painel, escala: false);
        var ligados = false;
        painel.Loaded += (_, _) =>
        {
            if (ligados) return;
            ligados = true;
            foreach (var filho in painel.Children.OfType<FrameworkElement>()) LigarSurgir(filho, escala: true);
        };
    }

    private static void LigarSurgir(FrameworkElement fe, bool escala)
    {
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true) Surgir(fe, escala);
        };
    }

    /// <summary>Entra com fade (150 ms) e, com <paramref name="escala"/>, crescendo de 0,98 a 1.</summary>
    public static void Surgir(FrameworkElement fe, bool escala = true)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var tempo = TimeSpan.FromMilliseconds(150);
        var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, tempo) { EasingFunction = suave, FillBehavior = FillBehavior.Stop });
        if (!escala) return;
        var s = new ScaleTransform(0.98, 0.98);
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        var antes = fe.RenderTransform;
        fe.RenderTransform = s;
        var cresce = new DoubleAnimation(0.98, 1, tempo) { EasingFunction = suave };
        cresce.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, s)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
    }

    // ===================== trilha das etapas =====================

    /// <summary>
    /// Numa lista de etapas (itens "feita"/"atual"/"futura", texto ou com a propriedade <c>Estado</c>): ao avançar a
    /// etapa, as partes novas da trilha se preenchem uma depois da outra (8.3, Fábrica e Pedidos). A
    /// <see cref="TrilhaChaveProperty"/> diz de quem é a trilha (ex.: "pedido-12"), para saber que avançou.
    /// </summary>
    public static readonly DependencyProperty TrilhaChaveProperty = DependencyProperty.RegisterAttached(
        "TrilhaChave", typeof(string), typeof(Movimentos), new PropertyMetadata(null, AoMudarChaveTrilha));

    public static string? GetTrilhaChave(DependencyObject o) => (string?)o.GetValue(TrilhaChaveProperty);
    public static void SetTrilhaChave(DependencyObject o, string? v) => o.SetValue(TrilhaChaveProperty, v);

    /// <summary>O quanto cada trilha já andou (quantas etapas feitas), pela chave.</summary>
    private static readonly Dictionary<string, int> Andamento = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemsControl, object> TrilhasLigadas = new();

    private static void AoMudarChaveTrilha(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl trilha) return;
        if (TrilhasLigadas.TryAdd(trilha, new object()))
            ((INotifyCollectionChanged)trilha.Items).CollectionChanged += (_, _) => ConferirTrilhaDepois(trilha);
        ConferirTrilhaDepois(trilha);
    }

    private static void ConferirTrilhaDepois(ItemsControl trilha) =>
        trilha.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ConferirTrilha(trilha));

    private static string EstadoDe(object? item) => item switch
    {
        string s => s,
        null => "",
        _ => item.GetType().GetProperty("Estado")?.GetValue(item) as string ?? ""
    };

    /// <summary>Compara com o que a trilha tinha; se andou, preenche as partes novas. Devolve quantas animou.</summary>
    public static int ConferirTrilha(ItemsControl trilha)
    {
        if (GetTrilhaChave(trilha) is not { Length: > 0 } chave || trilha.Items.Count == 0) return 0;
        var estados = trilha.Items.Cast<object>().Select(EstadoDe).ToList();
        var feitas = estados.Count(e => e == "feita");
        var tinha = Andamento.GetValueOrDefault(chave, -1);
        Andamento[chave] = feitas;
        if (tinha < 0 || feitas <= tinha || !GerenciadorDeDesempenho.AnimacoesAtivas || !trilha.IsVisible) return 0;

        // As que viraram "feita" e a nova "atual" se preenchem, da esquerda para a direita.
        var fim = Math.Min(estados.Count - 1, estados.IndexOf("atual") is var a and >= 0 ? a : feitas - 1);
        var animadas = 0;
        for (var i = tinha; i <= fim; i++)
        {
            if (trilha.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement parte) continue;
            var escala = new ScaleTransform(0, 1);
            parte.RenderTransformOrigin = new Point(0, 0.5);
            parte.RenderTransform = escala;
            var enche = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350))
            {
                BeginTime = TimeSpan.FromMilliseconds(150 * animadas),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            enche.Completed += (_, _) => parte.ClearValue(UIElement.RenderTransformProperty);
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, enche);
            animadas++;
        }
        return animadas;
    }

    // ===================== entrar deslizando / pulsar ao abrir =====================

    /// <summary>Ao aparecer, entra deslizando de um lado ("Direita", "Esquerda", "Baixo"), 40 px e 250 ms, com fade.</summary>
    public static readonly DependencyProperty EntrarDeProperty = DependencyProperty.RegisterAttached(
        "EntrarDe", typeof(string), typeof(Movimentos), new PropertyMetadata(null, AoLigarEntrarDe));

    public static string? GetEntrarDe(DependencyObject o) => (string?)o.GetValue(EntrarDeProperty);
    public static void SetEntrarDe(DependencyObject o, string? v) => o.SetValue(EntrarDeProperty, v);

    private static void AoLigarEntrarDe(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.OldValue is not null || e.NewValue is not string lado) return;
        fe.IsVisibleChanged += (_, args) => { if (args.NewValue is true) EntrarDeLado(fe, GetEntrarDe(fe) ?? lado); };
    }

    public static void EntrarDeLado(FrameworkElement fe, string lado, double distancia = 40)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var desloc = new TranslateTransform();
        var antes = fe.RenderTransform;
        fe.RenderTransform = desloc;
        var (prop, de) = lado switch
        {
            "Esquerda" => (TranslateTransform.XProperty, -distancia),
            "Baixo" => (TranslateTransform.YProperty, distancia),
            "Cima" => (TranslateTransform.YProperty, -distancia),
            _ => (TranslateTransform.XProperty, distancia),
        };
        var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
        var anda = new DoubleAnimation(de, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = suave };
        anda.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, desloc)) fe.RenderTransform = antes; };
        desloc.BeginAnimation(prop, anda);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { EasingFunction = suave, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>
    /// "Troca com deslize": o conteúdo sai para a esquerda e o novo entra pela direita (120 + 220 ms), com um brilho
    /// verde no fim. O conteúdo já é o novo; o movimento só mostra que mudou (ex.: orçamento que virou pedido).
    /// </summary>
    public static void Trocar(FrameworkElement fe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var desloc = new TranslateTransform();
        var antes = fe.RenderTransform;
        fe.RenderTransform = desloc;
        var x = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(340) };
        x.KeyFrames.Add(new EasingDoubleKeyFrame(-28, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        x.KeyFrames.Add(new DiscreteDoubleKeyFrame(28, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(121))));
        x.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        x.Completed += (_, _) =>
        {
            if (ReferenceEquals(fe.RenderTransform, desloc)) fe.RenderTransform = antes;
            Piscar(fe, Verde, TimeSpan.FromMilliseconds(700), forte: false);
        };
        var o = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(340), FillBehavior = FillBehavior.Stop };
        o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        o.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340))));
        desloc.BeginAnimation(TranslateTransform.XProperty, x);
        fe.BeginAnimation(UIElement.OpacityProperty, o);
    }

    /// <summary>
    /// Conta paga (8.3): um risco atravessa a linha (250 ms) e a linha some (250 ms). Devolve o que desfaz o sumiço,
    /// para chamar depois que a lista se refizer (a linha da tabela é reaproveitada).
    /// </summary>
    public static async Task<Action?> RiscarESumirAsync(FrameworkElement linha)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !linha.IsVisible || AdornerLayer.GetAdornerLayer(linha) is not { } camada) return null;
        var risco = new Risco(linha);
        camada.Add(risco);
        risco.BeginAnimation(Risco.ProgressoProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)) { BeginTime = TimeSpan.FromMilliseconds(250) };
        linha.BeginAnimation(UIElement.OpacityProperty, some);
        risco.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)) { BeginTime = TimeSpan.FromMilliseconds(250) });
        await Task.Delay(520);
        return () =>
        {
            camada.Remove(risco);
            linha.BeginAnimation(UIElement.OpacityProperty, null);
        };
    }

    private sealed class Risco : Adorner
    {
        public static readonly DependencyProperty ProgressoProperty = DependencyProperty.Register(
            "Progresso", typeof(double), typeof(Risco), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly Pen _caneta;

        public Risco(UIElement alvo) : base(alvo)
        {
            IsHitTestVisible = false;
            var cor = (alvo as FrameworkElement)?.TryFindResource("CorTexto") as SolidColorBrush ?? Brushes.Gray;
            _caneta = new Pen(cor, 1.6);
            _caneta.Freeze();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var t = (double)GetValue(ProgressoProperty);
            var r = AdornedElement.RenderSize;
            var y = Math.Round(r.Height / 2) + 0.5;
            dc.DrawLine(_caneta, new Point(8, y), new Point(8 + (r.Width - 16) * t, y));
        }
    }

    /// <summary>"Pop": cresce de 0,85 a 1 passando um pouco (300 ms), com fade e um brilho azul de leve.</summary>
    public static void Pop(FrameworkElement fe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var s = new ScaleTransform(0.85, 0.85);
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        var antes = fe.RenderTransform;
        fe.RenderTransform = s;
        var cresce = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } };
        cresce.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, s)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop });
        Piscar(fe, Color.FromRgb(0x25, 0x63, 0xEB), TimeSpan.FromMilliseconds(800), forte: false);
    }

    /// <summary>Pulsa uma vez quando a tela abre (ex.: o contador "precisam de atenção"): cresce 4% e volta, 450 ms.</summary>
    public static readonly DependencyProperty PulsarAoAbrirProperty = DependencyProperty.RegisterAttached(
        "PulsarAoAbrir", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarPulsar));

    public static bool GetPulsarAoAbrir(DependencyObject o) => (bool)o.GetValue(PulsarAoAbrirProperty);
    public static void SetPulsarAoAbrir(DependencyObject o, bool v) => o.SetValue(PulsarAoAbrirProperty, v);

    private static void AoLigarPulsar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not true) return;
        // Selo pequeno pulsa mais (18%), para ser visto; faixa ou texto largo, só 4%.
        fe.Loaded += (_, _) => Pulsar(fe, fe.ActualWidth is > 0 and < 80 ? 0.18 : 0.04);
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true && fe.IsLoaded)
                fe.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Pulsar(fe, fe.ActualWidth is > 0 and < 80 ? 0.18 : 0.04));
        };
    }

    public static void Pulsar(FrameworkElement fe, double quanto = 0.04)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var s = new ScaleTransform();
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        var antes = fe.RenderTransform;
        fe.RenderTransform = s;
        var pulso = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(450), BeginTime = TimeSpan.FromMilliseconds(200) };
        pulso.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        pulso.KeyFrames.Add(new EasingDoubleKeyFrame(1 + quanto, KeyTime.FromPercent(0.4), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        pulso.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        pulso.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, s)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, pulso);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, pulso);
    }

    // ===================== piscar quando o valor muda =====================

    /// <summary>
    /// Num TextBlock: quando o texto muda (ex.: a diferença do caixa), pisca de leve na cor do próprio texto, para o
    /// olho achar o que mudou.
    /// </summary>
    public static readonly DependencyProperty PiscarAoMudarProperty = DependencyProperty.RegisterAttached(
        "PiscarAoMudar", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarPiscarAoMudar));

    public static bool GetPiscarAoMudar(DependencyObject o) => (bool)o.GetValue(PiscarAoMudarProperty);
    public static void SetPiscarAoMudar(DependencyObject o, bool v) => o.SetValue(PiscarAoMudarProperty, v);

    private static readonly System.ComponentModel.DependencyPropertyDescriptor DescTexto =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void AoLigarPiscarAoMudar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb || e.NewValue is not true) return;
        DescTexto.AddValueChanged(tb, (_, _) =>
        {
            if (!tb.IsLoaded || DependencyPropertyHelper.GetValueSource(tb, TextBlock.TextProperty).IsAnimated) return;
            // Espera o estilo trocar a cor (o gatilho do Tag vem junto) e pisca na cor nova.
            tb.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                if (tb.Foreground is SolidColorBrush cor && !string.IsNullOrWhiteSpace(tb.Text))
                    Piscar(tb, cor.Color, TimeSpan.FromMilliseconds(600), forte: false);
            });
        });
    }

    // ===================== tremer e piscar =====================

    /// <summary>O campo treme (350 ms) e fica vermelho por um instante.</summary>
    public static void Tremer(FrameworkElement campo, Color? cor = null)
    {
        Piscar(campo, cor ?? Vermelho, TimeSpan.FromMilliseconds(650), forte: true);
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var desloc = campo.RenderTransform as TranslateTransform;
        if (desloc is null || desloc.IsFrozen)
        {
            desloc = new TranslateTransform();
            campo.RenderTransform = desloc;
        }
        var treme = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(350), FillBehavior = FillBehavior.Stop };
        var passos = new[] { 0, -8, 8, -6, 6, -3, 3, 0 };
        for (var i = 0; i < passos.Length; i++)
            treme.KeyFrames.Add(new LinearDoubleKeyFrame(passos[i], KeyTime.FromPercent((double)i / (passos.Length - 1))));
        desloc.BeginAnimation(TranslateTransform.XProperty, treme);
    }

    /// <summary>
    /// Um brilho por cima do elemento (borda e fundo leve na <paramref name="cor"/>) que se apaga em
    /// <paramref name="duracao"/>. Um brilho novo no mesmo elemento troca o anterior.
    /// </summary>
    public static void Piscar(FrameworkElement alvo, Color cor, TimeSpan? duracao = null, bool forte = true)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !alvo.IsVisible) return;
        if (AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return;
        foreach (var velho in camada.GetAdorners(alvo)?.OfType<Brilho>() ?? Enumerable.Empty<Brilho>())
            camada.Remove(velho);
        var brilho = new Brilho(alvo, cor, forte);
        camada.Add(brilho);
        var apaga = new DoubleAnimation(1, 0, duracao ?? TimeSpan.FromMilliseconds(500)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        apaga.Completed += (_, _) => camada.Remove(brilho);
        brilho.BeginAnimation(UIElement.OpacityProperty, apaga);
    }

    private sealed class Brilho : Adorner
    {
        private readonly Brush _fundo;
        private readonly Pen _borda;
        private readonly double _raio;

        public Brilho(UIElement alvo, Color cor, bool forte) : base(alvo)
        {
            IsHitTestVisible = false;
            _fundo = new SolidColorBrush(Color.FromArgb(forte ? (byte)0x30 : (byte)0x38, cor.R, cor.G, cor.B));
            _fundo.Freeze();
            _borda = new Pen(new SolidColorBrush(Color.FromArgb(forte ? (byte)0xE6 : (byte)0x00, cor.R, cor.G, cor.B)), 2);
            _borda.Freeze();
            _raio = alvo is Control c && c.Template?.FindName("ContentBorder", c) is Border b ? b.CornerRadius.TopLeft : 6;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(AdornedElement.RenderSize);
            if (r.Width < 1 || r.Height < 1) return;
            r.Inflate(-1, -1);
            dc.DrawRoundedRectangle(_fundo, _borda, r, _raio, _raio);
        }
    }

    // ===================== leitor de código de barras =====================

    private static bool _leitorLigado;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, Digitacao> Digitacoes = new();

    private sealed class Digitacao
    {
        public long Ultima;
        public int Rapidas;
    }

    /// <summary>Uma digitação de leitor: pelo menos 6 caracteres seguidos com menos de 40 ms entre eles, e então Enter.</summary>
    public const int MinimoDeCaracteres = 6;
    public static readonly TimeSpan IntervaloDoLeitor = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// Liga em todo o programa: quando um leitor de código de barras "digita" num campo (muito rápido, terminando em
    /// Enter), o campo dá um flash verde. Chamado uma vez ao abrir.
    /// </summary>
    public static void LigarLeitorDeCodigo()
    {
        if (_leitorLigado) return;
        _leitorLigado = true;
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewTextInputEvent, new TextCompositionEventHandler((s, e) =>
        {
            if (s is TextBox caixa) Tecla(caixa, e.Text.Length > 0 ? e.Timestamp : 0);
        }), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, e) =>
        {
            if (s is TextBox caixa && e.Key is Key.Enter or Key.Return) Enter(caixa, e.Timestamp);
        }), handledEventsToo: true);
    }

    /// <summary>Registra um caractere digitado no instante <paramref name="ms"/> (o relógio dos eventos, em ms).</summary>
    public static void Tecla(TextBox caixa, long ms)
    {
        var d = Digitacoes.GetOrCreateValue(caixa);
        d.Rapidas = d.Ultima != 0 && ms - d.Ultima <= IntervaloDoLeitor.TotalMilliseconds ? d.Rapidas + 1 : 1;
        d.Ultima = ms;
    }

    /// <summary>Enter: se veio de um leitor, o flash verde. Devolve se reconheceu a leitura.</summary>
    public static bool Enter(TextBox caixa, long ms)
    {
        if (!Digitacoes.TryGetValue(caixa, out var d)) return false;
        var leitor = d.Rapidas >= MinimoDeCaracteres && ms - d.Ultima <= 150;
        d.Rapidas = 0;
        d.Ultima = 0;
        if (leitor) Piscar(caixa, Verde, TimeSpan.FromMilliseconds(450));
        return leitor;
    }
}
