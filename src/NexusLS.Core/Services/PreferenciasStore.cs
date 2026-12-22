using System.Text.Json;

namespace NexusLS.Core.Services;

/// <summary>Preferências deste computador (não vão para o banco nem para a nuvem).</summary>
public class Preferencias
{
    /// <summary>Tamanho das telas em % (90 a 150). 100 = normal.</summary>
    public int ZoomPercentual { get; set; } = 100;

    /// <summary>Desconto sugerido por peça na Venda Cliente, em centavos.</summary>
    public long DescontoPorPecaCentavos { get; set; } = 200;

    /// <summary>Tema das cores: "Automatico" (segue o Windows), "Claro" ou "Escuro". Veja <see cref="RegrasDeTema"/>.</summary>
    public string Tema { get; set; } = nameof(ModoTema.Automatico);

    /// <summary>Desempenho do visual: "Automatico" (olha o computador), "Leve", "MuitoLeve" ou "Completo". Veja <see cref="RegrasDeDesempenho"/>.</summary>
    public string Desempenho { get; set; } = nameof(ModoDesempenho.Automatico);

    /// <summary>Já avisou (uma vez só) que este computador é simples e o Nexus vai usar o modo muito leve.</summary>
    public bool PcFracoAvisado { get; set; }

    /// <summary>Menu lateral recolhido (só os ícones).</summary>
    public bool MenuRecolhido { get; set; }

    /// <summary>Imprime o relatório do dia com QR Code sozinho quando o caixa é fechado.</summary>
    public bool ImprimirRelatorioAoFechar { get; set; }

    /// <summary>Menu lateral da Gestão recolhido (só os ícones). Guardado à parte do balcão (8.13).</summary>
    public bool GestaoMenuRecolhido { get; set; }

    /// <summary>Marca do topo do menu (8.12): nome, subtítulo e logo da loja. Vazio = o padrão do Nexus.</summary>
    public string MarcaNome { get; set; } = "";
    public string MarcaSubtitulo { get; set; } = "";
    /// <summary>Nome do arquivo da logo própria, guardado na pasta "marca" dos dados do Nexus.</summary>
    public string MarcaLogo { get; set; } = "";

    /// <summary>Cores da empresa (editor de tema): "#RRGGBB" ou vazio = padrão do Nexus. Veja <see cref="TemaDaEmpresa"/>.</summary>
    public string CorPrincipal { get; set; } = "";
    public string CorMenu { get; set; } = "";
    public string CorFundoTela { get; set; } = "";

    public CoresDaEmpresa Cores => new(TemaDaEmpresa.Normalizar(CorPrincipal) ?? "", TemaDaEmpresa.Normalizar(CorMenu) ?? "", TemaDaEmpresa.Normalizar(CorFundoTela) ?? "");

    public static readonly int[] ZoomsPermitidos = { 90, 100, 110, 125, 150 };

    public void Normalizar()
    {
        if (ZoomPercentual is < 80 or > 160) ZoomPercentual = 100;
        Tema = RegrasDeTema.Ler(Tema).ToString();
        Desempenho = RegrasDeDesempenho.Ler(Desempenho).ToString();
        if (DescontoPorPecaCentavos is < 0 or > 100_000) throw new RegraDeNegocioException("O desconto por peça deve ficar entre R$ 0,00 e R$ 1.000,00.");
    }
}

public class PreferenciasStore
{
    private readonly string _caminho;
    public PreferenciasStore(string caminho) => _caminho = caminho;

    public static string CaminhoPadrao() => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "preferencias.json");

    public Preferencias Carregar()
    {
        try
        {
            if (!File.Exists(_caminho)) return new();
            var p = JsonSerializer.Deserialize<Preferencias>(File.ReadAllText(_caminho)) ?? new();
            if (p.ZoomPercentual is < 80 or > 160) p.ZoomPercentual = 100;
            if (p.DescontoPorPecaCentavos is < 0 or > 100_000) p.DescontoPorPecaCentavos = 200;
            p.Tema = RegrasDeTema.Ler(p.Tema).ToString();
            p.Desempenho = RegrasDeDesempenho.Ler(p.Desempenho).ToString();
            return p;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Muda só o desempenho (usado pelo Nexus Hub): lê o arquivo, troca esse campo e grava, sem mexer no resto.</summary>
    public void SalvarDesempenho(ModoDesempenho modo)
    {
        var p = Carregar();
        p.Desempenho = modo.ToString();
        Salvar(p);
    }

    public void Salvar(Preferencias p)
    {
        p.Normalizar();
        Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
        var tmp = _caminho + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(p, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _caminho, overwrite: true);
    }
}
