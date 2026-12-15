using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Models;
using NexusLS.Core.Seguranca;

namespace NexusLS.Core.Services;

/// <summary>A ficha pessoal do funcionário. Tudo opcional. Em <see cref="DadosFuncionario"/>, nulo = não mexer na ficha.</summary>
public record FichaFuncionario(
    string? Cpf = null, string? Rg = null, DateTime? DataNascimento = null, string? Email = null,
    string? Cep = null, string? Endereco = null, string? Numero = null, string? Complemento = null,
    string? Bairro = null, string? Cidade = null, string? Estado = null,
    DateTime? DataAdmissao = null, long? SalarioCentavos = null,
    string? ContatoEmergenciaNome = null, string? ContatoEmergenciaTelefone = null,
    string? Observacao = null, byte[]? Foto = null);

public record DadosFuncionario(
    string Nome,
    PerfilFuncionario Perfil,
    Permissao PermissoesPersonalizadas = Permissao.Nenhuma,
    string? Cargo = null,
    string? Telefone = null,
    FichaFuncionario? Ficha = null,
    string? Entrada = null);

/// <summary>Quem está usando o programa agora. Os serviços gravam o nome nas vendas, no caixa e nos cancelamentos.</summary>
public static class OperadorAtual
{
    public static string? Nome { get; set; }
}

/// <summary>
/// Funcionários, PIN e permissões. O PIN (4 a 8 números) nunca é guardado: só o hash PBKDF2 com sal. Depois de 5 erros
/// seguidos o funcionário fica 30 segundos sem poder tentar. O sistema nunca fica sem administrador ativo, e o primeiro
/// administrador recebe um código de recuperação (mostrado uma única vez) para redefinir o PIN se esquecer.
/// </summary>
public class FuncionarioService
{
    public const int MaxTentativas = TentativasLoginStore.MaxFalhas;
    public static readonly TimeSpan TempoDeBloqueio = TentativasLoginStore.TempoDeBloqueio;

    /// <summary>Iterações do formato novo. O formato antigo (sem versão) usava 100.000.</summary>
    private const int IteracoesAtuais = 600_000;
    private const int IteracoesLegado = 100_000;

    /// <summary>Trava contra um hash adulterado pedir iterações absurdas e travar a máquina.</summary>
    private const int MaxIteracoesAceitas = 10_000_000;

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;
    private readonly ITentativasLoginStore _tentativas;

    /// <param name="tentativas">
    /// Onde o bloqueio de PIN é guardado. Sem informar, usa o arquivo padrão em
    /// %LOCALAPPDATA%\NexusLS\seguranca\tentativas.json (sobrevive a reiniciar o programa).
    /// </param>
    public FuncionarioService(
        IDbContextFactory<PdvDbContext> fabrica,
        Func<DateTime>? agora = null,
        ITentativasLoginStore? tentativas = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
        _tentativas = tentativas ?? new TentativasLoginStore();
    }

