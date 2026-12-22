using NexusLS.Core.Diagnostico;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;

namespace NexusLS.App.ViewModels;

/// <summary>
/// A janela de Gestão: cada item do menu abre a sua tela (agenda, clientes, financeiro, relatórios, compras, funcionários, empresa e configurações).
/// Fica fora do menu do balcão e só abre com o PIN de um gerente ou administrador (ver GestaoWindow.Abrir).
/// </summary>
public partial class GestaoViewModel : ObservableObject
{
    private readonly ContainerDeServicos _servicos;
    public ContainerDeServicos Servicos => _servicos;
    private readonly Action<double> _aoMudarZoom;
    private readonly Func<string> _licencaTexto;

    [ObservableProperty] private object? _telaAtual;
    [ObservableProperty] private ItemMenu _itemAtivo;
    [ObservableProperty] private double _zoom = 1.0;

    public GestaoViewModel(ContainerDeServicos servicos, double zoom, Action<double> aoMudarZoom, Func<string> licencaTexto)
    {
        _servicos = servicos;
        Zoom = zoom;
        _aoMudarZoom = aoMudarZoom;
        _licencaTexto = licencaTexto;
        Sessao.Mudou += AtualizarPermissoes;
    }

    /// <summary>Solta o ouvinte da sessão ao fechar a janela.</summary>
    public void Encerrar() => Sessao.Mudou -= AtualizarPermissoes;

    /// <summary>Quais itens da Gestão cada permissão libera. Meu dia e Agenda são de quem entrou na Gestão.</summary>
    public static bool Permitido(ItemMenu item) => item switch
    {
        ItemMenu.Agenda or ItemMenu.Secretaria => true,
        ItemMenu.Planilhas or ItemMenu.DocumentosCelular => Sessao.Pode(Permissao.Estoque) || Sessao.Pode(Permissao.Relatorios)
            || Sessao.Pode(Permissao.Financeiro) || Sessao.Pode(Permissao.Clientes),
        ItemMenu.Clientes or ItemMenu.MensagensClientes => Sessao.Pode(Permissao.Clientes),
        ItemMenu.Financeiro or ItemMenu.ContasESaldos or ItemMenu.Comprovantes or ItemMenu.Carteira => Sessao.Pode(Permissao.Financeiro),
        ItemMenu.EntradasESaidas or ItemMenu.RelatorioFinanceiro => Sessao.Pode(Permissao.Financeiro),
        ItemMenu.Relatorios or ItemMenu.RelatorioProdutos or ItemMenu.Gaveta or ItemMenu.Desempenho => Sessao.Pode(Permissao.Relatorios),
        ItemMenu.Compras or ItemMenu.Fornecedores => Sessao.Pode(Permissao.Compras),
        ItemMenu.CalculadoraPrecos or ItemMenu.EstoqueDaLoja => Sessao.Pode(Permissao.Estoque),
        ItemMenu.Funcionarios => Sessao.Pode(Permissao.Funcionarios),
        // Gestão da empresa (lojas e preços) é só do administrador: quem tem Configurações.
        ItemMenu.Configuracoes or ItemMenu.CatalogoOnline or ItemMenu.GestaoEmpresa or ItemMenu.Atividades => Sessao.Pode(Permissao.Configuracoes),
        _ => false
    };

    /// <summary>Itens que esta janela sabe abrir (o MainViewModel manda para cá os atalhos do Início).</summary>
    public static bool EhDaGestao(ItemMenu item) => item is ItemMenu.Agenda or ItemMenu.Secretaria or ItemMenu.Clientes or ItemMenu.MensagensClientes or ItemMenu.Financeiro or ItemMenu.ContasESaldos
        or ItemMenu.Relatorios or ItemMenu.Funcionarios or ItemMenu.Configuracoes or ItemMenu.CatalogoOnline or ItemMenu.Atividades
        or ItemMenu.Compras or ItemMenu.Fornecedores or ItemMenu.CalculadoraPrecos
        or ItemMenu.RelatorioFinanceiro or ItemMenu.RelatorioProdutos or ItemMenu.GestaoEmpresa or ItemMenu.EntradasESaidas or ItemMenu.Gaveta or ItemMenu.Planilhas or ItemMenu.DocumentosCelular or ItemMenu.Comprovantes or ItemMenu.Carteira;

