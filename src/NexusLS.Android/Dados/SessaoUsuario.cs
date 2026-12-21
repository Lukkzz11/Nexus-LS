namespace NexusLS.Android.Dados;

/// <summary>
/// Mesmas flags de permissão do Nexus do PC (NexusLS.Core.Models.Permissao).
/// Os números nunca mudam. O app monta abas e telas lendo estas permissões do Firebase.
/// </summary>
[Flags]
public enum PermissaoApp
{
    Nenhuma = 0,
    Vender = 1,
    Caixa = 2,
    CancelarVendas = 4,
    Estoque = 8,
    Compras = 16,
    Clientes = 32,
    Financeiro = 64,
    Relatorios = 128,
    Configuracoes = 256,
    Funcionarios = 512,
    Producao = 1024
}

/// <summary>5 perfis finais do Nexus Mobile (sem perfil Vendedor).</summary>
public enum PerfilApp
{
    Administrador = 1,
    Gerente = 2,
    OperadorDeCaixa = 3,
    FuncionarioFabrica = 4,
    Cliente = 5,
    Personalizado = 6
}

public sealed record FuncionarioMobile(
    string Id,
    string Nome,
    string Celular,
    string Email,
    string Cpf,
    PerfilApp Perfil,
    PermissaoApp Permissoes,
    bool Suspenso = false,
    string? UidAuth = null);

public sealed record OrdemProducaoMobile(
    string Id,
    string Codigo,
    string ProdutoNome,
    int Quantidade,
    int EtapaIndex, // 0=Corte, 1=Costura, 2=Acabamento, 3=Pronta
    string Responsavel,
    bool Transferida = false);

public sealed record ReservaClienteMobile(
    string Id,
    string ClienteNome,
    string ClienteTelefone,
    string ProdutoNome,
    string Tamanho,
    decimal Preco,
    DateTime DataHora,
    string Status = "pendente");

public static class PermissoesAppHelper
{
    public const PermissaoApp Todas =
        PermissaoApp.Vender | PermissaoApp.Caixa | PermissaoApp.CancelarVendas | PermissaoApp.Estoque |
        PermissaoApp.Compras | PermissaoApp.Clientes | PermissaoApp.Financeiro | PermissaoApp.Relatorios |
        PermissaoApp.Configuracoes | PermissaoApp.Funcionarios | PermissaoApp.Producao;

    public static PermissaoApp PadraoDoPerfil(PerfilApp perfil) => perfil switch
    {
        PerfilApp.Administrador => Todas,
        PerfilApp.Gerente => Todas & ~(PermissaoApp.Configuracoes | PermissaoApp.Funcionarios),
        PerfilApp.OperadorDeCaixa => PermissaoApp.Vender | PermissaoApp.Caixa | PermissaoApp.Clientes,
        PerfilApp.FuncionarioFabrica => PermissaoApp.Estoque | PermissaoApp.Producao,
        PerfilApp.Cliente => PermissaoApp.Nenhuma,
        _ => PermissaoApp.Nenhuma
    };

    public static string NomePerfil(PerfilApp perfil) => perfil switch
    {
        PerfilApp.Administrador => "Administrador",
        PerfilApp.Gerente => "Gerente",
        PerfilApp.OperadorDeCaixa => "Operador de caixa",
        PerfilApp.FuncionarioFabrica => "Funcionário da fábrica",
        PerfilApp.Cliente => "Cliente",
        PerfilApp.Personalizado => "Personalizado",
        _ => "Usuário"
    };

    public static readonly (PermissaoApp Flag, string Nome, string Descricao)[] ListaPermissoes =
    [
        (PermissaoApp.Vender, "Vender", "Fazer vendas no PDV do celular"),
        (PermissaoApp.Caixa, "Caixa", "Abrir, sangria, suprimento e fechar o caixa"),
        (PermissaoApp.CancelarVendas, "Cancelar vendas", "Cancelar uma venda já registrada"),
        (PermissaoApp.Estoque, "Estoque", "Consultar estoque, contagem e imprimir etiquetas"),
        (PermissaoApp.Compras, "Compras", "Ver compras e fornecedores"),
        (PermissaoApp.Clientes, "Clientes", "Ver ficha de clientes, limite e cadastrar cliente"),
        (PermissaoApp.Financeiro, "Financeiro", "Ver dinheiro, contas a pagar e a receber"),
        (PermissaoApp.Relatorios, "Relatórios", "Ver faturamento, meta do mês, custo e lucro"),
        (PermissaoApp.Configuracoes, "Configurações", "Mudar Pix, dados da loja e ajustes do sistema"),
        (PermissaoApp.Funcionarios, "Funcionários", "Cadastrar equipe, ajustar permissões e suspender acesso")
    ];
}

