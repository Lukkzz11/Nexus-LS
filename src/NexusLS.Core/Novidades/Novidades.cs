using System.Text.Json;

namespace NexusLS.Core.Novidades;

/// <summary>Uma página da tela "Novidades": um ícone (Segoe Fluent), um título curto e uma frase.</summary>
public sealed record PaginaDeNovidade(string Icone, string Titulo, string Frase);

/// <summary>
/// A tela "Novidades" depois de atualizar (8.8): aparece uma vez por versão na primeira abertura, e dá para rever em
/// Configurações › Sobre. Cada release grande troca a lista em <see cref="Paginas"/>.
/// </summary>
public static class Novidades
{
    public static IReadOnlyList<PaginaDeNovidade> Paginas { get; } = new[]
    {
        new PaginaDeNovidade("", "Meta do dia", "Uma barra que enche a cada venda, no PDV e no Início. Ao bater a meta, uma chuva de confete. Dá para ajustar em Configurações."),
        new PaginaDeNovidade("", "Pulso da loja", "No Início, um gráfico hora a hora compara hoje com os mesmos dias das semanas passadas e avisa quando a venda para."),
        new PaginaDeNovidade("", "Resumo do dia", "Ao fechar o caixa, quatro telas curtas: quanto vendeu, o produto campeão, a hora de pico e a comparação com a semana passada."),
        new PaginaDeNovidade("", "Busca para tudo (Ctrl+K)", "Uma busca só para produtos, clientes, vendas, telas e configurações. Digite e Enter."),
        new PaginaDeNovidade("", "PDFs novos", "Ficha e extrato do cliente, ficha e recibo do funcionário, posição de estoque, lista de reposição, vendas do período e comprovante estreito para o WhatsApp."),
        new PaginaDeNovidade("", "Detalhes que dão gosto", "Botões que respondem ao toque, abas com linha deslizante, \"✓ Salvo\" nos botões, impressora com luzinha e menu que recolhe suave.")
    };

    /// <summary>Mostra se a pessoa ainda não viu esta versão e há novidades para contar.</summary>
    public static bool DeveMostrar(string? ultimaVista, string versaoAtual) =>
        Paginas.Count > 0 && !string.Equals(ultimaVista?.Trim(), versaoAtual.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Guarda, neste computador, a última versão cujas novidades a pessoa já viu.</summary>
public sealed class NovidadesVistasStore(string caminho)
{
    private sealed record Dados(string? UltimaVersao);

    public static string CaminhoPadrao() =>
        Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "novidades-vistas.json");

    public string? Ler()
    {
        try { return File.Exists(caminho) ? JsonSerializer.Deserialize<Dados>(File.ReadAllText(caminho))?.UltimaVersao : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public void Marcar(string versao)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
            File.WriteAllText(caminho, JsonSerializer.Serialize(new Dados(versao)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* sem gravar, só aparece de novo na próxima abertura */ }
    }
}
