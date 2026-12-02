/*
  Nexus Móvel — aba Painel (Painel do dono): vendas do dia, situação do caixa,
  contas a pagar, crediário a receber e produtos com estoque baixo.
  Tudo que vem do banco é escrito com textContent (nunca como HTML).
*/
(() => {
  "use strict";

  const el = (id) => document.getElementById(id);
  let sequencia = 0;

  function no(tag, classe, texto) {
    const e = document.createElement(tag);
    if (classe) e.className = classe;
    if (texto !== undefined && texto !== null) e.textContent = String(texto);
    return e;
  }

  const dinheiro = (c) => window.NexusMovel.dinheiro(c);
  const dataCurta = (iso) => {
    const p = String(iso || "").split("-");
    return p.length === 3 ? p[2] + "/" + p[1] : iso;
  };
  const plural = (n, um, varios) => n + " " + (n === 1 ? um : varios);

  function kpiSimples(rotulo, valor, detalhe, classeExtra) {
    const k = no("div", "kpi" + (classeExtra ? " " + classeExtra : ""));
    k.appendChild(no("div", "rotulo", rotulo));
    k.appendChild(no("div", "valor", valor));
    if (detalhe) k.appendChild(no("div", "var", detalhe));
    return k;
  }

  function linha(titulo, detalhe, numero, destaqueErro) {
    const l = no("div", "linha-dado");
    const esq = no("span");
    esq.appendChild(document.createTextNode(titulo));
    if (detalhe) esq.appendChild(no("small", destaqueErro ? "desce" : "", detalhe));
    l.appendChild(esq);
    const dir = no("span", "num" + (destaqueErro ? " desce" : ""), numero);
    l.appendChild(dir);
    return l;
  }

  function bloco(titulo, linhas, vazio) {
    const b = no("section", "bloco");
    b.appendChild(no("h3", "", titulo));
    if (!linhas.length) b.appendChild(no("p", "vazio-texto", vazio));
    linhas.forEach((l) => b.appendChild(l));
    return b;
  }

  // Últimos 7 dias em colunas; tocar numa coluna mostra o valor do dia.
  function colunasDias(dias, hoje) {
    const b = no("section", "bloco");
    b.appendChild(no("h3", "", "Vendas nos últimos 7 dias"));
    if (!dias.length) {
      b.appendChild(no("p", "vazio-texto", "Sem vendas registradas."));
      return b;
    }
    const legenda = no("p", "colunas-legenda", "Toque num dia para ver o valor.");
    const grade = no("div", "colunas");
    const maior = Math.max(1, ...dias.map((d) => Number(d.totalCentavos) || 0));
    dias.forEach((d) => {
      const col = no("button", "coluna" + (d.dia === hoje ? " hoje" : ""));
      col.type = "button";
      col.setAttribute("aria-label", dataCurta(d.dia) + ": " + dinheiro(d.totalCentavos));
      const poste = no("span", "poste");
      poste.style.height = Math.max(2, Math.round((Number(d.totalCentavos) || 0) / maior * 100)) + "%";
      col.appendChild(poste);
      col.appendChild(no("small", "", dataCurta(d.dia)));
      col.addEventListener("click", () => {
        legenda.textContent = dataCurta(d.dia) + ": " + dinheiro(d.totalCentavos) + " em " + plural(d.vendas, "venda", "vendas");
      });
      grade.appendChild(col);
    });
    b.appendChild(grade);
    b.appendChild(legenda);
    return b;
  }

  function desenhar(p) {
    const raiz = el("painel-conteudo");
    raiz.replaceChildren();

    const lblAtu = el("painel-atualizado");
    if (lblAtu) lblAtu.textContent = "Hoje (" + dataCurta(p.dia) + ") · atualizado às " + p.atualizadoEm;

    // 1. Situação do caixa + Vendas de hoje
    const v = p.vendasHoje;
    let varOntem = "Ontem: " + dinheiro(v.totalOntemCentavos);
    if (v.variacaoOntemPct !== null && v.variacaoOntemPct !== undefined) {
      const pct = Number(v.variacaoOntemPct);
      const sinal = pct > 0 ? "▲ +" : pct < 0 ? "▼ " : "= ";
      varOntem = sinal + pct.toLocaleString("pt-BR", { maximumFractionDigits: 1 }) + "% vs ontem (" + dinheiro(v.totalOntemCentavos) + ")";
    }

    const kpis = no("div", "kpis dois");
    kpis.appendChild(kpiSimples(
      "Situação do caixa",
      p.caixa.aberto ? "Aberto" : "Fechado",
      p.caixa.aberto && p.caixa.abertoDesde ? "Desde " + p.caixa.abertoDesde : "Nenhum turno aberto agora",
      "grande"
    ));
    kpis.appendChild(kpiSimples("Vendas hoje", dinheiro(v.totalCentavos), varOntem, "grande"));
    kpis.appendChild(kpiSimples("Nº de vendas", String(v.quantidade), plural(v.pecas, "peça", "peças")));
    kpis.appendChild(kpiSimples("Ticket médio", dinheiro(v.ticketMedioCentavos), v.canceladas > 0 ? plural(v.canceladas, "cancelada", "canceladas") : "Sem cancelamentos"));
    raiz.appendChild(kpis);

    // 2. Contas a pagar (vencidas e próximos 7 dias)
    const cp = p.contasAPagar;
    const linhasContas = (cp.itens || []).map((c) =>
      linha(
        c.descricao,
        (c.atrasada ? "Atrasada · " : "Vence em ") + dataCurta(c.vencimento),
        dinheiro(c.valorCentavos),
        c.atrasada
      )
    );
    const resumoContas = cp.quantidade > 0
      ? "Contas a pagar (" + cp.quantidade + " · " + dinheiro(cp.totalCentavos) +
        (cp.atrasadasCentavos > 0 ? " · " + dinheiro(cp.atrasadasCentavos) + " atrasado" : "") + ")"
      : "Contas a pagar (próximos 7 dias)";
    raiz.appendChild(bloco(resumoContas, linhasContas, "Nenhuma conta a pagar nos próximos 7 dias."));

    // 3. Crediário (a receber)
    const cr = p.crediario;
    const linhasCred = [];
    if (cr.dividaTotalCentavos > 0 || cr.clientesComDivida > 0) {
      linhasCred.push(linha("Total a receber", plural(cr.clientesComDivida, "cliente", "clientes"), dinheiro(cr.dividaTotalCentavos), false));
      linhasCred.push(linha("Vencido", plural(cr.clientesComVencida, "cliente com atraso", "clientes com atraso"), dinheiro(cr.dividaVencidaCentavos), cr.dividaVencidaCentavos > 0));
    }
    raiz.appendChild(bloco("Crediário (a receber)", linhasCred, "Nenhum cliente com saldo em aberto."));

    // 4. Estoque baixo
    const eb = p.estoqueBaixo;
    const linhasEstoque = (eb.piores || []).map((item) =>
      linha(
        item.nome,
        "Mínimo: " + item.minimo,
        item.estoque <= 0 ? "Esgotado" : item.estoque + " un.",
        item.estoque <= 0
      )
    );
    const tituloEstoque = eb.totalAbaixoDoMinimo > 0
      ? "Estoque baixo (" + plural(eb.totalAbaixoDoMinimo, "produto", "produtos") + ")"
      : "Estoque baixo";
    raiz.appendChild(bloco(tituloEstoque, linhasEstoque, "Nenhum produto abaixo do estoque mínimo."));

    // 5. Últimos 7 dias
    raiz.appendChild(colunasDias(p.ultimosDias || [], p.dia));
  }

  async function carregar() {
    const minha = ++sequencia;
    const raiz = el("painel-conteudo");
    if (!raiz) return;
    raiz.replaceChildren(no("p", "vazio-texto", "Carregando painel…"));
    try {
      const dados = await window.NexusMovel.api("/api/painel");
      if (minha === sequencia) desenhar(dados);
    } catch (erro) {
      if (minha === sequencia) raiz.replaceChildren(no("p", "vazio-texto", erro.message || "Não foi possível carregar o painel."));
    }
  }

  document.addEventListener("DOMContentLoaded", () => {
    if (window.NexusMovel) {
      window.NexusMovel.aoAbrirPainel = carregar;
    }
    const btn = el("painel-atualizar");
    if (btn) btn.addEventListener("click", carregar);
  });
})();
