using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// Quem de fato manda o texto para uma impressora. O Core só conhece esta interface; a implementação
/// (impressora do Windows) fica no projeto da interface, e os testes usam uma impressora de mentira.
/// </summary>
public interface IImpressoraCupom
{
    Task ImprimirAsync(string texto, ConfiguracaoLoja loja);

    /// <summary>O texto com um código de barras embaixo. Quem não sabe desenhar o código imprime só o texto.</summary>
    Task ImprimirComCodigoAsync(string texto, ConfiguracaoLoja loja, string codigo) => ImprimirAsync(texto, loja);

    /// <summary>O texto com um QR Code embaixo (relatório do dia). Quem não desenha QR imprime o texto e o código.</summary>
    Task ImprimirComQrAsync(string texto, ConfiguracaoLoja loja, string conteudoQr) => ImprimirAsync(texto + "\n" + conteudoQr, loja);
}

/// <summary>Gera e imprime o cupom de uma venda com os dados da loja salvos em Configurações.</summary>
public class CupomService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly ConfiguracaoService _configuracao;
    private readonly IImpressoraCupom _impressora;
    private readonly Gaveta.GavetaService? _gaveta;

    public CupomService(IDbContextFactory<PdvDbContext> fabrica, ConfiguracaoService configuracao, IImpressoraCupom impressora, Gaveta.GavetaService? gaveta = null)
    {
        _fabrica = fabrica;
        _configuracao = configuracao;
        _impressora = impressora;
        _gaveta = gaveta;
    }

    public async Task<string> GerarTextoAsync(int vendaId)
    {
        var (texto, _) = await GerarAsync(vendaId);
        return texto;
    }

    /// <summary>Imprime (ou reimprime) o cupom, mesmo que a impressão automática esteja desligada.</summary>
    public async Task ImprimirAsync(int vendaId)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        var texto = MontadorCupom.Montar(venda, loja);
        if (venda.Cancelada || !MontadorCupom.CodigoDoCupomLigado(loja)) await _impressora.ImprimirAsync(texto, loja);
        else await _impressora.ImprimirComCodigoAsync(texto, loja, MontadorCupom.CodigoDeTroca(venda));
    }
    /// <summary>Imprime o comprovante para presente: sem preços e com o código de barras de troca.</summary>
    public async Task ImprimirPresenteAsync(int vendaId)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        if (venda.Cancelada) throw new RegraDeNegocioException("Venda cancelada não tem comprovante para presente.");
        await EnviarAsync(PersonalizacaoCupons.Presente, MontadorCupom.MontarPresente(venda, loja), loja, MontadorCupom.CodigoDeTroca(venda));
    }

    /// <summary>Manda um documento (fora o cupom de venda) com o logo e o código de barras só se a loja marcou.</summary>
    private Task EnviarAsync(string documento, string texto, ConfiguracaoLoja loja, string? codigo)
    {
        // A configuração vem nova do banco a cada impressão: mudar aqui não afeta mais nada.
        loja.CupomMostrarLogo = MontadorCupom.ComLogo(loja, documento);
        return codigo is not null && MontadorCupom.ComCodigo(loja, documento)
            ? _impressora.ImprimirComCodigoAsync(texto, loja, codigo)
            : _impressora.ImprimirAsync(texto, loja);
    }

    /// <summary>O comprovante da venda em PDF (padrão visual do Nexus, com campo de assinatura do cliente).</summary>
    public async Task<byte[]> GerarPdfAsync(int vendaId, bool pedirAssinatura = true)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        return Pdf.DocumentosPdf.ComprovanteVenda(venda, loja, null, pedirAssinatura);
    }

    /// <summary>Gera o PDF do comprovante e guarda na gaveta (Cupons). Devolve o caminho do arquivo.</summary>
    public async Task<string> GuardarPdfNaGavetaAsync(int vendaId)
    {
        if (_gaveta is null) throw new RegraDeNegocioException("A gaveta de documentos não está disponível.");
        var (venda, _) = await CarregarVendaAsync(vendaId);
        var bytes = await GerarPdfAsync(vendaId);
        return _gaveta.Salvar(Gaveta.CategoriaGaveta.Cupons, Pdf.DocumentosPdf.NomeComprovante(venda), bytes);
    }

    /// <summary>Tudo o que o envio por WhatsApp precisa: o PDF (guardado na gaveta), o telefone do cliente (vazio sem cliente) e a mensagem.</summary>
    public async Task<(string Telefone, string Mensagem, string Caminho)> PrepararWhatsAppAsync(int vendaId)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        // O PDF do WhatsApp é o estreito (100 mm), que cabe na tela do celular; a gaveta recebe o mesmo arquivo.
        if (_gaveta is null) throw new RegraDeNegocioException("A gaveta de documentos não está disponível.");
        var caminho = _gaveta.Salvar(Gaveta.CategoriaGaveta.Cupons, Pdf.DocumentosPdf.NomeComprovante(venda),
            Pdf.ComprovanteEstreito.Gerar(venda, loja, await ExtrasDoComprovanteAsync(venda)));
        return (venda.Cliente?.Telefone ?? "", Comunicacao.RegrasWhatsApp.MensagemComprovante(venda, loja.NomeLoja), caminho);
    }

    /// <summary>O comprovante estreito (o mesmo do WhatsApp do PC) em bytes, com nome do arquivo, telefone do cliente e a mensagem pronta. Não grava nada.</summary>
    public async Task<(byte[] Pdf, string NomeArquivo, string Telefone, string Mensagem)> ComprovanteEstreitoAsync(int vendaId)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        var pdf = Pdf.ComprovanteEstreito.Gerar(venda, loja, await ExtrasDoComprovanteAsync(venda));
        return (pdf, Pdf.DocumentosPdf.NomeComprovante(venda), venda.Cliente?.Telefone ?? "",
            Comunicacao.RegrasWhatsApp.MensagemComprovante(venda, loja.NomeLoja));
    }

    /// <summary>
    /// Chamado logo após finalizar a venda: guarda o PDF na gaveta (se a opção estiver ligada) e imprime (se a impressão
    /// automática estiver ligada). Falha ao guardar o PDF nunca impede a venda nem a impressão. Devolve se imprimiu.
    /// </summary>
    public async Task<bool> ImprimirAoFinalizarAsync(int vendaId)
    {
        var loja = await _configuracao.ObterAsync();
        if (loja.SalvarCupomPdfAoFinalizar && _gaveta is not null)
        {
            try { await GuardarPdfNaGavetaAsync(vendaId); }
            catch (Exception ex) { Diagnostico.RegistroDeLog.Erro("Não foi possível guardar o PDF do cupom na gaveta.", ex); }
        }
        if (loja.NaoImprimeComprovantes || !loja.ImprimirCupomAoFinalizar) return false;

        await ImprimirAsync(vendaId);
        return true;
    }

    /// <summary>Imprime a lista de separação de um pedido (sem preços), na mesma impressora do cupom.</summary>
    public async Task ImprimirListaSeparacaoAsync(int pedidoId)
    {
        var loja = await _configuracao.ObterAsync();
        await using var db = await _fabrica.CreateDbContextAsync();
        var pedido = await db.Pedidos.AsNoTracking().Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pedidoId)
            ?? throw new RegraDeNegocioException("Pedido não encontrado.");
        await EnviarAsync(PersonalizacaoCupons.Separacao, MontadorCupom.MontarListaSeparacao(pedido, loja), loja, null);
    }

    /// <summary>Imprime (ou reimprime) o vale-troca pelo código, com o saldo de agora.</summary>
    public async Task ImprimirValeTrocaAsync(string codigo)
    {
        var loja = await _configuracao.ObterAsync();
        await EnviarAsync(PersonalizacaoCupons.Vale, await GerarValeTrocaAsync(codigo, loja), loja, null);
    }

    /// <summary>Imprime (ou reimprime) o comprovante de uma troca.</summary>
    public async Task ImprimirComprovanteTrocaAsync(int devolucaoId)
    {
        var loja = await _configuracao.ObterAsync();
        await EnviarAsync(PersonalizacaoCupons.Troca, await GerarComprovanteTrocaAsync(devolucaoId, loja), loja, null);
    }

    /// <summary>O texto do comprovante da troca (o mesmo que vai para a impressora).</summary>
    public async Task<string> GerarComprovanteTrocaAsync(int devolucaoId, ConfiguracaoLoja? loja = null)
    {
        loja ??= await _configuracao.ObterAsync();
        await using var db = await _fabrica.CreateDbContextAsync();
        var troca = await db.Devolucoes.AsNoTracking().Include(d => d.Itens).FirstOrDefaultAsync(d => d.Id == devolucaoId)
            ?? throw new RegraDeNegocioException("Troca não encontrada.");
        if (troca.Cancelada) throw new RegraDeNegocioException("Esta troca foi cancelada: não há comprovante.");
        var vale = await db.ValesTroca.AsNoTracking().Where(v => v.DevolucaoId == troca.Id).Select(v => v.Codigo).FirstOrDefaultAsync();
        var cliente = troca.ClienteId is int c
            ? await db.Clientes.AsNoTracking().Where(x => x.Id == c).Select(x => x.Nome).FirstOrDefaultAsync()
            : null;
        return MontadorCupom.MontarComprovanteTroca(troca, vale, cliente, loja);
    }

    /// <summary>Imprime (ou reimprime) a etiqueta de uma peça com defeito, com o código de barras.</summary>
    public async Task ImprimirDefeitoAsync(int pecaId)
    {
        var loja = await _configuracao.ObterAsync();
        await using var db = await _fabrica.CreateDbContextAsync();
        var peca = await db.PecasDefeito.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pecaId)
            ?? throw new RegraDeNegocioException("Peça com defeito não encontrada.");
        await EnviarAsync(PersonalizacaoCupons.Defeito, MontadorCupom.MontarDefeito(peca, loja), loja, TrocaService.CodigoDeDefeito(peca.Id));
    }

    /// <summary>O texto do vale-troca (o mesmo que vai para a impressora).</summary>
    public async Task<string> GerarValeTrocaAsync(string codigo, ConfiguracaoLoja? loja = null)
    {
        loja ??= await _configuracao.ObterAsync();
        await using var db = await _fabrica.CreateDbContextAsync();
        var vale = await TrocaService.AcharValeAsync(db, codigo) ?? throw new RegraDeNegocioException("Vale-troca não encontrado.");
        var saldo = await TrocaService.SaldoAsync(db, vale);
        var itens = vale.DevolucaoId is int d
            ? await db.ItensDevolucao.AsNoTracking().Where(i => i.DevolucaoId == d).OrderBy(i => i.Id).ToListAsync()
            : new List<ItemDevolucao>();
        return MontadorCupom.MontarValeTroca(saldo, itens, loja);
    }

    /// <summary>Cupom de teste com uma venda de exemplo, usando os dados do formulário (mesmo antes de salvar).</summary>
    /// <summary>Imprime um texto pronto (recibo de pagamento do crediário etc.) com os dados de impressão da loja.</summary>
    public async Task ImprimirTextoAsync(string texto)
    {
        var loja = await _configuracao.ObterAsync();
        await _impressora.ImprimirAsync(texto, loja);
    }

    /// <summary>"Imprimir relatório": na impressora de comprovantes, só o dia e o QR (os valores não vão no papel).</summary>
    public async Task ImprimirRelatorioDoDiaAsync(DateTime dia)
    {
        var loja = await _configuracao.ObterAsync();
        if (loja.NaoImprimeComprovantes)
            throw new RegraDeNegocioException("A loja está configurada para não imprimir comprovantes.");
        var texto = RelatorioDiaQr.TextoDoPapel(dia, loja.NomeLoja, loja.LarguraCupom, DateTime.Now);
        await _impressora.ImprimirComQrAsync(texto, loja, RelatorioDiaQr.Codigo(dia));
    }

    public Task ImprimirTesteAsync(ConfiguracaoLoja loja)
    {
        var venda = MontadorCupom.VendaDeExemplo();
        venda.Operador = loja.NomeOperador;
        var texto = MontadorCupom.Montar(venda, loja);
        return MontadorCupom.CodigoDoCupomLigado(loja)
            ? _impressora.ImprimirComCodigoAsync(texto, loja, MontadorCupom.CodigoDeTroca(venda))
            : _impressora.ImprimirAsync(texto, loja);
    }

    /// <summary>Teste de um documento com dados de exemplo e os ajustes da tela (mesmo antes de salvar).</summary>
    public Task ImprimirTesteDocumentoAsync(ConfiguracaoLoja loja, string documento)
    {
        switch (documento)
        {
            case PersonalizacaoCupons.Presente:
            {
                var venda = MontadorCupom.VendaDeExemplo();
                return EnviarAsync(documento, MontadorCupom.MontarPresente(venda, loja), loja, MontadorCupom.CodigoDeTroca(venda));
            }
            case PersonalizacaoCupons.Troca:
                return EnviarAsync(documento, MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, "Consumidor Final", loja), loja, null);
            case PersonalizacaoCupons.Vale:
            {
                var (vale, itens) = MontadorCupom.ValeDeExemplo();
                return EnviarAsync(documento, MontadorCupom.MontarValeTroca(vale, itens, loja), loja, vale.Codigo);
            }
            case PersonalizacaoCupons.Defeito:
            {
                var peca = MontadorCupom.DefeitoDeExemplo();
                return EnviarAsync(documento, MontadorCupom.MontarDefeito(peca, loja), loja, TrocaService.CodigoDeDefeito(peca.Id));
            }
            case PersonalizacaoCupons.Separacao:
                return EnviarAsync(documento, MontadorCupom.MontarListaSeparacao(MontadorCupom.PedidoDeExemplo(), loja), loja, null);
            default:
                return ImprimirTesteAsync(loja);
        }
    }

    private async Task<(string texto, ConfiguracaoLoja loja)> GerarAsync(int vendaId)
    {
        var (venda, loja) = await CarregarVendaAsync(vendaId);
        return (MontadorCupom.Montar(venda, loja), loja);
    }

    /// <summary>A venda com itens e cliente (e a referência de cada item, se o cupom mostra), e os dados da loja.</summary>
    /// <summary>Fotos dos produtos e, na venda a prazo, o vencimento e quanto o cliente ainda pode comprar.</summary>
    private async Task<Pdf.ExtrasDoComprovante> ExtrasDoComprovanteAsync(Venda venda)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var ids = venda.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var fotos = new Dictionary<int, byte[]>();
        if (Pdf.ComprovanteEstreito.CarregarFoto is { } carregar)
        {
            var arquivos = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id) && p.FotoArquivo != null)
                .Select(p => new { p.Id, p.FotoArquivo }).ToListAsync();
            foreach (var a in arquivos)
            {
                try { if (carregar(a.FotoArquivo!) is { Length: > 0 } jpg) fotos[a.Id] = jpg; }
                catch (Exception) { /* foto que não abre: sai a inicial */ }
            }
        }
        DateTime? vencimento = null;
        long? disponivel = null;
        if (venda.FormaPagamento == FormaPagamento.APrazo && venda.ClienteId is int clienteId)
        {
            var conta = await ClienteService.ContaAsync(db, clienteId);
            vencimento = conta.Titulos.FirstOrDefault(t => t.VendaId == venda.Id)?.Vencimento;
            var limite = venda.Cliente?.LimiteCreditoCentavos ?? 0;
            if (limite > 0) disponivel = limite - conta.SaldoDevedorCentavos;
        }
        return new Pdf.ExtrasDoComprovante(fotos, vencimento, disponivel);
    }

    private async Task<(Venda venda, ConfiguracaoLoja loja)> CarregarVendaAsync(int vendaId)
    {
        var loja = await _configuracao.ObterAsync();

        await using var db = await _fabrica.CreateDbContextAsync();
        var venda = await db.Vendas.AsNoTracking()
            .Include(v => v.Itens).Include(v => v.Cliente)
            .FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException("Venda não encontrada.");

        if (loja.CupomMostrarReferencia)
        {
            var ids = venda.Itens.Select(i => i.ProdutoId).Distinct().ToList();
            var refs = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Referencia }).ToDictionaryAsync(p => p.Id, p => p.Referencia);
            foreach (var item in venda.Itens) item.Referencia = refs.GetValueOrDefault(item.ProdutoId);
        }

        return (venda, loja);
    }
}
