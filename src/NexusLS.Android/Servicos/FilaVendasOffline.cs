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
    public sealed record ItemSalvo(string ProdutoId, string Tamanho, int Quantidade, decimal PrecoUnitario, decimal? TotalEditado,
        string? ProdutoNome = null, string? Referencia = null, bool VenderSemBaixa = false);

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
        string? UltimoErro = null,
        int Tentativas = 0,
        bool Parada = false);

    private static string CaminhoRascunho => Path.Combine(FileSystem.AppDataDirectory, "rascunho_venda.json");
    private static string CaminhoPendentes => Path.Combine(FileSystem.AppDataDirectory, "vendas_pendentes.json");

    public static event Action? FilaAlterada;

    // Uma trava só para o arquivo da fila e outra para o reenvio: o timer da tela, o monitor e o botão de sincronizar
    // podem chamar ao mesmo tempo, e uma venda nova guardada no meio de um reenvio não pode ser apagada.
    private static readonly object TravaArquivo = new();
    private static readonly SemaphoreSlim TravaReenvio = new(1, 1);

    /// <summary>Erro que não melhora tentando de novo (produto apagado, regras): a venda para de ser reenviada sozinha.</summary>
    private static bool ErroDefinitivo(string mensagem) =>
        mensagem.Contains("não existe mais", StringComparison.OrdinalIgnoreCase)
        || mensagem.Contains("regras de permissão", StringComparison.OrdinalIgnoreCase);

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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            RegistroDeFalhas.Gravar("guardar o rascunho da venda", ex);
        }
    }

    public static RascunhoSalvo? LerRascunho()
    {
        try
        {
            if (!File.Exists(CaminhoRascunho)) return null;
            return JsonSerializer.Deserialize<RascunhoSalvo>(File.ReadAllText(CaminhoRascunho));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            RegistroDeFalhas.Gravar("ler o rascunho da venda", ex);
            return null;
        }
    }

    public static void LimparRascunho()
    {
        try { if (File.Exists(CaminhoRascunho)) File.Delete(CaminhoRascunho); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { RegistroDeFalhas.Gravar("apagar o rascunho da venda", ex); }
    }

    public static List<VendaPendente> ListarPendentes()
    {
        lock (TravaArquivo)
        {
            try
            {
                if (!File.Exists(CaminhoPendentes)) return [];
                return JsonSerializer.Deserialize<List<VendaPendente>>(File.ReadAllText(CaminhoPendentes)) ?? [];
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                RegistroDeFalhas.Gravar("ler a fila de vendas offline", ex);
                return [];
            }
        }
    }

    /// <summary>Lê, muda e grava a fila numa vez só (ninguém mexe no arquivo no meio).</summary>
    private static void AlterarLista(Action<List<VendaPendente>> mudar)
    {
        lock (TravaArquivo)
        {
            var lista = ListarPendentes();
            mudar(lista);
            SalvarListaSemAviso(lista);
        }
        FilaAlterada?.Invoke();
    }

    public static int QuantidadePendentes => ListarPendentes().Count;

    public static void GuardarPendente(EnviadorDeVenda.PedidoEnvioVenda pedido, string? erro)
    {
        var c = pedido.Calculo;
        var nova = new VendaPendente(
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
            pedido.Itens.Select(i => new ItemSalvo(i.Produto.Id, i.Tamanho, i.Quantidade, i.PrecoUnitario, i.TotalEditado,
                i.Produto.Nome, i.Produto.Referencia, i.Produto.VenderSemBaixa)).ToList(),
            erro);

        AlterarLista(lista =>
        {
            lista.RemoveAll(x => x.VendaGuid == pedido.VendaGuid);
            lista.Add(nova);
        });
    }

    public static void RemoverPendente(Guid guid) => AlterarLista(lista => lista.RemoveAll(x => x.VendaGuid == guid));

    /// <param name="incluirParadas">Botão de sincronizar: tenta também as que pararam por erro definitivo.</param>
    public static async Task<(int Enviadas, int Restantes)> ReenviarPendentesAsync(CancellationToken ct = default, bool incluirParadas = false)
    {
        if (!NuvemDaLoja.Entrou) return (0, QuantidadePendentes);
        if (!await TravaReenvio.WaitAsync(0, ct)) return (0, QuantidadePendentes); // outro reenvio já está rodando

        try
        {
            var lista = ListarPendentes();
            if (lista.Count == 0) return (0, 0);

            int enviadas = 0;
            var resultados = new Dictionary<Guid, (bool Ok, string Mensagem)>();

            foreach (var pend in lista)
            {
                if (pend.Parada && !incluirParadas) continue;
                var itens = new List<ItemCarrinho>();
                foreach (var it in pend.Itens)
                {
                    var prod = DadosLocais.Produtos.FirstOrDefault(p => p.Id == it.ProdutoId)
                        ?? new ProdutoMobile(it.Referencia ?? "", "", it.ProdutoNome ?? "Produto", "", it.PrecoUnitario, 0m, 0, 0,
                            new Dictionary<string, int>(), it.ProdutoId, VenderSemBaixa: it.VenderSemBaixa);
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
                resultados[pend.VendaGuid] = (res.Sucesso, res.Mensagem);
                if (res.Sucesso)
                {
                    enviadas++;
                    if (!string.IsNullOrEmpty(res.DocId)) LeitorErpFirebase.MarcarVendaPropria(res.DocId);
                }
            }

            // Grava de novo só o que mudou, sobre a fila ATUAL (uma venda guardada durante o envio continua lá).
            var paradasAgora = new List<VendaPendente>();
            int restantes = 0;
            AlterarLista(atual =>
            {
                for (var i = atual.Count - 1; i >= 0; i--)
                {
                    var p = atual[i];
                    if (!resultados.TryGetValue(p.VendaGuid, out var r)) continue;
                    if (r.Ok) { atual.RemoveAt(i); continue; }
                    var parada = ErroDefinitivo(r.Mensagem);
                    if (parada && !p.Parada) paradasAgora.Add(p);
                    atual[i] = p with { UltimoErro = r.Mensagem, Tentativas = p.Tentativas + 1, Parada = parada };
                }
                restantes = atual.Count;
            });

            foreach (var p in paradasAgora)
                NotificadorVendasAndroid.NotificarEvento("Venda do celular não entrou na loja",
                    $"Venda de {DadosLocais.FormatarMoeda(p.Total)} ({p.ClienteNome}): {p.UltimoErro ?? "erro"} Ela fica guardada; toque em sincronizar para tentar de novo.",
                    9200 + Math.Abs(p.VendaGuid.GetHashCode() % 500));

            return (enviadas, restantes);
        }
        finally
        {
            TravaReenvio.Release();
        }
    }

    private static void SalvarListaSemAviso(List<VendaPendente> lista)
    {
        try
        {
            if (lista.Count == 0)
            {
                if (File.Exists(CaminhoPendentes)) File.Delete(CaminhoPendentes);
            }
            else
            {
                // Grava num arquivo novo e troca: se o app fechar no meio, a fila antiga não fica corrompida.
                var tmp = CaminhoPendentes + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(lista));
                File.Move(tmp, CaminhoPendentes, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RegistroDeFalhas.Gravar("gravar a fila de vendas offline", ex);
        }
    }
}
