using NexusLS.Core.Services;

namespace NexusLS.Core.Models;

/// <summary>O que o funcionário pode abrir ou fazer. Os valores ficam gravados no banco: nunca reaproveitar nem mudar um número.</summary>
[Flags]
public enum Permissao
{
    Nenhuma = 0,
    Vender = 1,            // PDV
    Caixa = 2,             // Caixa, Fechamento (abrir, sangria, fechar)
    CancelarVendas = 4,    // cancelar uma venda já feita
    Estoque = 8,           // Estoque da loja, etiquetas, importar CSV
    Compras = 16,          // Compras e Fornecedores
    Clientes = 32,         // Clientes e dívidas a prazo
    Financeiro = 64,       // contas a pagar e a receber
    Relatorios = 128,      // Relatórios e Mais vendidos (mostram custo e lucro)
    Configuracoes = 256,   // dados da loja, impressora, backup, catálogo online
    Funcionarios = 512     // cadastrar funcionários e mudar permissões
}

/// <summary>Os números ficam gravados no banco: nunca reaproveitar nem mudar um número.</summary>
public enum PerfilFuncionario
{
    Administrador = 1,
    Gerente = 2,
    OperadorDeCaixa = 3,
    Vendedor = 4,
    Personalizado = 5
}

public static class Permissoes
{
    public const Permissao Todas =
        Permissao.Vender | Permissao.Caixa | Permissao.CancelarVendas | Permissao.Estoque | Permissao.Compras |
        Permissao.Clientes | Permissao.Financeiro | Permissao.Relatorios | Permissao.Configuracoes | Permissao.Funcionarios;

    /// <summary>Quem tem alguma destas pode entrar na janela de Gestão (relatórios, financeiro, configurações, funcionários e, desde que Compras, Fornecedores e a Calculadora de preços passaram para lá, compras e estoque).</summary>
    public const Permissao Gestao = Permissao.Relatorios | Permissao.Financeiro | Permissao.Configuracoes | Permissao.Funcionarios | Permissao.Compras | Permissao.Estoque;

    /// <summary>O que cada perfil pronto pode. "Personalizado" usa as permissões marcadas à mão.</summary>
    public static Permissao DoPerfil(PerfilFuncionario perfil) => perfil switch
    {
        PerfilFuncionario.Administrador => Todas,
        PerfilFuncionario.Gerente => Todas & ~(Permissao.Configuracoes | Permissao.Funcionarios),
        PerfilFuncionario.OperadorDeCaixa => Permissao.Vender | Permissao.Caixa | Permissao.Clientes,
        PerfilFuncionario.Vendedor => Permissao.Vender | Permissao.Clientes,
        _ => Permissao.Nenhuma
    };

    public static string Nome(PerfilFuncionario perfil) => perfil switch
    {
        PerfilFuncionario.Administrador => "Administrador",
        PerfilFuncionario.Gerente => "Gerente",
        PerfilFuncionario.OperadorDeCaixa => "Operador de caixa",
        PerfilFuncionario.Vendedor => "Vendedor",
        _ => "Personalizado"
    };

    public static string Nome(Permissao p) => p switch
    {
        Permissao.Vender => "Vender (PDV)",
        Permissao.Caixa => "Caixa e fechamento",
        Permissao.CancelarVendas => "Cancelar vendas",
        Permissao.Estoque => "Estoque e etiquetas",
        Permissao.Compras => "Compras e fornecedores",
        Permissao.Clientes => "Clientes e dívidas",
        Permissao.Financeiro => "Financeiro",
        Permissao.Relatorios => "Relatórios",
        Permissao.Configuracoes => "Configurações e backup",
        Permissao.Funcionarios => "Funcionários",
        _ => ""
    };

    public static readonly IReadOnlyList<Permissao> Lista = new[]
    {
        Permissao.Vender, Permissao.Caixa, Permissao.CancelarVendas, Permissao.Estoque, Permissao.Compras,
        Permissao.Clientes, Permissao.Financeiro, Permissao.Relatorios, Permissao.Configuracoes, Permissao.Funcionarios
    };
}

public class Funcionario
{
    public int Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Cargo { get; set; }
    public string? Telefone { get; set; }
    public PerfilFuncionario Perfil { get; set; }

    /// <summary>Só vale para o perfil Personalizado; nos outros vem do perfil.</summary>
    public Permissao PermissoesPersonalizadas { get; set; }

    /// <summary>Senha numérica (PIN) guardada só como hash com sal. Nunca o PIN em si.</summary>
    public string PinHash { get; set; } = string.Empty;

    /// <summary>Código de recuperação do administrador (hash). Nulo nos demais.</summary>
    public string? RecuperacaoHash { get; set; }

    public bool Ativo { get; set; } = true;
    public DateTime DataCadastro { get; set; }

    // ----- Ficha pessoal (tudo opcional; não tem efeito no login nem nas permissões) -----
    public string? Cpf { get; set; }
    public string? Rg { get; set; }
    public DateTime? DataNascimento { get; set; }
    public string? Email { get; set; }
    public string? Cep { get; set; }
    public string? Endereco { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
    public DateTime? DataAdmissao { get; set; }

    /// <summary>Salário combinado, em centavos. Só informação da ficha: nada no Nexus calcula folha.</summary>
    public long? SalarioCentavos { get; set; }
    public string? ContatoEmergenciaNome { get; set; }
    public string? ContatoEmergenciaTelefone { get; set; }
    public string? Observacao { get; set; }

    /// <summary>Foto já reduzida (JPEG). Fica no banco, então entra no backup.</summary>
    public byte[]? Foto { get; set; }

    /// <summary>Tela em que o Nexus abre depois do PIN: inicio, pdv, caixa, estoque, fabrica ou etiquetas. Nulo = início.</summary>
    public string? EntradaPadrao { get; set; }

    /// <summary>Última vez que entrou no sistema.</summary>
    public DateTime? UltimoAcesso { get; set; }

    public string CpfFormatado => ValidadorDocumento.Formatar(Cpf);

    public Permissao PermissoesEfetivas => Perfil == PerfilFuncionario.Personalizado ? PermissoesPersonalizadas : Permissoes.DoPerfil(Perfil);

    public string PerfilTexto => Permissoes.Nome(Perfil);

    public bool Pode(Permissao p) => (PermissoesEfetivas & p) == p;

    /// <summary>Verdadeiro se tiver pelo menos uma das permissões pedidas.</summary>
    public bool PodeAlguma(Permissao p) => (PermissoesEfetivas & p) != 0;
}
