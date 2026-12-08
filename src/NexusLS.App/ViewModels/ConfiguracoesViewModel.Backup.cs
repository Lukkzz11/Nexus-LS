using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Backup;
using NexusLS.Core.Data;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public record OpcaoIntervaloBackup(string Texto, int Horas);

/// <summary>Uma linha da lista de backups.</summary>
public record ItemBackup(InfoBackup Info)
{
    public string Texto =>
        $"{Info.Data:dd/MM/yyyy HH:mm}  ·  {Descricao(Info.Motivo)}  ·  {TamanhoTexto(Info.Bytes)}" +
        (BackupService.ProtegidoPorSenha(Info.Caminho) ? "  ·  com senha" : "");

    private static string Descricao(MotivoBackup m) => m switch
    {
        MotivoBackup.Manual => "manual",
        MotivoBackup.Automatico => "automático",
        MotivoBackup.PreAtualizacao => "antes de atualizar",
        MotivoBackup.PreLimpeza => "antes de apagar dados",
        MotivoBackup.PreImportacao => "antes de importar",
        _ => "antes de restaurar"
    };

    private static string TamanhoTexto(long bytes) =>
        bytes >= 1_048_576 ? $"{TextoBr.Numero(bytes / 1_048_576.0, "0.0")} MB" : $"{Math.Max(1, bytes / 1024)} KB";
}

/// <summary>Parte "Backup" da tela de Configurações (preferências, backup manual, lista e restauração).</summary>
public partial class ConfiguracoesViewModel
{
    private readonly GestorBackup? _backup;
    private readonly NexusLS.App.Backup.IDialogosBackup? _dialogos;

    public IReadOnlyList<OpcaoIntervaloBackup> IntervalosBackup { get; } = new[]
    {
        new OpcaoIntervaloBackup("Desligado (só manual)", 0),
        new OpcaoIntervaloBackup("A cada hora", 1),
        new OpcaoIntervaloBackup("A cada 6 horas", 6),
        new OpcaoIntervaloBackup("A cada 12 horas", 12),
        new OpcaoIntervaloBackup("Todo dia", 24),
        new OpcaoIntervaloBackup("Toda semana", 168)
    };

    public ObservableCollection<ItemBackup> Backups { get; } = new();

    /// <summary>Só mostra a seção de backup quando o gestor foi entregue (nos testes antigos ele não existe).</summary>
    public bool TemBackup => _backup is not null;

    /// <summary>Bloco "Apagar dados". Nulo nos testes antigos; a tela só mostra quando existe e o usuário é administrador.</summary>
    public LimparDadosViewModel? LimparDados { get; }

    /// <summary>Versão do programa e botão "Verificar atualizações". Nulo nos testes antigos.</summary>
    public AtualizacaoViewModel? Atualizacao { get; }
    public bool TemAtualizacao => Atualizacao is not null;
    public bool TemLimparDados => LimparDados?.Visivel ?? false;

    [ObservableProperty] private string _pastaBackup = "";
    [ObservableProperty] private string _segundaPastaBackup = "";
    [ObservableProperty] private string _avisoSegundaCopia = "";
    [ObservableProperty] private OpcaoIntervaloBackup _intervaloSelecionado = null!;
    [ObservableProperty] private string _manterTexto = "20";
    [ObservableProperty] private string _ultimoBackupTexto = "";
    /// <summary>Estado do backup em uma frase ("Tudo certo", "Backup atrasado"...), para o cartão de cima (8.14).</summary>
    [ObservableProperty] private string _situacaoBackupTexto = "";
    /// <summary>Nunca fez ou está atrasado: o cartão de cima fica em alerta.</summary>
    [ObservableProperty] private bool _backupEmAlerta;
    [ObservableProperty] private string _avisoBackup = "";
    [ObservableProperty] private ItemBackup? _backupSelecionado;
    [ObservableProperty] private string _mensagemBackup = "";
    [ObservableProperty] private bool _mensagemBackupEhErro;

    [ObservableProperty] private bool _enviarAoDrive = true;

    // ----- Senha dos backups -----
    private SenhaDosBackups? _senhaBackups;

