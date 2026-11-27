using PdfSharp.Fonts;
using SkiaSharp;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Fontes para o texto que o app escreve em PDF (numeracao de paginas). Usa as fontes instaladas no
/// computador, pelo SkiaSharp, para funcionar igual no Windows e nos testes.
/// </summary>
public sealed class FontesPdf : IFontResolver
{
    public const string Familia = "Arquivos SPOBRAS";

    /// <summary>
    /// Fonte do relatorio fotografico: Carlito (licenca OFL, medidas iguais as da Calibri do Excel), embutida no app.
    /// Igual no computador, no celular e nos testes, e com as mesmas larguras da conta do plano (TextoMedido).
    /// </summary>
    public const string FamiliaDoRelatorio = "SPOBRAS Relatorio";

    private static readonly Lazy<byte[]> CarlitoRegular = new(() => Embutida("SpobrasRelatorio-Regular.ttf"));
    private static readonly Lazy<byte[]> CarlitoNegrito = new(() => Embutida("SpobrasRelatorio-Bold.ttf"));

    /// <summary>Arquivo da fonte do relatorio (os testes conferem as letras e as larguras).</summary>
    internal static byte[] FonteDoRelatorio(bool negrito) => negrito ? CarlitoNegrito.Value : CarlitoRegular.Value;

    private static byte[] Embutida(string nome)
    {
        using var fluxo = typeof(FontesPdf).Assembly.GetManifestResourceStream("Spobras.Documentos.Fontes." + nome)
            ?? throw new PdfInvalidoException("A fonte do relatório não foi encontrada no app.");
        using var copia = new MemoryStream();
        fluxo.CopyTo(copia);
        return copia.ToArray();
    }
    private static readonly string[] Preferidas = ["Segoe UI", "Arial", "Inter", "Roboto", "DejaVu Sans", "Liberation Sans", "FreeSans"];
    private static readonly Lazy<byte[]> Regular = new(() => Carregar(SKFontStyle.Normal));
    private static readonly Lazy<byte[]> Negrito = new(() => Carregar(SKFontStyle.Bold));
    private static readonly object Trava = new();

    public static void Garantir()
    {
        lock (Trava)
        {
            GlobalFontSettings.FontResolver ??= new FontesPdf();
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        // A Carlito embutida nao tem italico: o PDF inclina a letra (as larguras continuam as da conta do plano).
        familyName == FamiliaDoRelatorio ? new(bold ? "carlito-negrito" : "carlito-regular", false, italic)
        : !bold ? new("spobras-regular")
        : NegritoDeVerdade.Value ? new("spobras-negrito")
        : new("spobras-regular", mustSimulateBold: true, mustSimulateItalic: false);

    /// <summary>
    /// No Android a Roboto e uma fonte variavel: o negrito vem no mesmo arquivo da regular. Nesse caso o PDF simula
    /// o negrito, senao titulos sairiam sem destaque.
    /// </summary>
    private static readonly Lazy<bool> NegritoDeVerdade = new(() => !Negrito.Value.AsSpan().SequenceEqual(Regular.Value));

    public byte[]? GetFont(string faceName) => faceName switch
    {
        "carlito-regular" => CarlitoRegular.Value,
        "carlito-negrito" => CarlitoNegrito.Value,
        "spobras-negrito" => Negrito.Value,
        _ => Regular.Value,
    };

    private static byte[] Carregar(SKFontStyle estilo)
    {
        foreach (string nome in Preferidas)
        {
            using var face = SKFontManager.Default.MatchFamily(nome, estilo);
            if (face is not null && face.FamilyName.Equals(nome, StringComparison.OrdinalIgnoreCase) && Ler(face) is { } dados)
            {
                return dados;
            }
        }

        using var padrao = SKTypeface.FromFamilyName(null, estilo) ?? SKTypeface.Default;
        return Ler(padrao) ?? throw new PdfInvalidoException("Nenhuma fonte encontrada neste computador para escrever no PDF.");
    }

    private static byte[]? Ler(SKTypeface face)
    {
        using var fluxo = face.OpenStream(out _);
        if (fluxo is null || !fluxo.HasLength || fluxo.Length == 0)
        {
            return null;
        }

        var dados = new byte[fluxo.Length];
        int lidos = fluxo.Read(dados, dados.Length);
        // Fontes .otf com contornos CFF ou colecoes .ttc nao servem para o PDFsharp: so TrueType simples.
        return lidos == dados.Length && dados.Length > 4 && (dados[0] == 0 && dados[1] == 1 || dados[0] == 't' && dados[1] == 'r') ? dados : null;
    }
}
