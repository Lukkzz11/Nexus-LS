/*
  Nexus Móvel — aba Início: quanto vendeu hoje, botão para ler código, atalhos e avisos.
  Usa os mesmos dados do Painel (GET /api/painel); não há rota nova.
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

  function icone(caminho) {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("aria-hidden", "true");
    const p = document.createElementNS("http://www.w3.org/2000/svg", "path");
    p.setAttribute("d", caminho);
    svg.appendChild(p);
    return svg;
  }

  const nm = () => window.NexusMovel;
  const dinheiro = (c) => nm().dinheiro(c);
  const plural = (n, um, varios) => n + " " + (n === 1 ? um : varios);

  function botao(classe, texto, acao) {
    const b = no("button", classe, texto);
    b.type = "button";
    b.addEventListener("click", acao);
    return b;
  }

  function atalho(texto, caminho, acao) {
    const b = botao("atalho", "", acao);
    b.appendChild(icone(caminho));
    b.appendChild(no("span", "", texto));
    return b;
  }

  function faixa(titulo, detalhe) {
    const b = botao("aviso-faixa", "", () => nm().mostrarAba("painel"));
    b.appendChild(no("strong", "", titulo));
    if (detalhe) b.appendChild(no("small", "", detalhe));
    return b;
  }

  function desenhar(p) {
    const raiz = el("inicio-conteudo");
    raiz.replaceChildren();
    raiz.className = "pilha";

    const v = p.vendasHoje;
    const total = no("section", "inicio-total");
    total.appendChild(no("span", "rotulo", "Vendido hoje"));
    total.appendChild(no("span", "valor", dinheiro(v.totalCentavos)));
    let detalhe = plural(v.quantidade, "venda", "vendas") + ", " + plural(v.pecas, "peça", "peças");
    if (v.variacaoOntemPct !== null && v.variacaoOntemPct !== undefined) {
      const pct = Number(v.variacaoOntemPct);
      detalhe += " · " + (pct > 0 ? "▲ " : pct < 0 ? "▼ " : "") +
        Math.abs(pct).toLocaleString("pt-BR", { maximumFractionDigits: 0 }) + "% contra ontem";
    }
    total.appendChild(no("span", "detalhe", detalhe));
    raiz.appendChild(total);

    raiz.appendChild(botao("botao acao largo gigante", "Ler código de um produto", () => nm().lerCodigo()));

    const atalhos = no("div", "atalhos");
    atalhos.appendChild(atalho("Consultar preço", "M3 12V4h8l10 10-8 8zM7.5 8.5h.01", () => nm().consultarPreco()));
    atalhos.appendChild(atalho("Contar estoque", "M9 11l3 3 8-8M20 12v8H4V4h11", () => nm().mostrarAba("contagem")));
    atalhos.appendChild(atalho("Vendas", "M5 20V11M12 20V4M19 20v-7", () => nm().mostrarAba("vendas")));
    atalhos.appendChild(atalho("Crediário", "M3 7h18v12H3zM3 11h18M7 15h4", () => nm().mostrarAba("painel")));
    raiz.appendChild(atalhos);

    const cr = p.crediario;
    if (cr.dividaVencidaCentavos > 0) {
      raiz.appendChild(faixa(dinheiro(cr.dividaVencidaCentavos) + " vencidos no crediário",
        plural(cr.clientesComVencida, "cliente com atraso", "clientes com atraso")));
    }
    const cp = p.contasAPagar;
    if (cp.atrasadasCentavos > 0) {
      raiz.appendChild(faixa(dinheiro(cp.atrasadasCentavos) + " em contas atrasadas", "Contas a pagar"));
    }
    const eb = p.estoqueBaixo;
    if (eb.totalAbaixoDoMinimo > 0) {
      raiz.appendChild(faixa(plural(eb.totalAbaixoDoMinimo, "produto", "produtos") + " com estoque baixo", "Abaixo do mínimo"));
    }

    raiz.appendChild(no("p", "linha-caixa",
      p.caixa.aberto
        ? "Caixa aberto" + (p.caixa.abertoDesde ? " desde " + p.caixa.abertoDesde : "")
        : "Caixa fechado"));
  }

  async function carregar() {
    const minha = ++sequencia;
    const raiz = el("inicio-conteudo");
    raiz.replaceChildren(no("p", "vazio-texto", "Carregando…"));
    try {
      const dados = await nm().api("/api/painel");
      if (minha !== sequencia) return;
      nm().marcarStatus(true);
      desenhar(dados);
    } catch {
      if (minha !== sequencia) return;
      nm().marcarStatus(false);
      const vazio = no("div", "vazio");
      vazio.appendChild(no("h3", "", "Sem resposta do computador da loja"));
      vazio.appendChild(no("p", "", "Confira se o NexusMovel está aberto e se o celular está no mesmo Wi-Fi."));
      vazio.appendChild(botao("botao primario", "Tentar de novo", carregar));
      raiz.replaceChildren(vazio);
    }
  }

  document.addEventListener("DOMContentLoaded", () => {
    if (window.NexusMovel) window.NexusMovel.aoAbrirInicio = carregar;
  });
})();
