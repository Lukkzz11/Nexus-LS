// Nexus do PC no celular (docs/NEXUS_MOBILE.md seção 24). Esqueleto da etapa E1.
// Regra da casa: tudo que vem do banco vai para a tela com textContent, nunca innerHTML.
(function () {
  'use strict';

  const $ = (id) => document.getElementById(id);

  async function api(caminho, opcoes) {
    const resposta = await fetch(caminho, Object.assign({ credentials: 'same-origin', cache: 'no-store' }, opcoes));
    if (resposta.status === 401) {
      mostrarFora('A conexão terminou. Leia o QR de novo no Nexus do computador.');
      throw new Error('sem sessão');
    }
    const dados = await resposta.json().catch(() => ({}));
    if (!resposta.ok) throw new Error(dados.erro || 'Falha ao falar com o computador da loja.');
    return dados;
  }

  function mostrarFora(msg) {
    $('dentro').hidden = true;
    $('fora').hidden = false;
    if (msg) $('fora-msg').textContent = msg;
  }

  async function entrarPeloQr() {
    // O código vem depois do # (não vai para o servidor no endereço); apaga do endereço logo em seguida.
    const m = /[#&]t=([A-Za-z0-9_-]{20,100})/.exec(location.hash);
    if (!m) return;
    history.replaceState(null, '', location.pathname);
    await api('/api/entrar', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ codigo: m[1] })
    }).catch(() => {});
  }

  function trocarAba(nome) {
    document.querySelectorAll('.abas button').forEach((b) => b.setAttribute('aria-selected', String(b.dataset.aba === nome)));
    document.querySelectorAll('.aba').forEach((s) => { s.hidden = s.id !== 'aba-' + nome; });
    // TODO(Sonnet): carregar a aba (E1 Hoje, E2 Vendas, E3/E4 Clientes).
  }

  async function iniciar() {
    await entrarPeloQr();
    let eu;
    try { eu = await api('/api/eu'); } catch { return; }

    $('ola').textContent = 'Olá, ' + eu.nome;
    document.querySelectorAll('[data-exige]').forEach((el) => { el.hidden = !eu.pode[el.dataset.exige]; });
    $('fora').hidden = true;
    $('dentro').hidden = false;

    document.querySelectorAll('.abas button').forEach((b) => b.addEventListener('click', () => trocarAba(b.dataset.aba)));
    $('sair').addEventListener('click', async () => {
      await api('/api/sair', { method: 'POST' }).catch(() => {});
      mostrarFora('Desconectado. Para entrar de novo, leia o QR no Nexus do computador.');
    });
    trocarAba('hoje');
  }

  iniciar();
})();
