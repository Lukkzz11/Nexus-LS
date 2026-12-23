using System.Globalization;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Os modelos de comprovante que a loja pode escolher.</summary>
public enum ModeloCupom
{
    /// <summary>O estilo do ERP PDV Life (padrão).</summary>
    Life = 0,
    /// <summary>Enxuto: um item por linha, sem rótulos extras.</summary>
    Compacto = 1,
    /// <summary>"Comprovante de venda" com número, referência, total da nota, recebido, troco, garantia e assinatura.</summary>
    Comprovante = 2,
    /// <summary>Gasta o mínimo de papel: um item por linha e sem os traços e rótulos que dão para dispensar.</summary>
    Economico = 3,
    /// <summary>Itens numerados, quantidade x preço e total de peças.</summary>
    Detalhado = 4,
    /// <summary>Uma caixinha [ ] por item (e por tamanho), total de peças e "Conferido por". Bom para atacado.</summary>
    Conferencia = 5
}

/// <summary>Um pedaço de uma linha do cupom, em negrito ou não. Grande = nome da loja, que sai maior no papel.</summary>
public record SegmentoCupom(string Texto, bool Negrito, bool Grande = false, double Escala = 1.4);

/// <summary>
/// Monta o texto do cupom NÃO FISCAL de uma venda, em colunas fixas (fonte de largura fixa), pronto para a
/// impressora. Não imprime nada e não conhece o banco nem a janela: recebe a venda e os dados da loja.
/// </summary>
public static class MontadorCupom
{
    /// <summary>O maior número de modelo que existe.</summary>
    public const int UltimoModelo = (int)ModeloCupom.Conferencia;

    public static string Montar(Venda venda, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var lay = Lay(loja);
        var traco = Traco(loja, largura);
        IEnumerable<string> Cab(string t, int l) => lay.CabecalhoEsquerda ? Quebrar(t, l) : Centralizar(t, l);

        // Cabeçalho da loja, na mesma ordem do ERP PDV Life: nome, razão social, endereço, cidade, CNPJ, IE, telefone, e-mail, mensagem
        linhas.AddRange(LinhasDoNome(loja, largura, true));
        if (loja.CupomMostrarRazaoSocial && !string.IsNullOrWhiteSpace(loja.RazaoSocial)) linhas.AddRange(Cab(loja.RazaoSocial, largura));
        var enderecoCompleto = EnderecoCompleto(loja);
        if (loja.CupomMostrarEndereco && enderecoCompleto.Length > 0) linhas.AddRange(Cab(enderecoCompleto, largura));
        if (loja.CupomMostrarCidade && !string.IsNullOrWhiteSpace(loja.CidadeUf)) linhas.AddRange(Cab(loja.CidadeUf, largura));
        if (loja.CupomMostrarDocumento && !string.IsNullOrWhiteSpace(loja.Documento)) linhas.AddRange(Cab($"CNPJ/CPF: {loja.Documento}", largura));
        if (loja.CupomMostrarInscricao && !string.IsNullOrWhiteSpace(loja.InscricaoEstadual)) linhas.AddRange(Cab($"IE: {loja.InscricaoEstadual}", largura));
        if (loja.CupomMostrarTelefone && !string.IsNullOrWhiteSpace(loja.Telefone)) linhas.AddRange(Cab($"WhatsApp / Tel: {loja.Telefone}", largura));
        if (loja.CupomMostrarEmail && !string.IsNullOrWhiteSpace(loja.Email)) linhas.AddRange(Cab(loja.Email, largura));
        if (lay.ExtrasMostrar)
        {
            if (!string.IsNullOrWhiteSpace(lay.Instagram)) linhas.AddRange(Cab($"Instagram: {lay.Instagram.Trim()}", largura));
            if (!string.IsNullOrWhiteSpace(lay.Site)) linhas.AddRange(Cab($"Site: {lay.Site.Trim()}", largura));
            if (!string.IsNullOrWhiteSpace(lay.Horario)) linhas.AddRange(Cab($"Horário: {lay.Horario.Trim()}", largura));
        }
        if (!string.IsNullOrWhiteSpace(loja.CupomMensagemCabecalho))
            foreach (var parte in Paragrafos(loja.CupomMensagemCabecalho))
                linhas.AddRange(Cab(parte, largura));

        var modelo = (ModeloCupom)Math.Clamp(loja.CupomModelo, 0, UltimoModelo);
        var enxuto = modelo is ModeloCupom.Compacto or ModeloCupom.Economico;
        var titulo = !string.IsNullOrWhiteSpace(lay.TituloTexto) ? lay.TituloTexto.Trim().ToUpper(new CultureInfo("pt-BR"))
            : modelo == ModeloCupom.Comprovante ? "COMPROVANTE DE VENDA" : "CUPOM NÃO FISCAL";
        if (loja.CupomTituloEmCaixa)
        {
            // Caixa desenhada com traço contínuo: o "-" da fonte de largura fixa sai picado (parece pontilhado).
            var miolo = $"│ {titulo} │";
            linhas.AddRange(Centralizar("┌" + new string('─', miolo.Length - 2) + "┐", largura));
            linhas.AddRange(Centralizar(miolo, largura));
            linhas.AddRange(Centralizar("└" + new string('─', miolo.Length - 2) + "┘", largura));
        }
        else linhas.AddRange(Centralizar(titulo, largura));
        if (modelo == ModeloCupom.Comprovante) linhas.AddRange(Centralizar($"(NÃO FISCAL)  Nº {venda.Id:000000}", largura));
        if (venda.Cancelada) linhas.AddRange(Centralizar("*** VENDA CANCELADA ***", largura));
        linhas.Add(traco);

        // Dados da venda
        if (modelo == ModeloCupom.Economico)
            linhas.Add(DuasPontas($"Venda #{venda.Id}", venda.DataHora.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), largura));
        else
        {
            linhas.Add($"{lay.Rotulo("venda", "Venda / Pedido:")} #{venda.Id}");
            linhas.Add($"{lay.Rotulo("data", "Data/Hora:")} {venda.DataHora.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
        }
        if (loja.CupomMostrarOperador && !string.IsNullOrWhiteSpace(venda.Operador)) linhas.AddRange(Quebrar($"{lay.Rotulo("operador", "Operador:")} {venda.Operador}", largura));
        if (loja.CupomMostrarCliente && venda.Cliente is not null) linhas.AddRange(Quebrar($"{lay.Rotulo("cliente", "Cliente:")} {venda.Cliente.Nome}", largura));
        if (venda.TabelaPreco == TabelaPreco.Atacado) linhas.Add("Tabela: Atacado");
        linhas.Add(traco);

        // Itens: nome (e tamanho) numa linha, "qtd x unitário ........ total" na seguinte
        if (!enxuto) linhas.Add(lay.Rotulo("itens", "ITENS DA VENDA"));
        // Na conferência cada tamanho tem a sua caixinha; nos outros, o produto aparece uma vez só.
        var unidades = modelo == ModeloCupom.Conferencia
            ? venda.Itens.Select(i => new List<ItemVenda> { i }).ToList()
            : AgruparPorProduto(venda.Itens);
        var numero = 0;
        foreach (var unidade in unidades)
        {
            numero++;
            var marca = modelo == ModeloCupom.Detalhado ? $"{numero:00}. " : "";
            // Produto com 2 ou mais tamanhos: uma entrada só, com cada tamanho e a quantidade (P x1, M x1).
            if (unidade.Count > 1)
            {
                var totalGrupo = Reais(unidade.Sum(i => i.TotalCentavos));
                var qtdGrupo = unidade.Sum(i => i.Quantidade);
                var grade = ResumoTamanhos.Texto(unidade.Select(i => (i.Tamanho, i.Quantidade)), " x");
                var nomeGrupo = unidade[0].NomeProduto;
                if (enxuto)
                {
                    var textoGrupo = $"{qtdGrupo}x {nomeGrupo} ({grade})";
                    if (textoGrupo.Length + totalGrupo.Length + 1 <= largura) linhas.Add(DuasPontas(textoGrupo, totalGrupo, largura));
                    else { linhas.AddRange(Quebrar(textoGrupo, largura)); linhas.Add(DuasPontas("", totalGrupo, largura)); }
                    continue;
                }
                linhas.AddRange(Quebrar(marca + nomeGrupo, largura));
                var referenciaGrupo = unidade.Select(i => i.Referencia).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r));
                if ((loja.CupomMostrarReferencia || modelo == ModeloCupom.Comprovante) && referenciaGrupo is not null)
                    linhas.AddRange(Quebrar($"Ref: {referenciaGrupo}", largura));
                linhas.AddRange(Quebrar($"Tam: {grade}", largura));
                linhas.Add(DuasPontas($"{qtdGrupo} pç", totalGrupo, largura));
                continue;
            }

