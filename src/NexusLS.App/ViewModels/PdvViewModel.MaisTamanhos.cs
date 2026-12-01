using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um tamanho na janela "somar tamanhos": quanto ainda há e quantas peças o operador quer agora.</summary>
public partial class TamanhoParaSomarViewModel : ObservableObject
{
    public TamanhoParaSomarViewModel(ProdutoTamanho real, int disponivel, int noCarrinho, bool semControle)
    {
        Real = real;
        Disponivel = disponivel;
        var estoque = semControle ? "sem controle de estoque" : disponivel > 0 ? $"{disponivel} disponível(is)" : "esgotado";
        Info = noCarrinho > 0 ? $"{estoque}  ·  {noCarrinho} no carrinho" : estoque;
    }

    public ProdutoTamanho Real { get; }
    public string Tamanho => Real.Tamanho;
    public int Disponivel { get; }
    public string Info { get; }
    public bool Pode => Disponivel > 0;

    [ObservableProperty] private string _quantidade = "";
}

/// <summary>Atalho do carrinho: somar vários tamanhos de um produto já lançado, sem buscar de novo.</summary>
public partial class PdvViewModel
{
    public ObservableCollection<TamanhoParaSomarViewModel> TamanhosParaSomar { get; } = new();

    [RelayCommand]
    private Task AbrirMaisTamanhos(ItemCarrinhoViewModel? item) =>
        item is null || Etapa != EtapaPdv.Busca ? Task.CompletedTask : ExecutarOcupadoAsync(() => CarregarMaisTamanhosAsync(item.Linha.ProdutoId));

    private async Task CarregarMaisTamanhosAsync(int produtoId)
    {
        var produto = await _produtos.ObterAsync(produtoId);
        if (produto is null || !produto.Ativo)
        {
            MostrarErro("Este produto não está mais disponível para venda.");
            return;
        }

        var grade = await _produtos.ListarTamanhosAsync(produto.Id);
        if (produto.VenderSemBaixa)
            foreach (var t in grade) t.Estoque = Produto.EstoqueVirtual;
        TamanhosParaSomar.Clear();
        foreach (var t in GradeTamanhos.OpcoesParaVenda(grade, _carrinho.Tabela)) // os mesmos tamanhos da venda normal
        {
            var noCarrinho = _carrinho.QuantidadeDe(produto.Id, t.Tamanho);
            TamanhosParaSomar.Add(new TamanhoParaSomarViewModel(t, Math.Max(0, t.Estoque - noCarrinho), noCarrinho, produto.VenderSemBaixa));
        }

        _produtoAtual = produto;
        _quantidadeSel = null;
        ProdutoModalTexto = $"{produto.Nome}  ·  {Dinheiro.Formatar(_carrinho.PrecoDeTabela(produto))}";
        Mensagem = "";
        IrPara(EtapaPdv.MaisTamanhos);
    }

    /// <summary>Confere todos os campos antes de lançar: ou entram todos, ou nenhum.</summary>
    [RelayCommand]
    private void ConfirmarMaisTamanhos()
    {
        if (Etapa != EtapaPdv.MaisTamanhos || _ocupado) return;

        var pedidos = new List<(ProdutoTamanho Tamanho, int Quantidade)>();
        foreach (var t in TamanhosParaSomar)
        {
            var texto = t.Quantidade.Trim();
            if (texto.Length == 0) continue;
            if (!int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var q))
            {
                MostrarErro($"Tamanho {t.Tamanho}: digite só números.");
                return;
            }
            if (q == 0) continue;
            if (q > t.Disponivel)
            {
                MostrarErro($"Tamanho {t.Tamanho}: só há {t.Disponivel} unidade(s) disponíveis.");
                return;
            }
            pedidos.Add((t.Real, q));
        }

        if (pedidos.Count == 0)
        {
            MostrarErro("Digite a quantidade em pelo menos um tamanho.");
            return;
        }

        try
        {
            LinhaCarrinho? ultima = null;
            foreach (var (tamanho, quantidade) in pedidos) ultima = _carrinho.Adicionar(_produtoAtual!, tamanho, quantidade);
            Sincronizar();
            ItemSelecionado = Itens.FirstOrDefault(i => i.Linha == ultima);
            IrPara(EtapaPdv.Busca);
            MostrarSucesso($"{pedidos.Sum(p => p.Quantidade)}× {_produtoAtual!.Nome} adicionado.");
        }
        catch (RegraDeNegocioException ex)
        {
            Sincronizar();
            MostrarErro(ex.Message);
        }
    }

    [RelayCommand]
    private void CancelarMaisTamanhos()
    {
        if (Etapa == EtapaPdv.MaisTamanhos) VoltarParaBusca();
    }

    private bool TeclaMaisTamanhos(ComandoTecla tecla)
    {
        switch (tecla)
        {
            case ComandoTecla.Enter: ConfirmarMaisTamanhos(); return true;
            case ComandoTecla.Esc: VoltarParaBusca(); return true;
            default: return false; // setas e espaço ficam com os campos; Tab pula de tamanho
        }
    }
}
