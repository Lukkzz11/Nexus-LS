using NexusLS.Core.Diagnostico;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.Impressao;
using NexusLS.Core.Data;
using NexusLS.Core.Services;

namespace NexusLS.App;

/// <summary>
/// Ponto único onde os serviços são criados (a "raiz de composição"). É um objeto comum, não estático:
/// quem precisa de serviços recebe este objeto (ou o serviço) pelo construtor. O programa cria UM só,
/// em <see cref="App.Servicos"/>; testes podem criar outro apontando para um banco de teste.
/// </summary>
public sealed class ContainerDeServicos
{
    private readonly System.Net.Http.HttpClient _httpFirebase = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly System.Net.Http.HttpClient _httpAtualizacao = new() { Timeout = TimeSpan.FromSeconds(20) };

    public ProdutoService Produtos { get; }
    public EstoqueService Estoque { get; }
    public VendaService Vendas { get; }
    /// <summary>Venda atacadista rápida: achar o produto e relatório só do atacado.</summary>
    public AtacadoRapidoService AtacadoRapido { get; }
    public RelatorioAtacado RelatorioAtacado { get; }
    public TrocaService Trocas { get; }
    public NexusLS.Core.Etiquetas.ModeloEtiquetaStore ModelosEtiqueta { get; }
    public CaixaService Caixa { get; }
    public NexusLS.Core.Pagamentos.ConfiguracaoPagamentosStore PagamentosConfig { get; }
    public NexusLS.Core.Pagamentos.RepositorioPixSqlite PixRepo { get; }
    public NexusLS.Core.Pagamentos.ServicoPix Pix { get; }
    public NexusLS.Core.Pagamentos.ReceptorWebhookPix WebhookPix { get; }
    public NexusLS.Core.Services.MesclaProdutos Mescla { get; }
    public ClienteService Clientes { get; }
    public MensagensClientesService MensagensClientes { get; }
    public ModelosMensagensStore ModelosMensagens { get; }
    public TituloPrazoService TitulosPrazo { get; }
    public ConfiguracaoService Configuracao { get; }
    public InicioService Inicio { get; }
    public NexusLS.Core.Consultor.ConsultorNexus Consultor { get; }
    public RelatorioService Relatorios { get; }
    public RelatorioCaixaPeriodoService RelatorioCaixa { get; }
    public DemonstrativoService Demonstrativo { get; }
    public DesempenhoService Desempenho { get; }
    public ResumoVendasService ResumoVendas { get; }
    public ProducaoService Producao { get; }
    public PlanilhasService Planilhas { get; }
    public AgendaService Agenda { get; }
    public SecretariaService Secretaria { get; }
    public FinanceiroService Financeiro { get; }
    public CategoriaFinanceiraService CategoriasFinanceiras { get; }
    public FornecedorService Fornecedores { get; }
    public CompraService Compras { get; }
    public PedidoService Pedidos { get; }
    public OrcamentoService Orcamentos { get; }
    public FuncionarioService Funcionarios { get; }
    public FuncionarioExtrasService FuncionarioExtras { get; }
    public ComprovanteService Comprovantes { get; }
    public CarteiraService Carteira { get; }
    public AtividadeService Atividades { get; }
    public ContaFinanceiraService ContasFinanceiras { get; }
    public LiquidacaoCartaoService Cartoes { get; }
    public ChequeService Cheques { get; }
    public ChequeEmitidoService ChequesEmitidos { get; }
    public AnexoService AnexosEmpresa { get; }

