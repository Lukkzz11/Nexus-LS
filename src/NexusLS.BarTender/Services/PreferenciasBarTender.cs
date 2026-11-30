using System.IO;
using System.Text.Json;

namespace NexusLS.BarTender.Services;

/// <summary>O que a preparação de impressão lembra de uma vez para a outra.</summary>
/// <param name="Fixada">O operador clicou em "Salvar como padrão": imprimir não muda mais o que está guardado.</param>
/// <param name="TipoEtiqueta">Tipo de etiqueta escolhido no padrão (nulo = etiqueta vinculada ao produto).</param>
/// <param name="ModeloJson">Desenho usado nos produtos que não têm etiqueta própria.</param>
public sealed record PredefinicaoImpressao(
    string? Impressora, NexusLS.Core.Etiquetas.PerfilMidia? Midia, int DescerMm,
    bool Fixada = false, string? TipoEtiqueta = null, string? ModeloJson = null);

/// <summary>O que foi salvo para um produto: tipo de etiqueta e quantas de cada tamanho.</summary>
public sealed record PredefinicaoProduto(string? TipoEtiqueta, Dictionary<string, int> Quantidades);

/// <summary>
/// Preferências do BarTender que sobrevivem ao fechar o programa. Hoje guarda o banco
/// escolhido, para o operador não ter que procurar o arquivo toda vez que abrir.
/// </summary>
public sealed class PreferenciasBarTender
{
    public string? CaminhoBanco { get; set; }

    /// <summary>O operador já viu (e fechou) o passo a passo de impressão da Fila.</summary>
    public bool GuiaImpressaoVisto { get; set; }

    /// <summary>Grade de tamanhos escolhida no Estúdio para cada produto (id do produto → nome da grade).</summary>
    public Dictionary<int, string> GradePorProduto { get; set; } = new();

    /// <summary>Impressora, papel e ajuste de posição usados na preparação de impressão.</summary>
    public PredefinicaoImpressao? Impressao { get; set; }

    /// <summary>Tipo e quantidades salvos por produto (id do produto).</summary>
    public Dictionary<int, PredefinicaoProduto> ImpressaoPorProduto { get; set; } = new();

    public static string CaminhoPadrao() => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData,
        "NexusLS",
        "bartender-preferencias.json");

    public static PreferenciasBarTender Carregar(string? caminho = null)
    {
        caminho ??= CaminhoPadrao();

        try
        {
            if (!File.Exists(caminho)) return new PreferenciasBarTender();

            var json = File.ReadAllText(caminho);
            return JsonSerializer.Deserialize<PreferenciasBarTender>(json) ?? new PreferenciasBarTender();
        }
        catch (Exception ex)
        {
            App.Log($"PreferenciasBarTender.Carregar: {ex.Message}");
            return new PreferenciasBarTender();
        }
    }

    /// <summary>Falso quando não deu para gravar (o motivo vai para o log).</summary>
    public bool Salvar(string? caminho = null)
    {
        caminho ??= CaminhoPadrao();

        try
        {
            var pasta = Path.GetDirectoryName(caminho);
            if (!string.IsNullOrEmpty(pasta))
            {
                Directory.CreateDirectory(pasta);
            }

            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            var temporario = caminho + ".tmp";
            File.WriteAllText(temporario, json);

            if (File.Exists(caminho))
            {
                File.Replace(temporario, caminho, null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporario, caminho);
            }
            return true;
        }
        catch (Exception ex)
        {
            App.Log($"PreferenciasBarTender.Salvar: {ex.Message}");
            return false;
        }
    }
}
