namespace NexusLS.Movel.Celular;

/// <summary>
/// O que o celular pode pedir ao computador da loja (imprimir, avisar o fechamento, desligar).
/// Implementado no App; os testes usam um de mentira, para nunca desligar máquina nenhuma.
/// </summary>
public interface IPcDaLoja
{
    bool VendaEmAndamento { get; }
    Task ImprimirRelatorioAsync(DateTime dia);
    /// <summary>O mesmo que a tela do PC faz depois de fechar: PDF na gaveta e envio para a nuvem.</summary>
    Task DepoisDeFecharCaixaAsync();
    void Desligar(int segundos);
    void CancelarDesligamento();
}