    /// <summary>A gaveta de documentos da Gestão (PDFs de cupons, relatórios, notas e comprovantes).</summary>
    public NexusLS.Core.Gaveta.GavetaService Gaveta { get; }
    public LancamentoEmpresaService LancamentosEmpresa { get; }
    public RelatorioFinanceiroService RelatorioFinanceiro { get; }
    public RelatorioProdutosService RelatorioProdutos { get; }
    public PosicaoFinanceiraService Posicao { get; }
    public CupomService Cupons { get; }
    public NexusLS.Core.Backup.GestorBackup Backup { get; }
    public NexusLS.Core.Backup.SenhaDosBackups SenhaDosBackups { get; }
    public NexusLS.Core.Seguranca.ConfiguracaoSegurancaStore Seguranca { get; }
    public ComissaoService Comissoes { get; }
    public PacoteContador Contador { get; }
    public NexusLS.Core.Atualizacao.AtualizadorService Atualizador { get; }
    public NexusLS.App.ViewModels.AtualizacaoViewModel Atualizacao { get; }
    public LimpezaService Limpeza { get; }
    public RetencaoService Retencao { get; }
    public NexusLS.Core.Sincronizacao.Firebase.ConfiguracaoFirebaseStore Firebase { get; }
    public NexusLS.Core.Sincronizacao.SincronizacaoRepositorio SincronizacaoRepo { get; }
    public NexusLS.Core.Sincronizacao.IDestinoCatalogo DestinoCatalogo { get; }
    public NexusLS.Core.Sincronizacao.SincronizadorCatalogo Sincronizador { get; }
    public FotoProdutoService Fotos { get; }
    public NexusLS.Core.Google.GoogleDriveBackup Google { get; }
    public NexusLS.Core.Google.EnviadorPdfDrive PdfsNoDrive { get; }
    public NexusLS.Core.Google.GoogleStore GoogleArmazem { get; }
    public NexusLS.Core.Google.AgendaGoogle AgendaNoGoogle { get; }
    public PreferenciasStore Preferencias { get; }
    public NexusLS.Core.Vitrine.VitrineStore Vitrine { get; }
    public NexusLS.Core.Vitrine.IPublicadorVitrine PublicadorVitrine { get; }
    public NexusLS.Core.Vitrine.ServicoCatalogoWeb CatalogoWeb { get; }
    public RascunhoService Rascunho { get; }
    /// <summary>O pedido da Venda atacadista rápida em montagem (arquivo próprio, não mistura com o rascunho do PDV).</summary>
    public RascunhoService RascunhoAtacado { get; }
    public IDbContextFactory<PdvDbContext> FabricaBanco { get; }
    public NexusLS.Core.Sincronizacao.Firebase.GestorLogin Login { get; }
    public NexusLS.Core.Sincronizacao.ProcessadorFila Fila { get; }
    public NexusLS.Core.Sincronizacao.Operacional.ConfiguracaoOperacionalStore Operacional { get; }
    public NexusLS.Core.Sincronizacao.Operacional.ProcessadorFilaOperacional FilaOperacional { get; }
    public NexusLS.App.ViewModels.SincronizacaoViewModel Sincronizacao { get; }
    public NexusLS.Core.Importacao.Erp.ConfiguracaoErpStore ErpConfig { get; }
    public NexusLS.Core.Importacao.Erp.ContaErp ContaErp { get; }
    public Func<NexusLS.Core.Importacao.Erp.ImportadorErp> CriarImportadorErp { get; }
    public NexusLS.Core.Importacao.Erp.EnvioErpAutomatico EnvioErpAuto { get; }
    public NexusLS.Core.Importacao.Erp.ImportacaoErpAutomatica ImportacaoErpAuto { get; }
    /// <summary>Sincronizar com a nuvem quando o usuário pede (ao abrir, no botão do Estoque, depois de salvar um cadastro).</summary>
    public NexusLS.Core.Importacao.Erp.SincronizadorNuvem SincronizadorNuvem { get; }
    public PrecoLojaService PrecosLoja { get; }
    public NexusLS.Core.Sincronizacao.Nuvem.CacheNuvemLoja CacheNuvem { get; }
    public NexusLS.Core.Sincronizacao.Nuvem.ServicoNuvemLoja NuvemLoja { get; }

    private NexusLS.App.Celular.ServidorCelularNoNexus? _celular;

    /// <summary>"Abrir no celular" (docs/NEXUS_MOBILE.md 24): criado só quando alguém abre a janela; o servidor só liga aí.</summary>
    public NexusLS.App.Celular.ServidorCelularNoNexus Celular
    {
        get
        {
            if (_celular is null)
            {
                _celular = new(FabricaBanco);
                _celular.Opcoes.Pc = new NexusLS.App.Celular.PcDaLoja(this);
            }
            return _celular;
        }
    }

