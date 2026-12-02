using NexusLS.Core.Models;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusLS.Core.Services;

/// <summary>O que a loja ajustou num documento impresso. Vazio/nulo = o padrão do Nexus.</summary>
public sealed class PersonalizacaoDocumento
{
    public const int TituloMaximo = 40;
    public const int TextoMaximo = 300;

    /// <summary>Troca o título do documento (ex.: "COMPROVANTE DE TROCA").</summary>
    public string? Titulo { get; set; }
    /// <summary>Mensagem logo abaixo do título.</summary>
    public string? Topo { get; set; }
    /// <summary>Mensagem no fim do documento. No vale e no comprovante para presente, substitui o texto padrão.</summary>
    public string? Rodape { get; set; }
    /// <summary>Linhas em branco no fim (0 a 15). Nulo = o padrão do documento.</summary>
    public int? LinhasFinais { get; set; }
    /// <summary>Esconde endereço e telefone da loja no documento (hoje só o comprovante para presente mostra).</summary>
    public bool SemContato { get; set; }
    /// <summary>Rótulos que a loja trocou neste documento, por chave (ver <see cref="RotulosDosDocumentos"/>).</summary>
    public Dictionary<string, string> Rotulos { get; set; } = new();
    /// <summary>O que sai neste documento (chaves de <see cref="ItensDoCupom"/>); nulo = o padrão do documento.</summary>
    public List<string>? Mostrar { get; set; }

    public bool EstaVazio => Mostrar is null && string.IsNullOrWhiteSpace(Titulo) && string.IsNullOrWhiteSpace(Topo)
                             && string.IsNullOrWhiteSpace(Rodape) && LinhasFinais is null && !SemContato && Rotulos.Count == 0;
}

/// <summary>O que a loja marca para sair em cada documento (logo, nome, razão social, CNPJ...).</summary>
public static class ItensDoCupom
{
    public const string Logo = "logo", Nome = "nome", Razao = "razao", Cnpj = "cnpj", Ie = "ie", Tel = "tel", Email = "email",
        Endereco = "end", Cidade = "cidade", Instagram = "insta", Rodape = "rodape", Codigo = "codigo";

    public static readonly IReadOnlyList<(string Chave, string Nome)> Todos = new[]
    {
        (Logo, "Logo"), (Nome, "Nome da loja"), (Razao, "Razão social"), (Cnpj, "CNPJ"), (Ie, "Inscrição estadual"),
        (Tel, "Telefone / WhatsApp"), (Email, "E-mail"), (Endereco, "Endereço"), (Cidade, "Cidade e UF"), (Instagram, "Instagram"),
        (Rodape, "Mensagem no fim"), (Codigo, "Código de barras")
    };

    /// <summary>Documentos que levam código de barras.</summary>
    public static bool TemCodigo(string documento) =>
        documento is PersonalizacaoCupons.Presente or PersonalizacaoCupons.Vale or PersonalizacaoCupons.Defeito or "venda";

    /// <summary>O que sai quando a loja não mexeu (é o que o Nexus sempre imprimiu).</summary>
    public static IReadOnlyCollection<string> Padrao(string documento) => documento switch
    {
        PersonalizacaoCupons.Presente => new[] { Logo, Nome, Endereco, Tel, Rodape, Codigo },
        PersonalizacaoCupons.Vale or PersonalizacaoCupons.Defeito => new[] { Logo, Nome, Rodape, Codigo },
        _ => new[] { Logo, Nome, Rodape }
    };

    /// <summary>O que sai neste documento (não serve para o cupom de venda, que usa as opções próprias).</summary>
    public static HashSet<string> Do(ConfiguracaoLoja loja, string documento)
    {
        var doc = PersonalizacaoCupons.Ler(loja.CuponsPersonalizadosJson).Doc(documento);
        if (doc.Mostrar is not null) return new(doc.Mostrar);
        var m = new HashSet<string>(Padrao(documento));
        // Opção antiga do presente ("não imprimir endereço e telefone"): continua valendo.
        if (doc.SemContato) { m.Remove(Endereco); m.Remove(Tel); }
        return m;
    }
}

