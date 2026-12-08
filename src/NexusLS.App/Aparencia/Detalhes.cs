using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Detalhes de canto da seção 8.7 (pequenos, em todo lugar): o sublinhado das abas desliza, etc.
/// Tudo respeita <see cref="GerenciadorDeDesempenho.AnimacoesAtivas"/>: desligado, fica como antes.
/// </summary>
public static class Detalhes
{
    // ==================== ABAS: O SUBLINHADO DESLIZA ====================

    public static readonly DependencyProperty SublinhadoDeslizanteProperty = DependencyProperty.RegisterAttached(
        "SublinhadoDeslizante", typeof(bool), typeof(Detalhes), new PropertyMetadata(false, AoLigarSublinhado));

    public static bool GetSublinhadoDeslizante(DependencyObject o) => (bool)o.GetValue(SublinhadoDeslizanteProperty);
    public static void SetSublinhadoDeslizante(DependencyObject o, bool v) => o.SetValue(SublinhadoDeslizanteProperty, v);

    public const int DuracaoSublinhado = 250; // protótipo: 0,25 s

    private static void AoLigarSublinhado(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TabControl abas) return;
        abas.SelectionChanged -= AoTrocarAba;
        if ((bool)e.NewValue) abas.SelectionChanged += AoTrocarAba;
    }

    private static void AoTrocarAba(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged sobe das listas de dentro das abas: só a troca da própria aba conta.
        if (!ReferenceEquals(e.OriginalSource, sender) || sender is not TabControl abas) return;
        if (e.RemovedItems.Count == 0 || e.AddedItems.Count == 0) return;
        DeslizarSublinhado(abas, Aba(abas, e.RemovedItems[0]), Aba(abas, e.AddedItems[0]));
    }

    private static TabItem? Aba(TabControl abas, object? item) =>
        item as TabItem ?? abas.ItemContainerGenerator.ContainerFromItem(item) as TabItem;

    /// <summary>Faz a linha correr da aba antiga até a nova. Devolve false quando não deu para animar.</summary>
    public static bool DeslizarSublinhado(TabControl abas, TabItem? antiga, TabItem? nova)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || antiga is null || nova is null || !abas.IsLoaded) return false;
        var tracoAntigo = Traco(antiga);
        var tracoNovo = Traco(nova);
        if (tracoAntigo is null || tracoNovo is null || tracoNovo.BorderThickness.Bottom <= 0) return false;
        var camada = AdornerLayer.GetAdornerLayer(abas);
        if (camada is null) return false;

        Rect Linha(Border b)
        {
            var p = b.TranslatePoint(new Point(0, 0), abas);
            var h = b.BorderThickness.Bottom;
            return new Rect(p.X, p.Y + b.ActualHeight - h, b.ActualWidth, h);
        }
        var de = Linha(tracoAntigo);
        var para = Linha(tracoNovo);

        foreach (var velho in camada.GetAdorners(abas)?.OfType<Sublinhado>().ToList() ?? new()) velho.Encerrar();
        var linha = new Sublinhado(abas, tracoNovo, de, para);
        camada.Add(linha);
        linha.Comecar(camada);
        return true;
    }

    private static Border? Traco(TabItem aba)
    {
        aba.ApplyTemplate();
        return aba.Template?.FindName("traco", aba) as Border;
    }

    /// <summary>A linha que corre por cima das abas; enquanto corre, a linha própria da aba nova fica escondida.</summary>
    private sealed class Sublinhado : Adorner
    {
        public static readonly DependencyProperty ProgressoProperty = DependencyProperty.Register(
            nameof(Progresso), typeof(double), typeof(Sublinhado),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly Border _traco;
        private readonly Rect _de, _para;
        private readonly Brush _cor;
        private AdornerLayer? _camada;

        public Sublinhado(UIElement alvo, Border traco, Rect de, Rect para) : base(alvo)
        {
            IsHitTestVisible = false;
            _traco = traco;
            _de = de;
            _para = para;
            _cor = traco.BorderBrush is SolidColorBrush s && s.Color.A > 0 ? s
                : (Brush?)traco.TryFindResource("CorPrimaria") ?? Brushes.DodgerBlue;
        }

        public double Progresso
        {
            get => (double)GetValue(ProgressoProperty);
            set => SetValue(ProgressoProperty, value);
        }

        public void Comecar(AdornerLayer camada)
        {
            _camada = camada;
            _traco.BorderBrush = Brushes.Transparent; // valor local vence o gatilho do modelo enquanto corre
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(DuracaoSublinhado))
            {
                EasingFunction = new CurvaCss(0.4, 0, 0.2, 1)
            };
            a.Completed += (_, _) => Encerrar();
            BeginAnimation(ProgressoProperty, a);
        }

        public void Encerrar()
        {
            _traco.ClearValue(Border.BorderBrushProperty);
            _camada?.Remove(this);
            _camada = null;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var p = Progresso;
            var x = _de.X + (_para.X - _de.X) * p;
            var w = _de.Width + (_para.Width - _de.Width) * p;
            var y = _de.Y + (_para.Y - _de.Y) * p;
            dc.DrawRectangle(_cor, null, new Rect(x, y, Math.Max(0, w), _para.Height));
        }
    }

    // ==================== SELOS DAS TECLAS (F1, F10…) ====================

    public static readonly Color Azul = Color.FromRgb(0x25, 0x63, 0xEB);

    /// <summary>
    /// Pisca em azul (150 ms) os selos visíveis da tecla apertada, para o caixa ver que o atalho pegou.
    /// Um selo é um TextBlock com o nome da tecla ("F8" ou "F8 / Espaço") dentro de uma borda. Devolve quantos piscaram.
    /// </summary>
    public static int PiscarSeloDaTecla(DependencyObject raiz, string tecla)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return 0;
        var n = 0;
        foreach (var t in Descendentes<TextBlock>(raiz))
        {
            if (!t.IsVisible || t.Text is not { Length: > 0 } texto) continue;
            if (!texto.Split('/').Select(p => p.Trim()).Contains(tecla, StringComparer.OrdinalIgnoreCase)) continue;
            if (VisualTreeHelper.GetParent(t) is not Border selo) continue;
            Movimentos.Piscar(selo, Azul, TimeSpan.FromMilliseconds(150));
            n++;
        }
        return n;
    }

    /// <summary>O nome que aparece no selo para a tecla (só as F1–F12; o F10 chega como tecla de sistema).</summary>
    public static string? NomeDaTecla(System.Windows.Input.KeyEventArgs e)
    {
        var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        return k is >= System.Windows.Input.Key.F1 and <= System.Windows.Input.Key.F12 ? k.ToString() : null;
    }

    public static IEnumerable<T> Descendentes<T>(DependencyObject raiz) where T : DependencyObject
    {
        var pilha = new Stack<DependencyObject>();
        pilha.Push(raiz);
        while (pilha.Count > 0)
        {
            var d = pilha.Pop();
            if (d is T t) yield return t;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) pilha.Push(VisualTreeHelper.GetChild(d, i));
        }
    }

    // ==================== BOTÕES: APERTAR ENCOLHE, FOCO DO TECLADO GANHA ANEL ====================

    private static bool _botoesLigados;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Controls.Primitives.ButtonBase, ScaleTransform> Apertos = new();
    public const double EscalaApertado = 0.97;

    /// <summary>Liga para todos os botões do app: apertar encolhe para 0,97; o foco vindo do teclado ganha um anel azul suave.</summary>
    public static void LigarBotoes()
    {
        if (_botoesLigados) return;
        _botoesLigados = true;
        var tipo = typeof(System.Windows.Controls.Primitives.ButtonBase);
        EventManager.RegisterClassHandler(tipo, UIElement.PreviewMouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((o, _) => Apertar(o, true)), true);
        EventManager.RegisterClassHandler(tipo, UIElement.PreviewMouseLeftButtonUpEvent, new System.Windows.Input.MouseButtonEventHandler((o, _) => Apertar(o, false)), true);
        EventManager.RegisterClassHandler(tipo, UIElement.MouseLeaveEvent, new System.Windows.Input.MouseEventHandler((o, _) => Apertar(o, false)), true);
        EventManager.RegisterClassHandler(tipo, UIElement.GotKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler(AoGanharFoco), true);
        EventManager.RegisterClassHandler(tipo, UIElement.LostKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler((o, _) => TirarAnel(o as UIElement)), true);
    }

    /// <summary>Encolhe (ou volta) o botão. Só mexe em botão sem outra transformação, para não brigar com outras animações.</summary>
    public static bool Apertar(object? o, bool apertado)
    {
        if (o is not System.Windows.Controls.Primitives.ButtonBase b) return false;
        if (!Apertos.TryGetValue(b, out var escala))
        {
            if (!apertado || !GerenciadorDeDesempenho.AnimacoesAtivas || !b.IsEnabled) return false;
            if (b.RenderTransform is not null && !b.RenderTransform.Value.IsIdentity) return false;
            if (b.RenderTransform is not null && b.RenderTransform != Transform.Identity && b.RenderTransform is not MatrixTransform) return false;
            escala = new ScaleTransform(1, 1);
            b.RenderTransformOrigin = new Point(0.5, 0.5);
            b.RenderTransform = escala;
            Apertos.Add(b, escala);
        }
        if (!ReferenceEquals(b.RenderTransform, escala)) return false;
        var alvo = apertado && GerenciadorDeDesempenho.AnimacoesAtivas ? EscalaApertado : 1.0;
        var a = new DoubleAnimation(alvo, TimeSpan.FromMilliseconds(apertado ? 70 : 120)) { EasingFunction = new QuadraticEase() };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        return true;
    }

    private static void AoGanharFoco(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (!ReferenceEquals(e.NewFocus, sender) || sender is not FrameworkElement fe) return;
        if (System.Windows.Input.InputManager.Current.MostRecentInputDevice is not System.Windows.Input.KeyboardDevice) return;
        PorAnel(fe);
    }

    /// <summary>O anel azul suave em volta do elemento com foco do teclado.</summary>
    public static bool PorAnel(FrameworkElement fe)
    {
        if (GerenciadorDeDesempenho.Leve || AdornerLayer.GetAdornerLayer(fe) is not { } camada) return false;
        if (camada.GetAdorners(fe)?.OfType<Anel>().Any() == true) return true;
        var anel = new Anel(fe);
        camada.Add(anel);
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
            anel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
        return true;
    }

    private static void TirarAnel(UIElement? e)
    {
        if (e is null || AdornerLayer.GetAdornerLayer(e) is not { } camada) return;
        foreach (var a in camada.GetAdorners(e)?.OfType<Anel>().ToList() ?? new()) camada.Remove(a);
    }

    private sealed class Anel : Adorner
    {
        private static readonly Pen Traco = Congelar(new Pen(new SolidColorBrush(Color.FromArgb(0x8C, 0x3B, 0x82, 0xF6)), 2.5));
        private readonly double _raio;

        public Anel(FrameworkElement alvo) : base(alvo)
        {
            IsHitTestVisible = false;
            _raio = (alvo is Control c ? c.Template?.FindName("ContentBorder", c) as Border : null)?.CornerRadius.TopLeft
                    ?? (VisualTreeHelper.GetChildrenCount(alvo) > 0 && VisualTreeHelper.GetChild(alvo, 0) is Border b ? b.CornerRadius.TopLeft : 6);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(AdornedElement.RenderSize);
            if (r.Width < 1 || r.Height < 1) return;
            r.Inflate(2, 2);
            dc.DrawRoundedRectangle(null, Traco, r, _raio + 2, _raio + 2);
        }

        private static Pen Congelar(Pen p) { p.Freeze(); return p; }
    }

    // ==================== "✓ SALVO" E "✓ COPIADO" ====================

    private static bool _confirmacoesLigadas;
    public static readonly TimeSpan TempoConfirmacao = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Liga para todos os botões: "Salvar…" vira "✓ Salvo" e "Copiar…" vira "✓ Copiado" por 1,5 s depois do clique,
    /// se o comando terminou sem erro e nenhum aviso de erro apareceu enquanto isso.
    /// </summary>
    public static void LigarConfirmacoes()
    {
        if (_confirmacoesLigadas) return;
        _confirmacoesLigadas = true;
        EventManager.RegisterClassHandler(typeof(Button), System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((o, _) => { if (o is Button b) b.Dispatcher.InvokeAsync(() => ConfirmarAsync(b)); }), true);
    }

    /// <summary>O texto de confirmação para o rótulo do botão (nulo quando o botão não é de salvar nem de copiar).</summary>
    public static string? Confirmacao(string? rotulo)
    {
        if (string.IsNullOrWhiteSpace(rotulo)) return null;
        var r = rotulo.Trim();
        // Estes abrem "Salvar como…" ou copiam de outro lugar: cancelar não é salvar.
        if (r.Contains("XML", StringComparison.OrdinalIgnoreCase) || r.Contains("LGPD") || r.StartsWith("Copiar da", StringComparison.OrdinalIgnoreCase)
            || r.StartsWith("Copiar de", StringComparison.OrdinalIgnoreCase)) return null;
        if (r.StartsWith("Salvar", StringComparison.OrdinalIgnoreCase)) return "✓ Salvo";
        if (r.StartsWith("Copiar", StringComparison.OrdinalIgnoreCase)) return "✓ Copiado";
        return null;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, object> Confirmando = new();

    public static async Task<bool> ConfirmarAsync(Button b)
    {
        if (GerenciadorDeDesempenho.Pausadas || b.Content is not string rotulo || Confirmacao(rotulo) is not { } texto) return false;
        if (Confirmando.TryGetValue(b, out _)) return false;
        var antes = Views.Avisos.Problemas;
        await Task.Yield(); // o botão executa o comando depois do evento Click
        try
        {
            if (b.Command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand { ExecutionTask: { } tarefa }) await tarefa;
            else await Task.Delay(60);
        }
        catch { return false; }
        if (Views.Avisos.Problemas != antes || !b.IsLoaded || !ReferenceEquals(b.Content, rotulo)) return false;

        Confirmando.AddOrUpdate(b, rotulo);
        var minimo = b.ReadLocalValue(FrameworkElement.MinWidthProperty);
        b.MinWidth = Math.Max(b.MinWidth, b.ActualWidth); // o botão não encolhe com o texto curto
        b.Content = texto;
        // protótipo: o botão fica verde com o texto branco enquanto mostra "✓ Salvo"
        var verde = Movimentos.FicarVerde(b, texto);
        await Task.Delay(TempoConfirmacao);
        verde?.Invoke();
        if (ReferenceEquals(b.Content, texto)) b.Content = rotulo;
        if (minimo == DependencyProperty.UnsetValue) b.ClearValue(FrameworkElement.MinWidthProperty);
        else b.MinWidth = (double)minimo;
        Confirmando.Remove(b);
        return true;
    }

    // ==================== CAMPO COM ERRO ====================

    private static readonly HashSet<string> Vazias = new(StringComparer.OrdinalIgnoreCase)
    { "para", "com", "sem", "uma", "esse", "este", "essa", "esta", "seu", "sua", "dos", "das", "que", "mais", "valor", "nome" };

    /// <summary>Palavras que contam para achar o campo: minúsculas, sem acento, com 3 letras ou mais.</summary>
    public static List<string> Palavras(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return new();
        var sem = new string(texto.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray());
        return sem.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 3).ToList();
    }

    /// <summary>O nome do campo: o nome de acessibilidade, a dica dentro dele ou o texto logo antes dele.</summary>
    public static string? RotuloDo(FrameworkElement campo)
    {
        var nome = System.Windows.Automation.AutomationProperties.GetName(campo);
        if (!string.IsNullOrWhiteSpace(nome)) return nome;
        if (campo is Wpf.Ui.Controls.TextBox { PlaceholderText: { Length: > 0 } dica }) return dica;
        DependencyObject d = campo;
        for (var nivel = 0; nivel < 3; nivel++)
        {
            var pai = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
            if (pai is null or Window) return null;
            if (pai is Panel p && d is UIElement u && p.Children.IndexOf(u) is var i and > 0)
            {
                for (var k = i - 1; k >= 0; k--)
                {
                    if (p.Children[k] is TextBlock { Text: { Length: > 0 } t }) return t;
                    if (p.Children[k] is Label { Content: string l }) return l;
                }
            }
            d = pai;
        }
        return null;
    }

    /// <summary>
    /// Acha o campo visível que a mensagem de erro cita (pelo nome do campo) e faz ele tremer, com a mensagem
    /// deslizando para baixo dele. Devolve o campo marcado, ou nulo quando nenhum combina.
    /// </summary>
    public static FrameworkElement? MarcarCampoComErro(DependencyObject raiz, string mensagem)
    {
        var doErro = Palavras(mensagem).Where(p => !Vazias.Contains(p)).ToHashSet();
        if (doErro.Count == 0) return null;
        FrameworkElement? melhor = null;
        var nota = 0;
        foreach (var c in Descendentes<Control>(raiz).Reverse())
        {
            if (c is not (TextBox or ComboBox or PasswordBox or DatePicker) || !c.IsVisible || !c.IsEnabled) continue;
            if (c is TextBox { IsReadOnly: true }) continue;
            if (c is TextBox && (Ancestral<ComboBox>(c) is not null || Ancestral<DatePicker>(c) is not null)) continue; // texto de dentro da caixa
            var n = Palavras(RotuloDo(c)).Count(p => !Vazias.Contains(p) && doErro.Contains(p));
            if (n > nota) { nota = n; melhor = c; }
        }
        if (melhor is null) return null;
        Movimentos.Tremer(melhor, duracaoMs: 350, amplitude: 5); // protótipo (animacoes-detalhes.html): 0,35 s, 5 px
        MostrarErroAbaixo(melhor, mensagem);
        return melhor;
    }

    private static T? Ancestral<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }

    /// <summary>A mensagem em vermelho, deslizando para baixo do campo; sai quando a pessoa mexe no campo ou em 5 s.</summary>
    public static void MostrarErroAbaixo(FrameworkElement campo, string mensagem)
    {
        if (AdornerLayer.GetAdornerLayer(campo) is not { } camada) return;
        foreach (var velha in camada.GetAdorners(campo)?.OfType<ErroAbaixo>().ToList() ?? new()) velha.Sair();
        var erro = new ErroAbaixo(campo, mensagem.Trim(), camada);
        camada.Add(erro);
        erro.Entrar();
    }

    private sealed class ErroAbaixo : Adorner
    {
        private readonly TextBlock _texto;
        private readonly TranslateTransform _desliza = new(0, -6);
        private readonly AdornerLayer _camada;
        private readonly FrameworkElement _campo;
        private readonly System.Windows.Threading.DispatcherTimer _tempo;

        public ErroAbaixo(FrameworkElement campo, string mensagem, AdornerLayer camada) : base(campo)
        {
            IsHitTestVisible = false;
            _campo = campo;
            _camada = camada;
            _texto = new TextBlock
            {
                Text = mensagem,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Movimentos.Vermelho),
                RenderTransform = _desliza,
                MaxWidth = Math.Max(160, campo.ActualWidth + 120)
            };
            AddVisualChild(_texto);
            _tempo = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _tempo.Tick += (_, _) => Sair();
            campo.PreviewKeyDown += AoMexer;
            if (campo is ComboBox cb) cb.SelectionChanged += AoMexer;
        }

        private void AoMexer(object? s, EventArgs e) => Sair();

        public void Entrar()
        {
            _tempo.Start();
            if (!GerenciadorDeDesempenho.AnimacoesAtivas) { _desliza.Y = 0; return; }
            _texto.Opacity = 0;
            // protótipo: a mensagem desce 4 px com fade em 0,2 s
            var dur = TimeSpan.FromMilliseconds(200);
            _desliza.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 0, dur) { EasingFunction = CurvaCss.Ease });
            _texto.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = CurvaCss.Ease });
        }

        public void Sair()
        {
            _tempo.Stop();
            _campo.PreviewKeyDown -= AoMexer;
            if (_campo is ComboBox cb) cb.SelectionChanged -= AoMexer;
            _camada.Remove(this);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _texto;

        protected override Size MeasureOverride(Size constraint)
        {
            _texto.Measure(new Size(_texto.MaxWidth, double.PositiveInfinity));
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var h = AdornedElement.RenderSize.Height;
            _texto.Arrange(new Rect(new Point(2, h + 3), _texto.DesiredSize));
            return finalSize;
        }
    }

    // ==================== VALOR SAINDO / ENTRANDO (GAVETA) ====================

    /// <summary>
    /// Um valor que voa junto do <paramref name="alvo"/>: saindo, parte dele e sobe sumindo; entrando, vem de cima e
    /// pousa nele. 1,1 s. Devolve false quando não deu para mostrar (animações desligadas, fora da tela).
    /// </summary>
    public static bool ValorVoando(FrameworkElement alvo, string texto, Color cor, bool entrando)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !alvo.IsVisible || AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return false;
        var voo = new Voando(alvo, texto, cor);
        camada.Add(voo);
        // protótipo (animacoes-detalhes.html, gaveta): 1,1 s; aparece no meio do caminho e some no fim
        var dur = TimeSpan.FromMilliseconds(1100);
        var curva = new CurvaCss(0.4, 0, 0.2, 1);
        var sobe = new DoubleAnimationUsingKeyFrames { Duration = dur };
        foreach (var (t, y) in entrando ? new[] { (0.0, -26.0), (0.5, -16.0), (1.0, 0.0) } : new[] { (0.0, 0.0), (0.5, -20.0), (1.0, -26.0) })
            sobe.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromPercent(t), curva));
        var some = new DoubleAnimationUsingKeyFrames { Duration = dur };
        some.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0), curva));
        some.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0.5), curva));
        some.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), curva));
        some.Completed += (_, _) => camada.Remove(voo);
        voo.Desloca.BeginAnimation(TranslateTransform.YProperty, sobe);
        voo.BeginAnimation(UIElement.OpacityProperty, some);
        return true;
    }

    private sealed class Voando : Adorner
    {
        private readonly TextBlock _texto;
        public TranslateTransform Desloca { get; } = new();

        public Voando(FrameworkElement alvo, string texto, Color cor) : base(alvo)
        {
            IsHitTestVisible = false;
            _texto = new TextBlock
            {
                Text = texto, FontWeight = FontWeights.Bold, FontSize = Math.Max(12, (alvo as TextBlock)?.FontSize ?? 13),
                Foreground = new SolidColorBrush(cor), RenderTransform = Desloca,
            };
            AddVisualChild(_texto);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _texto;

        protected override Size MeasureOverride(Size constraint)
        {
            _texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var s = AdornedElement.RenderSize;
            var d = _texto.DesiredSize;
            _texto.Arrange(new Rect(new Point(s.Width - d.Width, (s.Height - d.Height) / 2), d));
            return finalSize;
        }
    }

    // ==================== MENUS SUSPENSOS E DICAS ====================

    private static bool _menusLigados;
    public const int DuracaoMenu = 120;

    /// <summary>Menus de contexto e listas suspensas abrem crescendo (0,96 → 1, 120 ms); as dicas entram com fade.</summary>
    public static void LigarMenusEDicas()
    {
        if (_menusLigados) return;
        _menusLigados = true;
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((o, _) => { if (o is FrameworkElement f) Crescer(f); }));
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((o, _) =>
        {
            if (o is UIElement t && GerenciadorDeDesempenho.AnimacoesAtivas)
                t.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(DuracaoMenu)));
        }));
        EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((o, _) =>
        {
            if (o is not ComboBox cb || Ligados.TryGetValue(cb, out object? _)) return;
            Ligados.Add(cb, true);
            cb.DropDownOpened += (_, _) =>
            {
                if (cb.Template?.FindName("PART_Popup", cb) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement filho }) Crescer(filho);
            };
        }));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> Ligados = new();

    /// <summary>O elemento cresce de 0,96 a 1 com fade, a partir do canto de cima (de onde o botão está).</summary>
    public static bool Crescer(FrameworkElement f)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return false;
        if (f.RenderTransform is not ScaleTransform escala || escala.IsFrozen)
        {
            if (f.RenderTransform is not null && !f.RenderTransform.Value.IsIdentity) return false;
            escala = new ScaleTransform(1, 1);
            f.RenderTransform = escala;
        }
        f.RenderTransformOrigin = new Point(0, 0); // cresce a partir do canto do botão, como no protótipo
        var dur = TimeSpan.FromMilliseconds(DuracaoMenu);
        var cresce = new DoubleAnimation(0.96, 1, dur) { EasingFunction = CurvaCss.Ease };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        f.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = CurvaCss.Ease });
        return true;
    }

    // ==================== TABELAS ====================

    private static bool _tabelasLigadas;
    private static readonly System.Windows.Media.Effects.DropShadowEffect SombraCabecalho = CriarSombra();

    private static System.Windows.Media.Effects.DropShadowEffect CriarSombra()
    {
        var e = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 2, Direction = 270, Opacity = 0.16 };
        e.Freeze();
        return e;
    }

    /// <summary>
    /// Para todas as tabelas: rolando, o cabeçalho ganha uma sombra fina; ordenando, a setinha gira; filtrando (a lista
    /// é refeita), a tabela troca com um fade curto.
    /// </summary>
    public static void LigarTabelas()
    {
        if (_tabelasLigadas) return;
        _tabelasLigadas = true;
        EventManager.RegisterClassHandler(typeof(DataGrid), FrameworkElement.LoadedEvent, new RoutedEventHandler((o, _) => { if (o is DataGrid g) LigarTabela(g); }));
    }

    public static void LigarTabela(DataGrid g)
    {
        if (Ligados.TryGetValue(g, out object? _)) return;
        Ligados.Add(g, true);
        var carregada = DateTime.UtcNow;
        g.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.VerticalChange != 0 || e.ExtentHeightChange != 0) SombraNoCabecalho(g, e.VerticalOffset > 0.5);
        }));
        g.Sorting += (_, e) =>
        {
            var coluna = e.Column;
            g.Dispatcher.BeginInvoke(() => GirarSeta(g, coluna), System.Windows.Threading.DispatcherPriority.Loaded);
        };
        ((System.Collections.Specialized.INotifyCollectionChanged)g.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Reset) return;
            if (!g.IsVisible || (DateTime.UtcNow - carregada).TotalMilliseconds < 500 || !GerenciadorDeDesempenho.AnimacoesAtivas) return;
            g.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(160)));
        };
    }

    /// <summary>Liga ou desliga a sombra fina embaixo do cabeçalho. Devolve se ficou com sombra.</summary>
    public static bool SombraNoCabecalho(DataGrid g, bool rolada)
    {
        var cab = Descendentes<System.Windows.Controls.Primitives.DataGridColumnHeadersPresenter>(g).FirstOrDefault();
        if (cab is null) return false;
        var com = rolada && !GerenciadorDeDesempenho.Leve;
        cab.Effect = com ? SombraCabecalho : null;
        if (com) Panel.SetZIndex(cab, 1);
        return com;
    }

    /// <summary>A setinha de ordenar da coluna dá meia-volta (180°, 200 ms) até a direção nova.</summary>
    public static bool GirarSeta(DataGrid g, DataGridColumn coluna)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return false;
        var cab = Descendentes<System.Windows.Controls.Primitives.DataGridColumnHeader>(g).FirstOrDefault(h => ReferenceEquals(h.Column, coluna));
        if (cab is null) return false;
        var seta = Descendentes<FrameworkElement>(cab).FirstOrDefault(f => f.IsVisible && f.Name.Contains("Sort", StringComparison.OrdinalIgnoreCase));
        if (seta is null) return false;
        var giro = new RotateTransform();
        seta.RenderTransformOrigin = new Point(0.5, 0.5);
        seta.RenderTransform = giro;
        giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(180, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = CurvaCss.Ease }); // protótipo: 0,25 s
        return true;
    }
}
