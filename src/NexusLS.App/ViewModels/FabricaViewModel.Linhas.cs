using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um passo da ordem na ficha (1 a 5): "feita", "atual" ou "".</summary>
public sealed record PassoOrdem(int Numero, string Nome, string Estado)
{
    public bool Feita => Estado == "feita";
}

/// <summary>Um tamanho da grade na ficha da ordem.</summary>
public sealed record GradeOrdemLinha(string Tamanho, int Quantidade);

/// <summary>Uma ordem de produção na lista e na ficha, com o prazo contado a partir de hoje (como a web).</summary>
public sealed record LinhaOrdem(OrdemProducao Ordem, DateTime Hoje)
{
    public string Codigo => Ordem.Codigo;
    public string Modelo => Ordem.Modelo;
    public string Etapa => FabricaViewModel.NomeEtapa(Ordem.Status);
    public int Total => Ordem.TotalPlanejado;
    public string Grade => FabricaViewModel.GradeTexto(Ordem.Grade);
    public string Previsao => Ordem.PrevisaoTermino?.ToString("dd/MM/yyyy") ?? "";
    public string CustoTotal => Dinheiro.Formatar(Ordem.CustoEstimadoTotalCentavos);

    public bool Cancelada => Ordem.Status == StatusOrdemProducao.Cancelada;
    public bool Concluida => Ordem.Status == StatusOrdemProducao.Concluida;
    public bool Aberta => !Cancelada && !Concluida;
    /// <summary>0 = planejamento … 4 = revisão e acabamento, 5 = concluída.</summary>
    public int Indice => Cancelada ? 0 : (int)Ordem.Status - 1;

    public int Dias => Ordem.PrevisaoTermino is DateTime d ? (d.Date - Hoje.Date).Days : 0;
    public SituacaoPrazo Prazo => ProducaoService.SituacaoDoPrazo(Ordem.PrevisaoTermino, Hoje);
    public bool Atrasada => Aberta && Prazo == SituacaoPrazo.Atrasada;
    /// <summary>Grupo da agenda: 0 atrasadas, 1 hoje e 7 dias, 2 mais adiante, 3 sem data.</summary>
    public int Grupo => Prazo switch
    {
        SituacaoPrazo.Atrasada => 0,
        SituacaoPrazo.Hoje or SituacaoPrazo.ProximosSeteDias => 1,
        SituacaoPrazo.MaisAdiante => 2,
        _ => 3
    };
    public string PrazoTexto => FabricaViewModel.TextoPrazo(Prazo, Dias);
    /// <summary>perigo (atrasada), aviso (vence hoje ou em até 3 dias) ou "".</summary>
    public string PrazoNivel => FabricaViewModel.NivelPrazo(Prazo, Dias);

    // ---- lista
    public string RefGrade => string.IsNullOrWhiteSpace(Ordem.Referencia) ? Grade : $"Ref. {Ordem.Referencia} · {Grade}";
    public IReadOnlyList<string> Trilha => Enumerable.Range(0, 5).Select(i => i < Indice ? "feita" : i == Indice ? "atual" : "").ToList();
    public string PrevisaoTexto => Ordem.PrevisaoTermino?.ToString("dd/MM/yyyy") ?? "—";
    public string PrazoLinha => Aberta ? PrazoTexto : "";
    public string ResponsavelTexto => string.IsNullOrWhiteSpace(Ordem.Responsavel) ? "—" : Ordem.Responsavel!;

