using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>O que aconteceu ao receber um valor do cliente.</summary>
/// <param name="Pagamento">O pagamento gravado na conta (null se o cliente não devia nada e tudo virou crédito).</param>
/// <param name="QuitadoCentavos">Quanto abateu da dívida.</param>
/// <param name="CreditoGeradoCentavos">Quanto passou da dívida e virou crédito do cliente.</param>
/// <param name="CreditoAtualCentavos">Crédito do cliente depois do recebimento.</param>
/// <param name="DividaDepoisCentavos">Quanto ele ainda deve.</param>
public record ResultadoRecebimento(PagamentoCliente? Pagamento, long QuitadoCentavos, long CreditoGeradoCentavos, long CreditoAtualCentavos, long DividaDepoisCentavos);

public partial class ClienteService
{
    /// <summary>Prévia do recebimento (nada é gravado): quanto quita e quanto sobra como crédito.</summary>
    public async Task<(long Quita, long ViraCredito, long DividaDepois)> PreverRecebimentoAsync(int clienteId, long valorCentavos)
    {
        var conta = await ContaAsync(clienteId);
        var quita = Math.Min(Math.Max(valorCentavos, 0), conta.SaldoDevedorCentavos);
        return (quita, Math.Max(valorCentavos, 0) - quita, conta.SaldoDevedorCentavos - quita);
    }

    /// <summary>
    /// Recebe um valor do cliente: abate a dívida (do título mais antigo ao mais novo, como no PC) e o que passar dela fica
    /// como crédito (saldo a favor). Tudo na mesma transação; o operador vem de quem pede (o celular não usa o do PC).
    /// </summary>
    public async Task<ResultadoRecebimento> ReceberDoClienteAsync(int clienteId, long valorCentavos, FormaPagamento forma, string? observacao, string operador)
    {
        if (valorCentavos <= 0)
            throw new RegraDeNegocioException("Informe um valor maior que zero.");
        if (forma == FormaPagamento.APrazo)
            throw new RegraDeNegocioException("Escolha como o cliente pagou: dinheiro, Pix, cartão ou cheque.");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();
        var cliente = await db.Clientes.FindAsync(clienteId)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");

        var conta = await ContaAsync(db, clienteId);
        var quita = Math.Min(valorCentavos, conta.SaldoDevedorCentavos);
        var sobra = valorCentavos - quita;
        var agora = _agora();

        PagamentoCliente? pagamento = null;
        if (quita > 0)
        {
            pagamento = new PagamentoCliente
            {
                ClienteId = clienteId,
                DataHora = agora,
                ValorCentavos = quita,
                Forma = forma,
                Observacao = Limpar(observacao),
                Operador = operador
            };
            db.PagamentosCliente.Add(pagamento);
            await db.SaveChangesAsync();

            // Pagou com cheque: o dinheiro só entra na conta quando o cheque for compensado.
            if (forma == FormaPagamento.Cheque)
            {
                db.ChequesRecebidos.Add(ChequeService.NovoPendente(quita, pagamento.DataHora, cliente.Nome, null, pagamento.Id));
                await db.SaveChangesAsync();
            }
        }

        if (sobra > 0)
            RegistrarAjusteDeCredito(db, cliente, cliente.CreditoCentavos + sobra,
                $"Sobra de pagamento de {Dinheiro.Formatar(valorCentavos)} recebido pelo celular", agora, operador);

        AtividadeService.Registrar(db, TipoAtividade.PagamentoRecebidoNoCelular,
            $"Recebeu {Dinheiro.Formatar(valorCentavos)} de {cliente.Nome} pelo celular" +
            (sobra > 0 ? $" ({Dinheiro.Formatar(quita)} quitou a conta e {Dinheiro.Formatar(sobra)} virou crédito)" : ""),
            $"Cliente {cliente.Nome}", operador, agora);

        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return new ResultadoRecebimento(pagamento, quita, sobra, cliente.CreditoCentavos, conta.SaldoDevedorCentavos - quita);
    }

    /// <summary>Cadastra um cliente pelo celular e deixa o registro na trilha de atividades.</summary>
    public async Task<Cliente> CadastrarPeloCelularAsync(DadosCliente dados, string operador)
    {
        var cliente = await CadastrarAsync(dados);
        await RegistrarAtividadeAsync(TipoAtividade.ClienteCadastradoNoCelular, $"Cadastrou o cliente {cliente.Nome} pelo celular", cliente.Nome, operador);
        return cliente;
    }

    /// <summary>Edita um cliente pelo celular e deixa o registro na trilha de atividades.</summary>
    public async Task EditarPeloCelularAsync(int id, DadosCliente dados, string operador)
    {
        await EditarAsync(id, dados);
        await RegistrarAtividadeAsync(TipoAtividade.ClienteEditadoNoCelular, $"Editou o cadastro de {dados.Nome} pelo celular", dados.Nome, operador);
    }

    private async Task RegistrarAtividadeAsync(TipoAtividade tipo, string descricao, string cliente, string operador)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        AtividadeService.Registrar(db, tipo, descricao, $"Cliente {cliente}", operador, _agora());
        await db.SaveChangesAsync();
    }
}
