using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Uma linha do "pacote do titular": o que a loja guarda sobre a pessoa.</summary>
public record DadoDoTitular(string Secao, string Campo, string Valor);

/// <summary>Direitos do titular (LGPD): entregar uma cópia dos dados e retirar os dados pessoais do cadastro.</summary>
public partial class ClienteService
{
    /// <summary>Cadastro, compras, pagamentos, ajustes de crédito, orçamentos e pedidos de um cliente.</summary>
    public async Task<List<DadoDoTitular>> DadosDoTitularAsync(int clienteId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == clienteId)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");

        var dados = new List<DadoDoTitular>();
        void Campo(string secao, string campo, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor)) dados.Add(new(secao, campo, valor));
        }
        static string Data(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        Campo("Cadastro", "Nome", c.Nome);
        Campo("Cadastro", "Razão social", c.RazaoSocial);
        Campo("Cadastro", "CPF/CNPJ", c.DocumentoFormatado);
        Campo("Cadastro", "Inscrição estadual", c.InscricaoEstadual);
        Campo("Cadastro", "Telefone", c.Telefone);
        Campo("Cadastro", "E-mail", c.Email);
        Campo("Cadastro", "Endereço", c.EnderecoCompleto);
        Campo("Cadastro", "Nascimento", c.DataNascimento?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        Campo("Cadastro", "Observação", c.Observacao);
        Campo("Cadastro", "Cliente desde", Data(c.DataCadastro));
        Campo("Cadastro", "Situação", c.Ativo ? "Ativo" : "Desativado");
        Campo("Cadastro", "Limite a prazo", c.LimiteCreditoCentavos > 0 ? Dinheiro.Formatar(c.LimiteCreditoCentavos) : null);
        Campo("Cadastro", "Crédito a favor", Dinheiro.Formatar(c.CreditoCentavos));
        Campo("Cadastro", "Compra no atacado", c.CompraNoAtacado ? "Sim" : "Não");

        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Itens)
            .Where(v => v.ClienteId == clienteId).OrderBy(v => v.Id).ToListAsync();
        foreach (var v in vendas)
        {
            var compra = $"Compra nº {v.Id}";
            Campo(compra, "Data", Data(v.DataHora));
            Campo(compra, "Total", Dinheiro.Formatar(v.TotalCentavos));
            Campo(compra, "Pagamento", SelecaoPagamento.Nome(v.FormaPagamento));
            Campo(compra, "Situação", v.Cancelada ? "Cancelada" : "Concluída");
            foreach (var i in v.Itens)
                Campo(compra, "Item", $"{i.Quantidade} x {i.NomeProduto}{(i.Tamanho == Tamanhos.SemTamanho ? "" : " " + i.Tamanho)} = {Dinheiro.Formatar(i.TotalCentavos)}");
        }

        var pagamentos = await db.PagamentosCliente.AsNoTracking().Where(p => p.ClienteId == clienteId).ToListAsync();
        foreach (var p in pagamentos.OrderBy(p => p.DataHora))
            Campo("Pagamentos da conta", Data(p.DataHora), $"{Dinheiro.Formatar(p.ValorCentavos)} ({SelecaoPagamento.Nome(p.Forma)})");

        foreach (var a in await db.AjustesCreditoCliente.AsNoTracking().Where(a => a.ClienteId == clienteId).OrderBy(a => a.Id).ToListAsync())
            Campo("Ajustes de crédito", Data(a.CriadoEm),
                $"{Dinheiro.Formatar(a.SaldoAnteriorCentavos)} → {Dinheiro.Formatar(a.SaldoNovoCentavos)}: {a.Motivo}");

        foreach (var o in await db.Orcamentos.AsNoTracking().Where(o => o.ClienteId == clienteId).OrderBy(o => o.Id).ToListAsync())
            Campo("Orçamentos", Data(o.CriadoEm), Dinheiro.Formatar(o.TotalCentavos));
        foreach (var p in await db.Pedidos.AsNoTracking().Where(p => p.ClienteId == clienteId).OrderBy(p => p.Id).ToListAsync())
            Campo("Pedidos", Data(p.CriadoEm), Dinheiro.Formatar(p.TotalCentavos));

        return dados;
    }

    /// <summary>Anota na trilha de atividades que a cópia dos dados foi entregue ao titular (pedido de acesso, LGPD). Não repete o nome.</summary>
    public async Task RegistrarEntregaDeDadosAsync(int clienteId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        if (!await db.Clientes.AnyAsync(x => x.Id == clienteId))
            throw new RegraDeNegocioException("Cliente não encontrado.");
        AtividadeService.Registrar(db, TipoAtividade.DadosEntreguesAoTitular,
            $"Entregou a cópia dos dados do cliente nº {clienteId} (LGPD)", $"Cliente nº {clienteId}", null, _agora());
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Retira os dados pessoais do cadastro (e o nome/telefone copiados em orçamentos e pedidos) e desativa o cliente. As
    /// vendas, pagamentos e a trilha de atividades continuam, porque a loja precisa guardá-los. Não tem volta.
    /// </summary>
    public async Task<string> AnonimizarAsync(int clienteId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.Clientes.FindAsync(clienteId)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");

        var devendo = (await ContaAsync(db, clienteId)).SaldoDevedorCentavos;
        if (devendo > 0)
            throw new RegraDeNegocioException($"O cliente ainda deve {Dinheiro.Formatar(devendo)}. Receba a dívida antes de anonimizar.");
        if (c.CreditoCentavos > 0)
            throw new RegraDeNegocioException($"O cliente tem {Dinheiro.Formatar(c.CreditoCentavos)} de crédito. Devolva e zere o crédito antes de anonimizar.");

        var nome = $"Cliente anonimizado nº {c.Id}";
        c.Nome = nome;
        c.RazaoSocial = c.Documento = c.Telefone = c.Email = c.Observacao = c.InscricaoEstadual = null;
        c.Cep = c.Endereco = c.Numero = c.Complemento = c.Bairro = c.Cidade = c.Estado = null;
        c.DataNascimento = null;
        c.LimiteCreditoCentavos = 0;
        c.CompraNoAtacado = false;
        c.Ativo = false;

        foreach (var o in await db.Orcamentos.Where(o => o.ClienteId == clienteId).ToListAsync())
        {
            o.ClienteNome = nome;
            o.ClienteTelefone = null;
        }
        foreach (var p in await db.Pedidos.Where(p => p.ClienteId == clienteId).ToListAsync())
        {
            p.ClienteNome = nome;
            p.ClienteTelefone = null;
        }

        // A trilha registra o fato sem repetir o nome que acabou de ser retirado.
        AtividadeService.Registrar(db, TipoAtividade.ClienteAnonimizado,
            $"Anonimizou os dados pessoais do cliente nº {c.Id} (LGPD)", $"Cliente nº {c.Id}", null, _agora());
        await db.SaveChangesAsync();
        return nome;
    }
}