    public bool VerClientes => Sessao.Pode(Permissao.Clientes);
    public bool VerFinanceiro => Sessao.Pode(Permissao.Financeiro);
    public bool VerRelatorios => Sessao.Pode(Permissao.Relatorios);
    public bool VerConfiguracoes => Sessao.Pode(Permissao.Configuracoes);
    public bool VerGrupoClientes => VerClientes;
    public bool VerGrupoAnalises => VerRelatorios || VerFuncionarios || VerConfiguracoes || VerPlanilhas;
    // Os títulos de grupo do menu só aparecem se sobrou algum item dentro.
    public bool VerGrupoEstoque => VerEstoque || VerCompras;
    public bool VerGrupoPessoas => VerFuncionarios || VerConfiguracoes;
    public bool VerGrupoEmpresa => VerConfiguracoes || VerFinanceiro;
    public bool VerCompras => Sessao.Pode(Permissao.Compras);
    public bool VerEstoque => Sessao.Pode(Permissao.Estoque);
    public bool VerFuncionarios => Sessao.Pode(Permissao.Funcionarios);
    public bool VerPlanilhas => Permitido(ItemMenu.Planilhas);
    public bool VerCarteira => Permitido(ItemMenu.Carteira);
    public bool VerComprovantes => Permitido(ItemMenu.Comprovantes);
    public bool VerDocumentosCelular => Permitido(ItemMenu.DocumentosCelular);
    public string UsuarioTexto => Sessao.Atual is { } f ? $"{f.Nome} · {Permissoes.Nome(f.Perfil)}" : "Sem login (acesso total)";

    private void AtualizarPermissoes()
    {
        foreach (var nome in new[] { nameof(VerClientes), nameof(VerGrupoClientes), nameof(VerFinanceiro), nameof(VerRelatorios), nameof(VerGrupoAnalises), nameof(VerConfiguracoes), nameof(VerCompras), nameof(VerEstoque), nameof(VerGrupoEstoque), nameof(VerGrupoPessoas), nameof(VerGrupoEmpresa), nameof(VerFuncionarios), nameof(VerPlanilhas), nameof(VerDocumentosCelular), nameof(VerComprovantes), nameof(VerCarteira), nameof(UsuarioTexto) })
            OnPropertyChanged(nome);
    }

    public void Ir(ItemMenu item)
    {
        if (!Permitido(item)) item = ItemMenu.Secretaria;
        switch (item)
        {
            case ItemMenu.Clientes: IrParaClientesHub("cadastro"); break;
            case ItemMenu.MensagensClientes: IrParaClientesHub("mensagens"); break;
            case ItemMenu.Financeiro: IrParaFinanceiroHub("lancamentos"); break;
            case ItemMenu.ContasESaldos: IrParaFinanceiroHub("contas"); break;
            case ItemMenu.EntradasESaidas: IrParaFinanceiroHub("entradas"); break;
            case ItemMenu.RelatorioFinanceiro: IrParaFinanceiroHub("relatorio"); break;
            case ItemMenu.Relatorios: IrParaRelatoriosHub("vendas"); break;
            case ItemMenu.Desempenho: IrParaRelatoriosHub("desempenho"); break;
            case ItemMenu.RelatorioProdutos: IrParaRelatoriosHub("produtos"); break;
            case ItemMenu.Planilhas: IrParaRelatoriosHub("planilhas"); break;
            case ItemMenu.Gaveta: IrParaRelatoriosHub("gaveta"); break;
            case ItemMenu.EstoqueDaLoja: IrParaEstoqueGestao(); break;
            case ItemMenu.Funcionarios: IrParaFuncionarios(); break;
            case ItemMenu.Atividades: IrParaAtividades(); break;
            case ItemMenu.DocumentosCelular: IrParaDocumentosCelular(); break;
            case ItemMenu.Comprovantes: IrParaComprovantes(); break;
            case ItemMenu.Carteira: IrParaCarteira(); break;
            case ItemMenu.Configuracoes: IrParaConfiguracoes(); break;
            case ItemMenu.CatalogoOnline: IrParaCatalogoOnline(); break;
            case ItemMenu.Compras: IrParaCompras(); break;
            case ItemMenu.Fornecedores: IrParaFornecedores(); break;
            case ItemMenu.CalculadoraPrecos: IrParaCalculadoraPrecos(); break;
            case ItemMenu.GestaoEmpresa: IrParaGestaoEmpresa(); break;
            case ItemMenu.Agenda: IrParaAgenda(); break;
            default: IrParaSecretaria(); break;
        }
    }