    // ---- ficha
    public string Titulo => $"{Codigo} · {Modelo}";
    public string Subtitulo => $"Ref. {Ordem.Referencia}{(string.IsNullOrWhiteSpace(Ordem.Categoria) ? "" : " · " + Ordem.Categoria)} · {Etapa}";
    public string SituacaoTexto => Cancelada ? "Cancelada" : Concluida ? "Concluída (na loja)" : PrazoTexto;
    public string SituacaoNivel => Cancelada ? "perigo" : Concluida ? "ok" : PrazoNivel == "" ? "apagado" : PrazoNivel;
    public IReadOnlyList<PassoOrdem> Passos => Enumerable.Range(0, 5)
        .Select(i => new PassoOrdem(i + 1, FabricaViewModel.NomeEtapa((StatusOrdemProducao)(i + 1)),
            Cancelada ? "" : Indice > i ? "feita" : Indice == i ? "atual" : ""))
        .ToList();
    public IReadOnlyList<GradeOrdemLinha> GradeLinhas => Ordem.Grade.Select(g => new GradeOrdemLinha(g.Tamanho, g.Quantidade)).ToList();
    public bool TemGrade => Ordem.Grade.Count > 0;
    public string TamanhosTexto => $"{Ordem.Grade.Count} tamanho(s)";
    public string CustoPeca => Dinheiro.Formatar(Ordem.CustoEstimadoPecaCentavos);
    public string PrevisaoCurta => Ordem.PrevisaoTermino?.ToString("dd/MM") ?? "—";
    public string PrevisaoDetalhe => Aberta ? PrazoTexto : Ordem.PrevisaoTermino?.ToString("dd/MM/yyyy") ?? "sem data";
    public string PrevisaoNivel => Atrasada ? "perigo" : "";
    public string Tecido => string.IsNullOrWhiteSpace(Ordem.TecidoUtilizado) ? "—" : Ordem.TecidoUtilizado!;
    public string Categoria => string.IsNullOrWhiteSpace(Ordem.Categoria) ? "—" : Ordem.Categoria!;
    public bool PodeAvancar => Aberta && Indice < 4;
    public bool EmAcabamento => Aberta && Indice == 4;
    public string TextoAvancar => PodeAvancar ? "Avançar para " + FabricaViewModel.NomeEtapa((StatusOrdemProducao)(Indice + 2)).ToLowerInvariant() : "";
    public bool AntesDoAcabamento => Aberta && Indice < 4;
    public string AvisoTransferencia => $"A ordem ainda está em {Etapa.ToLowerInvariant()}. Normalmente se transfere depois da revisão e acabamento.";
}

public sealed record LinhaMateria(MateriaPrima Materia)
{
    public string Nome => Materia.Nome;
    public string Tipo => Materia.Tipo;
    public string Estoque => $"{Materia.EstoqueAtual.ToString("0.###", TextoBr.Cultura)} {Materia.Unidade}";
    public string Minimo => Materia.EstoqueMinimo.ToString("0.###", TextoBr.Cultura);
    public string Custo => Dinheiro.Formatar(Materia.CustoUnitarioCentavos);
    public string Situacao => Materia.AbaixoDoMinimo ? "Abaixo do mínimo" : "";

    public bool Abaixo => Materia.AbaixoDoMinimo;
    public string CustoPorUnidade => $"{Custo}/{Materia.Unidade}";
    /// <summary>Barrinha do estoque: o mínimo fica na metade (como a web).</summary>
    public double Fracao => Materia.EstoqueMinimo > 0 ? (double)Math.Min(1m, Math.Max(0m, Materia.EstoqueAtual / Materia.EstoqueMinimo * 0.5m)) : 1;
    public System.Windows.GridLength Cheia => new(Fracao, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Vazia => new(1 - Fracao, System.Windows.GridUnitType.Star);

    // ---- ficha
    public string Subtitulo => string.Join(" · ", new[] { Materia.Tipo, Materia.Fornecedor, Materia.Localizacao }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public string SituacaoFicha => Abaixo ? "Abaixo do mínimo" : "Ok";
    public string NivelFicha => Abaixo ? "aviso" : "ok";
    public string EstoqueFicha => $"{Materia.EstoqueAtual.ToString("0.#", TextoBr.Cultura)} {Materia.Unidade}";
    public string MinimoFicha => $"{Minimo} {Materia.Unidade}";
    public string PorUnidade => $"por {Materia.Unidade}";
    public string RotuloQuantidade => $"Quantidade ({Materia.Unidade})";
}

public sealed record LinhaPerda(PerdaProducao Perda)
{
    public string Data => Perda.DataHora.ToString("dd/MM/yyyy");
    public string Ordem => string.IsNullOrWhiteSpace(Perda.OrdemCodigo) ? "—" : Perda.OrdemCodigo!;
    public string Motivo => FabricaViewModel.NomeMotivo(Perda.Motivo);
    public string Material => string.IsNullOrWhiteSpace(Perda.MaterialNome) ? "—" : Perda.MaterialNome;
    public string Quantidade => $"{Perda.Quantidade.ToString("0.###", TextoBr.Cultura)} {Perda.Unidade}";
    public string Custo => Dinheiro.Formatar(Perda.CustoEstimadoCentavos);
}

public sealed record OpcaoMotivo(MotivoPerda Valor, string Texto);

/// <summary>Opção de lista com "—" para nada escolhido.</summary>
public sealed record OpcaoMateria(MateriaPrima? Materia, string Texto);
public sealed record OpcaoOrdem(OrdemProducao? Ordem, string Texto);

/// <summary>Um grupo da agenda: Atrasadas, Hoje e próximos 7 dias, Mais adiante, Sem data.</summary>
public sealed record GrupoAgenda(string Titulo, bool Vermelho, IReadOnlyList<LinhaAgenda> Linhas)
{
    public int Quantidade => Linhas.Count;
}
