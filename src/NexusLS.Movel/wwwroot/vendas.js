/*
  Nexus Móvel — aba Vendas (resumo do dia/semana/mês e pesquisa por referência/produto).
  Tudo que vem do banco é escrito com textContent (nunca montado como HTML).
  Usa o PIN e o acesso à API do app.js (window.NexusMovel).
*/
(() => {
  "use strict";

  const el = (id) => document.getElementById(id);
  let periodo = "hoje";
  let timerBusca = 0;
  let sequencia = 0;

  function no(tag, classe, texto) {
    const e = document.createElement(tag);
    if (classe) e.className = classe;
    if (texto !== undefined && texto !== null) e.textContent = String(texto);
    return e;
  }

  const dinheiro = (c) => window.NexusMovel.dinheiro(c);

  const CONTRA = { hoje: "contra ontem", semana: "contra os 7 dias anteriores", mes: "contra o mês anterior" };

  function variacao(c, formato) {
    const v = no("div", "var");
    if (c.variacaoPct === null || c.variacaoPct === undefined) {
      v.textContent = "Sem base para comparar";
      return [v];
    }

    const pct = Number(c.variacaoPct);
    const sinal = pct > 0 ? "▲ " : pct < 0 ? "▼ " : "";
    v.classList.add(pct > 0 ? "sobe" : pct < 0 ? "desce" : "igual");
    v.textContent = sinal + Math.abs(pct).toLocaleString("pt-BR", { maximumFractionDigits: 0 }) + "% " + (CONTRA[periodo] || "");
    return [v, no("div", "antes", "Antes: " + formato(c.anterior))];
  }

  function kpi(rotulo, comparativo, formato, grande) {
    const k = no("div", "kpi" + (grande ? " grande" : ""));
    k.appendChild(no("div", "rotulo", rotulo));
    k.appendChild(no("div", "valor", formato(comparativo.atual)));
    const partes = variacao(comparativo, formato);
    // Nos cartões pequenos cabe só a porcentagem; o "contra ..." fica no total.
    if (!grande) partes[0].textContent = partes[0].textContent.replace(/% .*/, "%");
    k.appendChild(partes[0]);
    if (grande && partes[1]) k.appendChild(partes[1]);
    return k;
  }

  function linha(titulo, detalhe, numero, proporcao) {
    const l = no("div", "linha-dado");
    const esq = no("span");
    esq.appendChild(document.createTextNode(titulo));
    if (detalhe) esq.appendChild(no("small", "", detalhe));
    l.appendChild(esq);
    l.appendChild(no("span", "num", numero));
    if (proporcao !== undefined) {
      const trilho = no("div", "trilho");
      const barra = no("span");
      barra.style.width = Math.max(2, Math.round(proporcao * 100)) + "%";
      trilho.appendChild(barra);
      l.appendChild(trilho);
    }
    return l;
  }

  function bloco(titulo, linhas, vazio) {
    const b = no("section", "bloco");
    b.appendChild(no("h3", "", titulo));
    if (!linhas.length && vazio) b.appendChild(no("p", "vazio-texto", vazio));
    linhas.forEach((l) => b.appendChild(l));
    return b;
  }

  const maior = (lista, campo) => Math.max(1, ...lista.map((x) => Number(x[campo]) || 0));

  const plural = (n, um, varios) => n + " " + (n === 1 ? um : varios);
  const data = (iso) => iso.split("-").reverse().join("/");

  function desenharResumo(r) {
    const raiz = el("vendas-resumo");
    raiz.replaceChildren();

    const rotuloPeriodo = r.periodo.dias === 1
      ? data(r.periodo.inicio)
      : data(r.periodo.inicio) + " a " + data(r.periodo.fim);
    raiz.appendChild(no("p", "vazio-texto", "Período: " + rotuloPeriodo + " (comparado com " +
      data(r.anterior.inicio) + (r.anterior.dias > 1 ? " a " + data(r.anterior.fim) : "") + ")"));

    const kpis = no("div", "kpis");
    kpis.appendChild(kpi("Total vendido", r.totalCentavos, dinheiro, true));
    kpis.appendChild(kpi("Vendas", r.vendas, (n) => String(n)));
    kpis.appendChild(kpi("Peças", r.pecas, (n) => String(n)));
    kpis.appendChild(kpi("Ticket médio", r.ticketMedioCentavos, dinheiro));
    raiz.appendChild(kpis);

    if (r.canceladas > 0) {
      raiz.appendChild(no("p", "vazio-texto", plural(r.canceladas, "venda cancelada fora dos totais.", "vendas canceladas fora dos totais.")));
    }

    const maxForma = maior(r.porForma, "valorCentavos");
    raiz.appendChild(bloco("Por forma de pagamento",
      r.porForma.map((f) => linha(f.forma, plural(f.vendas, "venda", "vendas"), dinheiro(f.valorCentavos), f.valorCentavos / maxForma)),
      "Nenhuma venda no período."));
    const maxPecas = maior(r.maisVendidos, "pecas");
    raiz.appendChild(bloco("Mais vendidos",
      r.maisVendidos.map((p) => linha(p.nome, dinheiro(p.valorCentavos), plural(p.pecas, "peça", "peças"), p.pecas / maxPecas)),
      "Nenhuma venda no período."));
  }

  function desenharBusca(b) {
    const raiz = el("vendas-busca");
    raiz.replaceChildren();

    if (!b.achou) {
      raiz.appendChild(no("p", "vazio-texto", "Nada vendido com “" + b.texto + "” neste período."));
      return;
    }

    const kpis = no("div", "kpis dois");
    const u = no("div", "kpi");
    u.appendChild(no("div", "rotulo", "Unidades"));
    u.appendChild(no("div", "valor", b.unidades));
    const v = no("div", "kpi");
    v.appendChild(no("div", "rotulo", "Valor vendido"));
    v.appendChild(no("div", "valor", dinheiro(b.valorCentavos)));
    kpis.appendChild(u);
    kpis.appendChild(v);
    raiz.appendChild(kpis);

    const maxUn = maior(b.variacoes, "unidades");
    raiz.appendChild(bloco("Por tamanho",
      b.variacoes.map((x) => linha(x.tamanho || "Sem tamanho", dinheiro(x.valorCentavos), plural(x.unidades, "un.", "un."), x.unidades / maxUn)),
      ""));

    raiz.appendChild(bloco("Últimas vendas",
      b.vendas.map((x) => {
        const quando = new Date(x.dataHora).toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
        return linha(x.produto, quando + (x.tamanho ? " · " + x.tamanho : ""), x.quantidade + " × " + dinheiro(x.valorCentavos));
      }),
      ""));
  }

  function erroEm(raiz, erro) {
    raiz.replaceChildren(no("p", "vazio-texto", erro.message || "Não foi possível consultar."));
  }

  async function carregarResumo() {
    const minha = ++sequencia;
    el("vendas-resumo").replaceChildren(no("p", "vazio-texto", "Carregando…"));
    try {
      const r = await window.NexusMovel.api("/api/vendas/resumo?periodo=" + encodeURIComponent(periodo));
      if (minha === sequencia) desenharResumo(r);
    } catch (erro) {
      if (minha === sequencia) erroEm(el("vendas-resumo"), erro);
    }
  }

  async function pesquisar() {
    const texto = el("vendas-texto").value.trim();
    const raiz = el("vendas-busca");
    if (texto.length < 2) {
      raiz.replaceChildren();
      return;
    }

    try {
      const b = await window.NexusMovel.api(
        "/api/vendas/busca?periodo=" + encodeURIComponent(periodo) + "&texto=" + encodeURIComponent(texto));
      if (el("vendas-texto").value.trim() === texto) desenharBusca(b);
    } catch (erro) {
      erroEm(raiz, erro);
    }
  }

  function atualizar() {
    carregarResumo();
    pesquisar();
  }

  document.addEventListener("DOMContentLoaded", () => {
    if (window.NexusMovel) window.NexusMovel.aoAbrirVendas = atualizar;

    document.querySelectorAll(".periodo").forEach((b) => b.addEventListener("click", () => {
      periodo = b.dataset.periodo;
      document.querySelectorAll(".periodo").forEach((x) => x.classList.toggle("ativa", x === b));
      atualizar();
    }));

    el("vendas-texto").addEventListener("input", () => {
      clearTimeout(timerBusca);
      timerBusca = setTimeout(pesquisar, 350);
    });
    el("vendas-texto").addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        e.preventDefault();
        clearTimeout(timerBusca);
        pesquisar();
      }
    });
  });
})();
