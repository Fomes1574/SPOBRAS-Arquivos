using PdfSharp.Drawing;

namespace Spobras.Documentos.Pdf;

public enum TamanhoLetraCarimbo
{
    Pequeno,
    Medio,
    Grande,
}

/// <summary>
/// Carimbo de identificacao para assinar por cima (no lugar da assinatura no app). Nome, cargo e numero do documento,
/// todos opcionais: linha vazia nao aparece nem deixa espaco. O rotulo do numero e livre (CREA, CPF, RF...) ou nenhum.
/// Nao e assinatura: so identifica quem assina por cima.
/// </summary>
public sealed record CarimboIdentificacao
{
    public string Apelido { get; init; } = "";
    public string Nome { get; init; } = "";
    public string Cargo { get; init; } = "";
    public string RotuloDocumento { get; init; } = "";
    public string NumeroDocumento { get; init; } = "";
    public bool Moldura { get; init; } = true;
    public bool LinhaAssinatura { get; init; } = true;
    public bool Centralizado { get; init; } = true;
    public TamanhoLetraCarimbo Letra { get; init; } = TamanhoLetraCarimbo.Medio;

    public double TamanhoDaLetra => Letra switch
    {
        TamanhoLetraCarimbo.Pequeno => 8,
        TamanhoLetraCarimbo.Grande => 12,
        _ => 10,
    };

    /// <summary>Linhas que saem, na ordem, com o negrito de cada uma. So as preenchidas.</summary>
    public IReadOnlyList<(string Texto, bool Negrito)> Linhas()
    {
        var linhas = new List<(string, bool)>();
        if (!string.IsNullOrWhiteSpace(Nome))
        {
            linhas.Add((Nome.Trim(), true));
        }

        if (!string.IsNullOrWhiteSpace(Cargo))
        {
            linhas.Add((Cargo.Trim(), false));
        }

        if (!string.IsNullOrWhiteSpace(NumeroDocumento))
        {
            string rotulo = RotuloDocumento.Trim().TrimEnd(':');
            linhas.Add((rotulo.Length == 0 ? NumeroDocumento.Trim() : $"{rotulo}: {NumeroDocumento.Trim()}", false));
        }

        return linhas;
    }

    private double Respiro => TamanhoDaLetra * 0.6;
    private double EspacoDeAssinar => TamanhoDaLetra * 3.2;
    private double Passo => TamanhoDaLetra * 1.25;

    /// <summary>Tamanho natural, em pontos (sem esticar).</summary>
    public (double Largura, double Altura) Medir()
    {
        FontesPdf.Garantir();
        using var g = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
        double largura = TamanhoDaLetra * 14; // espaco minimo para a assinatura
        foreach (var (texto, negrito) in Linhas())
        {
            largura = Math.Max(largura, g.MeasureString(texto, Fonte(negrito)).Width);
        }

        double altura = EspacoDeAssinar + (LinhaAssinatura ? Respiro : 0) + Linhas().Count * Passo;
        return (largura + 2 * Respiro, altura + 2 * Respiro);
    }

    private XFont Fonte(bool negrito) => new(FontesPdf.Familia, TamanhoDaLetra, negrito ? XFontStyleEx.Bold : XFontStyleEx.Regular);

    /// <summary>Desenha no retangulo pedido; se ele for diferente do natural, o carimbo inteiro escala (sem deformar).</summary>
    public void Desenhar(XGraphics g, XRect area)
    {
        var (w, h) = Medir();
        double escala = Math.Min(area.Width / w, area.Height / h);
        var estado = g.Save();
        g.TranslateTransform(area.X + (area.Width - w * escala) / 2, area.Y + (area.Height - h * escala) / 2);
        g.ScaleTransform(escala);
        var caneta = new XPen(XColors.Black, 0.8);
        if (Moldura)
        {
            g.DrawRectangle(caneta, 0.4, 0.4, w - 0.8, h - 0.8);
        }

        double y = Respiro + EspacoDeAssinar;
        if (LinhaAssinatura)
        {
            g.DrawLine(caneta, Respiro, y, w - Respiro, y);
            y += Respiro;
        }

        foreach (var (texto, negrito) in Linhas())
        {
            var fonte = Fonte(negrito);
            var formato = Centralizado ? XStringFormats.TopCenter : XStringFormats.TopLeft;
            g.DrawString(texto, fonte, XBrushes.Black, new XRect(Respiro, y, w - 2 * Respiro, Passo), formato);
            y += Passo;
        }

        g.Restore(estado);
    }
}
