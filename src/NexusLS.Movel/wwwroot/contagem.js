/*
  Nexus Móvel — aba Contagem: conferência de estoque pelo celular.
  Não muda o estoque: guarda o que foi contado no computador e gera uma planilha que o Nexus importa.
  Tudo que vem do banco é escrito com textContent (nunca como HTML).
*/
(() => {
  "use strict";

  const el = (id) => document.getElementById(id);

  function no(tag, classe, texto) {
    const e = document.createElement(tag);
    if (classe) e.className = classe;
    if (texto !== undefined && texto !== null) e.textContent = String(texto);
    return e;
  }

  const api = (caminho, corpo) => window.NexusMovel.api(caminho, corpo);
  const aviso = (texto) => { el("contagem-aviso").textContent = texto || ""; };

  async function atualizarLista() {
    const dados = await api("/api/contagem");
    const lista = el("contagem-lista");
    lista.replaceChildren();
    const itens = dados.itens || [];
    el("contagem-total").textContent = itens.length === 1 ? "1 linha" : itens.length + " linhas";
    if (itens.length === 0) {
      lista.appendChild(no("p", "vazio-texto", "Nada contado ainda."));
      return;
    }
    for (const i of itens) {
      const l = no("div", "linha-dado");
      const esq = no("span");
      esq.appendChild(document.createTextNode(i.nome + (i.tamanho && i.tamanho !== "Sem tamanho" ? " · " + i.tamanho : "")));
      const diferenca = i.contado - i.noSistema;
      esq.appendChild(no("small", diferenca !== 0 ? "desce" : "",
        "No sistema: " + i.noSistema + (diferenca !== 0 ? " (" + (diferenca > 0 ? "+" : "") + diferenca + ")" : "")));
      l.appendChild(esq);
      l.appendChild(no("span", "num", i.contado));
      // Barra: quanto do que o sistema diz foi encontrado.
      const trilho = no("div", "trilho");
      const barra = no("span");
      const base = Math.max(i.contado, i.noSistema, 1);
      barra.style.width = Math.max(2, Math.round(i.contado / base * 100)) + "%";
      trilho.appendChild(barra);
      l.appendChild(trilho);
      lista.appendChild(l);
    }
  }

  function desenharProduto(p) {
    const raiz = el("contagem-produto");
    raiz.replaceChildren();
    raiz.className = "bloco";
    raiz.appendChild(no("h3", "", p.nome + (p.referencia ? " · Ref. " + p.referencia : "")));
    const campos = [];
    for (const t of p.tamanhos || []) {
      const l = no("div", "contador");
      const esq = no("span");
      esq.appendChild(no("span", "nome", t.nome));
      esq.appendChild(no("small", "", "No sistema: " + t.estoque));
      l.appendChild(esq);
      const campo = document.createElement("input");
      campo.type = "number";
      campo.inputMode = "numeric";
      campo.min = "0";
      campo.step = "1";
      campo.placeholder = "0";
      campo.setAttribute("aria-label", "Contado, tamanho " + t.nome);
      campos.push({ tamanho: t.nome, campo });
      const passo = no("div", "passo");
      const mudar = (delta) => {
        const atual = Number.parseInt(campo.value, 10);
        campo.value = String(Math.max(0, (Number.isInteger(atual) ? atual : 0) + delta));
      };
      const menos = no("button", "", "−");
      menos.type = "button";
      menos.setAttribute("aria-label", "Uma a menos, tamanho " + t.nome);
      menos.addEventListener("click", () => mudar(-1));
      const mais = no("button", "", "+");
      mais.type = "button";
      mais.setAttribute("aria-label", "Uma a mais, tamanho " + t.nome);
      mais.addEventListener("click", () => mudar(1));
      passo.append(menos, campo, mais);
      l.appendChild(passo);
      raiz.appendChild(l);
    }
    const salvar = no("button", "botao primario largo", "Salvar contagem");
    salvar.type = "button";
    salvar.addEventListener("click", async () => {
      const tamanhos = campos
        .filter((c) => c.campo.value.trim() !== "")
        .map((c) => ({ tamanho: c.tamanho, contado: Number.parseInt(c.campo.value, 10) }));
      if (tamanhos.length === 0) { aviso("Digite pelo menos uma quantidade."); return; }
      if (tamanhos.some((t) => !Number.isInteger(t.contado) || t.contado < 0)) { aviso("Use só números inteiros, sem negativo."); return; }
      try {
        await api("/api/contagem", { produtoId: p.id, tamanhos });
        aviso("Contagem salva.");
        raiz.replaceChildren();
        raiz.className = "";
        el("contagem-codigo").value = "";
        el("contagem-codigo").focus();
        await atualizarLista();
      } catch (erro) { aviso(erro.message); }
    });
    raiz.appendChild(salvar);
  }

  async function buscar() {
    const texto = el("contagem-codigo").value.trim();
    if (!texto) return;
    aviso("");
    try {
      const r = await api("/api/produto/" + encodeURIComponent(texto));
      if (!r.encontrado || !r.produto) {
        el("contagem-produto").replaceChildren();
        aviso(r.mensagem || "Produto não encontrado.");
        return;
      }
      desenharProduto(r.produto);
    } catch (erro) { aviso(erro.message); }
  }

  async function aoAbrir() {
    aviso("");
    try { await atualizarLista(); } catch (erro) { aviso(erro.message); }
    el("contagem-codigo").focus();
  }

  document.addEventListener("DOMContentLoaded", () => {
    if (window.NexusMovel) window.NexusMovel.aoAbrirContagem = aoAbrir;
    el("contagem-codigo").addEventListener("keydown", (e) => {
      if (e.key === "Enter") { e.preventDefault(); buscar(); }
    });
    el("contagem-finalizar").addEventListener("click", async () => {
      try {
        const r = await api("/api/contagem/finalizar", {});
        aviso("Planilha gerada no computador: " + r.arquivo);
        await atualizarLista();
      } catch (erro) { aviso(erro.message); }
    });
    el("contagem-limpar").addEventListener("click", async () => {
      if (!window.confirm("Apagar tudo que foi contado neste aparelho?")) return;
      try { await api("/api/contagem/limpar", {}); aviso("Contagem apagada."); await atualizarLista(); }
      catch (erro) { aviso(erro.message); }
    });
  });
})();