    /// <summary>A janela de Configurações entrega o cofre da senha; sem ele a opção não aparece.</summary>
    public SenhaDosBackups? SenhaBackups
    {
        get => _senhaBackups;
        set
        {
            _senhaBackups = value;
            OnPropertyChanged(nameof(TemSenhaBackups));
            AtualizarTextoSenha();
        }
    }

    public bool TemSenhaBackups => _senhaBackups is not null;
    public bool SenhaBackupsLigada => _senhaBackups?.Ligada ?? false;

    [ObservableProperty] private string _textoSenhaBackups = "";

    private void AtualizarTextoSenha()
    {
        TextoSenhaBackups = SenhaBackupsLigada
            ? "Ligada: os próximos backups saem protegidos. Guarde a senha fora deste computador."
            : "Desligada: quem pegar o arquivo de backup consegue ler os dados.";
        OnPropertyChanged(nameof(SenhaBackupsLigada));
    }

    [RelayCommand]
    private Task DefinirSenhaBackupsAsync() => ExecutarBackupAsync(() =>
    {
        var senha = _dialogos?.PedirSenha("Senha dos backups",
            "Os próximos backups (e os enviados ao Google Drive) só abrem com esta senha. Anote em um lugar seguro, fora " +
            "deste computador: se o computador quebrar e você não lembrar dela, os backups não abrem e ninguém consegue recuperar.",
            confirmar: true);
        if (senha is null || _senhaBackups is null) return Task.CompletedTask;
        _senhaBackups.Definir(senha);
        AtualizarTextoSenha();
        MostrarBackup("Senha definida. Os backups antigos continuam como estavam.", false);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task DesligarSenhaBackupsAsync() => ExecutarBackupAsync(() =>
    {
        if (_senhaBackups is null || _dialogos is null) return Task.CompletedTask;
        if (!_dialogos.Confirmar("Desligar a senha? Os próximos backups poderão ser lidos por quem pegar o arquivo. " +
                                 "Os que já têm senha continuam pedindo a senha.")) return Task.CompletedTask;
        _senhaBackups.Desligar();
        AtualizarTextoSenha();
        MostrarBackup("Senha dos backups desligada.", false);
        return Task.CompletedTask;
    });

    private void CarregarBackup()
    {
        IntervaloSelecionado = IntervalosBackup[4];
        if (_backup is null) return;

        var c = _backup.Configuracao;
        PastaBackup = c.Pasta;
        SegundaPastaBackup = c.SegundaPasta;
        ManterTexto = c.Manter.ToString();
        EnviarAoDrive = c.EnviarAoDrive;
        IntervaloSelecionado = IntervalosBackup.FirstOrDefault(i => i.Horas == c.IntervaloHoras)
                               ?? new OpcaoIntervaloBackup($"A cada {c.IntervaloHoras} horas", c.IntervaloHoras);
        AtualizarListaBackup();
    }

    partial void OnPastaBackupChanged(string value) => AtualizarAvisoDisco();

    partial void OnSegundaPastaBackupChanged(string value) => AtualizarAvisoSegundaCopia();

    private void AtualizarAvisoSegundaCopia()
    {
        var pasta = SegundaPastaBackup?.Trim() ?? "";
        var salva = _backup?.Configuracao;
        if (pasta.Length == 0) AvisoSegundaCopia = "";
        else if (salva is not null && salva.FalhaSegundaCopia.Length > 0 && string.Equals(salva.SegundaPasta, pasta, StringComparison.OrdinalIgnoreCase))
            AvisoSegundaCopia = "A última segunda cópia não saiu: " + salva.FalhaSegundaCopia;
        else if (RegrasBackup.MesmoDisco(CaminhoBanco.Padrao(), pasta))
            AvisoSegundaCopia = "Esta pasta fica no mesmo disco do banco, então não protege contra defeito no disco.";
        else AvisoSegundaCopia = "";
    }

    private void AtualizarAvisoDisco() =>
        AvisoBackup = !string.IsNullOrWhiteSpace(PastaBackup) && RegrasBackup.MesmoDisco(CaminhoBanco.Padrao(), PastaBackup)
            ? "Esta pasta fica no mesmo disco do banco: se o disco falhar, o backup se perde junto. Prefira um pen drive, HD externo ou pasta sincronizada na nuvem."
            : "";

    private void AtualizarListaBackup()
    {
        if (_backup is null) return;
        var c = _backup.Configuracao;
        Backups.Clear();
        foreach (var b in _backup.Servico.Listar(c.Pasta)) Backups.Add(new ItemBackup(b));
        AtualizarAvisoSegundaCopia();
        var agora = DateTime.Now;
        UltimoBackupTexto = c.UltimoBackup is { } u ? $"Último backup: {QuandoFoiBackup(u, agora)}" : "Ainda não foi feito nenhum backup.";
        var situacao = RegrasBackup.Situacao(c.UltimoBackup, agora, c.IntervaloHoras);
        BackupEmAlerta = situacao is SituacaoBackup.Nunca or SituacaoBackup.Atrasado;
        SituacaoBackupTexto = situacao switch
        {
            SituacaoBackup.Nunca => "Seus dados ainda não têm cópia",
            SituacaoBackup.Atrasado => "Backup atrasado",
            SituacaoBackup.SoManual => "Backup só quando você clicar",
            _ => "Seus dados estão guardados"
        };
    }

    /// <summary>"hoje às 14:00", "ontem às 09:30" ou "05/12/2026 às 18:00".</summary>
    internal static string QuandoFoiBackup(DateTime d, DateTime agora)
    {
        var dias = (agora.Date - d.Date).Days;
        var dia = dias switch { 0 => "hoje", 1 => "ontem", _ => d.ToString("dd/MM/yyyy") };
        return $"{dia} às {d:HH:mm}";
    }

    private void MostrarBackup(string texto, bool erro)
    {
        MensagemBackupEhErro = erro;
        MensagemBackup = texto;
    }

    /// <summary>Roda uma ação do backup mostrando qualquer erro na própria seção (nunca em silêncio).</summary>
    private async Task ExecutarBackupAsync(Func<Task> acao)
    {
        try { await acao(); }
        catch (RegraDeNegocioException ex) { MostrarBackup(ex.Message, true); }
        catch (Exception ex) { MostrarBackup("Erro inesperado: " + ex.Message, true); }
    }

    private ConfiguracaoBackup LerPreferenciasBackup()
    {
        if (!int.TryParse(ManterTexto.Trim(), out var manter))
            throw new RegraDeNegocioException("Informe quantos backups guardar (um número inteiro).");
        return new ConfiguracaoBackup { Pasta = PastaBackup.Trim(), IntervaloHoras = IntervaloSelecionado.Horas, Manter = manter, EnviarAoDrive = EnviarAoDrive, SegundaPasta = SegundaPastaBackup.Trim() };
    }

    [RelayCommand]
    private void EscolherPastaBackup()
    {
        var escolhida = _dialogos?.EscolherPasta(PastaBackup);
        if (!string.IsNullOrWhiteSpace(escolhida)) PastaBackup = escolhida;
    }

    [RelayCommand]
    private void EscolherSegundaPastaBackup()
    {
        var escolhida = _dialogos?.EscolherPasta(SegundaPastaBackup);
        if (!string.IsNullOrWhiteSpace(escolhida)) SegundaPastaBackup = escolhida;
    }

    [RelayCommand]
    private Task SalvarBackupAsync() => ExecutarBackupAsync(() =>
    {
        _backup!.SalvarConfiguracao(LerPreferenciasBackup());
        AtualizarListaBackup();
        MostrarBackup("Preferências de backup salvas.", false);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task FazerBackupAgoraAsync() => ExecutarBackupAsync(async () =>
    {
        _backup!.SalvarConfiguracao(LerPreferenciasBackup()); // usa a pasta que está na tela
        var info = await _backup.FazerAsync(MotivoBackup.Manual);
        AtualizarListaBackup();
        var falha = _backup.Configuracao.FalhaSegundaCopia;
        if (falha.Length > 0) MostrarBackup($"Backup feito: {info.Nome}. Mas a segunda cópia não saiu: {falha}", true);
        else MostrarBackup($"Backup feito: {info.Nome}" + (SegundaPastaBackup.Trim().Length > 0 ? " (com a segunda cópia)" : ""), false);
    });

    [RelayCommand]
    private Task RestaurarAsync() => ExecutarBackupAsync(async () =>
    {
        ExigirSoEstaJanelaDoNexus();
        var arquivo = BackupSelecionado?.Info.Caminho
                      ?? _dialogos?.EscolherArquivoBackup(_backup!.Configuracao.Pasta);
        if (string.IsNullOrWhiteSpace(arquivo)) return;

        string? senha = null;
        if (_backup!.Servico.PrecisaDeSenha(arquivo))
        {
            senha = _dialogos?.PedirSenha("Senha do backup", "Digite a senha com que este backup foi feito.", confirmar: false);
            if (senha is null) return;
        }

        var (ok, detalhe) = _backup.Servico.ConferirBackup(arquivo, senha);
        if (!ok) throw new RegraDeNegocioException("Esse backup não pode ser restaurado: " + detalhe);

        var pergunta = "Restaurar este backup vai trocar TODOS os dados atuais (produtos, vendas, clientes, caixa) " +
                       "pelos dados dele.\n\nAntes disso o programa guarda uma cópia dos dados de agora, para você poder voltar atrás." +
                       "\n\nO programa será reiniciado. Continuar?";
        if (_dialogos is null || !_dialogos.Confirmar(pergunta)) return;

        var seguranca = await _backup!.Servico.RestaurarAsync(arquivo, _backup.Configuracao.Pasta, senha);
        MostrarBackup("Backup restaurado." + (seguranca is null ? "" : $" Cópia dos dados anteriores: {seguranca.Nome}"), false);
        _dialogos.Reiniciar();
    });

    /// <summary>O programa preenche: o balcão e a Gestão podem estar abertos juntos.</summary>
    public static Func<string?> OutraParteAberta { get; set; } = () => null;

    /// <summary>Verdadeiro quando o programa está no Modo Simulação (8.11); ligado pelo App ao abrir.</summary>
    public static bool EmSimulacao { get; set; }

    private static void ExigirSoEstaJanelaDoNexus()
    {
        if (OutraParteAberta() is { } nome)
            throw new RegraDeNegocioException($"Feche {nome} antes de restaurar um backup: ele troca o banco inteiro.");
    }

    // ------------------------------------------------ backup completo (um arquivo para formatar o PC)

    [RelayCommand]
    private Task CriarBackupCompletoAsync() => ExecutarBackupAsync(async () =>
    {
        if (_dialogos is null) return;
        var destino = _dialogos.EscolherDestinoPacote(PacoteCompleto.NomeSugerido(DateTime.Now));
        if (string.IsNullOrWhiteSpace(destino)) return;
        var senha = _dialogos.PedirSenha("Senha do backup completo",
            "O arquivo guarda tudo (vendas, clientes, certificado e chaves) e fica protegido por esta senha. " +
            "Anote em lugar seguro: sem ela não há como abrir o backup.", confirmar: true);
        if (senha is null) return;

        MostrarBackup("Criando o backup completo...", false);
        var pacote = new PacoteCompleto(CaminhoBanco.Padrao(), NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString() ?? "");
        await pacote.CriarAsync(destino, senha);
        MostrarBackup($"Backup completo salvo em: {destino}", false);
    });

    [RelayCommand]
    private Task RestaurarBackupCompletoAsync() => ExecutarBackupAsync(async () =>
    {
        if (_dialogos is null) return;
        ExigirSoEstaJanelaDoNexus();
        var arquivo = _dialogos.EscolherArquivoPacote();
        if (string.IsNullOrWhiteSpace(arquivo)) return;
        var senha = _dialogos.PedirSenha("Senha do backup completo", "Digite a senha que você definiu ao criar este backup.", confirmar: false);
        if (senha is null) return;

        var resumo = PacoteCompleto.LerResumo(arquivo, senha);
        var pergunta = $"Este backup é de {resumo.CriadoEm:dd/MM/yyyy HH:mm} ({resumo.Arquivos} arquivos além do banco).\n\n" +
                       "Restaurar vai trocar TODOS os dados atuais (vendas, produtos, clientes, anexos, documentos e configurações) pelos dele. " +
                       "O que existe agora fica guardado numa pasta \"antes-da-restauracao\".\n\nO programa será reiniciado. Continuar?";
        if (!_dialogos.Confirmar(pergunta)) return;

        var pasta = await new PacoteCompleto(CaminhoBanco.Padrao()).RestaurarAsync(arquivo, senha);
        MostrarBackup("Backup restaurado." + (pasta is null ? "" : $" Dados anteriores guardados em: {pasta}"), false);
        _dialogos.Reiniciar();
    });
}