/// <summary>Os textos fixos de cada documento que a loja pode trocar (chave, descrição na tela, texto padrão).</summary>
public static class RotulosDosDocumentos
{
    public sealed record Rotulo(string Chave, string Nome, string Padrao);

    public static readonly IReadOnlyDictionary<string, Rotulo[]> Por = new Dictionary<string, Rotulo[]>
    {
        [PersonalizacaoCupons.Presente] = new[]
        {
            new Rotulo("venda", "Número da venda", "Venda / Pedido:"),
            new Rotulo("data", "Data e hora", "Data/Hora:"),
            new Rotulo("troca", "Número da troca (embaixo)", "Troca nº")
        },
        [PersonalizacaoCupons.Troca] = new[]
        {
            new Rotulo("troca", "Número da troca", "Troca"),
            new Rotulo("data", "Data", "Data:"),
            new Rotulo("venda", "Número da venda", "Venda / Pedido:"),
            new Rotulo("cliente", "Cliente", "Cliente:"),
            new Rotulo("atendeu", "Quem atendeu", "Quem atendeu:"),
            new Rotulo("devolvido", "Lista do que voltou", "DEVOLVIDO:"),
            new Rotulo("levou", "Lista do que levou", "LEVOU NO LUGAR:"),
            new Rotulo("mesmo", "Frase da troca pelo mesmo modelo", "Troca pelo mesmo modelo: sem diferença a pagar."),
            new Rotulo("total", "Total devolvido", "Total devolvido:"),
            new Rotulo("vale", "Vale-troca", "Vale-troca:"),
            new Rotulo("motivo", "Motivo", "Motivo:"),
            new Rotulo("assinatura", "Linha da assinatura", "Assinatura do cliente")
        },
        [PersonalizacaoCupons.Vale] = new[]
        {
            new Rotulo("valor", "Valor", "Valor:"),
            new Rotulo("saldo", "Saldo", "Saldo:"),
            new Rotulo("emitido", "Data de emissão", "Emitido em:"),
            new Rotulo("origem", "Venda de origem", "Troca da venda"),
            new Rotulo("cliente", "Cliente", "Cliente:")
        },
        [PersonalizacaoCupons.Defeito] = new[]
        {
            new Rotulo("defeito", "Descrição do defeito", "DEFEITO:"),
            new Rotulo("venda", "Número da venda", "Venda / Pedido:"),
            new Rotulo("recebida", "Data em que voltou", "Recebida em:"),
            new Rotulo("quem", "Quem recebeu", "Quem recebeu:"),
            new Rotulo("naovender", "Aviso final", "NÃO COLOCAR À VENDA")
        },
        [PersonalizacaoCupons.Separacao] = new[]
        {
            new Rotulo("pedido", "Número do pedido", "Pedido"),
            new Rotulo("etapa", "Etapa", "Etapa:"),
            new Rotulo("cliente", "Cliente", "Cliente:"),
            new Rotulo("tel", "Telefone", "Tel:"),
            new Rotulo("total", "Total de peças", "Total de peças:"),
            new Rotulo("obs", "Observação", "Obs:"),
            new Rotulo("separado", "Linha de conferência", "Separado por:")
        }
    };

    /// <summary>O texto que sai: o que a loja escreveu ou, em branco, o padrão do Nexus.</summary>
    public static string Texto(PersonalizacaoDocumento p, string documento, string chave)
    {
        if (p.Rotulos.TryGetValue(chave, out var t) && !string.IsNullOrWhiteSpace(t)) return t.Trim();
        return Por[documento].First(r => r.Chave == chave).Padrao;
    }
}

/// <summary>
/// O visual de todos os cupons e o conteúdo do cupom de venda: nome da loja, rótulos, linhas livres, separador, código de barras.
/// Tudo em branco ou no valor de fábrica = o padrão do Nexus.
/// </summary>
public sealed class LayoutCupom
{
    public const string SeparadorTraco = "-", SeparadorIgual = "=", SeparadorAsterisco = "*", SeparadorPonto = ".", SeparadorNenhum = "";

