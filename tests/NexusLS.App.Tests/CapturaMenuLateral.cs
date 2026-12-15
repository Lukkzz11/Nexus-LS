using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;

namespace NexusLS.App.Tests;

/// <summary>
/// Desenha o menu lateral novo (aberto, recolhido e no tema escuro) com dados de mentira no lugar do MainViewModel.
/// Só roda com NEXUSLS_PRINTS.
/// </summary>
public sealed partial class CapturaMenuLateral
{
    public partial class MenuDeMentira : ObservableObject
    {
        [ObservableProperty] private bool _menuRecolhido;
        public bool MenuAberto => !MenuRecolhido;
        partial void OnMenuRecolhidoChanged(bool value) => OnPropertyChanged(nameof(MenuAberto));
        public string MarcaLojaTexto => "Life Surf · Loja 1";
        public ItemMenu ItemAtivo => ItemMenu.Pdv;
        public bool VerSecaoVendas => true; public bool VerPdv => true; public bool VerCaixa => true; public bool VerRelatorios => true;
        public bool VerSecaoEstoque => true; public bool VerEstoque => true; public bool VerGestao => true; public bool VerConfiguracoes => true;
        public string VersaoCurta => "Versão 1.2.156";
        public bool TemVersaoNova => true;
        public string VersaoDetalhe => "Nova 1.2.157 disponível";
        public string LicencaTexto => "Licença ativa";
        public bool BolinhaFirebase { get; set; }
        public bool BolinhaCatalogo { get; set; }
        public bool BolinhaMobile { get; set; }
        public bool NuvemTodaCaida => !(BolinhaFirebase || BolinhaCatalogo || BolinhaMobile);
        public bool NuvemConectada => !NuvemTodaCaida;
        public string NuvemTitulo => NuvemConectada ? "Nuvem: conectado" : "Nuvem: não conectado";
        public string BancoTexto => NuvemConectada ? "Conectado" : "Não conectado";
        public bool TemaEscuro => GerenciadorDeTema.EscuroAtivo;
        public string TemaTitulo => GerenciadorDeTema.EscuroAtivo ? "Tema escuro" : "Tema claro";
        public bool TemUsuario => true;
        public string UsuarioNome => "Lucas Emanuel";
        public string UsuarioIniciais => "LE";
        public string UsuarioTexto => "Lucas Emanuel · Administrador";
    }

    [Fact]
    public void Desenha_o_menu_lateral()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = new MenuDeMentira();
        Capturador.Desenhar(() => new MenuLateral { DataContext = vm }, Path.Combine(saida, "menu-aberto.png"), 420, 860);
        // nuvem: nenhuma ligada (vermelha com X) e depois só Firebase + Nexus Mobile (3 bolinhas, uma vermelha)
        Capturador.Desenhar(() => new MenuLateral { DataContext = new MenuDeMentira { BolinhaFirebase = true, BolinhaMobile = true } }, Path.Combine(saida, "menu-nuvem-bolinhas.png"), 420, 860);
        Capturador.Rodar(() => vm.MenuRecolhido = true);
        Capturador.Desenhar(() => new MenuLateral { DataContext = vm }, Path.Combine(saida, "menu-recolhido.png"), 300, 860);
        Capturador.Rodar(() => vm.MenuRecolhido = false);
        try
        {
            Capturador.Rodar(() => GerenciadorDeTema.Aplicar(true));
            Capturador.Desenhar(() => new MenuLateral { DataContext = new MenuDeMentira() }, Path.Combine(saida, "menu-escuro.png"), 420, 860);
        }
        finally { Capturador.Rodar(() => GerenciadorDeTema.Aplicar(false)); }
    }
}