            var item = unidade[0];
            var nome = item.Tamanho == Tamanhos.SemTamanho ? item.NomeProduto : $"{item.NomeProduto} ({item.Tamanho})";
            var total = Reais(item.TotalCentavos);
            if (enxuto)
            {
                // Uma linha por item: "2x Camiseta (M) ........ R$ 119,80" (se o nome não couber, quebra e o valor vai na linha de baixo)
                var texto = $"{item.Quantidade}x {nome}";
                if (texto.Length + total.Length + 1 <= largura) linhas.Add(DuasPontas(texto, total, largura));
                else { linhas.AddRange(Quebrar(texto, largura)); linhas.Add(DuasPontas("", total, largura)); }
                continue;
            }
            linhas.AddRange(Quebrar(modelo == ModeloCupom.Conferencia ? $"[ ] {item.Quantidade} x {nome}" : marca + nome, largura));
            if ((loja.CupomMostrarReferencia || modelo == ModeloCupom.Comprovante) && !string.IsNullOrWhiteSpace(item.Referencia))
                linhas.AddRange(Quebrar($"Ref: {item.Referencia}", largura));
            linhas.Add(DuasPontas(modelo == ModeloCupom.Conferencia
                ? $"    {Reais(item.PrecoUnitarioCentavos)} cada"
                : $"{item.Quantidade}x {Reais(item.PrecoUnitarioCentavos)}", total, largura));
        }
        if (modelo is ModeloCupom.Detalhado or ModeloCupom.Conferencia)
            linhas.Add($"Total de peças: {venda.Itens.Sum(i => i.Quantidade)}");
        linhas.Add(traco);

        // Totais
        var temAjuste = venda.DescontoCentavos > 0 || venda.AcrescimoCentavos > 0;
        if (!enxuto || temAjuste)
            linhas.Add(DuasPontas(lay.Rotulo("subtotal", "Subtotal:"), Reais(venda.SubtotalCentavos), largura));
        if (venda.DescontoCentavos > 0)
            linhas.Add(DuasPontas(lay.Rotulo("desconto", "Desconto:"), "- " + Reais(venda.DescontoCentavos), largura));
        if (venda.AcrescimoCentavos > 0)
            linhas.Add(DuasPontas(venda.FormaPagamento == FormaPagamento.CartaoCredito || venda.Dividida ? "Acréscimo crédito:" : "Acréscimo:", "+" + Reais(venda.AcrescimoCentavos), largura));
        if (venda.ValeTrocaCentavos > 0)
        {
            linhas.Add(DuasPontas("Total:", Reais(venda.TotalCentavos), largura));
            linhas.Add(DuasPontas("Vale-troca:", "- " + Reais(venda.ValeTrocaCentavos), largura));
            linhas.Add(DuasPontas(modelo == ModeloCupom.Comprovante ? "Restante:" : lay.Rotulo("total", "TOTAL A PAGAR:"), Reais(venda.ValorPagoCentavos), largura));
        }
        else
            linhas.Add(DuasPontas(lay.Rotulo("total", modelo == ModeloCupom.Comprovante ? "Total da Nota:" : "TOTAL A PAGAR:"), Reais(venda.TotalCentavos), largura));

        // Pagamento
        if (loja.CupomMostrarPagamento)
        {
            if (modelo != ModeloCupom.Economico) linhas.Add(traco);
            var rotuloForma = lay.Rotulo("pagamento", modelo == ModeloCupom.Comprovante ? "FORMA DE PGTO.:" : enxuto ? "Pgto:" : "Forma de Pagamento:");
            if (venda.Dividida)
            {
                linhas.AddRange(Quebrar($"{rotuloForma} DIVIDIDO", largura));
                foreach (var parte in venda.Partes())
                {
                    var nome = SelecaoPagamento.Nome(parte.Forma) + (parte.Forma == FormaPagamento.CartaoCredito && parte.Parcelas > 1 ? $" {parte.Parcelas}x" : "");
                    linhas.Add(DuasPontas(nome, Reais(parte.ValorCentavos), largura));
                }
            }
            else
            {
            var forma = SelecaoPagamento.Nome(venda.FormaPagamento).ToUpper(new CultureInfo("pt-BR"));
            if (venda.FormaPagamento == FormaPagamento.CartaoCredito && venda.Parcelas > 1)
                forma += $" {venda.Parcelas}x";
            linhas.AddRange(Quebrar($"{rotuloForma} {forma}", largura));
            }
            if ((venda.FormaPagamento == FormaPagamento.Dinheiro || venda.Dividida) && venda.ValorRecebidoCentavos is long recebido && venda.TrocoCentavos > 0)
            {
                linhas.Add(DuasPontas(lay.Rotulo("recebido", modelo == ModeloCupom.Comprovante ? "Valor Recebido:" : "Recebido:"), Reais(recebido), largura));
                linhas.Add(DuasPontas(lay.Rotulo("troco", "TROCO:"), Reais(venda.TrocoCentavos), largura));
            }
            if (!venda.Dividida && venda.FormaPagamento == FormaPagamento.CartaoCredito && venda.Parcelas > 1)
                linhas.Add(DuasPontas($"{venda.Parcelas}x de", Reais(PrimeiraParcela(venda.ValorPagoCentavos, venda.Parcelas)), largura));
        }

        // Rodapé
        // Como no ERP: sempre há um traço e uma mensagem de agradecimento (a da loja, ou a padrão)
        linhas.Add(traco);
        if (lay.RodapeMostrar)
            foreach (var parte in Paragrafos(string.IsNullOrWhiteSpace(loja.MensagemCupom) ? MensagemPadrao : loja.MensagemCupom))
                linhas.AddRange(Centralizar(parte, largura));
        if (loja.CupomMostrarPix && !string.IsNullOrWhiteSpace(loja.ChavePix))
            linhas.AddRange(Centralizar($"Pix: {loja.ChavePix}", largura));
        MensagemCentral(linhas, lay.LinhasLivres, largura);
        if (!string.IsNullOrWhiteSpace(loja.CupomTextoGarantia))
        {
            linhas.Add(traco);
            foreach (var parte in Paragrafos(loja.CupomTextoGarantia))
                linhas.AddRange(Quebrar(parte, largura));
        }
        if (modelo == ModeloCupom.Conferencia)
        {
            linhas.Add("");
            linhas.AddRange(Quebrar("Conferido por: " + new string('_', Math.Max(8, largura - 16)), largura));
        }
        if (loja.CupomMostrarAssinaturaCliente)
        {
            linhas.Add("");
            linhas.Add("");
            linhas.AddRange(Centralizar(new string('_', Math.Max(10, largura - 8)), largura));
            linhas.AddRange(Centralizar("Assinatura do cliente", largura));
        }
        if (loja.CupomMostrarAssinatura)
            linhas.AddRange(Centralizar(lay.Rotulo("impresso", "Impresso pelo Nexus LS"), largura));

        for (var i = 0; i < Math.Clamp(loja.CupomLinhasFinais, 0, 15); i++) linhas.Add("");
        return string.Join("\n", linhas);
    }

    /// <summary>
    /// Comprovante para presente: o que foi comprado, SEM preços nem dados do pagamento. O código de barras impresso embaixo
    /// leva o número da venda (<see cref="CodigoDeTroca"/>), que é o que a tela Trocas pede.
    /// </summary>
    public static string MontarPresente(Venda venda, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var traco = Traco(loja, largura);

        var p = Pers(loja, PersonalizacaoCupons.Presente);
        string R(string k) => RotulosDosDocumentos.Texto(p, PersonalizacaoCupons.Presente, k);
        CabecalhoDoc(linhas, loja, PersonalizacaoCupons.Presente, largura, true);
        linhas.AddRange(Centralizar(TituloDe(p, "*** PARA PRESENTE ***"), largura));
        MensagemCentral(linhas, p.Topo, largura);
        linhas.Add(traco);
        linhas.Add($"{R("venda")} #{venda.Id}");
        linhas.Add($"{R("data")} {venda.DataHora.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
        linhas.Add(traco);
        foreach (var item in venda.Itens.Where(i => i.Quantidade > 0))
        {
            var nome = item.Tamanho == Tamanhos.SemTamanho ? item.NomeProduto : $"{item.NomeProduto} ({item.Tamanho})";
            linhas.AddRange(Quebrar($"{item.Quantidade} x {nome}", largura));
        }
        linhas.Add(traco);
        if (!string.IsNullOrWhiteSpace(loja.CupomTextoGarantia))
        {
            foreach (var parte in Paragrafos(loja.CupomTextoGarantia))
                linhas.AddRange(Quebrar(parte, largura));
            linhas.Add(traco);
        }
        if (!ComRodape(loja, PersonalizacaoCupons.Presente)) { }
        else if (string.IsNullOrWhiteSpace(p.Rodape))
        {
            linhas.AddRange(Centralizar("PARA TROCAR, APRESENTE ESTE", largura));
            linhas.AddRange(Centralizar("COMPROVANTE NA LOJA", largura));
        }
        else MensagemCentral(linhas, p.Rodape, largura);
        linhas.AddRange(Centralizar($"{R("troca")} {venda.Id}", largura));
        LinhasDoFim(linhas, p, 0);
        return string.Join("\n", linhas);
    }

    /// <summary>Sai embaixo do código de barras de troca (a loja pode trocar o texto ou desligar em Configurações).</summary>
    public const string AvisoDeTroca = "Para trocar a mercadoria, traga este comprovante. A troca não tem prazo.";

    /// <summary>O aviso a imprimir embaixo deste código de barras; nulo se não é código de troca ou a loja desligou o aviso.</summary>
    public static string? AvisoSobBarras(ConfiguracaoLoja loja, string codigo)
    {
        if (!codigo.StartsWith("TROCA", StringComparison.Ordinal)) return null;
        var p = PersonalizacaoCupons.Ler(loja.CuponsPersonalizadosJson);
        if (!p.AvisoTrocaLigado) return null;
        return string.IsNullOrWhiteSpace(p.AvisoTroca) ? AvisoDeTroca : p.AvisoTroca.Trim();
    }

    /// <summary>Como o código de barras e o aviso aparecem na prévia (o código de barras de verdade só sai na impressora).</summary>
    public static string BlocoDoCodigo(ConfiguracaoLoja loja, string codigo)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string> { "" };
        linhas.AddRange(Centralizar("||| || ||| | |||| || |||", largura));
        linhas.AddRange(Centralizar(LegendaDoCodigo(loja, codigo), largura));
        if (AvisoSobBarras(loja, codigo) is { } aviso)
            foreach (var parte in Paragrafos(aviso)) linhas.AddRange(Centralizar(parte, largura));
        return string.Join("\n", linhas);
    }

    /// <summary>
    /// O conteúdo do código de barras impresso no cupom. Tem o prefixo TROCA para o PDV não confundir com a referência
    /// de um produto, e só letras e números para o leitor digitar certo em qualquer teclado.
    /// </summary>
    public static string CodigoDeTroca(Venda venda) => "TROCA" + venda.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>O número da venda de um código de troca ("TROCA6", "troca 6"); nulo se o texto não é um.</summary>
    public static int? LerCodigoDeTroca(string? texto)
    {
        var limpo = (texto ?? "").Trim();
        if (!limpo.StartsWith("TROCA", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(limpo[5..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }

    private static LayoutCupom Lay(ConfiguracaoLoja loja) => PersonalizacaoCupons.Ler(loja.CuponsPersonalizadosJson).Lay;

    /// <summary>A linha que separa as partes do cupom, no caractere que a loja escolheu (nenhum = uma linha em branco).</summary>
    private static string Traco(ConfiguracaoLoja loja, int largura)
    {
        var sep = Lay(loja).Separador;
        return string.IsNullOrEmpty(sep) ? "" : new string(sep[0], largura);
    }

    /// <summary>O nome da loja no topo do cupom: o texto escolhido (ou o nome fantasia), ou nada se a loja desligou.</summary>
    private static IEnumerable<string> LinhasDoNome(ConfiguracaoLoja loja, int largura, bool maiusculas)
    {
        var lay = Lay(loja);
        if (!lay.NomeMostrar) return Array.Empty<string>();
        var nome = string.IsNullOrWhiteSpace(lay.NomeTexto) ? loja.NomeLoja : lay.NomeTexto.Trim();
        if (maiusculas) nome = nome.ToUpper(new CultureInfo("pt-BR"));
        return Centralizar(nome, largura);
    }

    /// <summary>O topo dos documentos (fora o cupom de venda): só o que a loja marcou para este documento.</summary>
    private static void CabecalhoDoc(List<string> linhas, ConfiguracaoLoja loja, string documento, int largura, bool maiusculas)
    {
        var m = ItensDoCupom.Do(loja, documento);
        var lay = Lay(loja);
        if (m.Contains(ItensDoCupom.Nome))
        {
            var nome = string.IsNullOrWhiteSpace(lay.NomeTexto) ? loja.NomeLoja : lay.NomeTexto.Trim();
            linhas.AddRange(Centralizar(maiusculas ? nome.ToUpper(new CultureInfo("pt-BR")) : nome, largura));
        }
        void Se(string chave, string? valor, string prefixo = "")
        {
            if (m.Contains(chave) && !string.IsNullOrWhiteSpace(valor)) linhas.AddRange(Centralizar(prefixo + valor.Trim(), largura));
        }
        Se(ItensDoCupom.Razao, loja.RazaoSocial);
        Se(ItensDoCupom.Endereco, EnderecoCompleto(loja));
        Se(ItensDoCupom.Cidade, loja.CidadeUf);
        Se(ItensDoCupom.Cnpj, loja.Documento, "CNPJ/CPF: ");
        Se(ItensDoCupom.Ie, loja.InscricaoEstadual, "IE: ");
        Se(ItensDoCupom.Tel, loja.Telefone, "WhatsApp / Tel: ");
        Se(ItensDoCupom.Email, loja.Email);
        Se(ItensDoCupom.Instagram, lay.Instagram, "Instagram: ");
    }

    /// <summary>Se este documento sai com a mensagem do fim (a padrão ou a que a loja escreveu).</summary>
    private static bool ComRodape(ConfiguracaoLoja loja, string documento) => ItensDoCupom.Do(loja, documento).Contains(ItensDoCupom.Rodape);

    /// <summary>Se o documento sai com código de barras: o cupom de venda usa a opção própria; os outros, o que a loja marcou.</summary>
    public static bool ComCodigo(ConfiguracaoLoja loja, string documento) =>
        documento == "venda" ? CodigoDoCupomLigado(loja) : ItensDoCupom.Do(loja, documento).Contains(ItensDoCupom.Codigo);

    /// <summary>Se o logo sai neste documento (precisa também ter um logo enviado).</summary>
    public static bool ComLogo(ConfiguracaoLoja loja, string documento) =>
        documento == "venda" || PersonalizacaoCupons.Ler(loja.CuponsPersonalizadosJson).Doc(documento).Mostrar is null
            ? loja.CupomMostrarLogo
            : ItensDoCupom.Do(loja, documento).Contains(ItensDoCupom.Logo);

    /// <summary>O que sai embaixo do código de barras (o número, ou o texto que a loja escreveu com {codigo}).</summary>
    public static string LegendaDoCodigo(ConfiguracaoLoja loja, string codigo)
    {
        var t = Lay(loja).CodigoLegenda;
        return string.IsNullOrWhiteSpace(t) ? codigo : t.Replace("{codigo}", codigo, StringComparison.OrdinalIgnoreCase).Trim();
    }

    /// <summary>Falso se a loja desligou o código de barras do cupom de venda.</summary>
    public static bool CodigoDoCupomLigado(ConfiguracaoLoja loja) => Lay(loja).CodigoMostrar;

    /// <summary>Altura do código de barras impresso, em pontos da tela (30 a 90).</summary>
    public static int AlturaDoCodigo(ConfiguracaoLoja loja) =>
        Math.Clamp(Lay(loja).CodigoAltura, LayoutCupom.CodigoAlturaMin, LayoutCupom.CodigoAlturaMax);

    private static PersonalizacaoDocumento Pers(ConfiguracaoLoja loja, string chave) =>
        PersonalizacaoCupons.Ler(loja.CuponsPersonalizadosJson).Doc(chave);

    private static string TituloDe(PersonalizacaoDocumento p, string padrao) => string.IsNullOrWhiteSpace(p.Titulo) ? padrao : p.Titulo.Trim();

    private static void MensagemCentral(List<string> linhas, string? texto, int largura)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        foreach (var parte in Paragrafos(texto)) linhas.AddRange(Centralizar(parte, largura));
    }

    private static void LinhasDoFim(List<string> linhas, PersonalizacaoDocumento p, int padrao)
    {
        for (var i = 0; i < Math.Clamp(p.LinhasFinais ?? padrao, 0, 15); i++) linhas.Add("");
    }

    private static readonly string[] RotulosEmNegrito =
    {
        "Venda / Pedido:", "Data/Hora:", "Operador:", "Cliente:", "Tabela:", "Forma de Pagamento:", "FORMA DE PGTO.:", "Pgto:",
        "Valor Recebido:", "Recebido:", "Subtotal:"
    };

    /// <summary>
    /// O mesmo texto de <see cref="Montar"/>, dividido em pedaços com e sem negrito (nome da loja, CUPOM NÃO FISCAL,
    /// rótulos, ITENS DA VENDA, TOTAL e TROCO). O nome da loja vai marcado como <see cref="SegmentoCupom.Grande"/>,
    /// porque sai em letra maior. Nas demais linhas só o peso muda, então as colunas continuam alinhadas na prévia
    /// e na impressora (fonte de largura fixa).
    /// </summary>
    public static List<List<SegmentoCupom>> Estilizar(string texto, ConfiguracaoLoja? loja = null)
    {
        var lay = loja is null ? new LayoutCupom() : Lay(loja);
        var pt = new CultureInfo("pt-BR");
        var titulo = string.IsNullOrWhiteSpace(lay.TituloTexto) ? null : lay.TituloTexto.Trim().ToUpper(pt);
        // Linhas inteiras em negrito (totais, título) e rótulos que ficam em negrito antes do valor.
        var inteiras = new List<string> { "TOTAL A PAGAR:", "TROCO:", "Total da Nota:", lay.Rotulo("total", "TOTAL A PAGAR:"), lay.Rotulo("troco", "TROCO:"), lay.Rotulo("itens", "ITENS DA VENDA") };
        var rotulos = RotulosEmNegrito.Concat(new[] { "venda", "data", "operador", "cliente", "pagamento", "recebido", "subtotal" }
            .Select(k => lay.Rotulos.TryGetValue(k, out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : "").Where(t => t.Length > 0)).ToArray();
        var resultado = new List<List<SegmentoCupom>>();
        var jaAchouNome = !lay.NomeMostrar;
        var nomeEsperado = loja is null ? null : (string.IsNullOrWhiteSpace(lay.NomeTexto) ? loja.NomeLoja : lay.NomeTexto).Trim();
        foreach (var linha in texto.Split('\n'))
        {
            var corte = linha.TrimStart();
            var segmentos = new List<SegmentoCupom>();
            if (!jaAchouNome && corte.Length > 0
                && (nomeEsperado is null || string.Equals(corte.Trim(), nomeEsperado, StringComparison.CurrentCultureIgnoreCase)))
            {
                jaAchouNome = true;
                segmentos.Add(new SegmentoCupom(linha, true, Grande: lay.NomeTamanho >= 1, Escala: lay.NomeTamanho >= 2 ? 1.8 : 1.4));
            }
            else if (corte is "CUPOM NÃO FISCAL" || inteiras.Contains(corte) || (titulo is not null && (corte == titulo || corte.StartsWith("│ " + titulo, StringComparison.Ordinal)))
                     || corte.StartsWith("***", StringComparison.Ordinal)
                     || corte.StartsWith("┌", StringComparison.Ordinal) || corte.StartsWith("└", StringComparison.Ordinal)
                     || corte.StartsWith("│ CUPOM", StringComparison.Ordinal)
                     || corte.StartsWith("COMPROVANTE DE VENDA", StringComparison.Ordinal) || corte.StartsWith("│ COMPROVANTE", StringComparison.Ordinal)
                     || inteiras.Any(i => i.EndsWith(':') && corte.StartsWith(i, StringComparison.Ordinal)))
            {
                segmentos.Add(new SegmentoCupom(linha, true));
            }
            else if (lay.RotulosNegrito && rotulos.FirstOrDefault(r => linha.StartsWith(r, StringComparison.Ordinal)) is { } rotulo)
            {
                segmentos.Add(new SegmentoCupom(rotulo, true));
                if (linha.Length > rotulo.Length) segmentos.Add(new SegmentoCupom(linha[rotulo.Length..], false));
            }
            else
            {
                segmentos.Add(new SegmentoCupom(linha, false));
            }
            resultado.Add(segmentos);
        }
        return resultado;
    }

    /// <summary>Mensagem de rodapé quando a loja não escreve a sua (a mesma do ERP PDV Life).</summary>
    public const string MensagemPadrao = "OBRIGADO PELA PREFERÊNCIA! VOLTE SEMPRE!";

    /// <summary>Endereço numa linha só, como no ERP: "Logradouro, número - Bairro".</summary>
    public static string EnderecoCompleto(ConfiguracaoLoja loja)
    {
        var rua = (loja.Endereco ?? "").Trim();
        var numero = (loja.EnderecoNumero ?? "").Trim();
        var bairro = (loja.Bairro ?? "").Trim();
        var texto = numero.Length > 0 ? (rua.Length > 0 ? $"{rua}, {numero}" : numero) : rua;
        if (bairro.Length > 0) texto = texto.Length > 0 ? $"{texto} - {bairro}" : bairro;
        return texto;
    }

    /// <summary>
    /// Lista de separação do pedido para a expedição: sem preços, com uma caixinha [ ] para marcar cada item conferido.
    /// </summary>
    public static string MontarListaSeparacao(Pedido pedido, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var traco = Traco(loja, largura);

        var p = Pers(loja, PersonalizacaoCupons.Separacao);
        string R(string k) => RotulosDosDocumentos.Texto(p, PersonalizacaoCupons.Separacao, k);
        CabecalhoDoc(linhas, loja, PersonalizacaoCupons.Separacao, largura, false);
        linhas.Add(traco);
        linhas.AddRange(Centralizar(TituloDe(p, "LISTA DE SEPARAÇÃO"), largura));
        MensagemCentral(linhas, p.Topo, largura);
        linhas.Add(DuasPontas($"{R("pedido")} {pedido.Numero}", pedido.CriadoEm.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), largura));
        linhas.Add($"{R("etapa")} {RegrasPedido.Nome(pedido.Status)}  ({RegrasPedido.Nome(pedido.Origem)})");
        linhas.AddRange(Quebrar($"{R("cliente")} {pedido.ClienteNome}", largura));
        if (!string.IsNullOrWhiteSpace(pedido.ClienteTelefone)) linhas.Add($"{R("tel")} {pedido.ClienteTelefone}");
        linhas.Add(traco);

        foreach (var item in pedido.Itens)
        {
            var nome = item.Tamanho == Tamanhos.SemTamanho ? item.Nome : $"{item.Nome} ({item.Tamanho})";
            linhas.AddRange(Quebrar($"[ ] {item.Quantidade} x {nome}", largura));
        }
        linhas.Add(traco);
        linhas.Add($"{R("total")} {pedido.Itens.Sum(i => i.Quantidade)}");
        if (!string.IsNullOrWhiteSpace(pedido.Observacao))
        {
            linhas.Add(traco);
            linhas.AddRange(Quebrar($"{R("obs")} {pedido.Observacao}", largura));
        }
        if (ComRodape(loja, PersonalizacaoCupons.Separacao) && !string.IsNullOrWhiteSpace(p.Rodape))
        {
            linhas.Add(traco);
            MensagemCentral(linhas, p.Rodape, largura);
        }
        linhas.Add("");
        linhas.Add(R("separado") + " ____________________");
        LinhasDoFim(linhas, p, 1);
        return string.Join("\n", linhas);
    }

    /// <summary>
    /// O vale-troca impresso: código grande (é o que o PDV lê, com F6), valor, saldo, de qual venda veio e as peças que
    /// voltaram. Sai na mesma impressora do cupom.
    /// </summary>
    public static string MontarValeTroca(SaldoVale vale, IReadOnlyList<ItemDevolucao> itens, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var traco = Traco(loja, largura);

        var p = Pers(loja, PersonalizacaoCupons.Vale);
        string R(string k) => RotulosDosDocumentos.Texto(p, PersonalizacaoCupons.Vale, k);
        CabecalhoDoc(linhas, loja, PersonalizacaoCupons.Vale, largura, false);
        linhas.Add(traco);
        linhas.AddRange(Centralizar(TituloDe(p, "VALE-TROCA"), largura));
        MensagemCentral(linhas, p.Topo, largura);
        linhas.Add("");
        linhas.AddRange(Centralizar(vale.Codigo, largura));
        linhas.Add("");
        linhas.Add(DuasPontas(R("valor"), Reais(vale.ValorCentavos), largura));
        if (vale.UsadoCentavos > 0) linhas.Add(DuasPontas(R("saldo"), Reais(vale.SaldoCentavos), largura));
        linhas.Add(DuasPontas(R("emitido"), vale.CriadoEm.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), largura));
        if (vale.VendaOrigemId is int origem) linhas.Add($"{R("origem")} #{origem}");
        if (!string.IsNullOrWhiteSpace(vale.Cliente)) linhas.AddRange(Quebrar($"{R("cliente")} {vale.Cliente}", largura));
        if (itens.Count > 0)
        {
            linhas.Add(traco);
            foreach (var item in itens)
            {
                var nome = item.Tamanho == Tamanhos.SemTamanho ? item.NomeProduto : $"{item.NomeProduto} ({item.Tamanho})";
                linhas.AddRange(Quebrar($"{item.Quantidade} x {nome}", largura));
            }
        }
        linhas.Add(traco);
        if (ComRodape(loja, PersonalizacaoCupons.Vale))
        foreach (var parte in Paragrafos(string.IsNullOrWhiteSpace(p.Rodape)
                     ? "Apresente este vale no caixa. Vale como pagamento, no todo ou em parte. Não é trocado por dinheiro."
                     : p.Rodape))
            linhas.AddRange(Quebrar(parte, largura));
        LinhasDoFim(linhas, p, 1);
        return string.Join("\n", linhas);
    }

    /// <summary>
    /// O papel que registra a troca: o que o cliente devolveu, quando, por quê e o que recebeu em troca.
    /// Sai mesmo quando o cliente já leva outra peça na hora.
    /// </summary>
    public static string MontarComprovanteTroca(Devolucao troca, string? codigoVale, string? cliente, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var traco = Traco(loja, largura);

        var p = Pers(loja, PersonalizacaoCupons.Troca);
        string R(string k) => RotulosDosDocumentos.Texto(p, PersonalizacaoCupons.Troca, k);
        CabecalhoDoc(linhas, loja, PersonalizacaoCupons.Troca, largura, false);
        linhas.Add(traco);
        linhas.AddRange(Centralizar(TituloDe(p, "COMPROVANTE DE TROCA"), largura));
        linhas.AddRange(Centralizar($"{R("troca")} #{troca.Id}", largura));
        MensagemCentral(linhas, p.Topo, largura);
        linhas.Add("");
        linhas.Add(DuasPontas(R("data"), troca.DataHora.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), largura));
        linhas.Add($"{R("venda")} #{troca.VendaId}");
        if (!string.IsNullOrWhiteSpace(cliente)) linhas.AddRange(Quebrar($"{R("cliente")} {cliente}", largura));
        if (!string.IsNullOrWhiteSpace(troca.Operador)) linhas.AddRange(Quebrar($"{R("atendeu")} {troca.Operador}", largura));
        linhas.Add(traco);
        linhas.Add(R("devolvido"));
        foreach (var item in troca.Itens.OrderBy(i => i.Id))
        {
            var nome = item.Tamanho == Tamanhos.SemTamanho ? item.NomeProduto : $"{item.NomeProduto} ({item.Tamanho})";
            linhas.AddRange(Quebrar($"{item.Quantidade} x {nome}", largura));
            if (!troca.MesmoModelo) linhas.Add(DuasPontas("", Reais(item.ValorCentavos), largura));
        }
        linhas.Add(traco);
        if (troca.MesmoModelo)
        {
            linhas.Add(R("levou"));
            foreach (var item in troca.Itens.OrderBy(i => i.Id))
            {
                var tamanho = item.TamanhoNovo ?? item.Tamanho;
                var nome = tamanho == Tamanhos.SemTamanho ? item.NomeProduto : $"{item.NomeProduto} ({tamanho})";
                linhas.AddRange(Quebrar($"{item.Quantidade} x {nome}", largura));
            }
            linhas.Add(traco);
            linhas.AddRange(Quebrar(R("mesmo"), largura));
        }
        else linhas.Add(DuasPontas(R("total"), Reais(troca.ValorCentavos), largura));
        if (codigoVale is not null) linhas.Add(DuasPontas(R("vale"), codigoVale, largura));
        linhas.Add("");
        foreach (var parte in Paragrafos(R("motivo") + " " + troca.Motivo))
            linhas.AddRange(Quebrar(parte, largura));
        if (ComRodape(loja, PersonalizacaoCupons.Troca) && !string.IsNullOrWhiteSpace(p.Rodape))
        {
            linhas.Add("");
            MensagemCentral(linhas, p.Rodape, largura);
        }
        linhas.Add("");
        linhas.Add("");
        linhas.Add(new string('_', largura));
        linhas.AddRange(Centralizar(R("assinatura"), largura));
        LinhasDoFim(linhas, p, 1);
        return string.Join("\n", linhas);
    }

    /// <summary>A etiqueta que vai junto da peça com defeito. O código de barras (<c>DEF{Id}</c>) sai embaixo.</summary>
    public static string MontarDefeito(PecaDefeito peca, ConfiguracaoLoja loja)
    {
        var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
        var linhas = new List<string>();
        var traco = Traco(loja, largura);

        var p = Pers(loja, PersonalizacaoCupons.Defeito);
        string R(string k) => RotulosDosDocumentos.Texto(p, PersonalizacaoCupons.Defeito, k);
        CabecalhoDoc(linhas, loja, PersonalizacaoCupons.Defeito, largura, false);
        linhas.Add(traco);
        linhas.AddRange(Centralizar(TituloDe(p, "*** PEÇA COM DEFEITO ***"), largura));
        linhas.AddRange(Centralizar(TrocaService.CodigoDeDefeito(peca.Id), largura));
        MensagemCentral(linhas, p.Topo, largura);
        linhas.Add(traco);
        var nome = peca.Tamanho == Tamanhos.SemTamanho ? peca.NomeProduto : $"{peca.NomeProduto} ({peca.Tamanho})";
        linhas.AddRange(Quebrar($"{peca.Quantidade} x {nome}", largura));
        linhas.Add("");
        linhas.Add(R("defeito"));
        foreach (var parte in Paragrafos(peca.Defeito))
            linhas.AddRange(Quebrar(parte, largura));
        linhas.Add(traco);
        linhas.Add($"{R("venda")} #{peca.VendaId}");
        linhas.Add($"{R("recebida")} {peca.CriadoEm.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(peca.Operador)) linhas.AddRange(Quebrar($"{R("quem")} {peca.Operador}", largura));
        linhas.Add("");
        linhas.AddRange(Centralizar(R("naovender"), largura));
        if (ComRodape(loja, PersonalizacaoCupons.Defeito)) MensagemCentral(linhas, p.Rodape, largura);
        LinhasDoFim(linhas, p, 0);
        return string.Join("\n", linhas);
    }

    /// <summary>Venda inventada para a prévia da tela de Configurações e para o cupom de teste.</summary>
    public static Venda VendaDeExemplo() => new()
    {
        Id = 123,
        DataHora = DateTime.Now,
        Operador = "Caixa",
        Cliente = new Cliente { Nome = "Consumidor Final" },
        FormaPagamento = FormaPagamento.Dinheiro,
        SubtotalCentavos = 15980,
        DescontoCentavos = 1000,
        TotalCentavos = 14980,
        ValorRecebidoCentavos = 20000,
        TrocoCentavos = 5020,
        Itens =
        {
            new ItemVenda { NomeProduto = "Camiseta Básica", Referencia = "CAM-001", Tamanho = "M", PrecoUnitarioCentavos = 5990, Quantidade = 2, TotalCentavos = 11980 },
            new ItemVenda { NomeProduto = "Boné Aba Reta", Tamanho = Tamanhos.SemTamanho, PrecoUnitarioCentavos = 4000, Quantidade = 1, TotalCentavos = 4000 }
        }
    };

    // ----- Exemplos para a prévia e o teste de impressão de cada documento -----

    public static Devolucao TrocaDeExemplo() => new()
    {
        Id = 45, VendaId = 123, DataHora = DateTime.Now, Operador = "Caixa", Motivo = "Tamanho: ficou grande", ValorCentavos = 5990,
        Itens = { new ItemDevolucao { NomeProduto = "Camiseta Básica", Tamanho = "M", Quantidade = 1, ValorCentavos = 5990 } }
    };

    public static (SaldoVale vale, List<ItemDevolucao> itens) ValeDeExemplo() =>
        (new SaldoVale(1, "VT7K3M9Q2A", 5990, 0, false, DateTime.Now, "Consumidor Final", 123),
         new List<ItemDevolucao> { new() { NomeProduto = "Camiseta Básica", Tamanho = "M", Quantidade = 1, ValorCentavos = 5990 } });

    public static PecaDefeito DefeitoDeExemplo() => new()
    {
        Id = 7, VendaId = 123, NomeProduto = "Camiseta Básica", Tamanho = "M", Quantidade = 1, Defeito = "Falha na costura da barra",
        CriadoEm = DateTime.Now, Operador = "Caixa"
    };

    public static Pedido PedidoDeExemplo() => new()
    {
        Numero = "PED-2612-0001", ClienteNome = "Consumidor Final", ClienteTelefone = "(81) 99999-0000", CriadoEm = DateTime.Now,
        Observacao = "Entregar até sexta.",
        Itens =
        {
            new ItemPedido { Nome = "Camiseta Básica", Tamanho = "M", Quantidade = 2, PrecoUnitarioCentavos = 5990 },
            new ItemPedido { Nome = "Boné Aba Reta", Tamanho = Tamanhos.SemTamanho, Quantidade = 1, PrecoUnitarioCentavos = 4000 }
        }
    };

    /// <summary>Valor de cada parcela. A primeira leva a sobra dos centavos, para a soma fechar exatamente no total.</summary>
    private static long PrimeiraParcela(long total, int parcelas) => total / parcelas + total % parcelas;

    /// <summary>Divide um texto digitado em várias linhas (Enter) nos seus parágrafos.</summary>
    private static string[] Paragrafos(string texto) => texto.ReplaceLineEndings(Environment.NewLine).Split(Environment.NewLine);

    /// <summary>
    /// Junta os itens do mesmo produto que têm tamanho (uma linha por tamanho no banco) para o cupom mostrar
    /// "P x1, M x1" numa entrada só. A ordem é a da primeira aparição; itens sem tamanho seguem um por um.
    /// </summary>
    internal static List<List<ItemVenda>> AgruparPorProduto(IEnumerable<ItemVenda> itens)
    {
        var resultado = new List<List<ItemVenda>>();
        var porProduto = new Dictionary<(int, string), List<ItemVenda>>();
        foreach (var item in itens)
        {
            if (item.Tamanho == Tamanhos.SemTamanho) { resultado.Add(new List<ItemVenda> { item }); continue; }
            if (!porProduto.TryGetValue((item.ProdutoId, item.NomeProduto), out var grupo))
            {
                porProduto[(item.ProdutoId, item.NomeProduto)] = grupo = new List<ItemVenda>();
                resultado.Add(grupo);
            }
            grupo.Add(item);
        }
        return resultado;
    }

    private static string Reais(long centavos) => Dinheiro.Formatar(centavos).Replace(' ', ' ');

    /// <summary>Texto à esquerda e texto à direita na mesma linha, com espaços no meio. Se não couber, corta o da esquerda.</summary>
    private static string DuasPontas(string esquerda, string direita, int largura)
    {
        var espaco = largura - direita.Length - 1;
        if (espaco < 1) return direita[..Math.Min(direita.Length, largura)];
        if (esquerda.Length > espaco) esquerda = esquerda[..espaco];
        return esquerda + new string(' ', largura - esquerda.Length - direita.Length) + direita;
    }

    private static IEnumerable<string> Centralizar(string texto, int largura) =>
        Quebrar(texto, largura).Select(l => new string(' ', (largura - l.Length) / 2) + l);

    /// <summary>Quebra o texto em linhas de no máximo "largura" caracteres, sem partir palavras (exceto as gigantes).</summary>
    private static List<string> Quebrar(string texto, int largura)
    {
        var resultado = new List<string>();
        var atual = "";

        foreach (var palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = palavra;
            while (p.Length > largura)                 // palavra maior que a linha: corta
            {
                if (atual.Length > 0) { resultado.Add(atual); atual = ""; }
                resultado.Add(p[..largura]);
                p = p[largura..];
            }

            if (atual.Length == 0) atual = p;
            else if (atual.Length + 1 + p.Length <= largura) atual += " " + p;
            else { resultado.Add(atual); atual = p; }
        }

        if (atual.Length > 0) resultado.Add(atual);
        if (resultado.Count == 0) resultado.Add("");
        return resultado;
    }
}