    /// <summary>Ao fechar o Nexus: derruba os celulares e desliga o servidor (se chegou a ser usado).</summary>
    public void EncerrarCelular()
    {
        var c = _celular;
        if (c is null) return;
        try { c.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(4)); }
        catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("encerrar o acesso pelo celular", ex); }
    }

    public ContainerDeServicos(DbContextOptions<PdvDbContext> opcoesBanco)
    {
        var fabrica = new FabricaContexto(opcoesBanco);
        FabricaBanco = fabrica;

        Produtos = new(fabrica);
        Mescla = new(fabrica);
        Estoque = new(fabrica);
        Planilhas = new(fabrica, Produtos, Estoque);
        Vendas = new(fabrica);
        AtacadoRapido = new(Produtos);
        RelatorioAtacado = new(fabrica);
        Trocas = new(fabrica);
        ModelosEtiqueta = new(NexusLS.Core.Etiquetas.ModeloEtiquetaStore.CaminhoPadrao());
        Caixa = new(fabrica);
        PagamentosConfig = new(NexusLS.Core.Pagamentos.ConfiguracaoPagamentosStore.CaminhoPadrao(), new NexusLS.App.Seguranca.ProtetorDpapi());
        PixRepo = new(fabrica);
        var httpPix = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        Pix = new(
            new NexusLS.Core.Pagamentos.IGatewayPix[]
            {
                new NexusLS.Core.Pagamentos.MercadoPagoGateway(httpPix, () => PagamentosConfig.Token(),
                    () => PagamentosConfig.Ler().EmailPagador, () => PagamentosConfig.Ler().ValidadeMinutos)
            },
            PixRepo,
            () => new[] { PagamentosConfig.Ler().TarifaMercadoPago() });
        WebhookPix = new(Pix, PagamentosConfig.Ler().WebhookPorta);
        WebhookPix.Iniciar();   // se a porta estiver ocupada o Pix segue funcionando pela consulta periódica
        Clientes = new(fabrica) { ExigirDocumentoNaTela = true };
        MensagensClientes = new(fabrica);
        ModelosMensagens = new(ModelosMensagensStore.CaminhoPadrao());
        TitulosPrazo = new(fabrica);
        Configuracao = new(fabrica);
        Inicio = new(fabrica);
        Consultor = new(fabrica, new NexusLS.Core.Consultor.DispensasConsultorStore(NexusLS.Core.Consultor.DispensasConsultorStore.CaminhoPadrao()));
        Relatorios = new(fabrica);
        RelatorioCaixa = new(fabrica);
        Demonstrativo = new(fabrica);
        Desempenho = new(fabrica);
        ResumoVendas = new(fabrica);
        Producao = new(fabrica, Produtos);
        Agenda = new(fabrica);
        Secretaria = new(fabrica);
        Financeiro = new(fabrica);
        CategoriasFinanceiras = new(fabrica);
        Fornecedores = new(fabrica);
        Compras = new(fabrica);
        Pedidos = new(fabrica);
        Orcamentos = new(fabrica);
        Funcionarios = new(fabrica);
        FuncionarioExtras = new(fabrica);
        Comprovantes = new(fabrica);
        Comissoes = new(fabrica);
        Carteira = new(fabrica, null, (de, ate) => Comissoes.VendidoPorVendedorAsync(de, ate), new NexusLS.App.Seguranca.ProtetorDpapi());
        Contador = new(fabrica);
        Atividades = new(fabrica);
        ContasFinanceiras = new(fabrica);
        Cartoes = new(fabrica);
        Cheques = new(fabrica);
        ChequesEmitidos = new(fabrica);
        AnexosEmpresa = new(fabrica, AnexoService.PastaPadrao(CaminhoBanco.Padrao()));
        Gaveta = new(AnexoService.PastaPadrao(CaminhoBanco.Padrao()));
        NexusLS.Core.Pdf.DocumentosPdf.ConversorLogo = NexusLS.App.Impressao.LogoParaPdf.Converter;
        NexusLS.Core.Pdf.CsvParaPdf.ProvedorLoja = () => Task.Run(() => Configuracao.ObterAsync()).GetAwaiter().GetResult();
        NexusLS.Core.Pdf.CsvParaPdf.AoGerar = (nome, bytes) => Gaveta.Salvar(nome.StartsWith("nota-", StringComparison.OrdinalIgnoreCase) || nome.StartsWith("comprovante", StringComparison.OrdinalIgnoreCase) ? NexusLS.Core.Gaveta.CategoriaGaveta.Cupons : NexusLS.Core.Gaveta.CategoriaGaveta.Relatorios, nome, bytes);
        LancamentosEmpresa = new(fabrica, AnexosEmpresa);
        RelatorioFinanceiro = new(fabrica);
        RelatorioProdutos = new(fabrica);
        Posicao = new(fabrica);
        Cupons = new(fabrica, Configuracao, new ImpressoraWindows(), Gaveta);
        Seguranca = new(NexusLS.Core.Seguranca.ConfiguracaoSegurancaStore.CaminhoPadrao());
        SenhaDosBackups = new(NexusLS.Core.Backup.SenhaDosBackups.CaminhoPadrao(), new NexusLS.App.Seguranca.ProtetorDpapi());
        Backup = new(
            new NexusLS.Core.Backup.BackupService(CaminhoBanco.Padrao()) { Senha = SenhaDosBackups.Obter },
            new NexusLS.Core.Backup.ConfiguracaoBackupStore(NexusLS.Core.Backup.ConfiguracaoBackupStore.CaminhoPadrao()));
        Atualizador = new(
            new NexusLS.Core.Atualizacao.FonteGitHub(_httpAtualizacao, NexusLS.Core.Atualizacao.ConfiguracaoAtualizacao.Repositorio()),
            NexusLS.Core.Atualizacao.AtualizadorService.PastaPadrao(),
            NexusLS.Core.Atualizacao.VersaoPrograma.Atual());
        NexusLS.Core.Backup.CopiaAntesDeImportar.Gancho = () => Backup.FazerAsync(NexusLS.Core.Backup.MotivoBackup.PreImportacao);
        Atualizacao = new(Atualizador, NexusLS.App.AplicadorDeAtualizacao.AplicarEReiniciarAsync);
        Limpeza = new(fabrica,
            async () => (await Backup.FazerAsync(NexusLS.Core.Backup.MotivoBackup.PreLimpeza)).Caminho);
        Retencao = new(fabrica);
        // Guarda a última resposta do GitHub em disco: pergunta "mudou?" (não gasta o limite por hora) e usa a cópia se o limite estourar.
        NexusLS.Core.Atualizacao.FonteGitHub.PastaPadraoDoCache = System.IO.Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "cache-releases");
        Firebase = new(NexusLS.Core.Sincronizacao.Firebase.ConfiguracaoFirebaseStore.CaminhoPadrao(), new NexusLS.App.Seguranca.ProtetorDpapi());
        SincronizacaoRepo = new(fabrica);
        DestinoCatalogo = new NexusLS.Core.Sincronizacao.Firebase.DestinoFirestoreConfiguravel(Firebase, _httpFirebase);
        Sincronizador = new(SincronizacaoRepo, DestinoCatalogo);
        Vitrine = new(NexusLS.Core.Vitrine.VitrineStore.CaminhoPadrao());
        PublicadorVitrine = new NexusLS.Core.Vitrine.PublicadorVitrineConfiguravel(Firebase, _httpFirebase);
        Preferencias = new(PreferenciasStore.CaminhoPadrao());
        CatalogoWeb = new(Produtos, Configuracao, new NexusLS.Core.Vitrine.VitrineCompletaStore(NexusLS.Core.Vitrine.VitrineCompletaStore.CaminhoPadrao()),
            NexusLS.Core.Vitrine.ServicoCatalogoWeb.PastaImagensPadrao(),
            new NexusLS.Core.Sincronizacao.Firebase.EnviadorFotoConfiguravel(Firebase, _httpFirebase),
            (NexusLS.Core.Vitrine.IPublicadorVitrineCompleta)PublicadorVitrine);
        // Nuvem das lojas (envio manual): preços por loja ficam numa tabela local; o PDV usa o preço da loja quando existe.
        PrecosLoja = new(fabrica);
        CacheNuvem = new(NexusLS.Core.Sincronizacao.Nuvem.CacheNuvemLoja.CaminhoAoLadoDoBanco(CaminhoBanco.Padrao()));
        var fabricaNuvem = new NexusLS.Core.Sincronizacao.Nuvem.FabricaClienteNuvemLoja(Firebase, CacheNuvem, _httpFirebase);
        NuvemLoja = new(fabrica, fabricaNuvem.Criar, CacheNuvem,
            () => { var c = Seguranca.Carregar(); return (c.LojaId, c.LojaNome); }, PrecosLoja,
            () => NexusLS.App.Seguranca.Sessao.EhAdministrador, () => NexusLS.App.Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.Financeiro),
            NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString());
        Carrinho.PrecoDaLojaPadrao = PrecosLoja.PrecoDe;
        _ = PrecosLoja.RecarregarAsync();
        NexusLS.App.Seguranca.Alcada.Config = () => Seguranca.Carregar();
        NexusLS.App.Seguranca.Alcada.Solicitar = NexusLS.App.Seguranca.Alcada.PedirNaTela;
        NexusLS.App.ViewModels.PdvViewModel.DescontoPorPecaPadrao = () => Preferencias.Carregar().DescontoPorPecaCentavos;
        var googleStore = new NexusLS.Core.Google.GoogleStore(NexusLS.Core.Google.GoogleStore.CaminhoPadrao(), new NexusLS.App.Seguranca.ProtetorDpapi());
        // Drive com tempo longo: o envio de um backup grande passava dos 30 s do _httpFirebase e falhava com "demorou demais".
        var httpDrive = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        var googleAuth = new NexusLS.Core.Google.GoogleOAuth(_httpFirebase, googleStore);
        Google = new(googleStore, googleAuth, new NexusLS.Core.Google.DriveRest(httpDrive, googleAuth));
        GoogleArmazem = googleStore;
        PdfsNoDrive = new(NexusLS.Core.Google.EnviadorPdfDrive.PastaPadrao(), () => googleStore.Carregar().EnviarPdfs, () => googleStore.Carregar().Conectado,
            NexusLS.Core.Google.EnviadorPdfDrive.ViaDrive(new NexusLS.Core.Google.DriveRest(httpDrive, googleAuth)));
        NexusLS.Core.Pdf.DocumentosPdf.AoEnviarAoDrive = (pastas, nome, bytes) => PdfsNoDrive.Enfileirar(pastas, nome, bytes);
        AgendaNoGoogle = new(googleStore, new NexusLS.Core.Google.CalendarRest(_httpFirebase, googleAuth));
        Fotos = new(fabrica, new NexusLS.App.Imagens.ProcessadorImagemWpf(), FotoProdutoService.PastaPadrao(),
            new NexusLS.Core.Sincronizacao.Firebase.EnviadorFotoConfiguravel(Firebase, _httpFirebase));
        // Comprovante do WhatsApp com a foto de cada produto; PDFs de cobrança com o QR do Pix.
        NexusLS.Core.Pdf.ComprovanteEstreito.CarregarFoto = arquivo =>
            Fotos.CaminhoDe(arquivo) is { } c && System.IO.File.Exists(c) ? NexusLS.App.Impressao.LogoParaPdf.Converter(System.IO.File.ReadAllBytes(c)) : null;
        NexusLS.Core.Pdf.PdfsDoNexus.GeradorQr = NexusLS.App.Impressao.QrParaPdf.Matriz;
        NexusLS.Core.Pdf.PdfsDoNexus.Padrao = new NexusLS.Core.Pdf.PdfsDoNexus(fabrica);
        NexusLS.Core.Pdf.PdfsDoNexus.MetaAtual = () => new NexusLS.Core.Metas.ConfiguracaoMetaStore(NexusLS.Core.Metas.ConfiguracaoMetaStore.CaminhoPadrao()).Ler();
        NexusLS.Core.Pdf.PdfsDoNexus.SegurancaAtual = () => Seguranca.Carregar();
        var protetor = new NexusLS.App.Seguranca.ProtetorDpapi();
        Operacional = new(NexusLS.Core.Sincronizacao.Operacional.ConfiguracaoOperacionalStore.CaminhoPadrao());
        Login = new(Firebase, _httpFirebase, new NexusLS.Core.Sincronizacao.Firebase.SessaoStore(NexusLS.Core.Sincronizacao.Firebase.SessaoStore.CaminhoPadrao()), protetor,
            operacional: Operacional);
        var destinoFila = new NexusLS.Core.Sincronizacao.Firebase.DestinoFilaFirestore(Login, Firebase, _httpFirebase, DestinoCatalogo);
        Fila = new(fabrica, SincronizacaoRepo, destinoFila);
        var destinoOperacional = new NexusLS.Core.Sincronizacao.Operacional.DestinoOperacionalConfiguravel(Operacional, Login, _httpFirebase);
        FilaOperacional = new(fabrica, new NexusLS.Core.Sincronizacao.Operacional.MontadorOperacional(fabrica), destinoOperacional);
        Sincronizacao = new(new NexusLS.Core.Sincronizacao.MonitorSincronizacao(Fila, () => Login.Configurado, () => destinoFila.PodeEnviar,
                FilaOperacional, () => destinoOperacional.PodeEnviar), Login,
            () => NexusLS.App.Seguranca.Sessao.Atual?.Nome);
        ErpConfig = new(NexusLS.Core.Importacao.Erp.ConfiguracaoErpStore.CaminhoPadrao());
        ContaErp = new(ErpConfig, _httpFirebase, protetor);
        CriarImportadorErp = () => new NexusLS.Core.Importacao.Erp.ImportadorErp(fabrica, ContaErp.CriarFonte());
        // Envio automático ao ERP: a cada 30 s, se algo foi gravado no banco, manda só o que mudou (precisa estar ligado e com a conta do ERP aberta).
        EnvioErpAuto = new(() => ErpConfig.Carregar(), async ct =>
            !ContaErp.Conectada && !await ContaErp.RestaurarAsync(ct) ? null
                : new NexusLS.Core.Importacao.Erp.EnviadorErp(fabrica, ErpConfig.Carregar(), ContaErp.CriarDestinoGravacao()),
            () => PdvDbContext.Alteracoes);
        // Busca automática do ERP (o que outro PC fez): depois do envio, para o que é daqui subir antes de descer o que é de lá.
        ImportacaoErpAuto = new(() => ErpConfig.Carregar(), async ct =>
            !ContaErp.Conectada && !await ContaErp.RestaurarAsync(ct) ? null : CriarImportadorErp(),
            async ct =>
            {
                await using var db = fabrica.CreateDbContext();
                return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(db.ImportacaoErpCursores, ct);
            });
        SincronizadorNuvem = new(() => ErpConfig.Carregar(),
            async ct => !ContaErp.Conectada && !await ContaErp.RestaurarAsync(ct) ? null
                : new NexusLS.Core.Importacao.Erp.EnviadorErp(fabrica, ErpConfig.Carregar(), ContaErp.CriarDestinoGravacao()),
            async ct => !ContaErp.Conectada && !await ContaErp.RestaurarAsync(ct) ? null : CriarImportadorErp(),
            async ct =>
            {
                await using var db = fabrica.CreateDbContext();
                return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(db.ImportacaoErpCursores, ct);
            }, EnvioErpAuto, ImportacaoErpAuto);
        _ = Task.Run(async () =>
        {
            // PC que já estava conectado antes desta versão: liga o envio agora (só com o login ainda válido).
            try
            {
                var c = ErpConfig.Carregar();
                if (c.EstaCompleta && !c.GravacaoAtivada && !c.EnvioDesligado && await ContaErp.RestaurarAsync() && c.LigarEnvioAoConectar())
                {
                    ErpConfig.Salvar(c);
                    RegistroDeLog.Info("Envio à nuvem ligado neste computador (já estava conectado).");
                }
            }
            catch (Exception erro) { RegistroDeLog.Falha("ligar o envio deste computador", erro); }

            try { await PdfsNoDrive.ProcessarAsync(); }
            catch (Exception erro) { RegistroDeLog.Falha("enviar PDFs pendentes ao Drive", erro); }

            using var relogio = new PeriodicTimer(TimeSpan.FromSeconds(30));
            var voltas = 0;
            while (await relogio.WaitForNextTickAsync())
            {
                if (++voltas % 10 == 0)
                {
                    try { await PdfsNoDrive.ProcessarAsync(); }
                    catch (Exception erro) { RegistroDeLog.Falha("enviar PDFs pendentes ao Drive", erro); }
                }
                if (NexusLS.App.Aparencia.GerenciadorDeDesempenho.AdiarTarefaDeFundo("envio-erp")) continue;   // muito leve: espera a venda acabar
                try { await EnvioErpAuto.TentarAsync(); }
                catch (Exception erro) { /* o envio automático nunca derruba o programa; a próxima volta tenta de novo */ RegistroDeLog.Falha("envio automático ao ERP", erro); }
                try { await ImportacaoErpAuto.TentarAsync(); }
                catch (Exception erro) { RegistroDeLog.Falha("busca automática do ERP", erro); }
            }
        });
        Rascunho = new(new RascunhoStore(RascunhoStore.CaminhoPadrao()), fabrica);
        RascunhoAtacado = new(new RascunhoStore(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(RascunhoStore.CaminhoPadrao())!, "rascunho-atacado.json")), fabrica);
    }
}
