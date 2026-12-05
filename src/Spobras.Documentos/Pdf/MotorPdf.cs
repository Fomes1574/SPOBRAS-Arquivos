using System.Runtime.InteropServices;

namespace Spobras.Documentos.Pdf;

/// <summary>Pagina desenhada em BGRA (32 bits, fundo branco), pronta para virar imagem na tela.</summary>
public sealed record PaginaDesenhada(int Largura, int Altura, int Passo, byte[] Pixels);

/// <summary>Trecho achado na busca: pagina (a partir de 0) e retangulos em pontos, com origem no alto a esquerda da pagina como aparece.</summary>
public sealed record ResultadoBusca(int Pagina, IReadOnlyList<RetanguloPdf> Retangulos);

public readonly record struct RetanguloPdf(double X, double Y, double Largura, double Altura);

/// <summary>
/// PDF aberto para ver: desenha paginas, mede, busca texto e mede a tinta (pagina quase em branco). Usa o PDFium
/// (motor do Chrome, pacote bblanchon.PDFium). O PDFium nao aceita chamadas ao mesmo tempo: tudo passa por uma trava.
/// O arquivo e lido para a memoria e nunca e alterado.
/// </summary>
public sealed class DocumentoVisualizado : IDisposable
{
    private static readonly Lock Trava = new();
    private static bool _iniciado;

    private IntPtr _doc;
    private IntPtr _memoria;
    private readonly (double Largura, double Altura)[] _tamanhos;

    private DocumentoVisualizado(IntPtr doc, IntPtr memoria, int paginas)
    {
        _doc = doc;
        _memoria = memoria;
        _tamanhos = new (double, double)[paginas];
        for (int i = 0; i < paginas; i++)
        {
            Nativo.FPDF_GetPageSizeByIndexF(doc, i, out var t);
            _tamanhos[i] = (t.Largura, t.Altura);
        }
    }

    public int Paginas => _tamanhos.Length;

    /// <summary>Tamanho da pagina em pontos, como aparece (ja com o giro gravado no PDF).</summary>
    public (double Largura, double Altura) Tamanho(int pagina) => _tamanhos[pagina];

