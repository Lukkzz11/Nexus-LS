using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Lê e grava o cadastro de funcionários (perfis e permissões ajustáveis pelo Administrador),
/// identifica automaticamente quem entrou no app (Funcionário vs Cliente) usando o MESMO Firebase
/// do ERP PDV Life (pdv---lifesurf), e gerencia reservas de clientes.
/// </summary>
public static class ServicoPerfisFirebase
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static List<FuncionarioMobile> Funcionarios { get; } = [];
    public static List<ReservaClienteMobile> Reservas { get; } = [];
    // Ordens de produção ainda não vêm do Firebase: a lista começa vazia (antes trazia 3 ordens de exemplo que pareciam reais).
    public static List<OrdemProducaoMobile> OrdensFabrica { get; } = [];

    public static event Action? EquipeAlterada;

    /// <summary>
    /// Identifica quem entrou no app lendo a coleção `funcionarios` no Firebase do ERP. Na dúvida, SEM acesso (nunca administrador):
    /// - não conseguiu ler (sem internet, regras) → usa o último acesso conferido deste e-mail neste celular; sem ele, entra sem permissão;
    /// - funcionário suspenso → sai da conta; funcionário ativo → perfil e permissões dele;
    /// - não é funcionário → procura em `clientes`; se também não é cliente → sem acesso (só o dono já conferido neste celular continua);
    /// - coleção `funcionarios` vazia (loja ainda sem equipe cadastrada) → Administrador (dono da loja).
    /// <paramref name="loginNovo"/>: acabou de digitar e-mail e senha (não vale a regra de transição dos celulares que já estavam conectados).
    /// </summary>
    public static async Task<(bool Permitido, string Mensagem)> CarregarSessaoDoUsuarioAsync(bool loginNovo = false, CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
            return (false, "Entre na sua conta primeiro.");

        var email = (NuvemDaLoja.Email ?? "").Trim();
        var salva = SessaoUsuario.LerSalva();
        var salvaDesteEmail = salva is not null && salva.Email.Equals(email, StringComparison.OrdinalIgnoreCase);

        if (!await CarregarFuncionariosAsync(ct))
        {
            if (salvaDesteEmail && SessaoUsuario.RestaurarSalva(email))
                return (true, "Sem conexão: usando o último acesso conferido.");
            SessaoUsuario.AplicarSemAcesso(email);
            return (false, "Não consegui conferir o seu acesso no Firebase. Confira a internet e tente de novo.");
        }

        if (Funcionarios.Count == 0)
        {
            // Loja ainda sem equipe cadastrada na nuvem: quem entra é o dono.
            SessaoUsuario.AplicarDonoPadrao(email);
            return (true, "Conectado como Administrador");
        }

        var func = Funcionarios.FirstOrDefault(f =>
            !string.IsNullOrWhiteSpace(f.Email) &&
            f.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        if (func is not null)
        {
            if (func.Suspenso)
            {
                NuvemDaLoja.Sair();
                SessaoUsuario.Limpar();
                return (false, "Acesso suspenso pelo administrador. Fale com a loja.");
            }
            SessaoUsuario.AplicarFuncionario(func);
            return (true, $"Bem-vindo(a), {func.Nome} ({PermissoesAppHelper.NomePerfil(func.Perfil)})");
        }

        // Não é funcionário → tenta localizar nos clientes pelo e-mail/telefone
        var cli = DadosLocais.Clientes.FirstOrDefault(c =>
            (!string.IsNullOrWhiteSpace(c.Telefone) && c.Telefone.Equals(email, StringComparison.OrdinalIgnoreCase)) ||
            c.Nome.Equals(email, StringComparison.OrdinalIgnoreCase));
        if (cli is not null)
        {
            SessaoUsuario.AplicarCliente(cli, email);
            return (true, $"Olá, {cli.Nome}!");
        }

        // O dono que já foi conferido neste celular (quando a loja não tinha equipe) continua dono.
        // Transição: celular que já estava conectado antes desta versão (sem acesso salvo) também continua, uma vez, para o dono não ficar trancado fora.
        if ((salvaDesteEmail && salva!.Dono) || (salva is null && !loginNovo))
        {
            SessaoUsuario.AplicarDonoPadrao(email);
            return (true, "Conectado como Administrador");
        }

        NuvemDaLoja.Sair();
        SessaoUsuario.Limpar();
        return (false, $"O e-mail {email} não está no cadastro de funcionários desta loja. Peça ao administrador para cadastrar você em Funcionários.");
    }

    /// <summary>Lê a equipe do Firebase. Falso se não conseguiu ler (aí a lista anterior fica como estava).</summary>
    public static async Task<bool> CarregarFuncionariosAsync(CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg) return false;
        try
        {
            var token = await NuvemDaLoja.ObterIdTokenAsync(false, ct);
            if (string.IsNullOrEmpty(token)) return false;

            // Lê em páginas de 200, continuando do último documento (antes parava nos 200 primeiros).
            const int Pagina = 200;
            var url = $"https://firestore.googleapis.com/v1/projects/{Uri.EscapeDataString(cfg.ProjectId)}/databases/(default)/documents/empresas/{Uri.EscapeDataString(cfg.LojaId)}:runQuery";
            var lista = new List<FuncionarioMobile>();
            string? ultimoNome = null;
            for (var pagina = 0; pagina < 50; pagina++)
            {
            var consulta = new JsonObject
            {
                ["from"] = new JsonArray(new JsonObject { ["collectionId"] = "funcionarios" }),
                ["orderBy"] = new JsonArray(new JsonObject { ["field"] = new JsonObject { ["fieldPath"] = "__name__" }, ["direction"] = "ASCENDING" }),
                ["limit"] = Pagina
            };
            if (ultimoNome is not null)
                consulta["startAt"] = new JsonObject { ["values"] = new JsonArray(new JsonObject { ["referenceValue"] = ultimoNome }), ["before"] = false };
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(new JsonObject { ["structuredQuery"] = consulta }.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return false;

            var texto = await resp.Content.ReadAsStringAsync(ct);
            var lidosNestaPagina = 0;
            if (JsonNode.Parse(texto) is JsonArray arr)
            {
                foreach (var item in arr)
                {
                    if (item?["document"] is not JsonObject doc) continue;
                    var nomeDoc = doc["name"]?.GetValue<string>() ?? "";
                    ultimoNome = nomeDoc;
                    lidosNestaPagina++;
                    var id = nomeDoc.Contains('/') ? nomeDoc[(nomeDoc.LastIndexOf('/') + 1)..] : nomeDoc;
                    var f = doc["fields"] as JsonObject;
                    if (f is null) continue;

                    var nome = LerStr(f, "nome") ?? "Sem nome";
                    var cel = LerStr(f, "celular") ?? LerStr(f, "telefone") ?? "";
                    var mail = LerStr(f, "email") ?? "";
                    var cpf = LerStr(f, "cpf") ?? "";
                    var perfilInt = LerInt(f, "perfil", (int)PerfilApp.OperadorDeCaixa);
                    var perfil = Enum.IsDefined(typeof(PerfilApp), perfilInt) ? (PerfilApp)perfilInt : PerfilApp.OperadorDeCaixa;
                    var permInt = LerInt(f, "permissoes", (int)PermissoesAppHelper.PadraoDoPerfil(perfil));
                    var susp = LerBool(f, "suspenso");

                    lista.Add(new FuncionarioMobile(id, nome, cel, mail, cpf, perfil, (PermissaoApp)permInt, susp));
                }
            }
            if (lidosNestaPagina < Pagina) break;
            }

            Funcionarios.Clear();
            Funcionarios.AddRange(lista.OrderBy(x => x.Nome));
            EquipeAlterada?.Invoke();
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    public static async Task<(bool Ok, string Mensagem)> SalvarFuncionarioAsync(FuncionarioMobile func, bool novo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(func.Nome) || func.Nome.Trim().Length < 2)
            return (false, "Informe o nome do funcionário.");
        if (string.IsNullOrWhiteSpace(func.Celular))
            return (false, "Informe o celular do funcionário.");

        // Regra dura: o administrador não pode tirar a própria permissão Funcionários
        if (func.Id == SessaoUsuario.FuncionarioId && !func.Permissoes.HasFlag(PermissaoApp.Funcionarios))
            return (false, "Você não pode tirar a sua própria permissão de Funcionários.");

        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
        {
            AtualizarLocal(func);
            return (true, "Salvo localmente.");
        }

        var utc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var @base = $"projects/{cfg.ProjectId}/databases/(default)/documents";
        var campos = new JsonObject
        {
            ["nome"] = Str(func.Nome.Trim()),
            ["celular"] = Str(func.Celular.Trim()),
            ["email"] = Str((func.Email ?? "").Trim()),
            ["cpf"] = Str((func.Cpf ?? "").Trim()),
            ["perfil"] = Int((int)func.Perfil),
            ["permissoes"] = Int((int)func.Permissoes),
            ["suspenso"] = new JsonObject { ["booleanValue"] = func.Suspenso },
            ["empresaId"] = Str(cfg.LojaId),
            ["atualizadoEm"] = new JsonObject { ["timestampValue"] = utc }
        };

        var write = new JsonObject
        {
            ["update"] = new JsonObject { ["name"] = $"{@base}/empresas/{cfg.LojaId}/funcionarios/{func.Id}", ["fields"] = campos },
            ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray(campos.Select(c => (JsonNode?)JsonValue.Create(c.Key)).ToArray()) }
        };
        if (novo) write["currentDocument"] = new JsonObject { ["exists"] = false };

        var corpo = new JsonObject { ["writes"] = new JsonArray(write) }.ToJsonString();
        var url = $"https://firestore.googleapis.com/v1/{@base}:commit";
        try
        {
            var token = await NuvemDaLoja.ObterIdTokenAsync(false, ct);
            if (string.IsNullOrEmpty(token)) return (false, "Sessão expirada.");
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode == HttpStatusCode.Forbidden)
                    return (false, "As regras do Firebase ainda não liberaram gravar funcionários. Salve após publicar as regras.");
                return (false, $"Erro ao salvar no Firebase ({(int)resp.StatusCode}).");
            }

            AtualizarLocal(func);
            return (true, novo ? $"Funcionário \"{func.Nome}\" cadastrado!" : "Permissões salvas!");
        }
        catch (HttpRequestException) { return (false, "Sem internet para salvar no Firebase."); }
    }

    public static void RegistrarReservaLocal(ProdutoMobile prod, string tamanho)
    {
        Reservas.Insert(0, new ReservaClienteMobile(
            "res-" + Guid.NewGuid().ToString("N")[..8],
            SessaoUsuario.Nome,
            SessaoUsuario.ClienteLogado?.Telefone ?? "",
            prod.Nome,
            tamanho,
            prod.PrecoVenda,
            DateTime.Now));
        EquipeAlterada?.Invoke();
    }

    private static void AtualizarLocal(FuncionarioMobile func)
    {
        var idx = Funcionarios.FindIndex(f => f.Id == func.Id);
        if (idx >= 0) Funcionarios[idx] = func;
        else Funcionarios.Add(func);
        EquipeAlterada?.Invoke();
    }

    private static JsonObject Str(string v) => new() { ["stringValue"] = v };
    private static JsonObject Int(int v) => new() { ["integerValue"] = v.ToString(CultureInfo.InvariantCulture) };
    private static string? LerStr(JsonObject f, string k) => f[k]?["stringValue"]?.GetValue<string>();
    private static bool LerBool(JsonObject f, string k) => f[k]?["booleanValue"]?.GetValue<bool>() ?? false;
    private static int LerInt(JsonObject f, string k, int padrao)
    {
        var node = f[k];
        if (node?["integerValue"] is JsonValue iv && int.TryParse(iv.ToString(), out var i)) return i;
        if (node?["doubleValue"] is JsonValue dv) return (int)dv.GetValue<double>();
        return padrao;
    }
}
