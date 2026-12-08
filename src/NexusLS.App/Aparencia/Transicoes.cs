using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Seção 8.2, nº 3 do VISUAL_NOVO: troca suave de telas e esqueleto de carregamento.
/// <list type="bullet">
/// <item><c>aparencia:Transicoes.TrocaDeTela="True"</c> no ContentControl das telas: a tela nova entra com fade e
/// 8 px de baixo para cima (250 ms). Se ela ainda está buscando os dados (<see cref="ViewModelBase.CarregandoTela"/>)
/// por mais de 120 ms, aparece o <see cref="EsqueletoCarregando"/>; quando os dados chegam, os blocos da tela entram
/// um depois do outro (350 ms, 50 ms de intervalo).</item>
/// <item><c>aparencia:Transicoes.DestaqueDeslizante="True"</c> nos botões do menu: o fundo e o pilar azul do item
/// aberto deslizam do item anterior até o novo (320 ms) em vez de pular.</item>
/// </list>
/// Nada disso segura o teclado, e no modo leve tudo aparece direto.
/// </summary>
public static class Transicoes
{
    private static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(120);

    // ===================== troca de telas =====================

    public static readonly DependencyProperty TrocaDeTelaProperty = DependencyProperty.RegisterAttached(
        "TrocaDeTela", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, AoLigarTroca));

    public static bool GetTrocaDeTela(DependencyObject o) => (bool)o.GetValue(TrocaDeTelaProperty);
    public static void SetTrocaDeTela(DependencyObject o, bool v) => o.SetValue(TrocaDeTelaProperty, v);

    private static readonly DependencyPropertyDescriptor DescritorConteudo =
        DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl));

    private static void AoLigarTroca(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContentControl cc) return;
        if ((bool)e.NewValue) DescritorConteudo.AddValueChanged(cc, AoTrocarConteudo);
        else DescritorConteudo.RemoveValueChanged(cc, AoTrocarConteudo);
    }

    private static void AoTrocarConteudo(object? sender, EventArgs e)
    {
        if (sender is not ContentControl cc) return;
        Esqueleto.Tirar(cc);
        cc.BeginAnimation(UIElement.OpacityProperty, null);
        cc.Opacity = 1;
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;

        if (cc.Content is ViewModelBase { CarregandoTela: true } vm)
        {
            EsperarDados(cc, vm);
            return;
        }
        Entrar(cc, cc, TimeSpan.FromMilliseconds(250));
    }

    /// <summary>Esconde a tela enquanto os dados não chegam; passado o tempo de espera, mostra o esqueleto.</summary>
    private static void EsperarDados(ContentControl cc, ViewModelBase vm)
    {
        cc.Opacity = 0;
        var relogio = new DispatcherTimer(DispatcherPriority.Background, cc.Dispatcher) { Interval = Espera };
        PropertyChangedEventHandler? aoMudar = null;

        DispatcherTimer? limite = null;
        var feito = false;

        void Pronto(bool comEsqueleto)
        {
            if (feito) return;
            feito = true;
            relogio.Stop();
            limite?.Stop();
            vm.PropertyChanged -= aoMudar;
            if (!ReferenceEquals(cc.Content, vm)) return; // já trocou de tela de novo
            Esqueleto.Tirar(cc);
            cc.Opacity = 1;
            // Espera a tela montar os dados (layout) e então solta os blocos um a um.
            cc.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (comEsqueleto) EntrarEmCascata(cc);
                else Entrar(cc, cc, TimeSpan.FromMilliseconds(250));
            });
        }

        aoMudar = (_, a) =>
        {
            if (a.PropertyName == nameof(ViewModelBase.CarregandoTela) && !vm.CarregandoTela) Pronto(relogio.Tag is true);
        };
        vm.PropertyChanged += aoMudar;
        relogio.Tick += (_, _) =>
        {
            relogio.Stop();
            if (!vm.CarregandoTela || !ReferenceEquals(cc.Content, vm)) return;
            relogio.Tag = true;
            Esqueleto.Mostrar(cc);
        };
        relogio.Start();
        // Proteção: se a busca travar, a tela aparece assim mesmo depois de 8 s (nunca fica só o esqueleto).
        limite = new DispatcherTimer(DispatcherPriority.Background, cc.Dispatcher) { Interval = TimeSpan.FromSeconds(8) };
        limite.Tick += (_, _) => { limite!.Stop(); if (vm.CarregandoTela) Pronto(true); };
        limite.Start();
        if (!vm.CarregandoTela) Pronto(false); // terminou entre a troca e agora
    }

    /// <summary>Fade + 8 px de baixo para cima. <paramref name="alvo"/> recebe a opacidade e o deslocamento.</summary>
    private static void Entrar(ContentControl cc, UIElement alvo, TimeSpan duracao, TimeSpan? atraso = null)
    {
        var curva = new CurvaCss(0.2, 0.8, 0.2, 1); // igual ao protótipo (animacoes.html, ideia 3)
        var fade = new DoubleAnimation(0, 1, duracao) { EasingFunction = curva, BeginTime = atraso, FillBehavior = FillBehavior.Stop };
        alvo.BeginAnimation(UIElement.OpacityProperty, fade);

        if (alvo.RenderTransform is TranslateTransform { IsFrozen: false } ou)
        {
            ou.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, duracao) { EasingFunction = curva, BeginTime = atraso, FillBehavior = FillBehavior.Stop });
        }
        else if (alvo.RenderTransform is null || alvo.RenderTransform == Transform.Identity)
        {
            var t = new TranslateTransform();
            alvo.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, duracao) { EasingFunction = curva, BeginTime = atraso, FillBehavior = FillBehavior.Stop });
        }
        _ = cc;
    }

    /// <summary>Depois do esqueleto: cada bloco de cima da tela entra um depois do outro.</summary>
    private static void EntrarEmCascata(ContentControl cc)
    {
        var raiz = RaizDaTela(cc);
        if (raiz is null) { Entrar(cc, cc, TimeSpan.FromMilliseconds(350)); return; }
        var blocos = raiz.Children.OfType<UIElement>().Where(b => b.Visibility == Visibility.Visible)
            .OrderBy(b => Grid.GetRow(b)).ThenBy(b => Grid.GetColumn(b)).Take(8).ToList();
        for (var i = 0; i < blocos.Count; i++)
            Entrar(cc, blocos[i], TimeSpan.FromMilliseconds(350), TimeSpan.FromMilliseconds(50 * i));
    }

    /// <summary>O painel de cima da tela (o Grid/StackPanel de dentro do UserControl).</summary>
    private static Panel? RaizDaTela(DependencyObject cc)
    {
        DependencyObject atual = cc;
        for (var nivel = 0; nivel < 8; nivel++)
        {
            if (VisualTreeHelper.GetChildrenCount(atual) == 0) return null;
            atual = VisualTreeHelper.GetChild(atual, 0);
            if (atual is UserControl { Content: Panel p }) return p.Children.Count > 1 ? p : RaizDeDentro(p);
        }
        return null;
    }

    private static Panel? RaizDeDentro(Panel p) =>
        p.Children.Count == 1 && p.Children[0] is Panel dentro && dentro.Children.Count > 1 ? dentro : p;

    /// <summary>O esqueleto vai numa camada por cima da área da tela (a tela em si fica invisível embaixo).</summary>
    private sealed class Esqueleto : Adorner
    {
        private readonly EsqueletoCarregando _desenho = new();
        private readonly VisualCollection _filhos;

        private Esqueleto(UIElement alvo) : base(alvo)
        {
            _filhos = new VisualCollection(this) { _desenho };
            IsHitTestVisible = false;
        }

        public static void Mostrar(UIElement alvo)
        {
            if (AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return;
            Tirar(alvo);
            camada.Add(new Esqueleto(alvo));
        }

        public static void Tirar(UIElement alvo)
        {
            if (AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return;
            foreach (var a in camada.GetAdorners(alvo)?.OfType<Esqueleto>().ToList() ?? []) camada.Remove(a);
        }

        protected override int VisualChildrenCount => _filhos.Count;
        protected override Visual GetVisualChild(int index) => _filhos[index];

        protected override Size MeasureOverride(Size constraint)
        {
            _desenho.Measure(AdornedElement.RenderSize);
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _desenho.Arrange(new Rect(AdornedElement.RenderSize));
            return finalSize;
        }
    }

    // ===================== destaque do menu =====================

    public static readonly DependencyProperty DestaqueDeslizanteProperty = DependencyProperty.RegisterAttached(
        "DestaqueDeslizante", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, AoLigarDestaque));

    public static bool GetDestaqueDeslizante(DependencyObject o) => (bool)o.GetValue(DestaqueDeslizanteProperty);
    public static void SetDestaqueDeslizante(DependencyObject o, bool v) => o.SetValue(DestaqueDeslizanteProperty, v);

    private static readonly DependencyPropertyDescriptor DescritorBorda =
        DependencyPropertyDescriptor.FromProperty(Control.BorderBrushProperty, typeof(Control));

    /// <summary>O item aberto por último em cada janela (para saber de onde o destaque sai).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, WeakReference<Button>> Ativos = new();

    private static void AoLigarDestaque(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button b || !(bool)e.NewValue) return;
        DescritorBorda.AddValueChanged(b, AoMudarBorda);
        b.Loaded += (_, _) => { if (EstaAtivo(b) && Window.GetWindow(b) is { } w) Ativos.AddOrUpdate(w, new WeakReference<Button>(b)); };
    }

    /// <summary>O item aberto é o que tem o pilar (BorderBrush) pintado; os outros ficam transparentes.</summary>
    private static bool EstaAtivo(Button b) => b.BorderBrush is SolidColorBrush { Color.A: > 0 };

    private static void AoMudarBorda(object? sender, EventArgs e)
    {
        if (sender is not Button novo || !EstaAtivo(novo) || Window.GetWindow(novo) is not { } janela) return;
        Ativos.TryGetValue(janela, out var anteriorRef);
        Ativos.AddOrUpdate(janela, new WeakReference<Button>(novo));
        if (anteriorRef is null || !anteriorRef.TryGetTarget(out var anterior) || ReferenceEquals(anterior, novo)) return;
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !anterior.IsVisible || !novo.IsVisible) return;

        double distancia;
        try { distancia = anterior.TranslatePoint(new Point(0, 0), novo).Y; }
        catch (InvalidOperationException) { return; } // não estão na mesma árvore
        if (Math.Abs(distancia) < 1 || Math.Abs(distancia) > 1200) return;

        var curva = new CurvaCss(0.2, 0.8, 0.2, 1);
        foreach (var nome in new[] { "fundo", "pilar" })
        {
            if (novo.Template?.FindName(nome, novo) is not FrameworkElement parte) continue;
            var t = new TranslateTransform();
            parte.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(distancia, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = curva });
        }
    }
}