    /// <summary>Abre o PDF. Senha, arquivo danificado ou que nao e PDF dao <see cref="PdfInvalidoException"/>.</summary>
    public static DocumentoVisualizado Abrir(string caminho)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfInvalidoException($"Não foi possível abrir \"{Path.GetFileName(caminho)}\": {ex.Message}");
        }

        return Abrir(bytes, Path.GetFileName(caminho));
    }

    public static DocumentoVisualizado Abrir(byte[] bytes, string nome)
    {
        lock (Trava)
        {
            if (!_iniciado)
            {
                Nativo.FPDF_InitLibrary();
                _iniciado = true;
            }

            // O PDFium le direto da memoria enquanto o documento estiver aberto: a copia fica fora do coletor.
            IntPtr memoria = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
            Marshal.Copy(bytes, 0, memoria, bytes.Length);
            IntPtr doc = Nativo.FPDF_LoadMemDocument64(memoria, (nuint)bytes.Length, null);
            if (doc == IntPtr.Zero)
            {
                uint erro = Nativo.FPDF_GetLastError();
                Marshal.FreeHGlobal(memoria);
                throw new PdfInvalidoException(erro == 4
                    ? $"\"{nome}\" é protegido por senha. O app não abre PDF protegido."
                    : $"\"{nome}\" não pôde ser aberto como PDF (arquivo danificado ou de outro tipo).");
            }

            int paginas = Nativo.FPDF_GetPageCount(doc);
            return new DocumentoVisualizado(doc, memoria, paginas);
        }
    }

    /// <summary>
    /// Desenha a pagina na escala pedida (1 = 72 pontos por polegada), com giro extra de 0, 90, 180 ou 270 graus
    /// (o da edicao, alem do gravado no PDF). O lado maior fica limitado para nao estourar a memoria (prancha A1 a 800%).
    /// </summary>
    public PaginaDesenhada Desenhar(int pagina, double escala, int giro = 0, int ladoMaximo = 8000)
    {
        var (w, h) = _tamanhos[pagina];
        int quartos = ((giro / 90) % 4 + 4) % 4;
        if (quartos % 2 == 1)
        {
            (w, h) = (h, w);
        }

        escala = Math.Min(escala, ladoMaximo / Math.Max(w, h));
        int largura = Math.Max(1, (int)Math.Round(w * escala));
        int altura = Math.Max(1, (int)Math.Round(h * escala));

        lock (Trava)
        {
            Vivo();
            IntPtr pag = Nativo.FPDF_LoadPage(_doc, pagina);
            if (pag == IntPtr.Zero)
            {
                return Branca(largura, altura);
            }

            IntPtr bmp = Nativo.FPDFBitmap_Create(largura, altura, 1);
            if (bmp == IntPtr.Zero)
            {
                Nativo.FPDF_ClosePage(pag);
                throw new OutOfMemoryException("Sem memória para desenhar a página.");
            }

            try
            {
                Nativo.FPDFBitmap_FillRect(bmp, 0, 0, largura, altura, 0xFFFFFFFF);
                // Anotacoes e campos de formulario com aparencia saem como no papel.
                Nativo.FPDF_RenderPageBitmap(bmp, pag, 0, 0, largura, altura, quartos, 0x01); // anotacoes; BGRA (sem inverter a ordem das cores)
                int passo = Nativo.FPDFBitmap_GetStride(bmp);
                var pixels = new byte[passo * altura];
                Marshal.Copy(Nativo.FPDFBitmap_GetBuffer(bmp), pixels, 0, pixels.Length);
                return new PaginaDesenhada(largura, altura, passo, pixels);
            }
            finally
            {
                Nativo.FPDFBitmap_Destroy(bmp);
                Nativo.FPDF_ClosePage(pag);
            }
        }
    }

    private static PaginaDesenhada Branca(int largura, int altura)
    {
        var pixels = new byte[largura * 4 * altura];
        Array.Fill(pixels, (byte)255);
        return new PaginaDesenhada(largura, altura, largura * 4, pixels);
    }

    /// <summary>Quantidade de letras na pagina (0 em pagina escaneada).</summary>
    public int Letras(int pagina)
    {
        lock (Trava)
        {
            Vivo();
            IntPtr pag = Nativo.FPDF_LoadPage(_doc, pagina);
            if (pag == IntPtr.Zero)
            {
                return 0;
            }

            IntPtr texto = Nativo.FPDFText_LoadPage(pag);
            try
            {
                return texto == IntPtr.Zero ? 0 : Math.Max(0, Nativo.FPDFText_CountChars(texto));
            }
            finally
            {
                if (texto != IntPtr.Zero)
                {
                    Nativo.FPDFText_ClosePage(texto);
                }

                Nativo.FPDF_ClosePage(pag);
            }
        }
    }

    /// <summary>Texto da pagina (vazio em pagina escaneada).</summary>
    public string Texto(int pagina)
    {
        lock (Trava)
        {
            Vivo();
            IntPtr pag = Nativo.FPDF_LoadPage(_doc, pagina);
            if (pag == IntPtr.Zero)
            {
                return "";
            }

            IntPtr texto = Nativo.FPDFText_LoadPage(pag);
            try
            {
                int n = texto == IntPtr.Zero ? 0 : Nativo.FPDFText_CountChars(texto);
                if (n <= 0)
                {
                    return "";
                }

                var buffer = new ushort[n + 1];
                int lidos = Nativo.FPDFText_GetText(texto, 0, n, buffer);
                var chars = new char[Math.Max(0, lidos - 1)];
                for (int i = 0; i < chars.Length; i++)
                {
                    chars[i] = (char)buffer[i];
                }

                return new string(chars);
            }
            finally
            {
                if (texto != IntPtr.Zero)
                {
                    Nativo.FPDFText_ClosePage(texto);
                }

                Nativo.FPDF_ClosePage(pag);
            }
        }
    }

    /// <summary>
    /// Fracao da pagina com tinta (pixels escuros), desenhada pequena. Serve para achar pagina quase em branco,
    /// inclusive escaneada (sujeira do scanner fica abaixo do limite).
    /// </summary>
    public double Tinta(int pagina)
    {
        var img = Desenhar(pagina, 0.5, 0, 1200); // 36 pontos por polegada: rapido e suficiente
        long escuros = 0, total = (long)img.Largura * img.Altura;
        for (int y = 0; y < img.Altura; y++)
        {
            int linha = y * img.Passo;
            for (int x = 0; x < img.Largura; x++)
            {
                int i = linha + x * 4;
                int luz = (img.Pixels[i] * 114 + img.Pixels[i + 1] * 587 + img.Pixels[i + 2] * 299) / 1000;
                if (luz < 160)
                {
                    escuros++;
                }
            }
        }

        return total == 0 ? 0 : (double)escuros / total;
    }

    /// <summary>Procura o texto (sem diferenca de maiusculas) em todas as paginas. Pagina escaneada nao tem resultado.</summary>
    public IReadOnlyList<ResultadoBusca> Buscar(string procurado, CancellationToken cancelamento = default, int maximo = 1000)
    {
        var resultados = new List<ResultadoBusca>();
        if (string.IsNullOrWhiteSpace(procurado))
        {
            return resultados;
        }

        var termo = new ushort[procurado.Length + 1];
        for (int i = 0; i < procurado.Length; i++)
        {
            termo[i] = procurado[i];
        }

        for (int p = 0; p < Paginas && resultados.Count < maximo; p++)
        {
            cancelamento.ThrowIfCancellationRequested();
            lock (Trava)
            {
                Vivo();
                IntPtr pag = Nativo.FPDF_LoadPage(_doc, p);
                if (pag == IntPtr.Zero)
                {
                    continue;
                }

                IntPtr texto = Nativo.FPDFText_LoadPage(pag);
                try
                {
                    if (texto == IntPtr.Zero)
                    {
                        continue;
                    }

                    var (w, h) = _tamanhos[p];
                    IntPtr busca = Nativo.FPDFText_FindStart(texto, termo, 0, 0);
                    try
                    {
                        while (resultados.Count < maximo && Nativo.FPDFText_FindNext(busca))
                        {
                            int inicio = Nativo.FPDFText_GetSchResultIndex(busca);
                            int qtd = Nativo.FPDFText_GetSchCount(busca);
                            int n = Nativo.FPDFText_CountRects(texto, inicio, qtd);
                            var rets = new List<RetanguloPdf>(n);
                            for (int r = 0; r < n; r++)
                            {
                                Nativo.FPDFText_GetRect(texto, r, out double esq, out double topo, out double dir, out double baixo);
                                // Coordenadas do PDF (origem embaixo, sem giro) para a pagina como aparece, em pontos.
                                Nativo.FPDF_PageToDevice(pag, 0, 0, (int)Math.Round(w * 100), (int)Math.Round(h * 100), 0, esq, topo, out int x1, out int y1);
                                Nativo.FPDF_PageToDevice(pag, 0, 0, (int)Math.Round(w * 100), (int)Math.Round(h * 100), 0, dir, baixo, out int x2, out int y2);
                                rets.Add(new RetanguloPdf(Math.Min(x1, x2) / 100.0, Math.Min(y1, y2) / 100.0, Math.Abs(x2 - x1) / 100.0, Math.Abs(y2 - y1) / 100.0));
                            }

                            resultados.Add(new ResultadoBusca(p, rets));
                        }
                    }
                    finally
                    {
                        Nativo.FPDFText_FindClose(busca);
                    }
                }
                finally
                {
                    if (texto != IntPtr.Zero)
                    {
                        Nativo.FPDFText_ClosePage(texto);
                    }

                    Nativo.FPDF_ClosePage(pag);
                }
            }
        }

        return resultados;
    }

    /// <summary>
    /// Copia do PDF com anotacoes e campos de formulario fixos na pagina, como impressos (achatado). Devolve os mesmos
    /// bytes se nao houver nada para achatar. Usado ao salvar a edicao (decisao do usuario: tudo fixo ao salvar).
    /// </summary>
    public static byte[] Achatar(byte[] pdf, string nome)
    {
        using var doc = Abrir(pdf, nome);
        lock (Trava)
        {
            bool mudou = false;
            for (int i = 0; i < doc.Paginas; i++)
            {
                IntPtr pag = Nativo.FPDF_LoadPage(doc._doc, i);
                if (pag == IntPtr.Zero)
                {
                    continue;
                }

                // 1 = como impresso (FLAT_PRINT): so o que sai no papel; 1 = feito, 2 = nada a fazer.
                mudou |= Nativo.FPDFPage_Flatten(pag, 1) == 1;
                Nativo.FPDF_ClosePage(pag);
            }

            if (!mudou)
            {
                return pdf;
            }

            using var saida = new MemoryStream(pdf.Length + 4096);
            Nativo.Escrever escrever = (_, dados, tamanho) =>
            {
                int n = checked((int)tamanho.Value);
                var bloco = new byte[n];
                Marshal.Copy(dados, bloco, 0, n);
                saida.Write(bloco);
                return 1;
            };
            var gravador = new Nativo.Gravador { Versao = 1, Escrever = Marshal.GetFunctionPointerForDelegate(escrever) };
            bool ok = Nativo.FPDF_SaveAsCopy(doc._doc, ref gravador, 2); // 2 = copia inteira, sem incremento
            GC.KeepAlive(escrever);
            if (!ok)
            {
                throw new PdfInvalidoException($"Não foi possível fixar os campos e anotações de \"{nome}\".");
            }

            return saida.ToArray();
        }
    }

    private void Vivo() => ObjectDisposedException.ThrowIf(_doc == IntPtr.Zero, this);

    public void Dispose()
    {
        lock (Trava)
        {
            if (_doc != IntPtr.Zero)
            {
                Nativo.FPDF_CloseDocument(_doc);
                _doc = IntPtr.Zero;
            }

            if (_memoria != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_memoria);
                _memoria = IntPtr.Zero;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Tamanho2
    {
        public float Largura;
        public float Altura;
    }

    /// <summary>Funcoes do PDFium usadas pelo app (fpdfview.h e fpdf_text.h).</summary>
    private static class Nativo
    {
        private const string Lib = "pdfium";

        [DllImport(Lib)] public static extern void FPDF_InitLibrary();
        [DllImport(Lib)] public static extern uint FPDF_GetLastError();
        [DllImport(Lib)] public static extern IntPtr FPDF_LoadMemDocument64(IntPtr dados, nuint tamanho, [MarshalAs(UnmanagedType.LPStr)] string? senha);
        [DllImport(Lib)] public static extern void FPDF_CloseDocument(IntPtr doc);
        [DllImport(Lib)] public static extern int FPDF_GetPageCount(IntPtr doc);
        [DllImport(Lib)] public static extern int FPDF_GetPageSizeByIndexF(IntPtr doc, int indice, out Tamanho2 tamanho);
        [DllImport(Lib)] public static extern IntPtr FPDF_LoadPage(IntPtr doc, int indice);
        [DllImport(Lib)] public static extern void FPDF_ClosePage(IntPtr pagina);
        [DllImport(Lib)] public static extern IntPtr FPDFBitmap_Create(int largura, int altura, int alfa);
        [DllImport(Lib)] public static extern void FPDFBitmap_FillRect(IntPtr bmp, int x, int y, int largura, int altura, uint cor);
        [DllImport(Lib)] public static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bmp);
        [DllImport(Lib)] public static extern int FPDFBitmap_GetStride(IntPtr bmp);
        [DllImport(Lib)] public static extern void FPDFBitmap_Destroy(IntPtr bmp);
        [DllImport(Lib)] public static extern void FPDF_RenderPageBitmap(IntPtr bmp, IntPtr pagina, int x, int y, int largura, int altura, int giro, int opcoes);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FPDF_PageToDevice(IntPtr pagina, int x, int y, int largura, int altura, int giro, double px, double py, out int dx, out int dy);
        [DllImport(Lib)] public static extern int FPDFPage_Flatten(IntPtr pagina, int opcao);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int Escrever(IntPtr eu, IntPtr dados, CULong tamanho);

        [StructLayout(LayoutKind.Sequential)]
        public struct Gravador
        {
            public int Versao;
            public IntPtr Escrever;
        }

        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FPDF_SaveAsCopy(IntPtr doc, ref Gravador gravador, uint opcoes);
        [DllImport(Lib)] public static extern IntPtr FPDFText_LoadPage(IntPtr pagina);
        [DllImport(Lib)] public static extern void FPDFText_ClosePage(IntPtr texto);
        [DllImport(Lib)] public static extern int FPDFText_CountChars(IntPtr texto);
        [DllImport(Lib)] public static extern int FPDFText_GetText(IntPtr texto, int inicio, int quantidade, [Out] ushort[] buffer);
        [DllImport(Lib)] public static extern IntPtr FPDFText_FindStart(IntPtr texto, ushort[] procurado, uint opcoes, int inicio);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FPDFText_FindNext(IntPtr busca);
        [DllImport(Lib)] public static extern int FPDFText_GetSchResultIndex(IntPtr busca);
        [DllImport(Lib)] public static extern int FPDFText_GetSchCount(IntPtr busca);
        [DllImport(Lib)] public static extern void FPDFText_FindClose(IntPtr busca);
        [DllImport(Lib)] public static extern int FPDFText_CountRects(IntPtr texto, int inicio, int quantidade);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FPDFText_GetRect(IntPtr texto, int indice, out double esquerda, out double topo, out double direita, out double baixo);
    }
}
