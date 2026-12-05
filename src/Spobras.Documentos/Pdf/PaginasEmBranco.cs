namespace Spobras.Documentos.Pdf;

/// <summary>
/// Acha paginas quase em branco (vazias, so com rodape ou uma linha) para a pessoa revisar. Nunca apaga nada:
/// so devolve os numeros (decisao do usuario). Funciona em PDF digital e escaneado, pela tinta da pagina desenhada.
/// </summary>
public static class PaginasEmBranco
{
    /// <summary>
    /// Fracao de pixels escuros abaixo da qual a pagina e marcada: 0,6%. Medido em PDFs reais: uma linha e o rodape
    /// dao cerca de 0,4%; pagina de texto, de 3% para cima; pagina escaneada com conteudo, acima de 1%.
    /// </summary>
    public const double LimiteDeTinta = 0.006;

    /// <summary>Paginas (a partir de 0) com menos tinta que o limite.</summary>
    public static IReadOnlyList<int> Procurar(DocumentoVisualizado pdf, CancellationToken cancelamento = default, IProgress<int>? progresso = null)
    {
        var achadas = new List<int>();
        for (int i = 0; i < pdf.Paginas; i++)
        {
            cancelamento.ThrowIfCancellationRequested();
            if (pdf.Tinta(i) < LimiteDeTinta)
            {
                achadas.Add(i);
            }

            progresso?.Report(i + 1);
        }

        return achadas;
    }
}