    /// <summary>Ganchos opcionais para testes (sem abrir processo real nem caixa de diálogo).</summary>
    public Func<string?>? LocalizarAppCatalogo { get; set; }
    public Action<string>? IniciarProcesso { get; set; }
    public Action<string, string>? AvisarUsuario { get; set; }

    /// <summary>Procura o executável do Nexus Catálogo (NexusLojaOnline.exe) nas pastas padrão de instalação.</summary>
    public static string? LocalizarNexusCatalogo(string? pastaBase = null, string? localAppData = null)
    {
        const string exe = "NexusLojaOnline.exe";
        var baseDir = pastaBase ?? AppContext.BaseDirectory;
        var local = localAppData ?? NexusLS.Core.Data.PastasDoUsuario.LocalAppData;
        var pastas = new[]
        {
            baseDir,
            Path.Combine(local, "Programs", "Nexus"),
            Path.Combine(local, "Programs", "NexusLS"),
            Path.Combine(local, "NexusLS"),
            @"C:\NexusLS\publicar"
        };
        return pastas
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => Path.Combine(p, exe))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Abre o aplicativo separado Nexus Catálogo; se não estiver instalado, orienta abrir o Nexus Hub.</summary>
    [RelayCommand]
    private void AbrirNexusCatalogo()
    {
        if (!Permitido(ItemMenu.Configuracoes)) return;

        var avisar = AvisarUsuario ?? ((titulo, msg) => CaixaDeMensagem.Mostrar(msg, titulo, MessageBoxButton.OK, MessageBoxImage.Information));
        var exe = (LocalizarAppCatalogo ?? (() => LocalizarNexusCatalogo()))();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            avisar(
                "Nexus Catálogo",
                "O aplicativo Nexus Catálogo ainda não está instalado neste computador.\n\nAbra o Nexus Hub e clique em \"INSTALAR CATÁLOGO\" no cartão Nexus Catálogo.");
            return;
        }

