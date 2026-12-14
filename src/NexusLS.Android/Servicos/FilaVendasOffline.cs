using System.Text.Json;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Persiste o rascunho do carrinho e a fila de vendas pendentes no disco do celular.
/// Se o app fechar no meio de uma venda ou a internet cair na hora de enviar,
/// nada se perde e o reenvio usa exatamente o mesmo Guid (exists=false no Firestore impede duplicar).
/// </summary>
public static class FilaVendasOffline
{
    public sealed record ItemSalvo(string ProdutoId, string Tamanho, int Quantidade, decimal PrecoUnitario, decimal? TotalEditado);

    public sealed record RascunhoSalvo(
        string ClienteNome,
        string? ClienteId,
        bool Atacado,
        string DescontoTexto,
        bool DescontoPercentual,
        List<ItemSalvo> Itens);

    public sealed record VendaPendente(
        Guid VendaGuid,
        string ClienteNome,
        string? ClienteId,
        string? ClienteTelefone,
        string? ClienteDocumento,
        bool Atacado,
        DateTime Agora,
        string FormaPrincipal,
        bool EhDividida,
        decimal Subtotal,
        decimal Desconto,
        decimal Acrescimo,
        decimal Total,
        decimal TaxaPercentual,
        int Parcelas,
        decimal ValorEntregue,
        decimal Troco,
        List<PartePagamento> Partes,
        List<ItemSalvo> Itens,
        string? UltimoErro = null);

    private static string CaminhoRascunho => Path.Combine(FileSystem.AppDataDirectory, "rascunho_venda.json");
    private static string CaminhoPendentes => Path.Combine(FileSystem.AppDataDirectory, "vendas_pendentes.json");

    public static event Action? FilaAlterada;

    public static void SalvarRascunho(RascunhoSalvo rascunho)
    {
        try
        {
            if (rascunho.Itens.Count == 0 && string.IsNullOrWhiteSpace(rascunho.ClienteNome))
            {
                LimparRascunho();
                return;
            }
            File.WriteAllText(CaminhoRascunho, JsonSerializer.Serialize(rascunho));
        }
        catch { }
    }

    public static RascunhoSalvo? LerRascunho()
    {
        try
        {
            if (!File.Exists(CaminhoRascunho)) return null;
            return JsonSerializer.Deserialize<RascunhoSalvo>(File.ReadAllText(CaminhoRascunho));
        }
        catch { return null; }
    }

    public static void LimparRascunho()
    {
        try { if (File.Exists(CaminhoRascunho)) File.Delete(CaminhoRascunho); }
        catch { }
    }

    public static List<VendaPendente> ListarPendentes()
    {
        try
        {
            if (!File.Exists(CaminhoPendentes)) return [];
            return JsonSerializer.Deserialize<List<VendaPendente>>(File.ReadAllText(CaminhoPendentes)) ?? [];
        }
        catch { return []; }
    }

    public static int QuantidadePendentes => ListarPendentes().Count;

    public static void GuardarPendente(EnviadorDeVenda.PedidoEnvioVenda pedido, string? erro)
    {
        var lista = ListarPendentes();
        lista.RemoveAll(x => x.VendaGuid == pedido.VendaGuid);
        var c = pedido.Calculo;
        lista.Add(new VendaPendente(
            pedido.VendaGuid,
            pedido.ClienteNome,
            pedido.Cliente?.Id,
            pedido.Cliente?.Telefone,
            pedido.Cliente?.Documento,
            pedido.Atacado,
            pedido.Agora,
            c.FormaPrincipal,
            c.EhDividida,
            c.Subtotal,
            c.Desconto,
            c.Acrescimo,
            c.Total,
            c.TaxaPercentual,
            c.Parcelas,
            c.ValorEntregue,
            c.Troco,
            c.Partes,
            pedido.Itens.Select(i => new ItemSalvo(i.Produto.Id, i.Tamanho, i.Quantidade, i.PrecoUnitario, i.TotalEditado)).ToList(),
            erro));

        SalvarLista(lista);
    }

    public static void RemoverPendente(Guid guid)
    {
        var lista = ListarPendentes();
        if (lista.RemoveAll(x => x.VendaGuid == guid) > 0)
            SalvarLista(lista);
    }

    public static async Task<(int Enviadas, int Restantes)> ReenviarPendentesAsync(CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou) return (0, QuantidadePendentes);
        var lista = ListarPendentes();
        if (lista.Count == 0) return (0, 0);

        int enviadas = 0;
        var restantes = new List<VendaPendente>();

        foreach (var pend in lista)
        {
            var itens = new List<ItemCarrinho>();
            foreach (var it in pend.Itens)
            {
                var prod = DadosLocais.Produtos.FirstOrDefault(p => p.Id == it.ProdutoId)
                    ?? new ProdutoMobile("", "", "Produto", "", it.PrecoUnitario, 0m, 0, 0, new Dictionary<string, int>(), it.ProdutoId);
                itens.Add(new ItemCarrinho(prod, it.Tamanho, it.Quantidade, it.PrecoUnitario, it.TotalEditado));
            }

            ClienteMobile? cliente = !string.IsNullOrWhiteSpace(pend.ClienteId)
                ? DadosLocais.Clientes.FirstOrDefault(c => c.Id == pend.ClienteId)
                  ?? new ClienteMobile(pend.ClienteId, pend.ClienteNome, pend.ClienteTelefone ?? "", pend.ClienteDocumento ?? "", false, 0m, 0m)
                : null;

            var calc = new ResumoCalculoVenda(
                pend.Subtotal, pend.Desconto, Math.Max(0m, pend.Subtotal - pend.Desconto),
                pend.Acrescimo, pend.Total, pend.TaxaPercentual, pend.Parcelas,
                pend.ValorEntregue, pend.Troco, pend.FormaPrincipal, pend.EhDividida, pend.Partes, null);

            var pedido = new EnviadorDeVenda.PedidoEnvioVenda(pend.VendaGuid, pend.ClienteNome, cliente, itens, calc, pend.Atacado, pend.Agora);
            var res = await EnviadorDeVenda.EnviarAsync(pedido, ct);
            if (res.Sucesso)
                enviadas++;
            else
                restantes.Add(pend with { UltimoErro = res.Mensagem });
        }

        SalvarLista(restantes);
        return (enviadas, restantes.Count);
    }

    private static void SalvarLista(List<VendaPendente> lista)
    {
        try
        {
            if (lista.Count == 0)
            {
                if (File.Exists(CaminhoPendentes)) File.Delete(CaminhoPendentes);
            }
            else
            {
                File.WriteAllText(CaminhoPendentes, JsonSerializer.Serialize(lista));
            }
        }
        catch { }
        FilaAlterada?.Invoke();
    }
}
