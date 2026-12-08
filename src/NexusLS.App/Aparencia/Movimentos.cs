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
        // protótipo (animacoes2.html, PDV): desce 10 px em 0,4 s e fica verde, que some em 1,1 s (segura até 30%)
        var desloc = new TranslateTransform(0, -10);
        linha.RenderTransform = desloc;
        var suave = new CurvaCss(0.2, 0.8, 0.2, 1);
        var entra = new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(400)) { EasingFunction = suave };
        entra.Completed += (_, _) => linha.ClearValue(UIElement.RenderTransformProperty);
        desloc.BeginAnimation(TranslateTransform.YProperty, entra);
        linha.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)) { EasingFunction = suave, FillBehavior = FillBehavior.Stop });
        Piscar(linha, Verde, TimeSpan.FromMilliseconds(1100), forte: false, segura: 0.3);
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
            var tempo = TimeSpan.FromMilliseconds(300); // protótipo: entra .3s, descendo 10 px
            var desloc = new TranslateTransform(0, -10);
            item.RenderTransform = desloc;
            var sobe = new DoubleAnimation(-10, 0, tempo) { BeginTime = atraso, EasingFunction = CurvaCss.Ease };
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
        // protótipo (animacoes2.html): cresce de 96% e sobe 6 px em 0,18 s
        var tempo = TimeSpan.FromMilliseconds(180);
        var suave = new CurvaCss(0.2, 0.8, 0.2, 1);
        var s = new ScaleTransform(0.96, 0.96);
        var sob = new TranslateTransform(0, 6);
        conteudo.RenderTransformOrigin = new Point(0.5, 0.5);
        var antes = conteudo.RenderTransform;
        var grupo = new TransformGroup { Children = { s, sob } };
        conteudo.RenderTransform = grupo;
        var cresce = new DoubleAnimation(0.96, 1, tempo) { EasingFunction = suave };
        cresce.Completed += (_, _) => { if (ReferenceEquals(conteudo.RenderTransform, grupo)) conteudo.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        sob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, tempo) { EasingFunction = suave });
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
        escuro.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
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
            var enche = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600))
            {
                BeginTime = TimeSpan.FromMilliseconds(600 * animadas),
                EasingFunction = new CurvaCss(0.4, 0, 0.2, 1) // protótipo: a trilha enche em 0,6 s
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
        var suave = new CurvaCss(0.2, 0.8, 0.2, 1);
        if (lado == "Cima")
        {
            // O vale sai da "fenda" como um tíquete impresso (protótipo: de −110% em 0,7 s), cortado na borda de cima.
            var altura = fe.ActualHeight > 0 ? fe.ActualHeight * 1.1 : 60;
            var corte = new TranslateTransform(0, altura);
            var antesCorte = fe.Clip;
            fe.Clip = new RectangleGeometry(new Rect(-4, 0, Math.Max(1, fe.ActualWidth) + 8, Math.Max(1, fe.ActualHeight) + 4)) { Transform = corte };
            desloc.Y = -altura;
            var desce = new DoubleAnimation(-altura, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = suave };
            desce.Completed += (_, _) =>
            {
                if (ReferenceEquals(fe.RenderTransform, desloc)) fe.RenderTransform = antes;
                fe.Clip = antesCorte;
            };
            corte.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(altura, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = suave });
            desloc.BeginAnimation(TranslateTransform.YProperty, desce);
            return;
        }
        if (lado == "Direita")
        {
            // Painel lateral desliza da direita (protótipo: de 100% em 0,35 s).
            var largura = fe.ActualWidth > 0 ? fe.ActualWidth : distancia;
            var vem = new DoubleAnimation(largura, 0, TimeSpan.FromMilliseconds(350)) { EasingFunction = suave };
            vem.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, desloc)) fe.RenderTransform = antes; };
            desloc.BeginAnimation(TranslateTransform.XProperty, vem);
            return;
        }
        var (prop, de) = lado switch
        {
            "Esquerda" => (TranslateTransform.XProperty, -distancia),
            "Baixo" => (TranslateTransform.YProperty, distancia),
            _ => (TranslateTransform.XProperty, distancia),
        };
        // passos do primeiro uso: 40 px de lado em 0,4 s com fade (protótipo)
        var anda = new DoubleAnimation(de, 0, TimeSpan.FromMilliseconds(400)) { EasingFunction = suave };
        anda.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, desloc)) fe.RenderTransform = antes; };
        desloc.BeginAnimation(prop, anda);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)) { EasingFunction = CurvaCss.Ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>
    /// "Troca com deslize": o conteúdo sai para a esquerda e o novo entra pela direita (120 + 220 ms), com um brilho
    /// verde no fim. O conteúdo já é o novo; o movimento só mostra que mudou (ex.: orçamento que virou pedido).
    /// </summary>
    public static void Trocar(FrameworkElement fe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        // protótipo (animacoes2.html, orçamento vira pedido): o cartão gira meia volta em 0,6 s e mostra o pedido.
        // O WPF não tem 3D simples aqui: a largura segue o |cos| do ângulo, que é o que se vê de frente.
        var escala = new ScaleTransform(1, 1);
        var antes = fe.RenderTransform;
        var origem = fe.RenderTransformOrigin;
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        fe.RenderTransform = escala;
        var curva = new CurvaCss(0.3, 0.7, 0.3, 1);
        var gira = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        const int passos = 24;
        for (var k = 0; k <= passos; k++)
        {
            var t = (double)k / passos;
            var angulo = Math.PI * curva.Ease(t);
            gira.KeyFrames.Add(new LinearDoubleKeyFrame(Math.Max(0.001, Math.Abs(Math.Cos(angulo))), KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600 * t))));
        }
        gira.Completed += (_, _) =>
        {
            if (!ReferenceEquals(fe.RenderTransform, escala)) return;
            fe.RenderTransform = antes;
            fe.RenderTransformOrigin = origem;
        };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, gira);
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
        // protótipo (animacoes3.html, Financeiro): risca em 0,3 s; a linha some em 0,3 s depois de 0,2 s
        risco.BeginAnimation(Risco.ProgressoProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = CurvaCss.Ease });
        var some = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = CurvaCss.Ease };
        linha.BeginAnimation(UIElement.OpacityProperty, some);
        risco.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = CurvaCss.Ease });
        await Task.Delay(560);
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
        // protótipo (animacoes3.html, Agenda): cresce do zero a partir do canto de cima, 0,45 s com mola
        var s = new ScaleTransform(0, 0);
        fe.RenderTransformOrigin = new Point(0, 0);
        var antes = fe.RenderTransform;
        fe.RenderTransform = s;
        var cresce = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CurvaCss(0.3, 1.6, 0.5, 1) };
        cresce.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, s)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CurvaCss(0.3, 1.6, 0.5, 1), FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Pulsa uma vez quando a tela abre (ex.: o contador "precisam de atenção"): cresce 4% e volta, 450 ms.</summary>
    public static readonly DependencyProperty PulsarAoAbrirProperty = DependencyProperty.RegisterAttached(
        "PulsarAoAbrir", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarPulsar));

    public static bool GetPulsarAoAbrir(DependencyObject o) => (bool)o.GetValue(PulsarAoAbrirProperty);
    public static void SetPulsarAoAbrir(DependencyObject o, bool v) => o.SetValue(PulsarAoAbrirProperty, v);

    private static void AoLigarPulsar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not true) return;
        // protótipo (animacoes2.html, Estoque): o contador pulsa a 112% duas vezes (0,9 s cada)
        fe.Loaded += (_, _) => Pulsar(fe);
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true && fe.IsLoaded)
                fe.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Pulsar(fe));
        };
        if (fe is TextBlock tb)
            DescritorTexto.AddValueChanged(tb, (_, _) => { if (tb.IsLoaded) Pulsar(tb); });
    }

    private static readonly System.ComponentModel.DependencyPropertyDescriptor DescritorTexto =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    public static void Pulsar(FrameworkElement fe, double quanto = 0.12)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var s = fe.RenderTransform as ScaleTransform;
        var antes = fe.RenderTransform;
        if (s is null || s.IsFrozen)
        {
            s = new ScaleTransform();
            fe.RenderTransformOrigin = new Point(0.5, 0.5);
            fe.RenderTransform = s;
        }
        else antes = null;
        var pulso = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900), RepeatBehavior = new RepeatBehavior(2), FillBehavior = FillBehavior.Stop };
        pulso.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        pulso.KeyFrames.Add(new EasingDoubleKeyFrame(1 + quanto, KeyTime.FromPercent(0.5), CurvaCss.Ease));
        pulso.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), CurvaCss.Ease));
        var alvo = s;
        pulso.Completed += (_, _) => { if (antes is not null && ReferenceEquals(fe.RenderTransform, alvo)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, pulso);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, pulso);
    }

    // ===================== selo "Nova versão" =====================

    /// <summary>O selo aparece crescendo (0,3 s com mola) e solta um anel uma vez só (protótipo animacoes3.html, "Aviso de versão").</summary>
    public static readonly DependencyProperty SeloNovoProperty = DependencyProperty.RegisterAttached(
        "SeloNovo", typeof(bool), typeof(Movimentos), new PropertyMetadata(false, AoLigarSeloNovo));

    public static bool GetSeloNovo(DependencyObject o) => (bool)o.GetValue(SeloNovoProperty);
    public static void SetSeloNovo(DependencyObject o, bool v) => o.SetValue(SeloNovoProperty, v);

    private static void AoLigarSeloNovo(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not true) return;
        fe.Loaded += (_, _) => { if (fe.IsVisible) SeloNovo(fe); };
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true && fe.IsLoaded)
                fe.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => SeloNovo(fe));
        };
    }

    public static void SeloNovo(FrameworkElement fe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var mola = new CurvaCss(0.3, 1.6, 0.5, 1);
        var s = new ScaleTransform(0.6, 0.6);
        var antes = fe.RenderTransform;
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        fe.RenderTransform = s;
        var cresce = new DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = mola };
        cresce.Completed += (_, _) => { if (ReferenceEquals(fe.RenderTransform, s)) fe.RenderTransform = antes; };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = mola, FillBehavior = FillBehavior.Stop });

        // anel: de 0 a 10 px em volta, apagando, 1 s depois de 0,35 s
        if (AdornerLayer.GetAdornerLayer(fe) is not { } camada) return;
        var cor = (fe as Border)?.Background is SolidColorBrush b ? b.Color : Color.FromRgb(0x2F, 0x7F, 0xC8);
        var anel = new Anel(fe, cor);
        camada.Add(anel);
        var abre = new DoubleAnimation(0, 10, TimeSpan.FromSeconds(1)) { BeginTime = TimeSpan.FromMilliseconds(350) };
        abre.Completed += (_, _) => camada.Remove(anel);
        anel.BeginAnimation(Anel.AberturaProperty, abre);
    }

    private sealed class Anel : Adorner
    {
        public static readonly DependencyProperty AberturaProperty = DependencyProperty.Register(
            "Abertura", typeof(double), typeof(Anel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly Color _cor;

        public Anel(UIElement alvo, Color cor) : base(alvo)
        {
            IsHitTestVisible = false;
            _cor = cor;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var a = (double)GetValue(AberturaProperty);
            if (a <= 0) return;
            var r = new Rect(AdornedElement.RenderSize);
            var raio = (AdornedElement as Border)?.CornerRadius.TopLeft ?? r.Height / 2;
            var alfa = (byte)(0xAA * (1 - a / 10));
            var caneta = new Pen(new SolidColorBrush(Color.FromArgb(alfa, _cor.R, _cor.G, _cor.B)), a);
            r.Inflate(a / 2, a / 2);
            dc.DrawRoundedRectangle(null, caneta, r, raio + a / 2, raio + a / 2);
        }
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
    public static void Tremer(FrameworkElement campo, Color? cor = null, int duracaoMs = 400, double amplitude = 6)
    {
        Piscar(campo, cor ?? Vermelho, TimeSpan.FromMilliseconds(650), forte: true);
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var desloc = campo.RenderTransform as TranslateTransform;
        if (desloc is null || desloc.IsFrozen)
        {
            desloc = new TranslateTransform();
            campo.RenderTransform = desloc;
        }
        // protótipo: 0,4 s; 20% e 60% a −6 px, 40% e 80% a +6 px
        var treme = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(duracaoMs), FillBehavior = FillBehavior.Stop };
        foreach (var (t, x) in new[] { (0.0, 0.0), (0.2, -amplitude), (0.4, amplitude), (0.6, -amplitude), (0.8, amplitude), (1.0, 0.0) })
            treme.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromPercent(t), CurvaCss.Ease));
        desloc.BeginAnimation(TranslateTransform.XProperty, treme);
    }

    /// <summary>
    /// Um brilho por cima do elemento (borda e fundo leve na <paramref name="cor"/>) que se apaga em
    /// <paramref name="duracao"/>. Um brilho novo no mesmo elemento troca o anterior.
    /// </summary>
    public static void Piscar(FrameworkElement alvo, Color cor, TimeSpan? duracao = null, bool forte = true, double segura = 0)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !alvo.IsVisible) return;
        if (AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return;
        foreach (var velho in camada.GetAdorners(alvo)?.OfType<Brilho>() ?? Enumerable.Empty<Brilho>())
            camada.Remove(velho);
        var brilho = new Brilho(alvo, cor, forte);
        camada.Add(brilho);
        var total = duracao ?? TimeSpan.FromMilliseconds(500);
        var apaga = new DoubleAnimationUsingKeyFrames { Duration = total };
        apaga.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (segura > 0) apaga.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(segura)));
        apaga.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), segura > 0 ? CurvaCss.Ease : new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        apaga.Completed += (_, _) => camada.Remove(brilho);
        brilho.BeginAnimation(UIElement.OpacityProperty, apaga);
    }

    /// <summary>
    /// Cobre o botão de verde com o <paramref name="texto"/> em branco (o "✓ Salvo"). Devolve o que tira a cobertura.
    /// </summary>
    public static Action? FicarVerde(FrameworkElement botao, string texto)
    {
        if (AdornerLayer.GetAdornerLayer(botao) is not { } camada) return null;
        var raio = 6.0;
        for (DependencyObject? o = botao; o is not null; o = VisualTreeHelper.GetChildrenCount(o) > 0 ? VisualTreeHelper.GetChild(o, 0) : null)
            if (o is Border { CornerRadius.TopLeft: > 0 } bd) { raio = bd.CornerRadius.TopLeft; break; }
        var capa = new Cobertura(botao, texto, raio);
        camada.Add(capa);
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
            capa.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        return () => camada.Remove(capa);
    }

    private sealed class Cobertura : Adorner
    {
        private readonly FormattedText _texto;
        private readonly double _raio;
        private static readonly Brush Fundo = Congelar(new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)));

        private static Brush Congelar(Brush b) { b.Freeze(); return b; }

        public Cobertura(FrameworkElement alvo, string texto, double raio) : base(alvo)
        {
            IsHitTestVisible = false;
            _raio = raio;
            var fonte = new Typeface(TextElement.GetFontFamily(alvo), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            _texto = new FormattedText(texto, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, fonte,
                TextElement.GetFontSize(alvo), Brushes.White, VisualTreeHelper.GetDpi(alvo).PixelsPerDip);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(AdornedElement.RenderSize);
            dc.DrawRoundedRectangle(Fundo, null, r, _raio, _raio);
            dc.DrawText(_texto, new Point((r.Width - _texto.Width) / 2, (r.Height - _texto.Height) / 2));
        }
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
