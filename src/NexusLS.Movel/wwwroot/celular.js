// Nexus do PC no celular (docs/NEXUS_MOBILE.md seção 24).
// Regra da casa: tudo que vem do banco vai para a tela com textContent, nunca innerHTML.
(function () {
  'use strict';

  const $ = (id) => document.getElementById(id);
  const tela = () => $('tela');

  // ---------- utilitários ----------

  function no(tag, classe, texto) {
    const e = document.createElement(tag);
    if (classe) e.className = classe;
    if (texto !== undefined && texto !== null) e.textContent = String(texto);
    return e;
  }

  const dinheiro = (c) => (Number(c || 0) / 100).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
  const dataHora = (iso) => new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
  const data = (iso) => new Date(iso).toLocaleDateString('pt-BR');
  const hojeIso = (deslocar) => {
    const d = new Date();
    d.setDate(d.getDate() + (deslocar || 0));
    return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
  };

  // "12,50", "1.234,56" ou "12.5" -> centavos (null se não for número positivo).
  function paraCentavos(texto) {
    let t = String(texto || '').trim().replace(/[R$\s]/g, '');
    if (!t) return null;
    if (t.includes(',')) t = t.replace(/\./g, '').replace(',', '.');
    const n = Number(t);
    return Number.isFinite(n) && n > 0 ? Math.round(n * 100) : null;
  }

  function chaveNova() {
    if (window.crypto && crypto.randomUUID) return crypto.randomUUID();
    return String(Date.now()) + '-' + Math.random().toString(36).slice(2);
  }

  async function api(caminho, opcoes) {
    const resposta = await fetch(caminho, Object.assign({ credentials: 'same-origin', cache: 'no-store' }, opcoes));
    if (resposta.status === 401) {
      mostrarFora('A conexão terminou. Leia o QR de novo no Nexus do computador.');
      throw new Error('sem sessão');
    }
    const dados = await resposta.json().catch(() => ({}));
    if (!resposta.ok) {
      const erro = new Error(dados.erro || 'Falha ao falar com o computador da loja.');
      erro.status = resposta.status;
      throw erro;
    }
    return dados;
  }

  const enviar = (metodo, caminho, corpo) =>
    api(caminho, { method: metodo, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(corpo) });

  // Espera o dedo parar de digitar antes de buscar.
  function atrasar(fn, ms) {
    let t;
    return (...a) => { clearTimeout(t); t = setTimeout(() => fn(...a), ms); };
  }

  let eu = null;
  let sequencia = 0;        // descarta resposta atrasada de uma tela que já foi trocada
  let relogio = null;

  function mostrarFora(msg) {
    clearInterval(relogio);
    $('dentro').hidden = true;
    $('fora').hidden = false;
    if (msg) $('fora-msg').textContent = msg;
  }

  function limpar() {
    sequencia += 1;
    clearInterval(relogio);
    tela().replaceChildren();
    window.scrollTo(0, 0);
    return sequencia;
  }

  function titulo(texto) {
    const d = no('div', 'titulo-tela');
    d.appendChild(no('h2', '', texto));
    return d;
  }

  function mensagem(texto, tipo) {
    return no('p', 'mensagem' + (tipo === 'erro' ? ' erro-caixa' : tipo === 'ok' ? ' ok-caixa' : ''), texto);
  }

  function voltar(rotulo, acao) {
    const b = no('button', 'link voltar', '‹ ' + rotulo);
    b.type = 'button';
    b.addEventListener('click', acao);
    return b;
  }

  function botao(texto, classe, acao) {
    const b = no('button', 'botao ' + (classe || 'secundario'), texto);
    b.type = 'button';
    if (acao) b.addEventListener('click', acao);
    return b;
  }

  function linkBotao(texto, href, classe, baixar) {
    const a = no('a', 'botao ' + (classe || 'secundario'), texto);
    a.href = href;
    if (baixar) a.setAttribute('download', '');
    else { a.target = '_blank'; a.rel = 'noopener'; }
    return a;
  }

  function linhaDado(titulo, detalhe, numero, erro) {
    const l = no('div', 'linha-dado');
    const esq = no('span');
    esq.appendChild(document.createTextNode(titulo));
    if (detalhe) esq.appendChild(no('small', erro ? 'desce' : '', detalhe));
    l.appendChild(esq);
    l.appendChild(no('span', 'num' + (erro ? ' desce' : ''), numero));
    return l;
  }

  function bloco(tituloBloco, linhas) {
    const b = no('section', 'bloco');
    if (tituloBloco) b.appendChild(no('h3', '', tituloBloco));
    linhas.forEach((l) => b.appendChild(l));
    return b;
  }

  function kpi(rotulo, valor, detalhe, classe) {
    const k = no('div', 'kpi' + (classe ? ' ' + classe : ''));
    k.appendChild(no('div', 'rotulo', rotulo));
    k.appendChild(no('div', 'valor', valor));
    if (detalhe) k.appendChild(no('div', 'var', detalhe));
    return k;
  }

  function ficha(nome, sub, valor, aoTocar, classe) {
    const f = no('button', 'ficha' + (classe ? ' ' + classe : ''));
    f.type = 'button';
    const esq = no('span');
    esq.appendChild(no('div', 'nome', nome));
    if (sub) esq.appendChild(no('small', '', sub));
    f.appendChild(esq);
    if (valor) f.appendChild(no('span', 'valor' + (valor.devendo ? ' devendo' : ''), valor.texto));
    f.addEventListener('click', aoTocar);
    return f;
  }

  function campoBusca(placeholder, valor, rotulo) {
    const campo = no('label', 'campo');
    const entrada = document.createElement('input');
    entrada.type = 'search';
    entrada.placeholder = placeholder;
    entrada.value = valor;
    entrada.setAttribute('aria-label', rotulo);
    campo.appendChild(entrada);
    return { campo, entrada };
  }

  const plural = (n) => n + (n === 1 ? ' cliente' : ' clientes');
  const pct = (v) => (v === null || v === undefined ? '' :
    (v >= 0 ? '▲ ' : '▼ ') + Math.abs(v).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '% sobre o período anterior');

  // ---------- Hoje ----------

  async function abrirHoje() {
    const n = limpar();
    const t = tela();
    const topo = titulo('Hoje');
    topo.appendChild(botao('Atualizar', 'secundario', () => abrirHoje()));
    t.appendChild(topo);

    const corpo = no('div', 'pilha');
    t.appendChild(corpo);

    async function carregar() {
      try {
        const nodes = [];
        if (eu.pode.vendas) {
          const r = await api('/api/vendas/resumo?periodo=hoje');
          if (n !== sequencia) return;
          const k = no('div', 'kpis dois');
          k.appendChild(kpi('Vendido hoje', dinheiro(r.totalCentavos.atual), pct(r.totalCentavos.variacaoPct), 'grande'));
          k.appendChild(kpi('Vendas', String(r.vendas.atual)));
          k.appendChild(kpi('Peças', String(r.pecas.atual)));
          k.appendChild(kpi('Ticket médio', dinheiro(r.ticketMedioCentavos.atual), '', 'grande'));
          nodes.push(k);
          if (r.canceladas) nodes.push(mensagem(r.canceladas + (r.canceladas === 1 ? ' venda cancelada hoje' : ' vendas canceladas hoje')));
          nodes.push(bloco('Como pagaram', r.porForma.length
            ? r.porForma.map((f) => linhaDado(f.forma, f.vendas + (f.vendas === 1 ? ' venda' : ' vendas'), dinheiro(f.valorCentavos)))
            : [no('p', 'vazio-texto', 'Nenhuma venda hoje.')]));
          if (r.maisVendidos.length) {
            nodes.push(bloco('Mais vendidos', r.maisVendidos.map((p) => linhaDado(p.nome, p.pecas + ' peças', dinheiro(p.valorCentavos)))));
          }
        }
        if (eu.pode.relatorios || eu.pode.financeiro) {
          const p = await api('/api/painel');
          if (n !== sequencia) return;
          nodes.push(bloco('Caixa', [linhaDado(p.caixa.aberto ? 'Aberto' : 'Fechado', p.caixa.aberto ? 'desde ' + p.caixa.abertoDesde : '', '')]));
          if (p.crediario.clientesComDivida) {
            nodes.push(bloco('Crediário a receber', [
              linhaDado('Total a receber', plural(p.crediario.clientesComDivida), dinheiro(p.crediario.dividaTotalCentavos)),
              linhaDado('Vencido', plural(p.crediario.clientesComVencida), dinheiro(p.crediario.dividaVencidaCentavos), p.crediario.dividaVencidaCentavos > 0)
            ]));
          }
        }
        if (!nodes.length) nodes.push(no('p', 'vazio', 'Seu usuário não tem telas de acompanhamento liberadas.'));
        const hora = new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' });
        nodes.push(no('p', 'dica', 'Atualizado às ' + hora + '. Atualiza sozinho a cada 30 segundos.'));
        corpo.replaceChildren(...nodes);
      } catch (e) {
        if (n === sequencia) corpo.replaceChildren(mensagem(e.message, 'erro'));
      }
    }

    await carregar();
    if (n === sequencia) relogio = setInterval(carregar, 30000);
  }

  // ---------- Vendas ----------

  const filtroVendas = { quando: 'hoje', texto: '' };

  function periodoVendas() {
    const q = filtroVendas.quando;
    if (q === 'ontem') return { de: hojeIso(-1), ate: hojeIso(-1) };
    if (q === '7') return { de: hojeIso(-6), ate: hojeIso(0) };
    if (q === 'mes') return { de: hojeIso(0).slice(0, 8) + '01', ate: hojeIso(0) };
    return { de: hojeIso(0), ate: hojeIso(0) };
  }

  async function abrirVendas() {
    const n = limpar();
    const t = tela();
    t.appendChild(titulo('Vendas'));

    const chips = no('div', 'fichas-linha');
    [['hoje', 'Hoje'], ['ontem', 'Ontem'], ['7', '7 dias'], ['mes', 'Mês']].forEach(([chave, rotulo]) => {
      const b = no('button', 'filtro' + (filtroVendas.quando === chave ? ' ativo' : ''), rotulo);
      b.type = 'button';
      b.addEventListener('click', () => { filtroVendas.quando = chave; abrirVendas(); });
      chips.appendChild(b);
    });
    t.appendChild(chips);

    const busca = campoBusca('Nº da venda, cliente ou produto', filtroVendas.texto, 'Buscar venda');
    t.appendChild(busca.campo);
    const resumo = no('div', 'pilha');
    const lista = no('div', 'fichas');
    t.append(resumo, lista);

    async function buscar() {
      const p = periodoVendas();
      const q = new URLSearchParams({ de: p.de, ate: p.ate, texto: busca.entrada.value.trim() });
      try {
        const r = await api('/api/vendas?' + q);
        if (n !== sequencia) return;
        const k = no('div', 'kpis dois');
        k.appendChild(kpi('Total', dinheiro(r.totalCentavos)));
        k.appendChild(kpi('Vendas', String(r.quantidade), r.canceladas ? r.canceladas + ' cancelada(s)' : ''));
        resumo.replaceChildren(k);
        lista.replaceChildren(...(r.itens.length
          ? r.itens.map((v) => ficha(
              '#' + v.id + (v.cliente ? ' · ' + v.cliente : ''),
              dataHora(v.dataHora) + ' · ' + v.pagamento + ' · ' + v.pecas + (v.pecas === 1 ? ' peça' : ' peças') + (v.cancelada ? ' · cancelada' : ''),
              { texto: dinheiro(v.totalCentavos) },
              () => abrirVenda(v.id, abrirVendas, 'Vendas'),
              v.cancelada ? 'cancelada' : ''))
          : [no('p', 'vazio', 'Nenhuma venda neste período.')]));
      } catch (e) {
        if (n === sequencia) lista.replaceChildren(mensagem(e.message, 'erro'));
      }
    }

    busca.entrada.addEventListener('input', atrasar(() => { filtroVendas.texto = busca.entrada.value; buscar(); }, 350));
    await buscar();
  }

  async function abrirVenda(id, aoVoltar, rotuloVoltar) {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar(rotuloVoltar, aoVoltar));
    try {
      const v = await api('/api/vendas/' + id);
      if (n !== sequencia) return;
      t.appendChild(titulo('Venda #' + v.id));
      if (v.cancelada) t.appendChild(mensagem('Venda cancelada' + (v.motivoCancelamento ? ': ' + v.motivoCancelamento : ''), 'erro'));

      const dados = [linhaDado('Data', '', dataHora(v.dataHora))];
      if (v.cliente) dados.push(linhaDado('Cliente', v.cliente.telefone || '', v.cliente.nome));
      if (v.vendedor) dados.push(linhaDado('Vendedor', '', v.vendedor));
      t.appendChild(bloco('', dados));

      t.appendChild(bloco('Itens', v.itens.map((i) =>
        linhaDado(i.produto, i.quantidade + ' × ' + dinheiro(i.precoCentavos) + (i.tamanho ? ' · ' + i.tamanho : ''), dinheiro(i.totalCentavos)))));

      const tot = [linhaDado('Subtotal', '', dinheiro(v.subtotalCentavos))];
      if (v.descontoCentavos) tot.push(linhaDado('Desconto', '', '− ' + dinheiro(v.descontoCentavos)));
      if (v.acrescimoCentavos) tot.push(linhaDado('Acréscimo', '', dinheiro(v.acrescimoCentavos)));
      tot.push(linhaDado('Total', '', dinheiro(v.totalCentavos)));
      t.appendChild(bloco('Total', tot));
      t.appendChild(bloco('Pagamento', v.pagamentos.map((p) => linhaDado(p.forma, p.parcelas > 1 ? p.parcelas + 'x' : '', dinheiro(p.valorCentavos)))));

      // Comprovante: ver, baixar e reenviar.
      const base = '/api/vendas/' + v.id;
      const acoes = no('div', 'acoes');
      acoes.appendChild(linkBotao('Ver comprovante (PDF)', base + '/comprovante.pdf', 'primario'));
      acoes.appendChild(linkBotao('Baixar PDF', base + '/comprovante.pdf?baixar=1', 'secundario', true));

      const telefone = document.createElement('input');
      telefone.type = 'tel';
      telefone.inputMode = 'tel';
      telefone.placeholder = 'Telefone com DDD';
      telefone.value = v.cliente && v.cliente.telefone ? v.cliente.telefone : '';
      telefone.setAttribute('aria-label', 'Telefone do WhatsApp');
      const campoTel = no('label', 'campo inteira');
      campoTel.appendChild(telefone);
      const aviso = no('div', 'inteira');
      const zap = botao('Enviar no WhatsApp', 'acao inteira', async () => {
        aviso.replaceChildren();
        try {
          const r = await api(base + '/whatsapp?telefone=' + encodeURIComponent(telefone.value));
          window.open(r.link, '_blank', 'noopener');
          aviso.replaceChildren(mensagem('WhatsApp aberto com a mensagem pronta. Para mandar o PDF, toque em "Baixar PDF" e anexe o arquivo na conversa.', 'ok'));
        } catch (e) {
          aviso.replaceChildren(mensagem(e.message, 'erro'));
        }
      });
      acoes.append(campoTel, zap, aviso);
      t.appendChild(acoes);
    } catch (e) {
      if (n === sequencia) t.appendChild(mensagem(e.message, 'erro'));
    }
  }

  // ---------- Clientes ----------

  let textoClientes = '';

  async function abrirClientes() {
    const n = limpar();
    const t = tela();
    const topo = titulo('Clientes');
    topo.appendChild(botao('+ Novo', 'acao', () => formularioCliente(null)));
    t.appendChild(topo);

    const busca = campoBusca('Nome, CPF ou telefone', textoClientes, 'Buscar cliente');
    const lista = no('div', 'fichas');
    t.append(busca.campo, lista);

    async function buscar() {
      try {
        const r = await api('/api/clientes?texto=' + encodeURIComponent(busca.entrada.value.trim()));
        if (n !== sequencia) return;
        lista.replaceChildren(...(r.itens.length
          ? r.itens.map((c) => ficha(c.nome,
              [c.telefone, c.vencidoCentavos > 0 ? 'vencido ' + dinheiro(c.vencidoCentavos) : '', c.creditoCentavos > 0 ? 'crédito ' + dinheiro(c.creditoCentavos) : ''].filter(Boolean).join(' · '),
              c.dividaCentavos > 0 ? { texto: dinheiro(c.dividaCentavos), devendo: c.vencidoCentavos > 0 } : null,
              () => abrirCliente(c.id)))
          : [no('p', 'vazio', 'Nenhum cliente encontrado.')]));
      } catch (e) {
        if (n === sequencia) lista.replaceChildren(mensagem(e.message, 'erro'));
      }
    }

    busca.entrada.addEventListener('input', atrasar(() => { textoClientes = busca.entrada.value; buscar(); }, 350));
    await buscar();
  }

  async function abrirCliente(id, aviso) {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar('Clientes', abrirClientes));
    try {
      const c = await api('/api/clientes/' + id);
      if (n !== sequencia) return;
      t.appendChild(titulo(c.nome));
      if (aviso) t.appendChild(aviso);

      const k = no('div', 'kpis dois');
      k.appendChild(kpi('Deve', dinheiro(c.dividaCentavos), c.vencidoCentavos > 0 ? 'vencido ' + dinheiro(c.vencidoCentavos) : '', 'grande'));
      k.appendChild(kpi('Crédito dele', dinheiro(c.creditoCentavos)));
      if (c.limiteCentavos > 0) k.appendChild(kpi('Pode comprar', dinheiro(Math.max(0, c.disponivelCentavos)), 'limite ' + dinheiro(c.limiteCentavos)));
      t.appendChild(k);

      const acoes = no('div', 'acoes');
      acoes.appendChild(botao('Receber pagamento', 'acao', () => formularioBaixa(c)));
      acoes.appendChild(botao('Editar', 'secundario', () => formularioCliente(c)));
      t.appendChild(acoes);

      const cad = [];
      if (c.documento) cad.push(linhaDado('CPF/CNPJ', '', c.documento));
      if (c.telefone) cad.push(linhaDado('Telefone', '', c.telefone));
      if (c.email) cad.push(linhaDado('E-mail', '', c.email));
      if (c.observacao) cad.push(linhaDado('Observação', '', c.observacao));
      if (cad.length) t.appendChild(bloco('Cadastro', cad));

      if (c.titulos.length) {
        t.appendChild(bloco('Em aberto', c.titulos.map((x) =>
          linhaDado('Venda #' + x.vendaId + (x.totalParcelas > 1 ? ' (' + x.parcela + '/' + x.totalParcelas + ')' : ''),
            (x.vencido ? 'venceu em ' : 'vence em ') + data(x.vencimento), dinheiro(x.saldoCentavos), x.vencido))));
      }

      if (c.pagamentos.length) {
        const b = bloco('Pagamentos recebidos', []);
        c.pagamentos.forEach((p) => {
          const l = linhaDado(p.forma, dataHora(p.dataHora), dinheiro(p.valorCentavos));
          const a = no('a', 'link', 'Recibo');
          a.href = '/api/clientes/' + c.id + '/pagamentos/' + p.id + '/recibo.pdf';
          a.target = '_blank';
          a.rel = 'noopener';
          l.firstChild.appendChild(a);
          b.appendChild(l);
        });
        t.appendChild(b);
      }

      if (c.compras.length && eu.pode.vendas) {
        const b = bloco('Últimas compras', []);
        c.compras.forEach((v) => {
          const l = linhaDado('Venda #' + v.id + (v.cancelada ? ' (cancelada)' : ''), dataHora(v.dataHora), dinheiro(v.totalCentavos));
          l.classList.add('toque');
          l.addEventListener('click', () => abrirVenda(v.id, () => abrirCliente(c.id), c.nome));
          b.appendChild(l);
        });
        t.appendChild(b);
      }
    } catch (e) {
      if (n === sequencia) t.appendChild(mensagem(e.message, 'erro'));
    }
  }

  function campoTexto(rotulo, valor, tipo, extra) {
    const l = no('label', '', rotulo);
    const i = document.createElement('input');
    i.type = tipo || 'text';
    i.value = valor || '';
    if (extra) Object.assign(i, extra);
    l.appendChild(i);
    return { rotulo: l, entrada: i };
  }

  function formularioCliente(c) {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar(c ? c.nome : 'Clientes', () => (c ? abrirCliente(c.id) : abrirClientes())));
    t.appendChild(titulo(c ? 'Editar cliente' : 'Novo cliente'));

    const nome = campoTexto('Nome', c && c.nome, 'text', { autocomplete: 'off', maxLength: 120 });
    const doc = campoTexto('CPF ou CNPJ', c && c.documento, 'text', { inputMode: 'numeric', maxLength: 18 });
    const fone = campoTexto('Telefone com DDD', c && c.telefone, 'tel', { inputMode: 'tel', maxLength: 20 });
    const email = campoTexto('E-mail (opcional)', c && c.email, 'email', { maxLength: 120 });
    const obs = campoTexto('Observação (opcional)', c && c.observacao, 'text', { maxLength: 200 });
    const aviso = no('div');
    const salvar = botao('Salvar', 'acao largo', async () => {
      salvar.disabled = true;
      aviso.replaceChildren();
      try {
        const corpo = { nome: nome.entrada.value, documento: doc.entrada.value, telefone: fone.entrada.value, email: email.entrada.value, observacao: obs.entrada.value };
        const r = c ? await enviar('PUT', '/api/clientes/' + c.id, corpo) : await enviar('POST', '/api/clientes', corpo);
        if (n === sequencia) abrirCliente(r.id, mensagem(c ? 'Cadastro atualizado.' : 'Cliente cadastrado.', 'ok'));
      } catch (e) {
        aviso.replaceChildren(mensagem(e.message, 'erro'));
        salvar.disabled = false;
      }
    });
    const form = no('div', 'formulario');
    form.append(nome.rotulo, doc.rotulo, fone.rotulo, email.rotulo, obs.rotulo, aviso, salvar);
    t.appendChild(form);
    nome.entrada.focus();
  }

  const FORMAS = [[1, 'Dinheiro'], [2, 'Pix'], [3, 'Cartão de débito'], [4, 'Cartão de crédito'], [5, 'Cheque']];

  function formularioBaixa(c) {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar(c.nome, () => abrirCliente(c.id)));
    t.appendChild(titulo('Receber pagamento'));
    t.appendChild(bloco('', [
      linhaDado('Deve hoje', c.vencidoCentavos > 0 ? 'vencido ' + dinheiro(c.vencidoCentavos) : '', dinheiro(c.dividaCentavos)),
      linhaDado('Crédito dele', '', dinheiro(c.creditoCentavos))]));

    const chave = chaveNova();            // a mesma chave em todo reenvio deste formulário: não lança em dobro
    const valor = campoTexto('Quanto o cliente pagou (R$)', '', 'text', { inputMode: 'decimal', placeholder: '0,00', autocomplete: 'off' });
    valor.rotulo.classList.add('valor-grande');
    const forma = document.createElement('select');
    FORMAS.forEach(([v, r]) => forma.appendChild(new Option(r, v)));
    const lForma = no('label', '', 'Forma de pagamento');
    lForma.appendChild(forma);
    const obs = campoTexto('Observação (opcional)', '', 'text', { maxLength: 200 });
    const previa = no('div', 'resumo-baixa', 'Digite o valor para ver como fica a conta.');
    const aviso = no('div');
    let conferido = false;

    const confirmar = botao('Conferir', 'acao largo');
    const valorPronto = () => paraCentavos(valor.entrada.value);

    const atualizarPrevia = atrasar(async () => {
      const v = valorPronto();
      conferido = false;
      confirmar.textContent = 'Conferir';
      if (!v) { previa.textContent = 'Digite o valor para ver como fica a conta.'; return; }
      try {
        const r = await api('/api/clientes/' + c.id + '/pagamentos/previa?valorCentavos=' + v);
        if (n !== sequencia) return;
        previa.textContent = 'Quita ' + dinheiro(r.quitaCentavos) +
          (r.viraCreditoCentavos > 0 ? ' e ' + dinheiro(r.viraCreditoCentavos) + ' ficam como crédito do cliente' : '') +
          '. Depois ele ' + (r.dividaDepoisCentavos > 0 ? 'deve ' + dinheiro(r.dividaDepoisCentavos) : 'não deve mais nada') + '.';
      } catch (e) { previa.textContent = e.message; }
    }, 300);
    valor.entrada.addEventListener('input', atualizarPrevia);

    confirmar.addEventListener('click', async () => {
      const v = valorPronto();
      aviso.replaceChildren();
      if (!v) { aviso.replaceChildren(mensagem('Digite um valor maior que zero.', 'erro')); return; }
      if (!conferido) {            // 1º toque: só confirma o que vai acontecer
        conferido = true;
        confirmar.textContent = 'Confirmar recebimento de ' + dinheiro(v);
        return;
      }
      confirmar.disabled = true;
      try {
        const r = await enviar('POST', '/api/clientes/' + c.id + '/pagamentos',
          { valorCentavos: v, forma: Number(forma.value), observacao: obs.entrada.value, chaveRepeticao: chave });
        if (n === sequencia) resultadoBaixa(c, r);
      } catch (e) {
        aviso.replaceChildren(mensagem(e.message, 'erro'));
        confirmar.disabled = false;
        conferido = false;
        confirmar.textContent = 'Conferir';
      }
    });

    const form = no('div', 'formulario');
    form.append(valor.rotulo, lForma, obs.rotulo, previa, aviso, confirmar);
    t.appendChild(form);
    valor.entrada.focus();
  }

  function resultadoBaixa(c, r) {
    limpar();
    const t = tela();
    t.appendChild(titulo('Pagamento recebido'));
    t.appendChild(mensagem('Quitou ' + dinheiro(r.quitadoCentavos) + (r.creditoGeradoCentavos > 0 ? ' e ' + dinheiro(r.creditoGeradoCentavos) + ' viraram crédito.' : '.') +
      (r.repetido ? ' (Este recebimento já tinha sido lançado; não foi lançado de novo.)' : ''), 'ok'));
    t.appendChild(bloco('Conta agora', [
      linhaDado('Ainda deve', '', dinheiro(r.dividaDepoisCentavos)),
      linhaDado('Crédito do cliente', '', dinheiro(r.creditoAtualCentavos))]));

    const acoes = no('div', 'acoes');
    if (r.pagamentoId) {
      const base = '/api/clientes/' + c.id + '/pagamentos/' + r.pagamentoId + '/recibo.pdf';
      acoes.appendChild(linkBotao('Ver recibo (PDF)', base, 'primario'));
      acoes.appendChild(linkBotao('Baixar recibo', base + '?baixar=1', 'secundario', true));
    }
    if (c.telefone) {
      const digitos = c.telefone.replace(/\D/g, '');
      const fone = digitos.length === 10 || digitos.length === 11 ? '55' + digitos : digitos;
      const texto = 'Olá, ' + c.nome.split(' ')[0] + '! Recebemos seu pagamento de ' + dinheiro(r.quitadoCentavos + r.creditoGeradoCentavos) + '. Obrigado!';
      const zap = no('a', 'botao acao inteira', 'Avisar no WhatsApp');
      zap.href = 'https://wa.me/' + fone + '?text=' + encodeURIComponent(texto);
      zap.target = '_blank';
      zap.rel = 'noopener';
      acoes.appendChild(zap);
    }
    acoes.appendChild(botao('Voltar ao cliente', 'secundario inteira', () => abrirCliente(c.id)));
    t.appendChild(acoes);
  }

  // ---------- Mais ----------

  function abrirMais() {
    limpar();
    const t = tela();
    t.appendChild(titulo('Mais'));
    if (eu.pode.relatorio) {
      t.appendChild(botao('Ler QR do relatório', 'primario largo', lerQr));
      t.appendChild(botao('Relatório de hoje', 'secundario largo', () => abrirRelatorio(hojeIso(0))));
    }
    if (eu.pode.caixa) t.appendChild(botao('Fechar o caixa', 'secundario largo', abrirCaixa));
    if (eu.pode.desligar) t.appendChild(botao('Desligar o computador da loja', 'secundario largo', abrirDesligar));
    t.appendChild(bloco('Quem está conectado', [linhaDado(eu.nome, 'Este celular', '')]));
    t.appendChild(mensagem('A conexão termina sozinha depois de 15 minutos sem uso. Para entrar de novo, leia outro QR no Nexus do computador.'));
    const sair = botao('Desconectar este celular', 'primario largo', async () => {
      sair.disabled = true;
      await api('/api/sair', { method: 'POST' }).catch(() => {});
      mostrarFora('Desconectado. Para entrar de novo, leia o QR no Nexus do computador.');
    });
    t.appendChild(sair);
  }

  // ---------- relatório do dia pelo QR ----------

  // O celular não deixa abrir a câmera ao vivo numa página da rede local: tira a foto e o computador lê o QR.
  function lerQr() {
    const entrada = no('input');
    entrada.type = 'file';
    entrada.accept = 'image/*';
    entrada.capture = 'environment';
    entrada.addEventListener('change', async () => {
      const foto = entrada.files && entrada.files[0];
      if (!foto) return;
      const n = limpar();
      tela().appendChild(mensagem('Lendo o QR...'));
      try {
        const img = await createImageBitmap(foto);
        const escala = Math.min(1, 1200 / Math.max(img.width, img.height));
        const c = document.createElement('canvas');
        c.width = Math.round(img.width * escala);
        c.height = Math.round(img.height * escala);
        const desenho = c.getContext('2d', { willReadFrequently: true });
        desenho.drawImage(img, 0, 0, c.width, c.height);
        const rgba = desenho.getImageData(0, 0, c.width, c.height).data;
        const cinza = new Uint8Array(c.width * c.height);
        for (let i = 0; i < cinza.length; i++) cinza[i] = (rgba[i * 4] * 299 + rgba[i * 4 + 1] * 587 + rgba[i * 4 + 2] * 114) / 1000;
        const r = await api('/api/relatorio/ler?largura=' + c.width + '&altura=' + c.height,
          { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: cinza });
        if (n === sequencia) abrirRelatorio(r.data);
      } catch (e) {
        if (n !== sequencia) return;
        tela().replaceChildren(voltar('Mais', abrirMais), mensagem(e.message, 'erro'), botao('Fotografar de novo', 'primario largo', lerQr));
      }
    });
    entrada.click();
  }

  async function abrirRelatorio(dia) {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar('Mais', abrirMais));
    t.appendChild(titulo('Relatório de ' + dia.split('-').reverse().join('/')));
    const corpo = no('div', 'pilha');
    t.appendChild(corpo);
    try {
      const r = await api('/api/relatorio/dia?data=' + encodeURIComponent(dia));
      if (n !== sequencia) return;
      const k = no('div', 'kpis dois');
      k.appendChild(kpi('Total vendido', dinheiro(r.totalCentavos), '', 'grande'));
      k.appendChild(kpi('Vendas', String(r.vendas)));
      k.appendChild(kpi('Peças', String(r.pecas)));
      corpo.appendChild(k);
      corpo.appendChild(bloco('Por forma de pagamento', r.porForma.length
        ? r.porForma.map((f) => linhaDado(f.forma, f.vendas + (f.vendas === 1 ? ' venda' : ' vendas'), dinheiro(f.valorCentavos)))
        : [no('p', 'vazio-texto', 'Nenhuma venda neste dia.')]));
      corpo.appendChild(bloco('Ajustes', [
        linhaDado('Descontos dados', '', dinheiro(r.descontoCentavos)),
        linhaDado('Acréscimo do crédito', 'cobrado do cliente', dinheiro(r.acrescimoCentavos)),
        linhaDado('Vendas canceladas', 'não entram no total', String(r.canceladas))
      ]));
      if (r.lista.length) {
        corpo.appendChild(bloco('Venda por venda', r.lista.map((v) => linhaDado(
          '#' + v.id + ' ' + v.pagamento + (v.cancelada ? ' (cancelada)' : ''),
          [dataHora(v.dataHora), v.vendedor, v.cliente].filter(Boolean).join(' · '),
          dinheiro(v.totalCentavos), v.cancelada))));
      }
      const imprimir = botao('Imprimir no computador', 'secundario largo', async () => {
        imprimir.disabled = true;
        try {
          await enviar('POST', '/api/relatorio/imprimir', { data: dia });
          corpo.appendChild(mensagem('Enviado para a impressora.', 'ok'));
        } catch (e) { corpo.appendChild(mensagem(e.message, 'erro')); }
        imprimir.disabled = false;
      });
      corpo.appendChild(imprimir);
    } catch (e) {
      if (n === sequencia) corpo.replaceChildren(mensagem(e.message, 'erro'));
    }
  }

  // ---------- fechar o caixa e desligar o computador ----------

  async function abrirCaixa() {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar('Mais', abrirMais));
    t.appendChild(titulo('Fechar o caixa'));
    try {
      const c = await api('/api/caixa');
      if (n !== sequencia) return;
      if (!c.aberto) {
        t.appendChild(mensagem('O caixa está fechado.'));
        if (eu.pode.desligar) t.appendChild(botao('Desligar o computador da loja', 'secundario largo', abrirDesligar));
        return;
      }
      t.appendChild(bloco('Esperado no caixa nº ' + c.numero, [
        linhaDado('Dinheiro', '', dinheiro(c.dinheiroCentavos)),
        linhaDado('Cartão', '', dinheiro(c.cartaoCentavos)),
        linhaDado('Pix', '', dinheiro(c.pixCentavos))
      ]));
      t.appendChild(no('p', 'dica', 'Conte e escreva. Campo vazio vale como "confere".'));
      const din = campoTexto('Dinheiro contado', '', 'text');
      const car = campoTexto('Cartão conferido', '', 'text');
      const pix = campoTexto('Pix conferido', '', 'text');
      const obs = campoTexto('Observação (obrigatória se houver diferença)', '', 'text');
      const imp = no('label', 'opcao');
      const marca = no('input');
      marca.type = 'checkbox';
      marca.checked = true;
      imp.append(marca, document.createTextNode(' Imprimir o relatório com QR'));
      const aviso = no('div', 'pilha');
      const fechar = botao('Fechar o caixa', 'primario largo', async () => {
        aviso.replaceChildren();
        const valores = {};
        for (const [chave, campo] of [['dinheiroCentavos', din], ['cartaoCentavos', car], ['pixCentavos', pix]]) {
          const texto = campo.entrada.value.trim();
          if (!texto) continue;
          const centavos = /^[R$\s]*0+([.,]0+)?$/.test(texto) ? 0 : paraCentavos(texto);
          if (centavos === null) { aviso.appendChild(mensagem('Valor inválido: ' + texto, 'erro')); return; }
          valores[chave] = centavos;
        }
        if (!window.confirm('Fechar o caixa agora?')) return;
        fechar.disabled = true;
        try {
          const r = await enviar('POST', '/api/caixa/fechar',
            Object.assign(valores, { observacao: obs.entrada.value, imprimir: marca.checked }));
          if (n !== sequencia) return;
          t.replaceChildren(voltar('Mais', abrirMais),
            mensagem('Caixa nº ' + r.numero + ' fechado' + (r.diferencaCentavos ? ', diferença de ' + dinheiro(r.diferencaCentavos) : ', sem diferença') + '.', 'ok'));
          if (r.aviso) t.appendChild(mensagem(r.aviso, 'erro'));
          if (eu.pode.relatorio) t.appendChild(botao('Ver o relatório de hoje', 'secundario largo', () => abrirRelatorio(hojeIso(0))));
          if (eu.pode.desligar) t.appendChild(botao('Desligar o computador da loja', 'secundario largo', abrirDesligar));
        } catch (e) {
          aviso.appendChild(mensagem(e.message, 'erro'));
          fechar.disabled = false;
        }
      });
      [din, car, pix].forEach((c) => { c.entrada.inputMode = 'decimal'; c.entrada.placeholder = '0,00'; });
      const form = no('div', 'formulario');
      form.append(din.rotulo, car.rotulo, pix.rotulo, obs.rotulo);
      t.append(form, imp, aviso, fechar);
    } catch (e) {
      if (n === sequencia) t.appendChild(mensagem(e.message, 'erro'));
    }
  }

  async function abrirDesligar() {
    const n = limpar();
    const t = tela();
    t.appendChild(voltar('Mais', abrirMais));
    t.appendChild(titulo('Desligar o computador'));
    t.appendChild(mensagem('O computador da loja desliga em 1 minuto. O celular perde a conexão.'));
    const area = no('div', 'pilha');
    t.appendChild(area);

    async function pedir(mesmoAssim) {
      try {
        await enviar('POST', '/api/pc/desligar', { mesmoAssim: mesmoAssim });
        if (n !== sequencia) return;
        area.replaceChildren(mensagem('Desligando em 1 minuto.', 'ok'),
          botao('Cancelar o desligamento', 'secundario largo', async () => {
            await enviar('POST', '/api/pc/cancelar-desligamento', {});
            area.replaceChildren(mensagem('Desligamento cancelado.', 'ok'));
          }));
      } catch (e) {
        if (n !== sequencia) return;
        area.replaceChildren(mensagem(e.message, 'erro'));
        if (e.status === 409) area.appendChild(botao('Desligar mesmo assim', 'primario largo', () => pedir(true)));
      }
    }

    t.appendChild(botao('Desligar', 'primario largo', () => { if (window.confirm('Tem certeza que quer desligar o computador da loja?')) pedir(false); }));
  }

  // ---------- navegação e início ----------

  const ABAS = { hoje: abrirHoje, vendas: abrirVendas, clientes: abrirClientes, mais: abrirMais };

  function irParaAba(nome) {
    document.querySelectorAll('.barra .aba').forEach((b) => b.classList.toggle('ativa', b.dataset.aba === nome));
    ABAS[nome]();
  }

  async function entrarPeloQr() {
    // O código vem depois do # (não vai para o servidor no endereço); sai do endereço logo em seguida.
    const m = /[#&]t=([A-Za-z0-9_-]{20,100})/.exec(location.hash);
    if (!m) return;
    history.replaceState(null, '', location.pathname);
    await enviar('POST', '/api/entrar', { codigo: m[1] }).catch(() => {});
  }

  async function iniciar() {
    await entrarPeloQr();
    try { eu = await api('/api/eu'); } catch { return; }

    $('ola').textContent = 'Olá, ' + eu.nome;
    document.querySelectorAll('[data-exige]').forEach((el) => { el.hidden = !eu.pode[el.dataset.exige]; });
    $('fora').hidden = true;
    $('dentro').hidden = false;
    document.querySelectorAll('.barra .aba').forEach((b) => b.addEventListener('click', () => irParaAba(b.dataset.aba)));
    irParaAba('hoje');
  }

  iniciar();
})();