/// <summary>Sessão do usuário logado no celular (sem seletor manual: sempre vinda do cadastro no Firebase).</summary>
public static class SessaoUsuario
{
    private const string ChaveFoto = "perfil.foto_caminho";
    private const string ChaveUltima = "sessao.ultima";

    /// <summary>Último acesso conferido no Firebase (para abrir sem internet com o MESMO perfil, nunca com mais).</summary>
    public sealed record SessaoSalva(string Email, int Perfil, int Permissoes, string Nome, string? FuncionarioId, bool Dono, string? ClienteId, string? ClienteTelefone);

    public static SessaoSalva? LerSalva()
    {
        try
        {
            var json = Preferences.Default.Get(ChaveUltima, (string?)null);
            return string.IsNullOrWhiteSpace(json) ? null : System.Text.Json.JsonSerializer.Deserialize<SessaoSalva>(json);
        }
        catch { return null; }
    }

    private static void Persistir(bool dono)
    {
        try
        {
            var s = new SessaoSalva(Email, (int)PerfilReal, (int)PermissoesReais, Nome, FuncionarioId, dono, ClienteLogado?.Id, ClienteLogado?.Telefone);
            Preferences.Default.Set(ChaveUltima, System.Text.Json.JsonSerializer.Serialize(s));
        }
        catch { /* sem disco: só não guarda o último acesso */ }
    }

    /// <summary>Volta o último acesso conferido deste e-mail (sem internet). Devolve falso se não houver.</summary>
    public static bool RestaurarSalva(string? email)
    {
        var s = LerSalva();
        if (s is null || string.IsNullOrWhiteSpace(email) || !s.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (s.Dono) { AplicarDonoPadrao(s.Email); return true; }
        var perfil = Enum.IsDefined(typeof(PerfilApp), s.Perfil) ? (PerfilApp)s.Perfil : PerfilApp.Personalizado;
        if (perfil == PerfilApp.Cliente)
        {
            var cli = DadosLocais.Clientes.FirstOrDefault(c => c.Id == s.ClienteId)
                ?? new ClienteMobile(s.ClienteId ?? "", s.Nome, s.ClienteTelefone ?? "", "", false, 0m, 0m);
            AplicarCliente(cli, s.Email);
            return true;
        }
        AplicarFuncionario(new FuncionarioMobile(s.FuncionarioId ?? "", s.Nome, "", s.Email, "", perfil, (PermissaoApp)s.Permissoes));
        return true;
    }

    /// <summary>Não deu para conferir quem é (ou não está no cadastro): entra sem permissão nenhuma.</summary>
    public static void AplicarSemAcesso(string email)
    {
        FuncionarioId = null;
        ClienteLogado = null;
        Email = email;
        EmModoPrevia = false;
        PerfilReal = PerfilApp.Personalizado;
        PermissoesReais = PermissaoApp.Nenhuma;
        Perfil = PerfilApp.Personalizado;
        Permissoes = PermissaoApp.Nenhuma;
        Suspenso = false;
        SessaoAlterada?.Invoke();
    }

    public static string Nome { get; private set; } = "Lucas";
    public static string Email { get; private set; } = "";
    public static string? FuncionarioId { get; private set; }
    public static ClienteMobile? ClienteLogado { get; private set; }
    public static PerfilApp Perfil { get; private set; } = PerfilApp.Administrador;
    public static PermissaoApp Permissoes { get; private set; } = PermissoesAppHelper.Todas;
    public static bool Suspenso { get; private set; }

    public static PerfilApp PerfilReal { get; private set; } = PerfilApp.Administrador;
    public static PermissaoApp PermissoesReais { get; private set; } = PermissoesAppHelper.Todas;
    public static bool EmModoPrevia { get; private set; }
    public static bool EhAdminReal => PerfilReal == PerfilApp.Administrador || PermissoesReais.HasFlag(PermissaoApp.Funcionarios);

    public static void IniciarPreviaPerfil(PerfilApp perfilAlvo)
    {
        if (!EhAdminReal) return;
        if (perfilAlvo == PerfilReal)
        {
            EncerrarPreviaPerfil();
            return;
        }
        EmModoPrevia = true;
        Perfil = perfilAlvo;
        Permissoes = PermissoesAppHelper.PadraoDoPerfil(perfilAlvo);
        if (perfilAlvo == PerfilApp.Cliente && ClienteLogado is null)
            ClienteLogado = DadosLocais.Clientes.FirstOrDefault() ?? new ClienteMobile("previa", "Cliente Prévia", "(81) 99999-0000", "", false, 1500m, 420m);
        SessaoAlterada?.Invoke();
    }

    public static void EncerrarPreviaPerfil()
    {
        if (!EmModoPrevia) return;
        EmModoPrevia = false;
        Perfil = PerfilReal;
        Permissoes = PermissoesReais;
        SessaoAlterada?.Invoke();
    }

    public static string? FotoCaminho
    {
        get => Preferences.Default.Get(ChaveFoto, (string?)null);
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Preferences.Default.Remove(ChaveFoto);
            else Preferences.Default.Set(ChaveFoto, value);
            FotoAlterada?.Invoke();
        }
    }

