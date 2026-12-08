using NexusLS.Core.Metas;
using NexusLS.Core.Models;
using NexusLS.Core.Pdf;
using NexusLS.Core.Seguranca;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>
/// Os PDFs da seção 8.4 montados com uma loja de exemplo. Com NEXUSLS_PRINTS apontando para uma pasta, grava os PDFs
/// lá para conferir lado a lado com os modelos aprovados (docs/estudo-visual/web/ideias/pdf).
/// </summary>
public sealed class PdfsDoNexusTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private static readonly DateTime Hoje = new(2026, 12, 5, 19, 40, 0);

    private static readonly ConfiguracaoLoja Loja = new()
    {
        NomeLoja = "Bella Moda", Documento = "12345678000190", InscricaoEstadual = "123.456.789.110", Endereco = "Rua das Flores",
        EnderecoNumero = "120", Bairro = "Centro", CidadeUf = "Campinas/SP", Telefone = "(19) 3232-4545", WhatsApp = "(19) 99876-5432",
        Instagram = "bellamoda", ChavePix = "financeiro@bellamoda.com.br", HorarioFuncionamento = "de segunda a sábado, das 9h às 19h"
    };

    public void Dispose() => _banco.Dispose();

    private (int Cliente, int Funcionario) Semear()
    {
        using var db = _banco.CriarContexto();
        var fornecedor = new Fornecedor { Nome = "Confecções Aurora", Telefone = "(11) 4002-8922" };
        db.Fornecedores.Add(fornecedor);
        var produtos = new[]
        {
            new Produto { Nome = "Vestido midi floral", Categoria = "Vestidos", PrecoVendaCentavos = 18990, PrecoCustoCentavos = 8200, EstoqueAtual = 2, EstoqueMinimo = 6, CodigoBarras = "7891234560011" },
            new Produto { Nome = "Calça jeans wide leg", Categoria = "Calças", PrecoVendaCentavos = 15990, PrecoCustoCentavos = 7100, EstoqueAtual = 0, EstoqueMinimo = 4, CodigoBarras = "7891234560028" },
            new Produto { Nome = "Blusa de linho", Categoria = "Blusas", PrecoVendaCentavos = 8990, PrecoCustoCentavos = 3600, EstoqueAtual = 14, EstoqueMinimo = 5, CodigoBarras = "7891234560035" },
            new Produto { Nome = "Saia plissada", Categoria = "Saias", PrecoVendaCentavos = 12990, PrecoCustoCentavos = 5400, EstoqueAtual = 9, EstoqueMinimo = 3 },
            new Produto { Nome = "Cinto de couro", Categoria = "Acessórios", PrecoVendaCentavos = 6990, PrecoCustoCentavos = 2500, EstoqueAtual = 1, EstoqueMinimo = 4 }
        };
        db.Produtos.AddRange(produtos);
        db.SaveChanges();
        var compra = new Compra { FornecedorId = fornecedor.Id, DataHora = Hoje.AddDays(-40), TotalCentavos = 0 };
        compra.Itens.Add(new ItemCompra { ProdutoId = produtos[0].Id, NomeProduto = produtos[0].Nome, Quantidade = 6, CustoUnitarioCentavos = 8200 });
        compra.Itens.Add(new ItemCompra { ProdutoId = produtos[1].Id, NomeProduto = produtos[1].Nome, Quantidade = 4, CustoUnitarioCentavos = 7100 });
        db.Compras.Add(compra);

        var cliente = new Cliente
        {
            Nome = "Mariana Alves Costa", Documento = "12345678909", Telefone = "(19) 99123-4567", Email = "mariana.costa@email.com",
            Endereco = "Av. Brasil", Numero = "450", Bairro = "Jardim Guanabara", Cidade = "Campinas", Estado = "SP",
            DataNascimento = new DateTime(1992, 1, 14), DataCadastro = new DateTime(2024, 3, 10), LimiteCreditoCentavos = 150000, CreditoCentavos = 4500
        };
        db.Clientes.Add(cliente);
        var func = new Funcionario
        {
            Nome = "Juliana Santos", Cargo = "Vendedora", Perfil = PerfilFuncionario.Vendedor, PinHash = "x", DataCadastro = new DateTime(2024, 2, 1),
            Cpf = "98765432100", Rg = "12.345.678-9", DataNascimento = new DateTime(1996, 7, 2), Telefone = "(19) 98888-1111", Email = "ju@email.com",
            Endereco = "Rua Sete", Numero = "33", Bairro = "Centro", Cidade = "Campinas", Estado = "SP", DataAdmissao = new DateTime(2024, 2, 1),
            SalarioCentavos = 180000, ContatoEmergenciaNome = "Ana Santos (mãe)", ContatoEmergenciaTelefone = "(19) 97777-2222"
        };
        db.Funcionarios.Add(func);
        db.SaveChanges();

        var rnd = new Random(7);
        var vendedores = new[] { "Juliana Santos", "Carla Mendes", "Rafael Lima" };
        var formas = new[] { FormaPagamento.Pix, FormaPagamento.CartaoCredito, FormaPagamento.CartaoDebito, FormaPagamento.Dinheiro };
        for (var d = -45; d <= 0; d++)
        {
            var dia = Hoje.Date.AddDays(d);
            var qtd = dia.DayOfWeek == DayOfWeek.Sunday ? 2 : 6 + rnd.Next(6);
            for (var k = 0; k < qtd; k++)
            {
                var p = produtos[rnd.Next(produtos.Length)];
                var q = 1 + rnd.Next(2);
                var total = p.PrecoVendaCentavos * q;
                var v = new Venda
                {
                    DataHora = dia.AddHours(9 + rnd.Next(10)).AddMinutes(rnd.Next(60)), SubtotalCentavos = total, TotalCentavos = total,
                    FormaPagamento = formas[rnd.Next(formas.Length)], Operador = vendedores[rnd.Next(vendedores.Length)],
                    ClienteId = rnd.Next(5) == 0 ? cliente.Id : null
                };
                v.Itens.Add(new ItemVenda { ProdutoId = p.Id, NomeProduto = p.Nome, PrecoUnitarioCentavos = p.PrecoVendaCentavos, Quantidade = q, TotalCentavos = total, CustoUnitarioCentavos = p.PrecoCustoCentavos });
                db.Vendas.Add(v);
            }
        }
        // Duas compras a prazo da Mariana: uma vencida e uma a vencer.
        foreach (var (dias, valor) in new[] { (-50, 24270L), (-20, 31980L) })
        {
            var v = new Venda { DataHora = Hoje.Date.AddDays(dias).AddHours(15), SubtotalCentavos = valor, TotalCentavos = valor, FormaPagamento = FormaPagamento.APrazo, Operador = "Juliana Santos", ClienteId = cliente.Id };
            v.Itens.Add(new ItemVenda { ProdutoId = produtos[0].Id, NomeProduto = produtos[0].Nome, PrecoUnitarioCentavos = valor, Quantidade = 1, TotalCentavos = valor });
            db.Vendas.Add(v);
        }
        db.PagamentosCliente.Add(new PagamentoCliente { ClienteId = cliente.Id, DataHora = Hoje.AddDays(-10), ValorCentavos = 8000, Forma = FormaPagamento.Pix });

        var turno = new TurnoCaixa { DataAbertura = Hoje.Date.AddHours(8).AddMinutes(52), TrocoInicialCentavos = 20000, Operador = "Juliana Santos", DataFechamento = Hoje.Date.AddHours(19).AddMinutes(12) };
        db.TurnosCaixa.Add(turno);
        db.SaveChanges();
        db.MovimentosCaixa.Add(new MovimentoCaixa { TurnoId = turno.Id, DataHora = Hoje.Date.AddHours(14), Tipo = TipoMovimentoCaixa.Sangria, ValorCentavos = 50000, Descricao = "banco" });
        db.FechamentosCaixa.Add(new FechamentoCaixa { TurnoId = turno.Id, DataHora = Hoje.Date.AddHours(19), EsperadoDinheiroCentavos = 41230, ConferidoDinheiroCentavos = 41230 });
        db.SaveChanges();
        return (cliente.Id, func.Id);
    }

    [Fact]
    public async Task Gera_todos_os_pdfs_da_secao_8_4()
    {
        var (cliente, func) = Semear();
        PdfsDoNexus.GeradorQr = _ => { var m = new bool[25, 25]; for (var i = 0; i < 25; i++) for (var j = 0; j < 25; j++) m[i, j] = (i * 7 + j * 3) % 5 < 2; return m; };
        var s = new PdfsDoNexus(_banco.Fabrica);
        var meta = new ConfiguracaoMeta(true, 300000, new Dictionary<string, long> { ["Juliana Santos"] = 100000, ["Carla Mendes"] = 90000 });
        var cfg = new ConfiguracaoSeguranca { ComissaoPadraoPercent = 3 };
        var de = new DateTime(2026, 11, 1); var ate = new DateTime(2026, 11, 30);
        var pdfs = new Dictionary<string, byte[]>
        {
            ["resumo-do-dia"] = await s.ResumoDoDiaAsync(Hoje.Date, Loja, meta, Hoje),
            ["vendas-do-periodo"] = await s.VendasDoPeriodoAsync(de, ate, Loja, cfg, Hoje),
            ["posicao-de-estoque"] = await s.PosicaoDeEstoqueAsync(Loja, Hoje),
            ["lista-de-reposicao"] = await s.ListaDeReposicaoAsync(Loja, Hoje),
            ["folha-de-inventario"] = await s.FolhaDeInventarioAsync(Loja, false, Hoje),
            ["ficha-do-cliente"] = await s.FichaDoClienteAsync(cliente, Loja, Hoje),
            ["extrato-da-conta"] = await s.ExtratoAsync(cliente, Loja, Hoje),
            ["lembrete-de-pagamento"] = await s.LembreteAsync(cliente, Loja, Hoje),
            ["ficha-do-funcionario"] = await s.FichaDoFuncionarioAsync(func, Loja, false, cfg, meta, Hoje),
            ["desempenho-e-comissao"] = await s.DesempenhoAsync(func, de, ate, Loja, cfg, meta, Hoje),
            ["recibo-de-pagamento"] = await s.ReciboAsync(func, de, ate, Loja, cfg, Hoje)
        };
        PdfsDoNexus.GeradorQr = null;
        foreach (var (nome, bytes) in pdfs)
        {
            Assert.True(bytes.Length > 800, nome);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
        if (Environment.GetEnvironmentVariable("NEXUSLS_PRINTS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            foreach (var (nome, bytes) in pdfs) File.WriteAllBytes(Path.Combine(pasta, nome + ".pdf"), bytes);
        }
    }

    [Fact]
    public void Comprovante_do_whatsapp_a_prazo_e_cartao()
    {
        var cliente = new Cliente { Nome = "Ana Paula Ribeiro" };
        var prazo = new Venda
        {
            Id = 1284, DataHora = new DateTime(2026, 12, 5, 15, 42, 0), SubtotalCentavos = 18480, TotalCentavos = 18480, FormaPagamento = FormaPagamento.APrazo,
            Operador = "Ana Souza", Cliente = cliente, ClienteId = 1,
            Itens = { new() { ProdutoId = 1, NomeProduto = "Bermuda tactel azul", Tamanho = "40", Quantidade = 1, PrecoUnitarioCentavos = 4500, TotalCentavos = 4500 },
                      new() { ProdutoId = 2, NomeProduto = "Bermuda jeans", Tamanho = "40", Quantidade = 2, PrecoUnitarioCentavos = 6990, TotalCentavos = 13980 } }
        };
        var cartao = new Venda
        {
            Id = 1291, DataHora = new DateTime(2026, 12, 8, 17, 8, 0), SubtotalCentavos = 26960, DescontoCentavos = 2696, TotalCentavos = 24264,
            FormaPagamento = FormaPagamento.CartaoCredito, Parcelas = 3, Operador = "Bruno", Cliente = new Cliente { Nome = "Carlos Lima" },
            Itens = { new() { ProdutoId = 3, NomeProduto = "Camiseta básica branca", Tamanho = "M", Quantidade = 2, PrecoUnitarioCentavos = 3490, TotalCentavos = 6980 },
                      new() { ProdutoId = 4, NomeProduto = "Boné aba curva", Tamanho = "Preto", Quantidade = 1, PrecoUnitarioCentavos = 3990, TotalCentavos = 3990 },
                      new() { ProdutoId = 5, NomeProduto = "Tênis casual", Tamanho = "41", Quantidade = 1, PrecoUnitarioCentavos = 15990, TotalCentavos = 15990 } }
        };
        var a = ComprovanteEstreito.Gerar(prazo, Loja, new ExtrasDoComprovante(null, new DateTime(2027, 1, 4), 37545));
        var b = ComprovanteEstreito.Gerar(cartao, Loja);
        cartao.Cancelada = true; cartao.MotivoCancelamento = "Cliente desistiu da compra";
        var c = ComprovanteEstreito.Gerar(cartao, Loja);
        foreach (var x in new[] { a, b, c }) Assert.Contains("/MediaBox [0 0 283.46 ", System.Text.Encoding.Latin1.GetString(x));
        if (Environment.GetEnvironmentVariable("NEXUSLS_PRINTS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllBytes(Path.Combine(pasta, "venda-a-prazo.pdf"), a);
            File.WriteAllBytes(Path.Combine(pasta, "venda-cartao.pdf"), b);
            File.WriteAllBytes(Path.Combine(pasta, "venda-cancelada.pdf"), c);
        }
    }

    [Fact]
    public async Task Pdfs_saem_com_banco_vazio()
    {
        using (var db = _banco.CriarContexto())
        {
            db.Clientes.Add(new Cliente { Nome = "Sem compras" });
            db.Funcionarios.Add(new Funcionario { Nome = "Novo", PinHash = "x" });
            db.SaveChanges();
        }
        var s = new PdfsDoNexus(_banco.Fabrica);
        Assert.NotEmpty(await s.ResumoDoDiaAsync(Hoje.Date, Loja, null, Hoje));
        Assert.NotEmpty(await s.VendasDoPeriodoAsync(Hoje.Date.AddDays(-6), Hoje.Date, Loja, null, Hoje));
        Assert.NotEmpty(await s.PosicaoDeEstoqueAsync(Loja, Hoje));
        Assert.NotEmpty(await s.ListaDeReposicaoAsync(Loja, Hoje));
        Assert.NotEmpty(await s.FolhaDeInventarioAsync(Loja, true, Hoje));
        Assert.NotEmpty(await s.FichaDoClienteAsync(1, Loja, Hoje));
        Assert.NotEmpty(await s.ExtratoAsync(1, Loja, Hoje));
        Assert.NotEmpty(await s.LembreteAsync(1, Loja, Hoje));
        Assert.NotEmpty(await s.FichaDoFuncionarioAsync(1, Loja, true, null, null, Hoje));
        Assert.NotEmpty(await s.DesempenhoAsync(1, Hoje.Date.AddDays(-6), Hoje.Date, Loja, null, null, Hoje));
        Assert.NotEmpty(await s.ReciboAsync(1, Hoje.Date.AddDays(-6), Hoje.Date, Loja, null, Hoje));
    }

    [Theory]
    [InlineData(182050, "mil oitocentos e vinte reais e cinquenta centavos")]
    [InlineData(100, "um real")]
    [InlineData(10000, "cem reais")]
    [InlineData(110000, "mil e cem reais")]
    [InlineData(250099, "dois mil e quinhentos reais e noventa e nove centavos")]
    [InlineData(5, "cinco centavos")]
    public void Valor_por_extenso(long centavos, string esperado) => Assert.Equal(esperado, Extenso.Reais(centavos));

    [Fact]
    public void Pix_copia_e_cola_tem_crc_certo()
    {
        var t = PixCopiaECola.Montar("financeiro@bellamoda.com.br", "Bella Moda", "Campinas/SP", 24270);
        Assert.StartsWith("000201", t);
        Assert.Contains("5406242.70", t);
        Assert.Contains("5802BR5910BELLA MODA6008CAMPINAS", t);
        Assert.Equal(PixCopiaECola.Crc16(t[..^4]).ToString("X4"), t[^4..]);
        // Exemplo público do CRC16-CCITT-FALSE: "123456789" → 29B1.
        Assert.Equal(0x29B1, PixCopiaECola.Crc16("123456789"));
    }
}
