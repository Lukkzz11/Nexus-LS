using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NexusLS.App.Aparencia;

/// <summary>
/// "Painel que acorda" (seção 8.2, nº 6 do VISUAL_NOVO), ligado no XAML com <c>aparencia:Painel.Efeito</c>:
/// <list type="bullet">
/// <item><c>Conta</c> (TextBlock): o número sobe contando até o valor em 1,1 s, desacelerando. Funciona com
/// <c>Text</c> ligado ou com o primeiro <c>Run</c> que tem número (os centavos pequenos ficam parados).</item>
/// <item><c>Barra</c> (em pé) e <c>BarraDeitada</c>: a barra cresce do zero; numa lista, uma depois da outra (60 ms).</item>
/// <item><c>ContaRapida</c>: igual à Conta, em 0,7 s (o fim da venda no PDV).</item>
/// <item><c>Placar</c> (TextBlock): o total do PDV rola do valor antigo até o novo a cada item (0,4 s); ao abrir não conta.</item>
/// <item><c>Depois</c>: aparece por último (a variação "▲ 12%"), quando a contagem termina.</item>
/// </list>
/// Anima ao abrir a tela e quando o valor muda (trocar o período). O texto ligado nunca é trocado: a contagem é uma
/// animação por cima dele e, no fim, fica o valor de verdade. No modo leve aparece o valor direto.
/// </summary>
public static class Painel
{
    public static readonly TimeSpan Duracao = TimeSpan.FromSeconds(1.1);
    private static readonly CultureInfo PtBr = new("pt-BR");
    private static readonly Regex Numero = new(@"-?\d{1,3}(?:\.\d{3})+(?:,\d+)?|-?\d+(?:,\d+)?", RegexOptions.Compiled);

    public static readonly DependencyProperty EfeitoProperty = DependencyProperty.RegisterAttached(
        "Efeito", typeof(string), typeof(Painel), new PropertyMetadata(null, AoLigar));

    public static string? GetEfeito(DependencyObject o) => (string?)o.GetValue(EfeitoProperty);
    public static void SetEfeito(DependencyObject o, string? v) => o.SetValue(EfeitoProperty, v);

    /// <summary>O último texto já contado, para a volta da animação (fim) não contar de novo.</summary>
    private static readonly DependencyProperty ContadoProperty = DependencyProperty.RegisterAttached(
        "Contado", typeof(string), typeof(Painel), new PropertyMetadata(null));

    /// <summary>A escala do crescimento guardada na barra (para não empilhar outra a cada Loaded).</summary>
    private static readonly DependencyProperty EscalaProperty = DependencyProperty.RegisterAttached(
        "Escala", typeof(ScaleTransform), typeof(Painel), new PropertyMetadata(null));

    private static readonly DependencyPropertyDescriptor DescTexto =
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
    private static readonly DependencyPropertyDescriptor DescRun =
        DependencyPropertyDescriptor.FromProperty(Run.TextProperty, typeof(Run));