        try
        {
            if (IniciarProcesso is not null)
            {
                IniciarProcesso(exe);
            }
            else
            {
                Process.Start(new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(exe)!
                });
            }
        }
        catch (Exception ex)
        {
            RegistroDeLog.Falha("abrir o Nexus Catálogo pela Gestão", ex);
            avisar("Nexus Catálogo", "Não foi possível abrir o Nexus Catálogo:\n" + ex.Message);
        }
    }

    [RelayCommand]
    private void IrParaEstoqueGestao() => Abrir(
        new EstoqueLojaViewModel(_servicos.Produtos, _servicos.Estoque, _servicos.Fotos, _servicos.Configuracao,
            ajustesCatalogo: new NexusLS.Core.Vitrine.AjustesProdutoStore(NexusLS.Core.Vitrine.AjustesProdutoStore.CaminhoPadrao()), trocas: _servicos.Trocas, vendas: _servicos.Vendas),
        ItemMenu.EstoqueDaLoja);

    [RelayCommand] private void IrParaCompras() => Abrir(new ComprasViewModel(_servicos.Compras, _servicos.Produtos, _servicos.Fornecedores), ItemMenu.Compras);
    [RelayCommand] private void IrParaFornecedores() => Abrir(new FornecedoresViewModel(_servicos.Fornecedores, _servicos.Compras), ItemMenu.Fornecedores);
    [RelayCommand] private void IrParaCalculadoraPrecos() => Abrir(new CalculadoraPrecosViewModel(_servicos.Produtos,
        new NexusLS.Core.Services.ParametrosCalculadoraStore(NexusLS.Core.Services.ParametrosCalculadoraStore.CaminhoPadrao())), ItemMenu.CalculadoraPrecos);
    [RelayCommand] private void IrParaRelatorioFinanceiro() => Abrir(new RelatorioFinanceiroViewModel(_servicos.RelatorioFinanceiro), ItemMenu.RelatorioFinanceiro);
    [RelayCommand] private void IrParaRelatorioProdutos() => Abrir(new RelatorioProdutosViewModel(_servicos.RelatorioProdutos), ItemMenu.RelatorioProdutos);
    [RelayCommand] private void IrParaEntradasESaidas() => Abrir(CriarEntradasESaidas(), ItemMenu.EntradasESaidas);
    [RelayCommand] private void IrParaGaveta()
    {
        var gaveta = new GavetaViewModel(_servicos.Gaveta);
        gaveta.EnviarPorWhatsApp = async arquivo =>
        {
            var nomeLoja = (await _servicos.Configuracao.ObterAsync()).NomeLoja;
            NexusLS.App.Views.WhatsAppWindow.Abrir(null, null, NexusLS.Core.Comunicacao.RegrasWhatsApp.MensagemDocumento(arquivo.Nome, nomeLoja), arquivo.Caminho);
        };
        Abrir(gaveta, ItemMenu.Gaveta);
    }

    /// <summary>Abre a janela do WhatsApp (ofertas do catálogo, comprovantes e documentos).</summary>
    [RelayCommand] private void AbrirWhatsApp() => NexusLS.App.Views.WhatsAppWindow.Abrir(null);

    [RelayCommand]
    private void IrParaGestaoEmpresa()
    {
        var lojas = new LojasViewModel(_servicos.RelatorioFinanceiro, () => _servicos.Seguranca.Carregar());
        lojas.UsarNuvem(_servicos.NuvemLoja, _servicos.Produtos);
        Abrir(new GestaoEmpresaViewModel(lojas, Sessao.Pode(Permissao.Financeiro) ? CriarEntradasESaidas() : null), ItemMenu.GestaoEmpresa);
    }

    private EntradasESaidasViewModel CriarEntradasESaidas() => new(_servicos.LancamentosEmpresa, _servicos.AnexosEmpresa);
    [RelayCommand] private void IrParaAgenda() => Abrir(new AgendaViewModel(_servicos.Agenda, null, _servicos.AgendaNoGoogle), ItemMenu.Agenda);
    [RelayCommand]
    private void IrParaSecretaria()
    {
        var secretaria = new SecretariaViewModel(_servicos.Secretaria, _servicos.Financeiro,
            async () => (await _servicos.Posicao.CalcularAsync(DateTime.Today, DateTime.Today)).SaldoDisponivelCentavos,
            async () => (await _servicos.Configuracao.ObterAsync()).NomeLoja,
            Sessao.Pode(Permissao.Financeiro), Sessao.Pode(Permissao.Clientes))
        {
            VerEstoque = Sessao.Pode(Permissao.Estoque),
            VerCompras = Sessao.Pode(Permissao.Compras),
            VerConfiguracoes = Sessao.Pode(Permissao.Configuracoes),
            IrParaTela = Ir,
            AbrirWhatsApp = (telefone, mensagem) => NexusLS.App.Views.WhatsAppWindow.Abrir(null, telefone, mensagem)
        };
        Abrir(secretaria, ItemMenu.Secretaria);
    }

    [RelayCommand]
    private void IrParaPlanilhas() => Abrir(new PlanilhasViewModel(_servicos.Planilhas, Sessao.Pode(Permissao.Estoque),
        Sessao.Pode(Permissao.Relatorios), Sessao.Pode(Permissao.Financeiro), Sessao.Pode(Permissao.Clientes)), ItemMenu.Planilhas);

    [RelayCommand] private void IrParaClientes() => IrParaClientesHub("cadastro");

    /// <summary>Leva o cliente para o PDV do balcão no modo cliente (a tela principal liga; nulo quando a Gestão roda sozinha).</summary>
    public static Func<Cliente, Task>? VenderParaCliente { get; set; }

    /// <summary>Fecha a janela da Gestão (a janela liga).</summary>
    public Action? FecharJanela { get; set; }

    private void IrParaClientesHub(string abaInicial)
    {
        var clientes = new ClientesViewModel(_servicos.Clientes, _servicos.TitulosPrazo)
        {
            ImprimirTexto = texto => _servicos.Cupons.ImprimirTextoAsync(texto),
            EditarCompra = vendaId => NexusLS.App.Views.EditarCompraWindow.Abrir(System.Windows.Application.Current.MainWindow, _servicos, vendaId)
        };
        if (VenderParaCliente is { } vender)
            clientes.VenderPara = cliente => { FecharJanela?.Invoke(); _ = vender(cliente); };
        _ = CarregarNomeLojaAsync(clientes);
        Abrir(new ClientesTelaViewModel(clientes, () => new MensagensClientesViewModel(
            _servicos.MensagensClientes,
            _servicos.ModelosMensagens,
            _servicos.Seguranca,
            async () => (await _servicos.Configuracao.ObterAsync()).NomeLoja)
        {
            AbrirWhatsApp = (telefone, texto) => NexusLS.App.Views.WhatsAppWindow.Abrir(null, telefone, texto)
        }, abaInicial), ItemMenu.Clientes);
    }

    [RelayCommand] private void IrParaMensagensClientes() => IrParaClientesHub("mensagens");

    private async Task CarregarNomeLojaAsync(ClientesViewModel clientes)
    {
        try
        {
            var loja = await _servicos.Configuracao.ObterAsync();
            clientes.NomeLoja = loja.NomeLoja;
            clientes.CidadePadrao = (loja.CidadeUf ?? "").Split(" - ")[0].Trim();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* sem o nome, a mensagem usa "nossa loja" */ RegistroDeLog.Falha("ler o nome da loja (clientes)", ex); }
    }

    [RelayCommand] private void IrParaFinanceiro() => IrParaFinanceiroHub("lancamentos");

    private void IrParaFinanceiroHub(string abaInicial)
    {
        var abas = new List<AbaDoHub>
        {
            new("lancamentos", "Contas a pagar e receber", () => new FinanceiroViewModel(_servicos.Financeiro, null, _servicos.CategoriasFinanceiras)),
            new("contas", "Contas, cartões e saldos", () => new ContasESaldosViewModel(_servicos.Posicao, _servicos.ContasFinanceiras, _servicos.Cartoes, _servicos.Cheques, chequesEmitidos: _servicos.ChequesEmitidos)),
            new("entradas", "Entradas e saídas", () => CriarEntradasESaidas()),
            new("relatorio", "Relatório financeiro", () => new RelatorioFinanceiroViewModel(_servicos.RelatorioFinanceiro))
        };
        Abrir(new GestaoHubViewModel("Financeiro", "Contas a pagar e receber, saldos, entradas e saídas avulsas e o relatório do mês.", abas, abaInicial), ItemMenu.Financeiro);
    }

    [RelayCommand] private void IrParaContasESaldos() => IrParaFinanceiroHub("contas");

    [RelayCommand] private void IrParaRelatorios() => IrParaRelatoriosHub("vendas");

    private void IrParaRelatoriosHub(string abaInicial)
    {
        var abas = new List<AbaDoHub>();
        if (Sessao.Pode(Permissao.Relatorios))
        {
            abas.Add(new("vendas", "Vendas e DRE", () => new RelatoriosViewModel(_servicos.Relatorios, null, _servicos.Demonstrativo)));
            abas.Add(new("desempenho", "Desempenho de vendas", () => new DesempenhoVendasViewModel(_servicos.Desempenho, resumo: _servicos.ResumoVendas)));
            abas.Add(new("produtos", "Produtos (ABC e parados)", () => new RelatorioProdutosViewModel(_servicos.RelatorioProdutos)));
        }
        if (Permitido(ItemMenu.Planilhas))
        {
            abas.Add(new("planilhas", "Planilhas", () => new PlanilhasViewModel(_servicos.Planilhas, Sessao.Pode(Permissao.Estoque),
                Sessao.Pode(Permissao.Relatorios), Sessao.Pode(Permissao.Financeiro), Sessao.Pode(Permissao.Clientes))));
        }
        if (Sessao.Pode(Permissao.Relatorios))
        {
            abas.Add(new("gaveta", "Gaveta de PDFs", () =>
            {
                var gaveta = new GavetaViewModel(_servicos.Gaveta);
                gaveta.EnviarPorWhatsApp = async arquivo =>
                {
                    var nomeLoja = (await _servicos.Configuracao.ObterAsync()).NomeLoja;
                    NexusLS.App.Views.WhatsAppWindow.Abrir(null, null, NexusLS.Core.Comunicacao.RegrasWhatsApp.MensagemDocumento(arquivo.Nome, nomeLoja), arquivo.Caminho);
                };
                return gaveta;
            }));
        }
        Abrir(new GestaoHubViewModel("Relatórios e documentos", "Desempenho de vendas, lucro (DRE), análise de produtos, planilhas e PDFs.", abas, abaInicial), ItemMenu.Relatorios);
    }
    [RelayCommand] private void IrParaFuncionarios()
    {
        var vm = new FuncionariosViewModel(_servicos.Funcionarios, () =>
        {
            var hoje = DateTime.Today;
            return _servicos.Comissoes.VendidoPorVendedorAsync(new DateTime(hoje.Year, hoje.Month, 1), hoje);
        });
        vm.UsarExtras(_servicos.FuncionarioExtras);
        Abrir(vm, ItemMenu.Funcionarios);
    }
    [RelayCommand] private void IrParaCarteira() => Abrir(new CarteiraViewModel(_servicos.Carteira, _servicos.Funcionarios), ItemMenu.Carteira);
    [RelayCommand] private void IrParaComprovantes() => Abrir(new ComprovantesViewModel(_servicos.Comprovantes), ItemMenu.Comprovantes);
    [RelayCommand] private void IrParaDocumentosCelular() => Abrir(new DocumentosCelularViewModel(new NexusLS.Core.Documentos.ArmazemDocumentosCelular()), ItemMenu.DocumentosCelular);

    [RelayCommand] private void IrParaAtividades() => Abrir(new AtividadesViewModel(_servicos.Atividades), ItemMenu.Atividades);

    [RelayCommand]
    private void IrParaCatalogoOnline()
    {
        var erp = new ImportacaoErpViewModel(_servicos.ErpConfig, _servicos.ContaErp, _servicos.CriarImportadorErp)
        {
            PedirLogin = () => Views.LoginFirebaseWindow.PedirErp(_servicos.ContaErp, System.Windows.Application.Current?.MainWindow),
            FabricaBanco = _servicos.FabricaBanco,
            EscolherArquivoLife = () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "Escolha o arquivo exportado pelo Life", Filter = "Exportação do Life (*.json)|*.json|Todos os arquivos|*.*" };
                return d.ShowDialog() == true ? d.FileName : null;
            }
        };
        Abrir(new CatalogoOnlineViewModel(_servicos.Firebase, _servicos.Sincronizador, _servicos.SincronizacaoRepo, _servicos.DestinoCatalogo, _servicos.Configuracao, _servicos.Operacional, erp, _servicos.Fotos), ItemMenu.CatalogoOnline);
    }

    [RelayCommand]
    private void IrParaConfiguracoes()
    {
        // As Configurações abrem em janela própria (uma só; se já estiver aberta, só vem para a frente).
        if (!Permitido(ItemMenu.Configuracoes)) return;
        var dono = System.Windows.Application.Current?.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive);
        Views.ConfiguracoesWindow.Abrir(_servicos, dono, Zoom, z => { Zoom = z; _aoMudarZoom(z); }, _licencaTexto, SouAdministrador);
    }

    /// <summary>Apagar dados é só do administrador. Com o login desligado (ninguém cadastrado) vale como administrador.</summary>
    private static bool SouAdministrador() =>
        !Sessao.LoginAtivo || Sessao.Atual?.Perfil == PerfilFuncionario.Administrador;

    private void Abrir(object tela, ItemMenu item)
    {
        if (!Permitido(item)) return; // defesa extra: o menu já esconde o que não é permitido
        TelaAtual = tela;
        ItemAtivo = item;
    }
}
