namespace NexusLS.Core.Models;

/// <summary>Uma grade pronta de tamanhos (o nome que aparece na tela e a lista, na ordem de venda).</summary>
public record GradeDeTamanho(string Nome, IReadOnlyList<string> Tamanhos);

/// <summary>As grades de tamanho usadas pela loja. O operador escolhe uma e cadastra todos os tamanhos de uma vez.</summary>
public static class GradesDeTamanho
{
    public static readonly GradeDeTamanho Letras = new("Letras (PP ao G10)",
        new[] { "PP", "P", "M", "G", "GG", "G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10" });

    public static readonly GradeDeTamanho CalcaBermuda = new("Calça e bermuda (34 ao 70)",
        Enumerable.Range(17, 19).Select(n => (n * 2).ToString()).ToArray()); // 34, 36, 38 ... 70

    public static readonly GradeDeTamanho CamisaBotao = new("Camisa de botão (1 ao 10)",
        Enumerable.Range(1, 10).Select(n => n.ToString()).ToArray());

    public static readonly IReadOnlyList<GradeDeTamanho> Todas = new[] { Letras, CalcaBermuda, CamisaBotao };

    private static readonly string[] _letrasEmOrdem =
        { "PP", "P", "M", "G", "GG", "XG", "EG", "EXG", "EGG", "XXG", "G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10" };

    /// <summary>
    /// Lugar do tamanho na hora de MOSTRAR: "Sem tamanho", depois as letras (PP, P, M, G, GG... G10), os números do menor
    /// para o maior e por fim os outros nomes. Não tem relação com o código de barras (esse vem da ordem de cadastro).
    /// </summary>
    public static int Posicao(string? tamanho)
    {
        var nome = tamanho?.Trim() ?? "";
        if (nome.Length == 0 || string.Equals(nome, Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase)) return -1;

        var letra = Array.FindIndex(_letrasEmOrdem, l => string.Equals(l, nome, StringComparison.OrdinalIgnoreCase));
        if (letra >= 0) return letra;

        return int.TryParse(nome, out var numero) && numero >= 0 ? 1000 + numero : int.MaxValue;
    }
}