    public static event Action? SessaoAlterada;
    public static event Action? FotoAlterada;

    public static bool Tem(PermissaoApp p) => Perfil != PerfilApp.Cliente && (Permissoes & p) == p;

    public static bool EhCliente => Perfil == PerfilApp.Cliente;

    public static bool EhAdmin => Perfil == PerfilApp.Administrador || Tem(PermissaoApp.Funcionarios);

    public static void AplicarFuncionario(FuncionarioMobile func)
    {
        FuncionarioId = func.Id;
        ClienteLogado = null;
        Nome = string.IsNullOrWhiteSpace(func.Nome) ? "Operador" : func.Nome;
        Email = func.Email;
        PerfilReal = func.Perfil;
        PermissoesReais = func.Permissoes;
        if (!EmModoPrevia)
        {
            Perfil = func.Perfil;
            Permissoes = func.Permissoes;
        }
        Suspenso = func.Suspenso;
        AjustesApp.Operador = Nome;
        Persistir(dono: false);
        SessaoAlterada?.Invoke();
    }

    public static void AplicarCliente(ClienteMobile cli, string emailOuTel)
    {
        FuncionarioId = null;
        ClienteLogado = cli;
        Nome = cli.Nome;
        Email = emailOuTel;
        EmModoPrevia = false;
        PerfilReal = PerfilApp.Cliente;
        PermissoesReais = PermissaoApp.Nenhuma;
        Perfil = PerfilApp.Cliente;
        Permissoes = PermissaoApp.Nenhuma;
        Suspenso = false;
        Persistir(dono: false);
        SessaoAlterada?.Invoke();
    }

    public static void AplicarDonoPadrao(string email)
    {
        FuncionarioId = null;
        ClienteLogado = null;
        Nome = string.IsNullOrWhiteSpace(AjustesApp.Operador) || AjustesApp.Operador == "Celular" ? "Lucas" : AjustesApp.Operador;
        Email = email;
        PerfilReal = PerfilApp.Administrador;
        PermissoesReais = PermissoesAppHelper.Todas;
        if (!EmModoPrevia)
        {
            Perfil = PerfilApp.Administrador;
            Permissoes = PermissoesAppHelper.Todas;
        }
        Suspenso = false;
        Persistir(dono: true);
        SessaoAlterada?.Invoke();
    }

    public static void Limpar()
    {
        FuncionarioId = null;
        ClienteLogado = null;
        Email = "";
        EmModoPrevia = false;
        PerfilReal = PerfilApp.Administrador;
        PermissoesReais = PermissoesAppHelper.Todas;
        Perfil = PerfilApp.Administrador;
        Permissoes = PermissoesAppHelper.Todas;
        Suspenso = false;
        Preferences.Default.Remove(ChaveUltima);
        SessaoAlterada?.Invoke();
    }
}
