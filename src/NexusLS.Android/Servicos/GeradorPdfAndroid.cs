using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Gera PDFs no modelo oficial do Nexus (ComprovanteEstreito 100 mm com faixa azul #0067B8,
/// resumo da compra, itens com inicial, total azul, cartão de pagamento, troca 30 dias e código de conferência)
/// e relatórios no modelo oficial A4, compartilhando via Android com a mensagem padrão do Nexus.
/// </summary>
public static class GeradorPdfAndroid
{
    public static string CodigoDeConferencia(VendaMobile v)
    {
        var totalCentavos = (long)Math.Round(v.Total * 100m);
        var texto = $"{v.Id}|{totalCentavos}|{v.DataHora:yyyyMMddHHmmss}|False";
        uint h = 2166136261;
        foreach (var c in texto) { h ^= c; h *= 16777619; }
        return $"{v.Id}-{(h ^ (h >> 16)) & 0xFFFF:X4}";
    }

    public static async Task CompartilharComprovanteAsync(VendaMobile venda)
    {
        var caminho = GerarComprovanteOficial(venda, presente: false);
        var mensagem = DadosLocais.MensagemComprovante(venda);
        await CompartilharArquivoComMensagemAsync(caminho, $"Comprovante #{venda.Id}", mensagem);
    }

    public static async Task CompartilharComprovantePresenteAsync(VendaMobile venda)
    {
        var caminho = GerarComprovanteOficial(venda, presente: true);
        var mensagem = $"Olá! Segue o comprovante de presente (sem preços) da *{DadosLocais.NomeLoja}* para troca em até 30 dias.";
        await CompartilharArquivoComMensagemAsync(caminho, $"Comprovante de presente #{venda.Id}", mensagem);
    }

    public static async Task CompartilharRelatorioAsync(RelatorioMobile relatorio)
    {
        var caminho = GerarRelatorioOficial(relatorio);
        var mensagem = DadosLocais.MensagemRelatorio(relatorio);
        await CompartilharArquivoComMensagemAsync(caminho, relatorio.Titulo, mensagem);
    }

    /// <summary>Bônus M4: Gera etiqueta de roupa 50×75 mm em PDF (com ou sem preço) pronta para impressora térmica Bluetooth/Wi-Fi.</summary>
    public static async Task CompartilharEtiquetaAsync(ProdutoMobile produto, string tamanho, int copias, bool comPreco)
    {
        var caminho = await Task.Run(() => GerarEtiquetaPdf(produto, tamanho, Math.Clamp(copias, 1, 30), comPreco));
        await CompartilharArquivoComMensagemAsync(caminho, $"Etiqueta {produto.Nome}", $"Etiqueta 50×75mm — {produto.Nome} ({tamanho})");
    }

    private static string GerarEtiquetaPdf(ProdutoMobile produto, string tamanho, int copias, bool comPreco)
    {
        var pasta = Path.Combine(FileSystem.CacheDirectory, "comprovantes");
        Directory.CreateDirectory(pasta);
        var caminho = Path.Combine(pasta, $"etiqueta-{produto.Referencia}-{DateTime.Now:HHmmss}.pdf");

#if ANDROID
        using var doc = new global::Android.Graphics.Pdf.PdfDocument();
        const int W = 142;
        const int H = 213;

        var navy = global::Android.Graphics.Color.ParseColor("#0D1526");
        var azul = global::Android.Graphics.Color.ParseColor("#0067B8");
        var cinza = global::Android.Graphics.Color.ParseColor("#475569");

        using var pBranco = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White };
        using var pNavy = new global::Android.Graphics.Paint { Color = navy, AntiAlias = true };
        using var pAzul = new global::Android.Graphics.Paint { Color = azul, AntiAlias = true };
        using var pMarca = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White, TextSize = 9.5f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pNome = new global::Android.Graphics.Paint { Color = navy, TextSize = 9.5f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pRef = new global::Android.Graphics.Paint { Color = cinza, TextSize = 8f, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pPreco = new global::Android.Graphics.Paint { Color = azul, TextSize = 15f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pCod = new global::Android.Graphics.Paint { Color = navy, TextSize = 7.5f, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pBarra = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.Black };

        var codigo = !string.IsNullOrWhiteSpace(produto.CodigoBarras) ? produto.CodigoBarras : produto.Referencia;
        var nomeCurto = produto.Nome.Length > 22 ? produto.Nome[..22] + "…" : produto.Nome;

        for (int n = 1; n <= copias; n++)
        {
            var pageInfo = new global::Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(W, H, n).Create();
            var page = doc.StartPage(pageInfo);
            var c = page.Canvas!;
            c.DrawRect(0, 0, W, H, pBranco);

            c.DrawRect(0, 0, W, 28, pNavy);
            c.DrawText(DadosLocais.NomeLoja.ToUpperInvariant(), W / 2f, 18, pMarca);

            c.DrawText(nomeCurto, W / 2f, 48, pNome);
            c.DrawText($"Ref. {produto.Referencia}", W / 2f, 62, pRef);

            c.DrawRoundRect(new global::Android.Graphics.RectF(42, 72, 100, 100), 6, 6, pAzul);
            c.DrawText(string.IsNullOrWhiteSpace(tamanho) ? "ÚN" : tamanho, W / 2f, 91, pMarca);

            if (comPreco)
                c.DrawText(DadosLocais.FormatarMoeda(produto.PrecoVenda), W / 2f, 128, pPreco);

            float x = 16;
            float yTop = comPreco ? 142 : 124;
            float barH = 38;
            foreach (var ch in codigo)
            {
                var bits = (ch * 31 + 7) & 0x1F;
                for (int b = 0; b < 5 && x < W - 16; b++)
                {
                    if (((bits >> b) & 1) == 1)
                        c.DrawRect(x, yTop, x + 1.5f, yTop + barH, pBarra);
                    x += 2.2f;
                }
            }
            c.DrawText(codigo, W / 2f, yTop + barH + 12, pCod);

            doc.FinishPage(page);
        }

        using var fs = File.Create(caminho);
        doc.WriteTo(fs);
#endif
        return caminho;
    }

    private static string GerarComprovanteOficial(VendaMobile venda, bool presente)
    {
        var pasta = Path.Combine(FileSystem.CacheDirectory, "comprovantes");
        Directory.CreateDirectory(pasta);
        var sufixo = presente ? "presente" : "venda";
        var caminho = Path.Combine(pasta, $"comprovante-{sufixo}-{venda.Id}.pdf");

#if ANDROID
        const int largura = 284; // 100 mm (igual ComprovanteEstreito.cs)
        const float m = 16f;
        const float w = largura - 2 * m;
        int extrasAltura = (!presente && venda.Desconto > 0m ? 18 : 0) + (!presente && venda.Acrescimo > 0m ? 18 : 0);
        int altura = 480 + extrasAltura + venda.Itens.Count * 42;

        using var doc = new global::Android.Graphics.Pdf.PdfDocument();
        var pageInfo = new global::Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(largura, altura, 1).Create();
        var page = doc.StartPage(pageInfo);
        var c = page.Canvas!;

        var azul = global::Android.Graphics.Color.ParseColor("#0067B8");
        var escuro = global::Android.Graphics.Color.ParseColor("#0F172A");
        var cinza = global::Android.Graphics.Color.ParseColor("#475569");
        var leve = global::Android.Graphics.Color.ParseColor("#64748B");
        var fundoCinza = global::Android.Graphics.Color.ParseColor("#F4F6F9");
        var fundoAzul = global::Android.Graphics.Color.ParseColor("#F0F6FC");
        var linha = global::Android.Graphics.Color.ParseColor("#E2E8F0");

        using var pBranco = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White, AntiAlias = true };
        using var pAzul = new global::Android.Graphics.Paint { Color = azul, AntiAlias = true };
        using var pFundoCinza = new global::Android.Graphics.Paint { Color = fundoCinza, AntiAlias = true };
        using var pFundoAzul = new global::Android.Graphics.Paint { Color = fundoAzul, AntiAlias = true };
        using var pLinha = new global::Android.Graphics.Paint { Color = linha, StrokeWidth = 0.8f, AntiAlias = true };
        using var pLinhaForte = new global::Android.Graphics.Paint { Color = escuro, StrokeWidth = 1.2f, AntiAlias = true };

        using var pLogoTxt = new global::Android.Graphics.Paint { Color = azul, TextSize = 13f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pFaixaTit = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White, TextSize = 13f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pFaixaSub = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.ParseColor("#DCEEFF"), TextSize = 8.5f, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pObrig = new global::Android.Graphics.Paint { Color = escuro, TextSize = 13.5f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pSubCentro = new global::Android.Graphics.Paint { Color = cinza, TextSize = 9.5f, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pRotulo = new global::Android.Graphics.Paint { Color = leve, TextSize = 8f, AntiAlias = true };
        using var pValor = new global::Android.Graphics.Paint { Color = escuro, TextSize = 9.5f, FakeBoldText = true, AntiAlias = true };
        using var pSec = new global::Android.Graphics.Paint { Color = cinza, TextSize = 8.5f, FakeBoldText = true, AntiAlias = true };
        using var pItemTit = new global::Android.Graphics.Paint { Color = escuro, TextSize = 9.5f, FakeBoldText = true, AntiAlias = true };
        using var pItemSub = new global::Android.Graphics.Paint { Color = leve, TextSize = 8f, AntiAlias = true };
        using var pItemVal = new global::Android.Graphics.Paint { Color = escuro, TextSize = 9.5f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pTotalVal = new global::Android.Graphics.Paint { Color = azul, TextSize = 16f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pBordaCard = new global::Android.Graphics.Paint { Color = linha, StrokeWidth = 0.9f, AntiAlias = true };
        pBordaCard.SetStyle(global::Android.Graphics.Paint.Style.Stroke);

        // Fundo branco
        c.DrawRect(0, 0, largura, altura, pBranco);

        // 1. Faixa azul superior (#0067B8)
        c.DrawRect(0, 0, largura, 88, pAzul);
        c.DrawRoundRect(new global::Android.Graphics.RectF(largura / 2f - 17, 14, largura / 2f + 17, 48), 8, 8, pBranco);
        c.DrawText("LS", largura / 2f, 35, pLogoTxt);
        c.DrawText(DadosLocais.NomeLoja, largura / 2f, 65, pFaixaTit);
        c.DrawText(presente ? "Comprovante de presente · Nexus" : "Comprovante oficial · Nexus", largura / 2f, 78, pFaixaSub);

        // 2. Saudação
        var primeiro = string.IsNullOrWhiteSpace(venda.Cliente) || venda.Cliente.Equals("Cliente balcão", StringComparison.OrdinalIgnoreCase) || venda.Cliente.StartsWith("Consumidor", StringComparison.OrdinalIgnoreCase)
            ? ""
            : ", " + venda.Cliente.Trim().Split(' ')[0];
        float y = 112;
        c.DrawText(presente ? "Presente especial para você!" : $"Obrigado pela compra{primeiro}!", largura / 2f, y, pObrig);
        y += 14;
        c.DrawText(presente ? "Guarde este comprovante caso precise trocar." : "Aqui está o resumo do que você levou.", largura / 2f, y, pSubCentro);

        // 3. Caixa de metadados (#F4F6F9)
        y += 14;
        c.DrawRoundRect(new global::Android.Graphics.RectF(m, y, m + w, y + 62), 8, 8, pFundoCinza);
        c.DrawText("Compra", m + 10, y + 15, pRotulo);
        c.DrawText($"nº {venda.Id}", m + 10, y + 27, pValor);
        c.DrawText("Data", m + w / 2f + 4, y + 15, pRotulo);
        c.DrawText($"{venda.DataHora:dd/MM/yyyy} às {venda.Hora}", m + w / 2f + 4, y + 27, pValor);
        c.DrawText("Origem", m + 10, y + 43, pRotulo);
        c.DrawText(venda.Origem, m + 10, y + 55, pValor);
        c.DrawText("Peças", m + w / 2f + 4, y + 43, pRotulo);
        c.DrawText(venda.Itens.Sum(i => i.Quantidade).ToString(), m + w / 2f + 4, y + 55, pValor);

        // 4. O QUE VOCÊ LEVOU
        y += 78;
        c.DrawText("O QUE VOCÊ LEVOU", m, y, pSec);
        y += 10;

        foreach (var item in venda.Itens)
        {
            c.DrawRoundRect(new global::Android.Graphics.RectF(m, y, m + 26, y + 26), 6, 6, pFundoCinza);
            var inicial = string.IsNullOrWhiteSpace(item.Nome) ? "P" : item.Nome[..1].ToUpperInvariant();
            c.DrawText(inicial, m + 13, y + 17, pLogoTxt);

            var nomeCurto = item.Nome.Length > 26 ? item.Nome[..25] + "…" : item.Nome;
            c.DrawText(nomeCurto, m + 34, y + 11, pItemTit);
            if (presente)
            {
                c.DrawText($"Quantidade: {item.Quantidade}", m + 34, y + 22, pItemSub);
            }
            else
            {
                c.DrawText($"{item.Quantidade} × {DadosLocais.FormatarMoeda(item.PrecoUnitario)}", m + 34, y + 22, pItemSub);
                c.DrawText(DadosLocais.FormatarMoeda(item.Subtotal), m + w, y + 15, pItemVal);
            }

            y += 34;
            c.DrawLine(m, y, m + w, y, pLinha);
            y += 8;
        }

        if (!presente)
        {
            if (venda.Desconto > 0m)
            {
                y += 8;
                c.DrawText("Desconto", m, y, pItemSub);
                c.DrawText("- " + DadosLocais.FormatarMoeda(venda.Desconto), m + w, y, pItemVal);
                y += 8;
            }
            if (venda.Acrescimo > 0m)
            {
                y += 8;
                c.DrawText($"Acréscimo cartão ({venda.Parcelas}x)", m, y, pItemSub);
                c.DrawText("+ " + DadosLocais.FormatarMoeda(venda.Acrescimo), m + w, y, pItemVal);
                y += 8;
            }

            // 5. Total em destaque azul
            y += 4;
            c.DrawLine(m, y, m + w, y, pLinhaForte);
            y += 22;
            c.DrawText("Total", m, y - 2, pValor);
            c.DrawText(DadosLocais.FormatarMoeda(venda.Total), m + w, y, pTotalVal);

            // 6. Cartão de pagamento
            y += 18;
            c.DrawText("PAGAMENTO", m, y, pSec);
            y += 8;
            var rectPag = new global::Android.Graphics.RectF(m, y, m + w, y + 38);
            c.DrawRoundRect(rectPag, 8, 8, pBranco);
            c.DrawRoundRect(rectPag, 8, 8, pBordaCard);
            var formaTxt = venda.FormaPagamento == "Cartão crédito" && venda.Parcelas > 1
                ? $"{venda.FormaPagamento} ({venda.Parcelas}x)"
                : venda.FormaPagamento;
            c.DrawText(formaTxt, m + 12, y + 17, pItemTit);
            c.DrawText($"Pago em {venda.DataHora:dd/MM/yyyy} · {venda.Cliente}", m + 12, y + 30, pItemSub);
            y += 50;
        }
        else
        {
            y += 14;
        }

        // 7. Aviso de troca com barra azul de 3pt
        c.DrawRoundRect(new global::Android.Graphics.RectF(m, y, m + w, y + 34), 6, 6, pFundoAzul);
        c.DrawRect(m, y, m + 3, y + 34, pAzul);
        c.DrawText("Troca em até 30 dias, com a etiqueta na peça", m + 10, y + 14, pItemTit);
        c.DrawText("e apresentando este comprovante.", m + 10, y + 26, pItemSub);

        // 8. Rodapé + Código de conferência
        y += 50;
        c.DrawLine(m, y, m + w, y, pLinha);
        y += 16;
        c.DrawText("Volte sempre!", largura / 2f, y, pObrig);
        y += 14;
        c.DrawText($"Código {CodigoDeConferencia(venda)}", largura / 2f, y, pSubCentro);
        y += 12;
        c.DrawText("Documento sem valor fiscal", largura / 2f, y, pSubCentro);

        doc.FinishPage(page);
        using var fs = File.Create(caminho);
        doc.WriteTo(fs);
#endif
        return caminho;
    }

    private static string GerarRelatorioOficial(RelatorioMobile relatorio)
    {
        var pasta = Path.Combine(FileSystem.CacheDirectory, "comprovantes");
        Directory.CreateDirectory(pasta);
        var caminho = Path.Combine(pasta, $"relatorio-{relatorio.Id}.pdf");

#if ANDROID
        using var doc = new global::Android.Graphics.Pdf.PdfDocument();
        var pageInfo = new global::Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(595, 842, 1).Create();
        var page = doc.StartPage(pageInfo);
        var c = page.Canvas!;

        var azul = global::Android.Graphics.Color.ParseColor("#0067B8");
        var escuro = global::Android.Graphics.Color.ParseColor("#0F172A");
        var cinza = global::Android.Graphics.Color.ParseColor("#475569");
        var linha = global::Android.Graphics.Color.ParseColor("#CBD5E1");

        using var pBranco = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White };
        using var pAzul = new global::Android.Graphics.Paint { Color = azul, AntiAlias = true };
        using var pLogoTxt = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.White, TextSize = 16, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Center };
        using var pCab = new global::Android.Graphics.Paint { Color = escuro, TextSize = 16, FakeBoldText = true, AntiAlias = true };
        using var pTit = new global::Android.Graphics.Paint { Color = escuro, TextSize = 20, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pSub = new global::Android.Graphics.Paint { Color = cinza, TextSize = 11, AntiAlias = true };
        using var pSubDir = new global::Android.Graphics.Paint { Color = cinza, TextSize = 11, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pTxt = new global::Android.Graphics.Paint { Color = escuro, TextSize = 12.5f, AntiAlias = true };
        using var pVal = new global::Android.Graphics.Paint { Color = escuro, TextSize = 12.5f, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pTot = new global::Android.Graphics.Paint { Color = azul, TextSize = 16, FakeBoldText = true, AntiAlias = true, TextAlign = global::Android.Graphics.Paint.Align.Right };
        using var pLinha = new global::Android.Graphics.Paint { Color = linha, StrokeWidth = 1 };
        using var pLinhaAzul = new global::Android.Graphics.Paint { Color = azul, StrokeWidth = 2 };

        c.DrawRect(0, 0, 595, 842, pBranco);

        // Cabeçalho igual resumo-do-dia.png
        c.DrawRoundRect(new global::Android.Graphics.RectF(40, 36, 78, 74), 8, 8, pAzul);
        c.DrawText("LS", 59, 61, pLogoTxt);
        c.DrawText(DadosLocais.NomeLoja, 90, 52, pCab);
        c.DrawText("Nexus Mobile · Relatório oficial", 90, 68, pSub);

        c.DrawText(relatorio.Titulo, 555, 54, pTit);
        c.DrawText($"Emitido em {DateTime.Now:dd/MM/yyyy às HH:mm}", 555, 70, pSubDir);
        c.DrawLine(40, 88, 555, 88, pLinhaAzul);

        float y = 122;
        int numPagina = 1;
        foreach (var (rotulo, valor) in relatorio.GerarLinhas())
        {
            if (y > 760)
            {
                c.DrawText($"Nexus LS · Página {numPagina} · Documento sem valor fiscal", 40, 810, pSub);
                doc.FinishPage(page);
                numPagina++;
                pageInfo = new global::Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(595, 842, numPagina).Create();
                page = doc.StartPage(pageInfo);
                c = page.Canvas!;
                c.DrawRect(0, 0, 595, 842, pBranco);
                c.DrawText($"{relatorio.Titulo} (cont.)", 40, 52, pCab);
                c.DrawLine(40, 66, 555, 66, pLinhaAzul);
                y = 96;
            }
            var rotCurto = rotulo.Length > 52 ? rotulo[..52] + "…" : rotulo;
            c.DrawText(rotCurto, 40, y, pTxt);
            c.DrawText(valor, 555, y, pVal);
            y += 10;
            c.DrawLine(40, y, 555, y, pLinha);
            y += 18;
        }

        y += 10;
        c.DrawText("Total", 40, y, pCab);
        c.DrawText(relatorio.ObterTotal(), 555, y, pTot);

        c.DrawText($"Nexus LS · emitido em {DateTime.Now:dd/MM/yyyy às HH:mm} · Documento sem valor fiscal", 40, 810, pSub);

        doc.FinishPage(page);
        using var fs = File.Create(caminho);
        doc.WriteTo(fs);
#endif
        return caminho;
    }

    private static Task CompartilharArquivoComMensagemAsync(string caminhoPdf, string titulo, string mensagem)
    {
#if ANDROID
        var ctx = global::Android.App.Application.Context;
        var arquivo = new Java.IO.File(caminhoPdf);
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(ctx, $"{ctx.PackageName}.arquivos", arquivo);

        var intent = new global::Android.Content.Intent(global::Android.Content.Intent.ActionSend);
        intent.SetType("application/pdf");
        intent.PutExtra(global::Android.Content.Intent.ExtraStream, uri);
        intent.PutExtra(global::Android.Content.Intent.ExtraText, mensagem);
        intent.PutExtra(global::Android.Content.Intent.ExtraSubject, titulo);
        intent.AddFlags(global::Android.Content.ActivityFlags.GrantReadUriPermission);

        var chooser = global::Android.Content.Intent.CreateChooser(intent, titulo);
        chooser!.AddFlags(global::Android.Content.ActivityFlags.NewTask);
        ctx.StartActivity(chooser);
#endif
        return Task.CompletedTask;
    }
}
