using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Como estão as proteções deste computador (o que o banco não sabe responder).</summary>
public sealed record EstadoDaProtecao(bool SenhaDoBackup, bool BackupNoDrive, bool NuvemConfigurada, bool SegundaCopia = true);

/// <summary>Um item do quadro "Falta configurar": o que falta, por que importa e o atalho para resolver.</summary>
public sealed record Pendencia(string Texto, string Dica, System.Windows.Input.ICommand Resolver);

/// <summary>Quadro "Falta configurar" do Início. Só aparece para quem pode resolver, e some quando está tudo feito.</summary>
public partial class InicioViewModel
{
    public ObservableCollection<Pendencia> Pendencias { get; } = new();
    public bool TemPendencias => Pendencias.Count > 0;

    private async Task AtualizarPendenciasAsync()
    {
        Pendencias.Clear();

        var semCusto = Sessao.Pode(Permissao.Estoque) ? await _inicio.ProdutosSemCustoAsync() : 0;
        if (semCusto > 0)
            Adicionar(semCusto == 1 ? "1 produto sem preço de custo" : $"{semCusto.ToString("N0", PtBr)} produtos sem preço de custo",
                "Sem o custo, o lucro dos relatórios não fica certo. Use Estoque > Mais > Planilha de custo.", ItemMenu.EstoqueDaLoja);

        if (_protecao is not null && Sessao.Pode(Permissao.Configuracoes))
        {
            var estado = _protecao();
            if (!estado.SenhaDoBackup)
                Adicionar("Backup sem senha", "Quem pegar o arquivo do backup consegue abrir. Defina em Configurações > Backup.", ItemMenu.Configuracoes);
            if (!estado.BackupNoDrive)
                Adicionar("Backup não vai para o Google Drive", "As cópias ficam só neste computador. Conecte em Configurações > Google Drive.", ItemMenu.Configuracoes);
            if (!estado.SegundaCopia)
                Adicionar("Sem segunda cópia do backup", "Escolha outro disco ou pen drive em Configurações > Backup.", ItemMenu.Configuracoes);
            if (!estado.NuvemConfigurada)
                Adicionar("Nuvem do Nexus não configurada", "Necessária para o catálogo online. Preencha o Firebase em Catálogo online.", ItemMenu.CatalogoOnline);
        }

        OnPropertyChanged(nameof(TemPendencias));
    }

    private void Adicionar(string texto, string dica, ItemMenu destino) =>
        Pendencias.Add(new Pendencia(texto, dica, new RelayCommand(() => _abrir(destino))));
}
