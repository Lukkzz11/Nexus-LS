using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Importacao.Erp;

/// <summary>
/// Caixa (só o turno já FECHADO, para não abrir um caixa fantasma no outro PC), movimentos da gaveta, lançamentos do financeiro,
/// pedidos e fábrica, nas coleções que o <see cref="ImportadorErp"/> lê. Só sobe o que nasceu neste PC (o que veio da nuvem não volta),
/// e só é reenviado quando muda. Vai depois das vendas: uma recusa aqui nunca segura venda.
/// </summary>
public sealed partial class EnviadorErp
{
    /// <summary>Coleções desta parte; a anotação do que foi enviado é <c>enviado_{coleção}</c>.</summary>
    internal static readonly string[] ColecoesDeGestao =
        { "caixa_turnos", "transacoes_financeiras", "pedidos", "materia_prima", "ordens_producao", "perdas_producao" };

    private async Task<int> EnviarGestaoAsync(PdvDbContext db, string empresa, DateTime agora, List<string> falhas, CancellationToken ct)
    {
        var marcas = ColecoesDeGestao.Select(c => "enviado_" + c).ToList();
        var anotados = await db.ImportacaoErp.Where(l => marcas.Contains(l.Colecao)).ToListAsync(ct);
        var vindos = (await db.ImportacaoErp.AsNoTracking().Where(l => ColecoesDeGestao.Contains(l.Colecao)).Select(l => l.EntidadeGuid).ToListAsync(ct)).ToHashSet();
        var outras = await db.ImportacaoErp.AsNoTracking().Where(l => l.Colecao == "clientes" || l.Colecao == "produtos" || l.Colecao == "vendas").ToListAsync(ct);
        var idNaNuvem = outras.OrderBy(l => l.Id).GroupBy(l => (l.Colecao, l.EntidadeGuid)).ToDictionary(g => g.Key, g => g.First().ErpId);
        string Id(Guid g) => g.ToString("D").ToLowerInvariant();
        string Ref(string colecao, Guid g) => idNaNuvem.TryGetValue((colecao, g), out var id) ? id : Id(g);
        var total = 0;
        var parar = false;

        async Task Subir(string colecao, Guid guid, Dictionary<string, object?> campos, DateTime criadoEm, string nome)
        {
            if (parar) return;
            var marca = "enviado_" + colecao;
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(campos))));
            var item = anotados.FirstOrDefault(e => e.Colecao == marca && e.EntidadeGuid == guid);
            if (item?.Hash == hash) return;
            campos["empresaId"] = empresa;
            campos["origemSistema"] = MontadorErp.Origem;
            campos["atualizadoEm"] = agora;
            if (item is null) campos["criadoEm"] = criadoEm;
            var doc = new DocumentoGravacaoErp($"empresas/{empresa}/{colecao}/{Id(guid)}", campos, campos.Keys.ToList(), item is null);
            try
            {
                // registro que já subiu e sumiu da nuvem: cria de novo em vez de ficar recusando a atualização
                var recriar = item is null ? null : new[] { new DocumentoGravacaoErp(doc.Caminho, new Dictionary<string, object?>(campos) { ["criadoEm"] = criadoEm }, campos.Keys.Append("criadoEm").Distinct().ToList(), true) };
                if (!await TentarAsync(new[] { doc }, nome, falhas, ct, recriar)) return;
            }
            catch (FalhaDestinoException) { parar = true; return; } // já está anotado em falhas; o resto tenta no próximo envio
            Anotar(db, anotados, marca, guid, Id(guid), hash, agora);
            await db.SaveChangesAsync(ct);
            total++;
        }

        // ---- caixa: turnos fechados e os movimentos deles ----
        var turnos = (await db.TurnosCaixa.AsNoTracking().Where(t => t.DataFechamento != null).OrderBy(t => t.DataAbertura).ToListAsync(ct))
            .Where(t => !vindos.Contains(t.Guid) && _config.DeveEnviar(t.DataFechamento!.Value)).ToList();
        var fechamentos = await db.Set<FechamentoCaixa>().AsNoTracking().OrderBy(f => f.Versao).ToListAsync(ct);
        foreach (var t in turnos)
        {
            var campos = new Dictionary<string, object?>
            {
                ["abertoEm"] = Utc(t.DataAbertura), ["fechadoEm"] = Utc(t.DataFechamento!.Value), ["status"] = "fechado",
                ["trocoInicial"] = t.TrocoInicialCentavos / 100.0, ["operador"] = t.Operador ?? ""
            };
            if (fechamentos.LastOrDefault(f => f.TurnoId == t.Id) is { } f)
                campos["conferencia"] = new Dictionary<string, object?>
                {
                    ["esperadoDinheiro"] = f.EsperadoDinheiroCentavos / 100.0, ["conferidoDinheiro"] = f.ConferidoDinheiroCentavos / 100.0,
                    ["esperadoCartao"] = f.EsperadoCartaoCentavos / 100.0, ["conferidoCartao"] = f.ConferidoCartaoCentavos / 100.0,
                    ["esperadoPix"] = f.EsperadoPixCentavos / 100.0, ["conferidoPix"] = f.ConferidoPixCentavos / 100.0,
                    ["observacao"] = f.Observacao ?? "", ["operador"] = f.Operador ?? "", ["quando"] = Utc(f.DataHora)
                };
            await Subir("caixa_turnos", t.Guid, campos, Utc(t.DataAbertura), "caixa");
        }

        var turnoPorId = (await db.TurnosCaixa.AsNoTracking().Where(t => t.DataFechamento != null).ToListAsync(ct)).ToDictionary(t => t.Id);
        foreach (var m in await db.MovimentosCaixa.AsNoTracking().OrderBy(m => m.DataHora).ToListAsync(ct))
        {
            if (vindos.Contains(m.Guid) || !turnoPorId.TryGetValue(m.TurnoId, out var t) || !_config.DeveEnviar(t.DataFechamento!.Value)) continue;
            var turnoNaNuvem = anotados.Any(e => e.Colecao == "enviado_caixa_turnos" && e.EntidadeGuid == t.Guid) ? Id(t.Guid)
                : (await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(l => l.Colecao == "caixa_turnos" && l.EntidadeGuid == t.Guid, ct))?.ErpId;
            if (turnoNaNuvem is null) continue;
            var entra = m.Tipo is TipoMovimentoCaixa.Reforco or TipoMovimentoCaixa.EntradaAvulsa;
            await Subir("transacoes_financeiras", m.Guid, new Dictionary<string, object?>
            {
                ["tipo"] = entra ? "entrada" : "saida",
                ["natureza"] = m.Tipo switch { TipoMovimentoCaixa.Sangria => "retirada", TipoMovimentoCaixa.Reforco => "reforco", TipoMovimentoCaixa.Despesa => "despesa", _ => "entrada" },
                ["valor"] = m.ValorCentavos / 100.0, ["data"] = Dia(m.DataHora), ["hora"] = m.DataHora.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                ["origem"] = "caixa", ["turnoId"] = turnoNaNuvem, ["afetaGaveta"] = true, ["descricao"] = m.Descricao ?? "", ["status"] = "concluido"
            }, Utc(m.DataHora), "movimento do caixa");
        }

        // ---- financeiro ----
        foreach (var l in await db.Lancamentos.AsNoTracking().OrderBy(l => l.CriadoEm).ToListAsync(ct))
        {
            if (vindos.Contains(l.Guid) || !_config.DeveEnviar(l.CriadoEm)) continue;
            await Subir("transacoes_financeiras", l.Guid, new Dictionary<string, object?>
            {
                ["tipo"] = l.Tipo == TipoLancamento.Receita ? "entrada" : "saida", ["descricao"] = l.Descricao, ["categoria"] = l.Categoria ?? "",
                ["fornecedorOuCliente"] = l.Contraparte ?? "", ["valor"] = l.ValorCentavos / 100.0, ["data"] = Dia(l.Vencimento),
                ["pagoEm"] = l.PagoEm is { } pago ? Dia(pago) : "", ["classificacao"] = (int)l.Classificacao,
                ["formaPagamento"] = l.FormaPagamento switch { FormaPagamento.Dinheiro => "dinheiro", FormaPagamento.Pix => "pix", FormaPagamento.CartaoDebito => "cartao_debito", FormaPagamento.CartaoCredito => "cartao_credito", FormaPagamento.Cheque => "cheque", _ => "" },
                ["observacoes"] = l.Observacao ?? "", ["responsavel"] = l.Operador ?? "Nexus",
                ["status"] = l.Cancelado ? "cancelado" : l.PagoEm is null ? "pendente" : "concluido", ["motivoCancelamento"] = l.MotivoCancelamento ?? ""
            }, Utc(l.CriadoEm), $"lançamento {l.Descricao}");
        }

        // ---- pedidos ----
        var clientes = await db.Clientes.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var produtos = await db.Produtos.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var vendas = await db.Vendas.AsNoTracking().Select(v => new { v.Id, v.Guid }).ToDictionaryAsync(v => v.Id, v => v.Guid, ct);
        foreach (var p in await db.Pedidos.AsNoTracking().Include(p => p.Itens).OrderBy(p => p.CriadoEm).ToListAsync(ct))
        {
            if (vindos.Contains(p.Guid) || !_config.DeveEnviar(p.CriadoEm)) continue;
            var cliente = new Dictionary<string, object?> { ["nome"] = p.ClienteNome, ["telefone"] = p.ClienteTelefone ?? "" };
            if (p.ClienteId is { } cid && clientes.TryGetValue(cid, out var c)) cliente["id"] = Ref("clientes", c.Guid);
            await Subir("pedidos", p.Guid, new Dictionary<string, object?>
            {
                ["numeroPedido"] = p.Numero, ["cliente"] = cliente,
                ["vendaId"] = p.VendaId is { } vid && vendas.TryGetValue(vid, out var vg) ? Ref("vendas", vg) : "",
                ["origem"] = p.Origem switch { OrigemPedido.Balcao => "balcao", OrigemPedido.Catalogo => "catalogo", OrigemPedido.Encomenda => "encomenda", OrigemPedido.Instagram => "instagram", OrigemPedido.Telefone => "telefone", _ => "whatsapp" },
                ["status"] = p.Status switch { StatusPedido.EmSeparacao => "em_separacao", StatusPedido.Separado => "separado", StatusPedido.ProntoRetirada => "pronto_retirada", StatusPedido.Entregue => "entregue", StatusPedido.Cancelado => "cancelado", _ => "novo" },
                ["total"] = p.TotalCentavos / 100.0, ["observacoes"] = p.Observacao ?? "", ["motivoCancelamento"] = p.MotivoCancelamento ?? "",
                ["itens"] = p.Itens.OrderBy(i => i.Id).Select(i => (object?)new Dictionary<string, object?>
                {
                    ["id"] = i.ProdutoId is { } pid && produtos.TryGetValue(pid, out var prod) ? Ref("produtos", prod.Guid) : "",
                    ["nome"] = i.Nome, ["tamanho"] = i.Tamanho, ["quantidade"] = i.Quantidade, ["precoUnitario"] = i.PrecoUnitarioCentavos / 100.0
                }).ToList()
            }, Utc(p.CriadoEm), $"pedido {p.Numero}");
        }

        // ---- fábrica ----
        foreach (var m in await db.MateriasPrimas.AsNoTracking().ToListAsync(ct))
        {
            if (vindos.Contains(m.Guid)) continue;
            await Subir("materia_prima", m.Guid, new Dictionary<string, object?>
            {
                ["nome"] = m.Nome, ["tipo"] = m.Tipo, ["unidade"] = m.Unidade, ["estoqueAtual"] = (double)m.EstoqueAtual, ["estoqueMinimo"] = (double)m.EstoqueMinimo,
                ["custoUnitario"] = m.CustoUnitarioCentavos / 100.0, ["fornecedor"] = m.Fornecedor ?? "", ["localizacao"] = m.Localizacao ?? ""
            }, agora, $"matéria-prima {m.Nome}");
        }
        foreach (var o in await db.OrdensProducao.AsNoTracking().Include(o => o.Grade).OrderBy(o => o.CriadoEm).ToListAsync(ct))
        {
            if (vindos.Contains(o.Guid) || !_config.DeveEnviar(o.CriadoEm)) continue;
            await Subir("ordens_producao", o.Guid, new Dictionary<string, object?>
            {
                ["codigoOP"] = o.Codigo, ["modelo"] = o.Modelo, ["referencia"] = o.Referencia ?? "", ["categoria"] = o.Categoria ?? "",
                ["status"] = o.Status switch { StatusOrdemProducao.Corte => "corte", StatusOrdemProducao.Costura => "costura", StatusOrdemProducao.Estampa => "estampa", StatusOrdemProducao.Acabamento => "acabamento", StatusOrdemProducao.Concluida => "concluido", StatusOrdemProducao.Cancelada => "cancelado", _ => "planejamento" },
                ["previsaoTermino"] = o.PrevisaoTermino is { } prev ? Dia(prev) : "", ["tecidoUtilizado"] = o.TecidoUtilizado ?? "",
                ["responsavel"] = o.Responsavel ?? "", ["custoEstimadoPeca"] = o.CustoEstimadoPecaCentavos / 100.0, ["observacoes"] = o.Observacoes ?? "",
                ["transferidaEm"] = o.TransferidaEm is { } tr ? Utc(tr) : null,
                ["gradePlanejada"] = o.Grade.GroupBy(g => g.Tamanho).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (object?)g.Sum(x => x.Quantidade))
            }, Utc(o.CriadoEm), $"ordem de produção {o.Codigo}");
        }
        foreach (var x in await db.PerdasProducao.AsNoTracking().OrderBy(x => x.DataHora).ToListAsync(ct))
        {
            if (vindos.Contains(x.Guid) || !_config.DeveEnviar(x.DataHora)) continue;
            // criadoEm = hora do envio: é por ele que os outros PCs procuram perdas novas; a data certa vai em dataHora.
            await Subir("perdas_producao", x.Guid, new Dictionary<string, object?>
            {
                ["dataHora"] = Utc(x.DataHora), ["opCodigo"] = x.OrdemCodigo ?? "Geral", ["materialNome"] = x.MaterialNome,
                ["motivo"] = x.Motivo switch { MotivoPerda.FalhaNoCorte => "falha_corte", MotivoPerda.DefeitoNoTecido => "defeito_tecido", MotivoPerda.ErroNaCostura => "erro_costura", MotivoPerda.FalhaNaEstampa => "falha_estampa", MotivoPerda.SobraDeRolo => "sobra_rolo", _ => "outro" },
                ["quantidade"] = (double)x.Quantidade, ["unidade"] = x.Unidade, ["custoEstimadoPerda"] = x.CustoEstimadoCentavos / 100.0,
                ["observacao"] = x.Observacao ?? "", ["registradoPor"] = x.RegistradoPor ?? "Nexus"
            }, agora, $"perda de {x.MaterialNome}");
        }
        return total;
    }

    private static DateTime Utc(DateTime local) => local.ToUniversalTime();
    private static string Dia(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
