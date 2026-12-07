using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using NexusLS.Catalogo.Models;
using NexusLS.Core.Data;

namespace NexusLS.Catalogo.Services;

public sealed record ResultadoGeracaoSite(string PastaSaida, string ArquivoIndex, int TotalArquivos, int TotalProdutos);

/// <summary>
/// Construtor de Site Estático nativo em C#: transforma o projeto montado no Nexus Catálogo
/// em um site responsivo completo (HTML/CSS/JS + fotos reais + sacola + WhatsApp + cupons + atacado),
/// pronto para abrir localmente, exportar em ZIP ou subir direto para Vercel / Netlify / Cloudflare Pages.
/// </summary>
public static class GeradorSiteEstaticoService
{
    public static string PastaPadraoSaida =>
        Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS", "site-gerado");

    public static ResultadoGeracaoSite GerarSite(
        EstadoEstudioPersistido estado,
        IEnumerable<ProdutoCatalogoItem> todosProdutos,
        string? pastaDestino = null)
    {
        var pasta = pastaDestino ?? PastaPadraoSaida;
        if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        Directory.CreateDirectory(pasta);
        var pastaAssets = Path.Combine(pasta, "assets");
        Directory.CreateDirectory(pastaAssets);

        var produtosVisiveis = todosProdutos
            .Where(p => p.Visivel && (!estado.OcultarZerados || p.Estoque > 0))
            .OrderByDescending(p => p.Destaque)
            .ThenBy(p => p.Nome)
            .ToList();

        var produtosJson = new List<object>(produtosVisiveis.Count);
        var arquivosCopiados = 0;

        foreach (var p in produtosVisiveis)
        {
            string fotoRel = "";
            if (!string.IsNullOrWhiteSpace(p.CaminhoFoto))
            {
                if (File.Exists(p.CaminhoFoto))
                {
                    var ext = Path.GetExtension(p.CaminhoFoto);
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
                    var nomeArq = $"{LimparSlug(p.GuidId)}{ext}";
                    File.Copy(p.CaminhoFoto, Path.Combine(pastaAssets, nomeArq), true);
                    fotoRel = $"assets/{nomeArq}";
                    arquivosCopiados++;
                }
                else if (p.CaminhoFoto.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    fotoRel = p.CaminhoFoto;
                }
            }

            var tams = (p.TamanhosTexto ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToArray();
            if (tams.Length == 0) tams = new[] { "Único" };

            produtosJson.Add(new
            {
                id = p.GuidId,
                nome = p.Nome,
                referencia = p.Referencia,
                categoria = p.Categoria,
                varejo = p.PrecoVarejo,
                atacado = p.PrecoAtacado,
                promo = p.PrecoPromocional,
                estoque = p.Estoque,
                destaque = p.Destaque,
                selo = p.Selo,
                tamanhos = tams,
                foto = fotoRel
            });
        }

        var dadosSite = new
        {
            loja = estado.Loja,
            cores = estado.Cores,
            layout = estado.Layout,
            blocos = estado.Blocos,
            atacado = estado.Atacado,
            cupons = estado.Cupons.Where(c => c.Ativo).ToList(),
            campanhas = estado.Campanhas.Where(c => c.Ativa).ToList(),
            produtos = produtosJson
        };

        var json = JsonSerializer.Serialize(dadosSite, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var html = MontarHtmlCompleto(estado, json);
        var caminhoIndex = Path.Combine(pasta, "index.html");
        File.WriteAllText(caminhoIndex, html, new UTF8Encoding(false));

        // Configuração pronta para Vercel (cleanUrls + cache de assets)
        File.WriteAllText(Path.Combine(pasta, "vercel.json"),
            "{\n  \"cleanUrls\": true,\n  \"trailingSlash\": false\n}\n",
            new UTF8Encoding(false));

        // Arquivo CNAME caso publique em GitHub Pages / Cloudflare
        var dominioLimpo = (estado.Loja.Dominio ?? "").Replace("https://", "").Replace("http://", "").Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(dominioLimpo) && dominioLimpo.Contains('.'))
            File.WriteAllText(Path.Combine(pasta, "CNAME"), dominioLimpo + "\n", new UTF8Encoding(false));

        return new ResultadoGeracaoSite(pasta, caminhoIndex, arquivosCopiados + 2, produtosVisiveis.Count);
    }

    public static string ExportarZip(string pastaSite, string caminhoZip)
    {
        if (File.Exists(caminhoZip)) File.Delete(caminhoZip);
        Directory.CreateDirectory(Path.GetDirectoryName(caminhoZip)!);
        ZipFile.CreateFromDirectory(pastaSite, caminhoZip, CompressionLevel.Optimal, includeBaseDirectory: false);
        return caminhoZip;
    }

    private static string LimparSlug(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var ch in texto.ToLowerInvariant())
            if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_') sb.Append(ch);
        return sb.Length > 0 ? sb.ToString() : Guid.NewGuid().ToString("N")[..8];
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string MontarHtmlCompleto(EstadoEstudioPersistido estado, string dadosJson)
    {
        var c = estado.Cores;
        var l = estado.Layout;
        var lj = estado.Loja;
        var jsonSeguro = dadosJson.Replace("</", "<\\/");

        return $$"""
<!DOCTYPE html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{E(lj.Nome)}} · Catálogo Online</title>
<meta name="description" content="{{E(lj.Apresentacao)}}">
<style>
:root{
  --fundo:{{E(c.Fundo)}};--cartao:{{E(c.Cartao)}};--titulo:{{E(c.Titulo)}};--texto:{{E(c.Texto)}};
  --destaque:{{E(c.Destaque)}};--botao:{{E(c.Botao)}};--promo:{{E(c.Promo)}};
  --raio:{{l.Raio}}px;--gap:{{l.Espacamento}}px;--cols:{{l.ColunasPc}};--cols-mob:{{l.ColunasCelular}};
}
*{box-sizing:border-box}
body{margin:0;background:var(--fundo);color:var(--texto);font:14px/1.5 "{{E(l.Fonte)}}",system-ui,-apple-system,sans-serif;-webkit-font-smoothing:antialiased}
a{color:inherit;text-decoration:none}
button,input,select{font:inherit;color:inherit}
.wrap{max-width:1220px;margin:0 auto;padding:0 18px}
.anuncio{background:var(--destaque);color:#fff;text-align:center;padding:8px 14px;font-size:12.5px;font-weight:600}
header{position:sticky;top:0;z-index:20;background:var(--cartao);border-bottom:1px solid #00000014;backdrop-filter:blur(8px)}
.hdr{height:64px;display:flex;align-items:center;justify-content:space-between;gap:12px}
.marca{display:flex;align-items:center;gap:10px;color:var(--titulo);font-weight:800;font-size:17px}
.marca-ic{width:36px;height:36px;border-radius:9px;background:var(--destaque);color:#fff;display:grid;place-items:center;font-weight:800}
.acoes-topo{display:flex;align-items:center;gap:8px}
.bt{height:38px;padding:0 16px;border-radius:8px;border:1px solid #0000001A;background:var(--cartao);color:var(--titulo);font-weight:600;cursor:pointer;display:inline-flex;align-items:center;gap:7px}
.bt.p{background:var(--botao);border-color:var(--botao);color:#fff}
.hero{background:var(--cartao);border-bottom:1px solid #00000012;padding:42px 0}
.hero-tag{display:inline-block;padding:4px 10px;border-radius:99px;background:#0000000D;color:var(--destaque);font-size:11.5px;font-weight:700;text-transform:uppercase;letter-spacing:.06em;margin-bottom:10px}
.hero h1{margin:0;font-size:clamp(26px,4vw,40px);line-height:1.12;color:var(--titulo)}
.hero p{margin:10px 0 20px;max-width:560px;font-size:15px}
.benef{background:var(--cartao);border-bottom:1px solid #00000010;padding:14px 0}
.benef-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px;text-align:center;font-size:12.5px;font-weight:600}
.filtros{padding:22px 0 10px;display:flex;gap:10px;flex-wrap:wrap;align-items:center}
.busca{flex:1;min-width:220px;height:40px;padding:0 14px;border-radius:8px;border:1px solid #00000020;background:var(--cartao);color:var(--titulo);outline:none}
.cats{display:flex;gap:8px;flex-wrap:wrap;padding:6px 0 18px}
.cat-bt{height:34px;padding:0 14px;border-radius:99px;border:1px solid #0000001C;background:var(--cartao);color:var(--titulo);font-size:12.5px;font-weight:600;cursor:pointer}
.cat-bt.on{background:var(--destaque);border-color:var(--destaque);color:#fff}
.grid{display:grid;grid-template-columns:repeat(var(--cols),minmax(0,1fr));gap:var(--gap);padding-bottom:44px}
.card{background:var(--cartao);border:1px solid #00000016;border-radius:var(--raio);overflow:hidden;display:flex;flex-direction:column;transition:transform .15s,box-shadow .15s}
.card:hover{transform:translateY(-2px);box-shadow:0 10px 26px #00000014}
.foto{position:relative;aspect-ratio:4/5;background:#E2E8F0;display:grid;place-items:center;overflow:hidden}
.foto img{width:100%;height:100%;object-fit:cover}
.selo{position:absolute;top:10px;left:10px;padding:3px 9px;border-radius:6px;font-size:11px;font-weight:700;color:#fff;background:var(--destaque)}
.selo.promo{background:var(--promo)}
.card-b{padding:14px;display:flex;flex-direction:column;gap:5px;flex:1}
.card-cat{font-size:11px;font-weight:700;color:var(--destaque);text-transform:uppercase}
.card-nome{font-size:14.5px;font-weight:700;color:var(--titulo);line-height:1.25}
.preco{font-size:17px;font-weight:800;color:var(--titulo);margin-top:2px}
.preco.promo{color:var(--promo)}
.preco s{font-size:12.5px;font-weight:500;color:var(--texto);margin-left:6px}
.tams{display:flex;gap:5px;flex-wrap:wrap;margin:6px 0}
.tams button{min-width:30px;height:26px;padding:0 7px;border-radius:5px;border:1px solid #00000022;background:transparent;font-size:11.5px;font-weight:600;cursor:pointer}
.tams button.on{background:var(--destaque);border-color:var(--destaque);color:#fff}
.add-bt{margin-top:auto;width:100%;height:36px;border:0;border-radius:7px;background:var(--botao);color:#fff;font-weight:700;cursor:pointer}
footer{background:var(--cartao);border-top:1px solid #00000014;padding:28px 0;font-size:13px}
.drawer-bg{position:fixed;inset:0;background:#0F172A88;display:none;justify-content:flex-end;z-index:50}
.drawer-bg.on{display:flex}
.drawer{width:min(400px,100%);background:var(--cartao);color:var(--titulo);height:100%;display:flex;flex-direction:column;padding:18px}
.drawer-itens{flex:1;overflow:auto;display:flex;flex-direction:column;gap:10px;margin:14px 0}
.sac-item{border:1px solid #00000016;border-radius:8px;padding:10px;display:flex;justify-content:space-between;gap:10px;align-items:center}
@media(max-width:900px){.grid{grid-template-columns:repeat(3,minmax(0,1fr))}.benef-grid{grid-template-columns:repeat(2,minmax(0,1fr))} }
@media(max-width:600px){.grid{grid-template-columns:repeat(var(--cols-mob),minmax(0,1fr))} }
</style>
</head>
<body>
<div id="app"></div>
<div class="drawer-bg" id="drawer-bg" onclick="if(event.target===this)fecharSacola()">
  <div class="drawer">
    <div style="display:flex;justify-content:space-between;align-items:center">
      <b style="font-size:16px">Sua sacola</b>
      <button class="bt" style="height:32px;padding:0 10px" onclick="fecharSacola()">✕</button>
    </div>
    <div class="drawer-itens" id="sac-itens"></div>
    <div style="border-top:1px solid #00000016;padding-top:12px;display:flex;flex-direction:column;gap:10px">
      <div style="display:flex;gap:6px">
        <input id="cupom-in" class="busca" style="height:36px" placeholder="Cupom de desconto">
        <button class="bt" style="height:36px" onclick="aplicarCupom()">Aplicar</button>
      </div>
      <div id="sac-total" style="font-size:17px;font-weight:800;display:flex;justify-content:space-between"></div>
      <button class="bt p" style="width:100%;justify-content:center;height:42px" onclick="enviarWhatsApp()">Finalizar pedido no WhatsApp</button>
    </div>
  </div>
</div>

<script>
const D = {{jsonSeguro}};
const fmt = v => Number(v||0).toLocaleString("pt-BR",{style:"currency",currency:"BRL"});
const esc = s => String(s??"").replace(/[&<>"']/g,m=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[m]));
let catAtiva="Todos", busca="", sacola=[], tamSel={}, cupomAtivo=null;

function blocoVis(id){const b=(D.blocos||[]).find(x=>x.id===id);return !b||b.visivel!==false;}

function render(){
  const cats=["Todos",...new Set(D.produtos.map(p=>p.categoria).filter(Boolean))];
  const lista=D.produtos.filter(p=>(catAtiva==="Todos"||p.categoria===catAtiva)&&(!busca||`${p.nome} ${p.referencia}`.toLowerCase().includes(busca.toLowerCase())));
  const qtdSac=sacola.reduce((s,i)=>s+i.qtd,0);
  const lj=D.loja;
  document.getElementById("app").innerHTML=`
    ${blocoVis("anuncio")&&lj.anuncio?`<div class="anuncio">${esc(lj.anuncio)}</div>`:""}
    <header><div class="wrap hdr">
      <div class="marca"><span class="marca-ic">${esc((lj.nome||"N")[0].toUpperCase())}</span><span>${esc(lj.nome)}</span></div>
      <div class="acoes-topo">
        <button class="bt p" onclick="abrirSacola()">Sacola (${qtdSac})</button>
      </div>
    </div></header>
    ${blocoVis("banner")?`<section class="hero"><div class="wrap">
      <span class="hero-tag">${esc(lj.tituloVitrine||"Catálogo")}</span>
      <h1>${esc(lj.bannerTitulo||lj.nome)}</h1>
      <p>${esc(lj.bannerSubtitulo||lj.apresentacao)}</p>
      <a class="bt p" href="#vitrine">${esc(lj.bannerCta||"Ver produtos")}</a>
    </div></section>`:""}
    ${blocoVis("beneficios")?`<section class="benef"><div class="wrap benef-grid">
      <span>⚡ Envio rápido</span><span>❖ Pix imediato</span><span>↺ Troca facilitada</span><span>★ Estoque atualizado</span>
    </div></section>`:""}
    <main class="wrap" id="vitrine">
      <div class="filtros">
        <input class="busca" placeholder="Buscar produto ou referência..." value="${esc(busca)}" oninput="busca=this.value;render()">
      </div>
      <div class="cats">${cats.map(c=>`<button class="cat-bt ${catAtiva===c?'on':''}" onclick="catAtiva='${esc(c)}';render()">${esc(c)}</button>`).join("")}</div>
      <div class="grid">${lista.map(p=>{
        const temPromo=p.promo>0&&p.promo<p.varejo;
        const preco=temPromo?p.promo:p.varejo;
        const tAtivo=tamSel[p.id]||p.tamanhos[0]||"Único";
        return `<article class="card">
          <div class="foto">
            ${p.foto?`<img src="${esc(p.foto)}" alt="${esc(p.nome)}" loading="lazy">`:`<span style="color:#64748B;font-weight:600">${esc(p.categoria)}</span>`}
            ${temPromo?`<span class="selo promo">Promoção</span>`:(p.selo?`<span class="selo">${esc(p.selo)}</span>`:"")}
          </div>
          <div class="card-b">
            <span class="card-cat">${esc(p.categoria)}</span>
            <div class="card-nome">${esc(p.nome)}</div>
            <div class="preco ${temPromo?'promo':''}">${fmt(preco)}${temPromo?`<s>${fmt(p.varejo)}</s>`:""}</div>
            <div class="tams">${p.tamanhos.map(t=>`<button class="${tAtivo===t?'on':''}" onclick="tamSel['${p.id}']='${esc(t)}';render()">${esc(t)}</button>`).join("")}</div>
            <button class="add-bt" onclick="adicionar('${p.id}')">Adicionar à sacola</button>
          </div>
        </article>`;
      }).join("")}</div>
    </main>
    <footer><div class="wrap" style="display:flex;justify-content:space-between;flex-wrap:wrap;gap:12px">
      <div><b>${esc(lj.nome)}</b> · ${esc(lj.rodape)}</div>
      <div>${esc(lj.whatsapp)} ${lj.instagram?`· ${esc(lj.instagram)}`:""}</div>
    </div></footer>`;
}

function adicionar(id){
  const p=D.produtos.find(x=>x.id===id); if(!p) return;
  const tam=tamSel[id]||p.tamanhos[0]||"Único";
  const ex=sacola.find(i=>i.id===id&&i.tam===tam);
  if(ex) ex.qtd++; else sacola.push({id,nome:p.nome,tam,qtd:1,unit:p.promo>0&&p.promo<p.varejo?p.promo:p.varejo});
  render(); abrirSacola();
}
function abrirSacola(){document.getElementById("drawer-bg").classList.add("on");renderSacola();}
function fecharSacola(){document.getElementById("drawer-bg").classList.remove("on");}
function renderSacola(){
  const el=document.getElementById("sac-itens");
  el.innerHTML=sacola.length?sacola.map((i,idx)=>`<div class="sac-item"><div><b>${esc(i.nome)}</b><div style="font-size:12px;opacity:.75">Tam: ${esc(i.tam)} · ${fmt(i.unit)}</div></div><div style="display:flex;align-items:center;gap:6px"><button class="bt" style="height:28px;padding:0 8px" onclick="altQtd(${idx},-1)">-</button><b>${i.qtd}</b><button class="bt" style="height:28px;padding:0 8px" onclick="altQtd(${idx},1)">+</button></div></div>`).join(""):"<p style='opacity:.7'>Sua sacola está vazia.</p>";
  const sub=sacola.reduce((s,i)=>s+i.qtd*i.unit,0);
  document.getElementById("sac-total").innerHTML=`<span>Total${cupomAtivo?` (${cupomAtivo.codigo})`:""}</span><span>${fmt(sub)}</span>`;
}
function altQtd(idx,d){sacola[idx].qtd+=d;if(sacola[idx].qtd<=0)sacola.splice(idx,1);render();renderSacola();}
function aplicarCupom(){
  const cod=(document.getElementById("cupom-in").value||"").trim().toUpperCase();
  const c=(D.cupons||[]).find(x=>String(x.codigo||"").toUpperCase()===cod);
  if(!c){alert("Cupom inválido ou inativo.");return;}
  cupomAtivo=c; renderSacola();
}
function enviarWhatsApp(){
  if(!sacola.length) return;
  const nums=String(D.loja.whatsapp||"").replace(/\D/g,"");
  const linhas=sacola.map(i=>`• ${i.qtd}x ${i.nome} (Tam ${i.tam}) - ${fmt(i.qtd*i.unit)}`).join("\n");
  const total=sacola.reduce((s,i)=>s+i.qtd*i.unit,0);
  const txt=`Olá! Pedido pelo catálogo *${D.loja.nome}*:\n\n${linhas}\n\n*Total: ${fmt(total)}*${cupomAtivo?`\nCupom: ${cupomAtivo.codigo}`:""}`;
  window.open(`https://wa.me/${nums.startsWith("55")?nums:"55"+nums}?text=${encodeURIComponent(txt)}`,"_blank");
}
render();
</script>
</body>
</html>
""";
    }
}
