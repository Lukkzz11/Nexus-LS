using System.Windows;
using System.Windows.Media.Effects;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Sombras e brilhos do visual completo, ligados por <c>aparencia:Efeitos.Tipo="Suspenso"</c> (ou "Foco", "Balao").
/// No modo leve o efeito sai de todos os elementos na hora (e volta ao trocar para o completo). Não dá para usar
/// DynamicResource com x:Null para isso: o WPF trata null como "recurso não achado" e acha o de baixo.
/// </summary>
public static class Efeitos
{
    public static readonly DependencyProperty TipoProperty = DependencyProperty.RegisterAttached(
        "Tipo", typeof(string), typeof(Efeitos), new PropertyMetadata(null, (d, _) => Aplicar(d)));

    public static string? GetTipo(DependencyObject o) => (string?)o.GetValue(TipoProperty);
    public static void SetTipo(DependencyObject o, string? v) => o.SetValue(TipoProperty, v);

    private static readonly Dictionary<string, Effect> Modelos = new()
    {
        ["Foco"] = Congelar(new DropShadowEffect { ShadowDepth = 0, BlurRadius = 7, Color = System.Windows.Media.Color.FromRgb(0x00, 0x67, 0xB8), Opacity = 0.75 }),
        ["Suspenso"] = Congelar(new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.14 }),
        ["Balao"] = Congelar(new DropShadowEffect { BlurRadius = 2, ShadowDepth = 1, Direction = 270, Opacity = 0.13 }),
    };

    private static readonly List<WeakReference<UIElement>> Usados = new();

    static Efeitos() => GerenciadorDeDesempenho.Mudou += () =>
    {
        foreach (var r in Usados.ToList())
        {
            if (r.TryGetTarget(out var e)) Aplicar(e); else Usados.Remove(r);
        }
    };

    /// <summary>O efeito que o tipo pede agora (nulo no modo leve ou sem tipo).</summary>
    public static Effect? EfeitoDe(string? tipo) =>
        GerenciadorDeDesempenho.Leve || tipo is null || !Modelos.TryGetValue(tipo, out var e) ? null : e;

    private static void Aplicar(DependencyObject d)
    {
        if (d is not UIElement e) return;
        if (GetTipo(d) is not null && !Usados.Any(r => r.TryGetTarget(out var x) && ReferenceEquals(x, e)))
            Usados.Add(new WeakReference<UIElement>(e));
        e.Effect = EfeitoDe(GetTipo(d));
    }

    private static Effect Congelar(Effect e) { e.Freeze(); return e; }
}