    // Nome da loja (todos os documentos)
    public bool NomeMostrar { get; set; } = true;
    /// <summary>O nome que sai no topo; em branco = o nome fantasia de Dados da loja.</summary>
    public string? NomeTexto { get; set; }
    /// <summary>0 = normal, 1 = grande (padrão), 2 = extra grande.</summary>
    public int NomeTamanho { get; set; } = 1;
    public string Separador { get; set; } = SeparadorTraco;
    public bool RotulosNegrito { get; set; } = true;

    // Cupom de venda
    public string? TituloTexto { get; set; }
    public bool CabecalhoEsquerda { get; set; }
    public string? LinhasLivres { get; set; }
    public bool CodigoMostrar { get; set; } = true;
    /// <summary>Mensagem do fim do cupom de venda (a do formulário ou "OBRIGADO PELA PREFERÊNCIA...").</summary>
    public bool RodapeMostrar { get; set; } = true;
    /// <summary>Texto embaixo do código de barras ({codigo} = o número). Em branco = só o número.</summary>
    public string? CodigoLegenda { get; set; }
    public int CodigoAltura { get; set; } = 44;

    // Contato extra (Dados da loja)
    public bool ExtrasMostrar { get; set; } = true;
    public string? Instagram { get; set; }
    public string? Site { get; set; }
    public string? Horario { get; set; }

    /// <summary>Rótulos que a loja trocou, por chave (ver <see cref="Chaves"/>).</summary>
    public Dictionary<string, string> Rotulos { get; set; } = new();

    public static readonly string[] Chaves =
        { "itens", "venda", "data", "operador", "cliente", "subtotal", "desconto", "total", "pagamento", "recebido", "troco", "impresso" };

    public const int CodigoAlturaMin = 30, CodigoAlturaMax = 90;

    public string Rotulo(string chave, string padrao) =>
        Rotulos.TryGetValue(chave, out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : padrao;

    [JsonIgnore]
    public bool EhPadrao => JsonSerializer.Serialize(this) == JsonSerializer.Serialize(new LayoutCupom());
}

/// <summary>
/// Os ajustes dos documentos impressos (além do cupom de venda, que tem a sua própria tela): guardados em JSON numa
/// coluna só da configuração da loja. JSON ruim ou vazio vale como "tudo no padrão".
/// </summary>
public sealed class PersonalizacaoCupons
{
    public const string Presente = "presente";
    public const string Troca = "troca";
    public const string Vale = "vale";
    public const string Defeito = "defeito";
    public const string Separacao = "separacao";
    public const int JsonMaximo = 8000;

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = false };

    /// <summary>Aviso embaixo do código de barras de troca (cupom de venda e comprovante para presente).</summary>
    public bool AvisoTrocaLigado { get; set; } = true;
    public string? AvisoTroca { get; set; }
    public Dictionary<string, PersonalizacaoDocumento> Documentos { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LayoutCupom? Layout { get; set; }

    [JsonIgnore]
    public LayoutCupom Lay => Layout ?? new LayoutCupom();

    public PersonalizacaoDocumento Doc(string chave) =>
        Documentos.TryGetValue(chave, out var d) && d is not null ? d : new PersonalizacaoDocumento();

    public static PersonalizacaoCupons Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PersonalizacaoCupons();
        try { return JsonSerializer.Deserialize<PersonalizacaoCupons>(json, Opcoes) ?? new PersonalizacaoCupons(); }
        catch (JsonException ex)
        {
            Diagnostico.RegistroDeLog.Falha("ler os ajustes dos cupons (voltando ao padrão)", ex);
            return new PersonalizacaoCupons();
        }
    }

    /// <summary>JSON para guardar; vazio quando nada foi mudado.</summary>
    public string Gravar()
    {
        foreach (var chave in Documentos.Where(p => p.Value is null || p.Value.EstaVazio).Select(p => p.Key).ToList())
            Documentos.Remove(chave);
        if (Layout is { EhPadrao: true }) Layout = null;
        if (AvisoTrocaLigado && string.IsNullOrWhiteSpace(AvisoTroca) && Documentos.Count == 0 && Layout is null) return "";
        return JsonSerializer.Serialize(this, Opcoes);
    }
}