    private static void AoLigar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.OldValue is not null) return;
        switch (e.NewValue as string)
        {
            case "Conta":
            case "ContaRapida":
            case "Placar":
                if (fe is not TextBlock tb) return;
                tb.Loaded += (_, _) => LigarContagem(tb);
                break;
            case "Barra":
            case "BarraDeitada":
                fe.Loaded += (_, _) => Crescer(fe, (string)e.NewValue == "Barra");
                break;
            case "Depois":
                fe.Loaded += (_, _) => AparecerDepois(fe);
                DescritorVisivel(fe);
                break;
        }
    }

    // ===================== números =====================

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, object> Ligados = new();

    private static void LigarContagem(TextBlock tb)
    {
        var placar = GetEfeito(tb) == "Placar";
        if (Ligados.TryAdd(tb, new object()))
        {
            if (BindingOperations.GetBindingExpressionBase(tb, TextBlock.TextProperty) is not null)
                DescTexto.AddValueChanged(tb, (_, _) => Contar(tb, false));
            else if (PrimeiroRun(tb) is { } run)
                DescRun.AddValueChanged(run, (_, _) => Contar(tb, false));
            // Num modal que só aparece depois (o troco no fim da venda): conta quando fica visível.
            if (!placar) tb.IsVisibleChanged += (_, e) => { if (e.NewValue is true) Contar(tb, true); };
        }
        if (placar) tb.SetValue(ContadoProperty, TextoAtual(tb)); // o placar só rola quando o valor muda
        else Contar(tb, true); // abriu a tela (ou voltou a ela)
    }

    private static string? TextoAtual(TextBlock tb) =>
        BindingOperations.GetBindingExpressionBase(tb, TextBlock.TextProperty) is not null ? tb.Text : PrimeiroRun(tb)?.Text;

    private static Run? PrimeiroRun(TextBlock tb) =>
        tb.Inlines.OfType<Run>().FirstOrDefault(r =>
            BindingOperations.GetBindingExpressionBase(r, Run.TextProperty) is not null && (r.Text ?? "").Any(char.IsDigit));

    private static void Contar(TextBlock tb, bool forcar)
    {
        DependencyObject alvo;
        DependencyProperty prop;
        if (BindingOperations.GetBindingExpressionBase(tb, TextBlock.TextProperty) is not null) { alvo = tb; prop = TextBlock.TextProperty; }
        else if (PrimeiroRun(tb) is { } run) { alvo = run; prop = Run.TextProperty; }
        else return;

        if (DependencyPropertyHelper.GetValueSource(alvo, prop).IsAnimated) return; // é a própria contagem mudando o texto
        var texto = (string?)alvo.GetValue(prop) ?? "";
        var anterior = tb.GetValue(ContadoProperty) as string;
        if (!forcar && Equals(anterior, texto)) return; // o mesmo valor (fim da contagem): não conta de novo
        tb.SetValue(ContadoProperty, texto);

        var quadros = GetEfeito(tb) switch
        {
            "Placar" => Quadros(texto, anterior ?? "", DuracaoPlacar),
            "ContaRapida" => Quadros(texto, null, DuracaoRapida),
            _ => Quadros(texto)
        };
        if (quadros is null || !GerenciadorDeDesempenho.AnimacoesAtivas || !tb.IsVisible)
        {
            Animar(alvo, prop, null);
            return;
        }
        Animar(alvo, prop, quadros);
    }

    private static void Animar(DependencyObject alvo, DependencyProperty prop, AnimationTimeline? anim)
    {
        if (alvo is UIElement u) u.BeginAnimation(prop, anim);
        else if (alvo is ContentElement c) c.BeginAnimation(prop, anim);
    }

    /// <summary>
    /// A contagem de 0 até o número do texto, com o resto do texto ("R$ ", "%", " peças") parado em volta.
    /// Nulo quando não há número para contar.
    /// </summary>
    public static StringAnimationUsingKeyFrames? Quadros(string texto) => Quadros(texto, null, Duracao);

    /// <summary>O placar do total: rola do número de <paramref name="de"/> até o do texto novo (0,4 s).</summary>
    public static readonly TimeSpan DuracaoPlacar = TimeSpan.FromMilliseconds(450); // protótipo: os dígitos rolam em 0,45 s

    /// <summary>"ContaRapida": a venda concluída inteira cabe em menos de 1 s (8.3).</summary>
    public static readonly TimeSpan DuracaoRapida = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// A contagem do número de <paramref name="de"/> (nulo = do zero) até o número do texto. Nulo quando não há o que
    /// contar (sem número, ou o mesmo valor).
    /// </summary>
    public static StringAnimationUsingKeyFrames? Quadros(string texto, string? de, TimeSpan duracao)
    {
        var m = Numero.Match(texto);
        if (!m.Success) return null;
        var bruto = m.Value;
        var casas = bruto.Contains(',') ? bruto.Length - bruto.IndexOf(',') - 1 : 0;
        var comMilhar = bruto.Contains('.');
        if (!decimal.TryParse(bruto.Replace(".", ""), NumberStyles.Number, PtBr, out var valor)) return null;
        var inicio = 0m;
        if (de is not null)
        {
            var md = Numero.Match(de);
            if (!md.Success || !decimal.TryParse(md.Value.Replace(".", ""), NumberStyles.Number, PtBr, out inicio)) inicio = 0;
        }
        if (valor == inicio) return null;

        var formato = (comMilhar ? "N" : "F") + casas;
        var antes = texto[..m.Index];
        var depois = texto[(m.Index + m.Length)..];
        var anim = new StringAnimationUsingKeyFrames { Duration = duracao, FillBehavior = FillBehavior.Stop };
        const int passos = 33;
        for (var i = 0; i <= passos; i++)
        {
            var q = (double)i / passos;
            var e = 1 - Math.Pow(1 - q, 3); // desacelera no fim, como na web
            var v = inicio + (decimal)e * (valor - inicio);
            var mostra = comMilhar || Math.Abs(v) < 1000 ? v.ToString(formato, PtBr) : v.ToString("F" + casas, PtBr);
            anim.KeyFrames.Add(new DiscreteStringKeyFrame(antes + mostra + depois, KeyTime.FromPercent(q)));
        }
        return anim;
    }

    // ===================== barras =====================

    private static void Crescer(FrameworkElement barra, bool emPe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        if (barra.GetValue(EscalaProperty) is not ScaleTransform escala)
        {
            escala = new ScaleTransform();
            barra.SetValue(EscalaProperty, escala);
            barra.RenderTransformOrigin = emPe ? new Point(0.5, 1) : new Point(0, 0.5);
            // A barra pode já ter a própria escala (a altura da coluna): a do crescimento vai junto, por cima.
            var atual = barra.RenderTransform;
            barra.RenderTransform = atual is null || atual == Transform.Identity
                ? escala
                : new TransformGroup { Children = { atual, escala } };
        }
        // como no protótipo (animacoes.html, ideia 6): 0,25 s + 60 ms por barra, 0,7 s com um leve passar do ponto
        var atraso = TimeSpan.FromMilliseconds(250 + 60 * Math.Min(PosicaoNaLista(barra), 20));
        var cresce = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700))
            { BeginTime = atraso, EasingFunction = new CurvaCss(0.2, 0.9, 0.25, 1.15) };
        escala.BeginAnimation(emPe ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty, cresce);
    }

    /// <summary>Em que lugar da lista (ItemsControl) está o item da barra; 0 fora de lista.</summary>
    private static int PosicaoNaLista(DependencyObject d)
    {
        var atual = d;
        while (atual is not null)
        {
            var pai = VisualTreeHelper.GetParent(atual);
            if (pai is Panel { IsItemsHost: true } p) return p.Children.IndexOf((UIElement)atual);
            atual = pai;
        }
        return 0;
    }

    // ===================== por último =====================

    private static void DescritorVisivel(FrameworkElement fe)
    {
        if (fe is TextBlock tb)
            DescTexto.AddValueChanged(tb, (_, _) => { if (!DependencyPropertyHelper.GetValueSource(tb, TextBlock.TextProperty).IsAnimated) AparecerDepois(tb); });
    }

    private static void AparecerDepois(FrameworkElement fe)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || !fe.IsVisible) return;
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        // a variação aparece em 0,4 s depois de 0,9 s (protótipo)
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1300)), CurvaCss.Ease));
        fe.BeginAnimation(UIElement.OpacityProperty, a);
    }
}
