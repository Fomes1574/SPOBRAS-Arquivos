using System.Globalization;
using System.Text;
using PdfSharp.Pdf.IO;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Avisos antes de editar um documento oficial: assinatura digital no arquivo, aparencia de assinatura no texto
/// (o PDF pode ter sido "impresso" de novo e perdido a assinatura) e codigo de autenticidade do SEI. Os avisos nao
/// bloqueiam: a pessoa decide.
/// </summary>
public static class AvisosPdf
{
    public const string AssinaturaNoArquivo = "Este PDF tem assinatura digital. Na cópia editada, a assinatura deixará de valer.";
    public const string AssinaturaNoTexto = "O texto deste PDF mostra uma assinatura digital (\"assinado de forma digital\" ou \"eletronicamente\"). Na cópia editada, ela não vale como assinatura.";
    public const string CodigoDoSei = "Este documento tem código de autenticidade (SEI). A cópia editada não confere com esse código.";

    public static IReadOnlyList<string> Verificar(string caminho, int maximoDePaginas = 300)
    {
        var avisos = new List<string>();
        try
        {
            using var doc = FerramentasPdf.Abrir(caminho, PdfDocumentOpenMode.Import);
            if (FerramentasPdf.Assinado(doc) || FormulariosComAssinatura(doc))
            {
                avisos.Add(AssinaturaNoArquivo);
            }
        }
        catch (PdfInvalidoException)
        {
            // O motor de desenho tambem tenta abrir; a mensagem certa sai de la.
        }

        using var pdf = DocumentoVisualizado.Abrir(caminho);
        bool textoAssinado = false, sei = false;
        for (int i = 0; i < pdf.Paginas && i < maximoDePaginas && !(textoAssinado && sei); i++)
        {
            string texto = SemAcento(pdf.Texto(i));
            textoAssinado |= texto.Contains("assinado de forma digital") || texto.Contains("assinado digitalmente") || texto.Contains("assinado eletronicamente") || texto.Contains("assinatura eletronica");
            sei |= texto.Contains("codigo verificador") || texto.Contains("codigo crc") || texto.Contains("autenticidade deste documento");
        }

        if (textoAssinado)
        {
            avisos.Add(AssinaturaNoTexto);
        }

        if (sei)
        {
            avisos.Add(CodigoDoSei);
        }

        return avisos;
    }

    private static bool FormulariosComAssinatura(PdfSharp.Pdf.PdfDocument doc)
    {
        var campos = doc.Internals.Catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields");
        if (campos is null)
        {
            return false;
        }

        foreach (var item in campos.Elements)
        {
            var d = item is PdfSharp.Pdf.Advanced.PdfReference r ? r.Value as PdfSharp.Pdf.PdfDictionary : item as PdfSharp.Pdf.PdfDictionary;
            if (d?.Elements.GetName("/FT") == "/Sig" && d.Elements["/V"] is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static string SemAcento(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (char c in texto.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.IsWhiteSpace(c) ? ' ' : c);
            }
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