    /// <summary>Anota na trilha que um gerente autorizou algo que o balcão não podia fazer sozinho (quem pediu fica como operador).</summary>
    public async Task RegistrarAutorizacaoAsync(Funcionario gerente, string motivo)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        AtividadeService.Registrar(db, TipoAtividade.AutorizacaoGerente, $"{gerente.Nome} autorizou: {motivo}", agora: _agora());
        await db.SaveChangesAsync();
    }

    /// <summary>Se existe algum funcionário cadastrado, o programa pede o PIN ao abrir. Sem nenhum, abre direto (como sempre foi).</summary>
    public async Task<bool> ExigeLoginAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Funcionarios.AnyAsync();
    }

    /// <summary>Cria o primeiro administrador (só quando não há ninguém cadastrado). Devolve também o código de recuperação.</summary>
    public async Task<(Funcionario Funcionario, string CodigoRecuperacao)> CriarPrimeiroAdministradorAsync(string nome, string pin)
    {
        ValidarNome(nome);
        ValidarPin(pin);
        await using var db = await _fabrica.CreateDbContextAsync();
        if (await db.Funcionarios.AnyAsync())
            throw new RegraDeNegocioException("Já existem funcionários cadastrados.");

        var codigo = NovoCodigoDeRecuperacao();
        var f = new Funcionario
        {
            Nome = nome.Trim(),
            Perfil = PerfilFuncionario.Administrador,
            PinHash = Hash(pin),
            RecuperacaoHash = Hash(NormalizarCodigo(codigo)),
            Ativo = true,
            DataCadastro = _agora()
        };
        db.Funcionarios.Add(f);
        await db.SaveChangesAsync();
        _tentativas.Limpar(f.Id); // funcionário novo nunca começa bloqueado por um id reaproveitado
        return (f, codigo);
    }

    public async Task<Funcionario> CadastrarAsync(DadosFuncionario dados, string pin)
    {
        ValidarNome(dados.Nome);
        ValidarPin(pin);
        ValidarFicha(dados.Ficha);
        await using var db = await _fabrica.CreateDbContextAsync();
        await GarantirNomeLivreAsync(db, dados.Nome, null);
        await GarantirPinLivreAsync(db, pin, null);

        var f = new Funcionario { Ativo = true, DataCadastro = _agora(), PinHash = Hash(pin) };
        Preencher(f, dados);
        db.Funcionarios.Add(f);
        AtividadeService.Registrar(db, TipoAtividade.FuncionarioCadastrado,
            $"Cadastrou o funcionário {f.Nome} ({f.PerfilTexto})", $"Funcionário {f.Nome}", agora: f.DataCadastro);
        await db.SaveChangesAsync();
        _tentativas.Limpar(f.Id); // funcionário novo nunca começa bloqueado
        return f;
    }

    public async Task EditarAsync(int id, DadosFuncionario dados)
    {
        ValidarNome(dados.Nome);
        ValidarFicha(dados.Ficha);
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await ObterAsync(db, id);
        await GarantirNomeLivreAsync(db, dados.Nome, id);

        var deixaDeSerAdmin = f.Ativo && f.Perfil == PerfilFuncionario.Administrador && dados.Perfil != PerfilFuncionario.Administrador;
        if (deixaDeSerAdmin) await GarantirOutroAdministradorAsync(db, id);

        Preencher(f, dados);
        AtividadeService.Registrar(db, TipoAtividade.FuncionarioEditado,
            $"Editou o funcionário {f.Nome} (perfil {f.PerfilTexto})", $"Funcionário {f.Nome}", agora: _agora());
        await db.SaveChangesAsync();
    }

    public async Task DefinirPinAsync(int id, string novoPin)
    {
        ValidarPin(novoPin);
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await ObterAsync(db, id);
        await GarantirPinLivreAsync(db, novoPin, id);
        f.PinHash = Hash(novoPin);
        AtividadeService.Registrar(db, TipoAtividade.PinRedefinido,
            $"Redefiniu o PIN de {f.Nome}", $"Funcionário {f.Nome}", agora: _agora());
        await db.SaveChangesAsync();
        _tentativas.Limpar(id);
    }

    public async Task DesativarAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await ObterAsync(db, id);
        if (f.Ativo && f.Perfil == PerfilFuncionario.Administrador) await GarantirOutroAdministradorAsync(db, id);
        f.Ativo = false;
        AtividadeService.Registrar(db, TipoAtividade.FuncionarioDesativado,
            $"Desativou o funcionário {f.Nome}", $"Funcionário {f.Nome}", agora: _agora());
        await db.SaveChangesAsync();
    }

    public async Task ReativarAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await ObterAsync(db, id);
        f.Ativo = true;
        AtividadeService.Registrar(db, TipoAtividade.FuncionarioReativado,
            $"Reativou o funcionário {f.Nome}", $"Funcionário {f.Nome}", agora: _agora());
        await db.SaveChangesAsync();
    }

    public async Task<List<Funcionario>> ListarAsync(bool incluirInativos = false)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var lista = await db.Funcionarios.AsNoTracking().Where(f => incluirInativos || f.Ativo).ToListAsync();
        return lista.OrderBy(f => f.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Confere o PIN. Erra com mensagem clara e bloqueia por 30 segundos depois de 5 erros seguidos.</summary>
    public async Task<Funcionario> AutenticarAsync(int id, string pin)
    {
        var agora = _agora();
        if (_tentativas.EstaBloqueado(id, agora, out var bloqueadoAte))
            throw new RegraDeNegocioException($"Muitas tentativas erradas. Aguarde {(int)Math.Ceiling((bloqueadoAte - agora).TotalSeconds)} segundo(s).");

        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await db.Funcionarios.FirstOrDefaultAsync(x => x.Id == id && x.Ativo)
            ?? throw new RegraDeNegocioException("Funcionário não encontrado ou desativado.");

        if (!Confere(pin ?? "", f.PinHash, out var legado))
        {
            var falhas = _tentativas.RegistrarFalha(id, agora);
            AtividadeService.Registrar(db, TipoAtividade.LoginFalhou,
                falhas == 0 ? $"PIN incorreto: {f.Nome} ficou bloqueado por {(int)TempoDeBloqueio.TotalSeconds} segundos." : $"PIN incorreto para {f.Nome}.",
                operador: f.Nome, agora: agora);
            await db.SaveChangesAsync();
            throw new RegraDeNegocioException("PIN incorreto.");
        }

        _tentativas.Limpar(id);
        AtividadeService.Registrar(db, TipoAtividade.LoginEfetuado, $"{f.Nome} entrou no sistema.", operador: f.Nome, agora: agora);
        await db.SaveChangesAsync();

        // Rehash transparente: o primeiro login certo de um hash antigo regrava no formato v2.
        // O PIN continua o mesmo; só a forma de guardar fica mais forte.
        if (legado)
        {
            try
            {
                f.PinHash = Hash(pin ?? "");
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // O PIN estava certo: uma falha ao regravar não pode barrar o login. Tenta de novo no próximo acerto.
                RegistroDeLog.Aviso("Não foi possível regravar o PIN no formato novo; o login foi mantido.");
            }
        }

        return f;
    }

    /// <summary>Entra só com o PIN: acha o funcionário ativo que tem esse PIN. Depois de 5 erros seguidos, todo mundo espera 30 segundos.</summary>
    public async Task<Funcionario> AutenticarPinAsync(string pin)
    {
        const int Geral = 0; // o bloqueio vale para a tela de entrada inteira, já que ninguém escolhe o nome
        var agora = _agora();
        if (_tentativas.EstaBloqueado(Geral, agora, out var bloqueadoAte))
            throw new RegraDeNegocioException($"Muitas tentativas erradas. Aguarde {(int)Math.Ceiling((bloqueadoAte - agora).TotalSeconds)} segundo(s).");

        await using var db = await _fabrica.CreateDbContextAsync();
        Funcionario? achado = null; var legado = false;
        if (!string.IsNullOrEmpty(pin))
            foreach (var x in await db.Funcionarios.Where(x => x.Ativo).ToListAsync())
                if (Confere(pin, x.PinHash, out var leg)) { achado = x; legado = leg; break; }

        if (achado is null)
        {
            _tentativas.RegistrarFalha(Geral, agora);
            AtividadeService.Registrar(db, TipoAtividade.LoginFalhou, "PIN incorreto na tela de entrada.", agora: agora);
            await db.SaveChangesAsync();
            throw new RegraDeNegocioException("PIN não confere. Tente de novo.");
        }

        _tentativas.Limpar(Geral);
        achado.UltimoAcesso = agora;
        if (legado) achado.PinHash = Hash(pin);
        AtividadeService.Registrar(db, TipoAtividade.LoginEfetuado, $"{achado.Nome} entrou no sistema.", operador: achado.Nome, agora: agora);
        await db.SaveChangesAsync();
        return achado;
    }

    private async Task GarantirPinLivreAsync(PdvDbContext db, string pin, int? ignorarId)
    {
        foreach (var x in await db.Funcionarios.AsNoTracking().Where(x => x.Ativo && x.Id != ignorarId).ToListAsync())
            if (Confere(pin, x.PinHash, out _)) throw new RegraDeNegocioException("Esse PIN já é de outro funcionário. Escolha outro.");
    }

    /// <summary>Redefine o PIN de um administrador com o código de recuperação. O código usado deixa de valer; devolve o novo.</summary>
    public async Task<(Funcionario Funcionario, string NovoCodigo)> RedefinirPinComCodigoAsync(string codigo, string novoPin)
    {
        ValidarPin(novoPin);
        var normalizado = NormalizarCodigo(codigo ?? "");
        await using var db = await _fabrica.CreateDbContextAsync();
        var admins = await db.Funcionarios.Where(f => f.Ativo && f.Perfil == PerfilFuncionario.Administrador && f.RecuperacaoHash != null).ToListAsync();
        var dono = admins.FirstOrDefault(a => Confere(normalizado, a.RecuperacaoHash!, out _))
            ?? throw new RegraDeNegocioException("Código de recuperação inválido.");

        await GarantirPinLivreAsync(db, novoPin, dono.Id);
        var novo = NovoCodigoDeRecuperacao();
        dono.PinHash = Hash(novoPin);
        dono.RecuperacaoHash = Hash(NormalizarCodigo(novo)); // hash novo já nasce em v2
        await db.SaveChangesAsync();
        _tentativas.Limpar(dono.Id);
        return (dono, novo);
    }

    /// <summary>Gera um código de recuperação novo para um administrador (o antigo deixa de valer).</summary>
    public async Task<string> NovoCodigoDeRecuperacaoAsync(int administradorId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await ObterAsync(db, administradorId);
        if (f.Perfil != PerfilFuncionario.Administrador) throw new RegraDeNegocioException("Só administradores têm código de recuperação.");
        var codigo = NovoCodigoDeRecuperacao();
        f.RecuperacaoHash = Hash(NormalizarCodigo(codigo));
        await db.SaveChangesAsync();
        return codigo;
    }

    // ---------- regras e hash ----------

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraDeNegocioException("Informe o nome do funcionário.");
        if (nome.Trim().Length > 80) throw new RegraDeNegocioException("O nome pode ter no máximo 80 caracteres.");
    }

    public static void ValidarPin(string pin)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length is < 3 or > 8 || !pin.All(char.IsAsciiDigit))
            throw new RegraDeNegocioException("O PIN deve ter de 3 a 8 números.");
    }

    private static void Preencher(Funcionario f, DadosFuncionario d)
    {
        f.Nome = d.Nome.Trim();
        f.Perfil = d.Perfil;
        f.PermissoesPersonalizadas = d.Perfil == PerfilFuncionario.Personalizado ? d.PermissoesPersonalizadas & Permissoes.Todas : Permissao.Nenhuma;
        f.Cargo = string.IsNullOrWhiteSpace(d.Cargo) ? null : d.Cargo.Trim();
        f.Telefone = string.IsNullOrWhiteSpace(d.Telefone) ? null : d.Telefone.Trim();
        if (d.Entrada is { } entrada) f.EntradaPadrao = entrada is "" or "inicio" ? null : entrada;
        if (d.Ficha is { } x)
        {
            static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            f.Cpf = T(x.Cpf) is { } cpf ? ValidadorDocumento.SoDigitos(cpf) : null;
            f.Rg = T(x.Rg); f.DataNascimento = x.DataNascimento?.Date; f.Email = T(x.Email);
            f.Cep = T(x.Cep); f.Endereco = T(x.Endereco); f.Numero = T(x.Numero); f.Complemento = T(x.Complemento);
            f.Bairro = T(x.Bairro); f.Cidade = T(x.Cidade); f.Estado = T(x.Estado)?.ToUpperInvariant();
            f.DataAdmissao = x.DataAdmissao?.Date; f.SalarioCentavos = x.SalarioCentavos;
            f.ContatoEmergenciaNome = T(x.ContatoEmergenciaNome); f.ContatoEmergenciaTelefone = T(x.ContatoEmergenciaTelefone);
            f.Observacao = T(x.Observacao);
            f.Foto = x.Foto is { Length: > 0 } ? x.Foto : null;
        }
    }

    public const int FotoMaximaBytes = 300 * 1024;

    private static void ValidarFicha(FichaFuncionario? x)
    {
        if (x is null) return;
        if (!string.IsNullOrWhiteSpace(x.Cpf) && !ValidadorDocumento.CpfValido(x.Cpf))
            throw new RegraDeNegocioException("CPF inválido: confira os números.");
        if (!string.IsNullOrWhiteSpace(x.Email) && !EmailPlausivel(x.Email.Trim()))
            throw new RegraDeNegocioException("E-mail inválido.");
        // Limites do banco: texto maior que a coluna seria cortado ou recusado só ao salvar.
        foreach (var (texto, max, nome) in new[]
        {
            (x.Rg, 30, "RG"), (x.Email, 120, "E-mail"), (x.Cep, 12, "CEP"), (x.Endereco, 120, "Endereço"), (x.Numero, 20, "Número"),
            (x.Complemento, 60, "Complemento"), (x.Bairro, 60, "Bairro"), (x.Cidade, 60, "Cidade"),
            (x.ContatoEmergenciaNome, 80, "Nome do contato de emergência"), (x.ContatoEmergenciaTelefone, 30, "Telefone do contato de emergência")
        })
            if ((texto?.Trim().Length ?? 0) > max)
                throw new RegraDeNegocioException($"{nome}: no máximo {max} caracteres.");
        if (!string.IsNullOrWhiteSpace(x.Estado) && !(x.Estado.Trim().Length == 2 && x.Estado.Trim().All(char.IsAsciiLetter)))
            throw new RegraDeNegocioException("O estado é a sigla com 2 letras (ex.: SP).");
        if (x.DataNascimento is { } n && (n.Date > DateTime.Today || n.Year < 1900))
            throw new RegraDeNegocioException("Data de nascimento inválida.");
        if (x.DataAdmissao is { } a && a.Year < 1950)
            throw new RegraDeNegocioException("Data de admissão inválida.");
        if (x.SalarioCentavos is < 0 or > 100_000_000_00)
            throw new RegraDeNegocioException("O salário deve estar entre zero e 100 milhões.");
        if (x.Foto is { Length: > FotoMaximaBytes })
            throw new RegraDeNegocioException("A foto é grande demais. Escolha outra imagem.");
        if ((x.Observacao?.Trim().Length ?? 0) > 500)
            throw new RegraDeNegocioException("A observação pode ter no máximo 500 caracteres.");
    }

    private static bool EmailPlausivel(string e)
    {
        var arroba = e.IndexOf('@');
        if (arroba < 1 || arroba != e.LastIndexOf('@') || e.Any(char.IsWhiteSpace)) return false;
        var dominio = e[(arroba + 1)..];
        return dominio.Contains('.') && !dominio.StartsWith('.') && !dominio.EndsWith('.') && !dominio.Contains("..");
    }

    private static async Task<Funcionario> ObterAsync(PdvDbContext db, int id) =>
        await db.Funcionarios.FirstOrDefaultAsync(f => f.Id == id) ?? throw new RegraDeNegocioException("Funcionário não encontrado.");

    private static async Task GarantirNomeLivreAsync(PdvDbContext db, string nome, int? idIgnorado)
    {
        var minusculo = nome.Trim().ToLower();
        if (await db.Funcionarios.AnyAsync(f => f.Ativo && f.Id != idIgnorado && f.Nome.ToLower() == minusculo))
            throw new RegraDeNegocioException("Já existe um funcionário ativo com esse nome.");
    }

    private static async Task GarantirOutroAdministradorAsync(PdvDbContext db, int id)
    {
        if (!await db.Funcionarios.AnyAsync(f => f.Id != id && f.Ativo && f.Perfil == PerfilFuncionario.Administrador))
            throw new RegraDeNegocioException("O sistema precisa de pelo menos um administrador ativo. Cadastre outro antes.");
    }

    private static string Hash(string segredo)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(segredo, sal, IteracoesAtuais, HashAlgorithmName.SHA256, 32);
        return $"v2:{IteracoesAtuais}:{Convert.ToBase64String(sal)}:{Convert.ToBase64String(hash)}";
    }

    /// <summary>
    /// Aceita o formato novo <c>v2:{iteracoes}:{salBase64}:{hashBase64}</c> e o legado <c>{sal}:{hash}</c>
    /// (100.000 iterações). Em <paramref name="legado"/> avisa quando o hash precisa ser regravado no login.
    /// </summary>
    private static bool Confere(string segredo, string guardado, out bool legado)
    {
        legado = false;
        if (string.IsNullOrEmpty(guardado)) return false;

        var partes = guardado.Split(':');
        int iteracoes;
        string salTexto, hashTexto;

        if (partes.Length == 4 && partes[0] == "v2")
        {
            if (!int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out iteracoes) ||
                iteracoes is < 1 or > MaxIteracoesAceitas)
                return false;
            salTexto = partes[2];
            hashTexto = partes[3];
        }
        else if (partes.Length == 2)
        {
            iteracoes = IteracoesLegado;
            salTexto = partes[0];
            hashTexto = partes[1];
            legado = true;
        }
        else return false;

        try
        {
            var sal = Convert.FromBase64String(salTexto);
            var esperado = Convert.FromBase64String(hashTexto);
            if (sal.Length == 0 || esperado.Length == 0) return false;

            var calculado = Rfc2898DeriveBytes.Pbkdf2(segredo, sal, iteracoes, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Código de 12 letras e números sem os confusos (0/O, 1/I), em grupos de 4: ABCD-EFGH-JKLM.</summary>
    private static string NovoCodigoDeRecuperacao()
    {
        const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var letras = new char[12];
        for (var i = 0; i < letras.Length; i++) letras[i] = alfabeto[RandomNumberGenerator.GetInt32(alfabeto.Length)];
        var s = new string(letras);
        return $"{s[..4]}-{s[4..8]}-{s[8..]}";
    }

    private static string NormalizarCodigo(string codigo) =>
        new string(codigo.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
