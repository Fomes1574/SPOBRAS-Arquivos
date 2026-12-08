using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Spobras.Core;
using Spobras.Core.Base;
using Spobras.Core.Nomes;
using Spobras.Core.Relatorio;
using Spobras.Documentos.Imagens;
using Spobras.Documentos.Pdf;

namespace Spobras.Documentos.Relatorio;

/// <summary>
/// PDF do relatorio de medicoes (A4 paisagem), para fiscais e gestores de contrato: cabecalho, identificacao, execucao
/// financeira, situacao contratual, resumo por contrato (com mais de um) e historico. Cada tabela fecha com uma linha
/// Total; nada de subtotal no meio das linhas. Tudo centralizado. Modelo: docs/interface/MedicoesPdfContrato.dc.html.
/// </summary>
public static class GeradorMedicoesPdf
{
    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly XColor Azul = Rgb(0x1F4E78);
    private static readonly XColor AzulEscuro = Rgb(0x17365D);
    private static readonly XColor Texto1 = Rgb(0x1F2937);
    private static readonly XColor Cinza = Rgb(0x6B7280);
    private static readonly XColor Borda = Rgb(0xD9DEE5);
    private static readonly XColor Zebra = Rgb(0xF7F9FB);
    private static readonly XColor FundoTotal = Rgb(0xE8F0F8);
    private static readonly XColor Verde = Rgb(0x166534);
    private static readonly XColor Vermelho = Rgb(0xA1121F);
    private static readonly XColor Laranja = Rgb(0x8A4300);
    private static XColor Rgb(int rgb) => XColor.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    private const double LarguraPagina = 841.89;
    private const double AlturaPagina = 595.28;
    private const double Margem = 30;
    private const double Largura = LarguraPagina - 2 * Margem;
    private const double FimDoConteudo = AlturaPagina - 40;

    public static string Reais(decimal? valor) => valor is { } v ? v.ToString("C2", Brasil) : "—";
    public static string Percentual(decimal? valor) => valor is { } v ? v.ToString("0.00", Brasil) + "%" : "—";
    public static string Data(DateOnly? data) => data?.ToString("dd/MM/yyyy", Brasil) ?? "—";

    public static string Nome(RelatorioMedicoes relatorio, DateTimeOffset agora) =>
        NomeArquivo.Corrigir($"Relatório de medições - {Limitar(relatorio.Recorte.Replace('/', '-'))} - {HoraDeBrasilia.De(agora):yyyy-MM-dd}.pdf");

    internal static string Limitar(string texto) =>
        texto.Trim()[..Math.Min(texto.Trim().Length, CabecalhoRelatorio.MaximoDaUnidadeNoNome)].TrimEnd(' ', '.', '-');

    /// <param name="leitura">Ultima leitura da planilha mestra ("Posição em").</param>
    public static void Gerar(string destino, RelatorioMedicoes relatorio, DateTimeOffset agora, DateTimeOffset? leitura, string? logo = null)
    {
        if (relatorio.Vazio)
        {
            throw new InvalidOperationException("Nenhuma obra com esses filtros: nada para exportar.");
        }

        FontesPdf.Garantir();
        using var doc = new PdfDocument();
        using (var folha = new Folha(doc, relatorio, agora, leitura, logo))
        {
            folha.Desenhar();
        }

        using var saida = new MemoryStream();
        doc.Save(saida, false);
        using var arquivo = new FileStream(destino, FileMode.CreateNew);
        try
        {
            saida.WriteTo(arquivo);
        }
        catch
        {
            arquivo.Dispose();
            File.Delete(destino);
            throw;
        }
    }

    /// <summary>Uma celula: texto, cor e negrito.</summary>
    private readonly record struct Celula(string Texto, XColor? Cor = null, bool Forte = false)
    {
        public static implicit operator Celula(string texto) => new(texto);
    }

    private sealed class Folha(PdfDocument doc, RelatorioMedicoes r, DateTimeOffset agora, DateTimeOffset? leitura, string? logo) : IDisposable
    {
        private XGraphics? _g;
        private double _y;
        private XGraphics G => _g!;
        private static XFont Fonte(double tamanho, bool forte = false) => new(FontesPdf.Familia, tamanho, forte ? XFontStyleEx.Bold : XFontStyleEx.Regular);

        public void Dispose() => _g?.Dispose();

        public void Desenhar()
        {
            Pagina();
            Identificacao();
            Indicadores();
            Situacao();
            if (r.Contratos.Count > 1) ResumoPorContrato();
            Historico();
            Rodapes();
        }

        private void Pagina()
        {
            _g?.Dispose();
            var pagina = doc.AddPage();
            pagina.Width = XUnit.FromPoint(LarguraPagina);
            pagina.Height = XUnit.FromPoint(AlturaPagina);
            _g = XGraphics.FromPdfPage(pagina);

            double x = Margem;
            if (!string.IsNullOrWhiteSpace(logo) && File.Exists(logo))
            {
                using var imagem = XImage.FromStream(new MemoryStream(Fotos.Preparar(logo, 480, 120)));
                double escala = Math.Min(110d / imagem.PixelWidth, 40d / imagem.PixelHeight);
                G.DrawImage(imagem, Margem, 24, imagem.PixelWidth * escala, imagem.PixelHeight * escala);
                x += imagem.PixelWidth * escala + 12;
            }

            double larguraTitulo = LarguraPagina - Margem - x - 190;
            Escrever("Relatório de medições", x, 25, larguraTitulo, 15, true, AzulEscuro, XStringFormats.TopLeft);
            Escrever(Caber(r.Subtitulo, larguraTitulo, 9, false), x, 45, larguraTitulo, 9, false, Rgb(0x4B5563), XStringFormats.TopLeft);
            string posicao = leitura is { } l ? "Posição em " + HoraDeBrasilia.De(l).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
            Escrever(posicao, LarguraPagina - Margem - 180, 27, 180, 8, false, Rgb(0x4B5563), XStringFormats.TopRight);
            Escrever(Caber(r.Contratada, 180, 8, false), LarguraPagina - Margem - 180, 39, 180, 8, false, Rgb(0x4B5563), XStringFormats.TopRight);
            G.DrawLine(new XPen(Azul, 2.2), Margem, 70, LarguraPagina - Margem, 70);
            _y = 78;
        }

        private void Escrever(string texto, double x, double y, double largura, double tamanho, bool forte, XColor cor, XStringFormat formato) =>
            G.DrawString(texto, Fonte(tamanho, forte), new XSolidBrush(cor), new XRect(x, y, largura, tamanho + 3), formato);

        /// <summary>Corta com reticencias o que nao cabe na largura (nomes longos de escola).</summary>
        private string Caber(string texto, double largura, double tamanho, bool forte)
        {
            var fonte = Fonte(tamanho, forte);
            if (G.MeasureString(texto, fonte).Width <= largura) return texto;
            string corte = texto;
            while (corte.Length > 1 && G.MeasureString(corte + "…", fonte).Width > largura) corte = corte[..^1];
            return corte.TrimEnd() + "…";
        }

        /// <summary>Letra um pouco menor (ate 6 pt) para o texto caber inteiro na coluna; abaixo disso, corta.</summary>
        private double Encolher(string texto, double largura, double tamanho, bool forte)
        {
            for (double t = tamanho; t >= 6; t -= .25)
            {
                if (G.MeasureString(texto, Fonte(t, forte)).Width <= largura) return t;
            }

            return 6;
        }

        /// <summary>Titulo de coluna em ate duas linhas (quebra nas palavras); o que ainda nao couber e cortado.</summary>
        private List<string> DuasLinhas(string texto, double largura, double tamanho)
        {
            var fonte = Fonte(tamanho, true);
            if (G.MeasureString(texto, fonte).Width <= largura) return [texto];
            string[] palavras = texto.Split(' ');
            for (int corte = palavras.Length - 1; corte > 0; corte--)
            {
                string primeira = string.Join(' ', palavras[..corte]);
                if (G.MeasureString(primeira, fonte).Width <= largura)
                {
                    return [primeira, Caber(string.Join(' ', palavras[corte..]), largura, tamanho, true)];
                }
            }

            return [Caber(texto, largura, tamanho, true)];
        }

        private void Secao(string titulo, double espacoSeguinte)
        {
            if (_y + 22 + espacoSeguinte > FimDoConteudo) Pagina();
            _y += 8;
            Escrever(titulo.ToUpper(Brasil), Margem, _y, Largura, 8.5, true, Azul, XStringFormats.TopLeft);
            _y += 14;
        }

        private void Identificacao()
        {
            var campos = r.Identificacao;
            if (campos.Count == 0) return;
            const int PorLinha = 4;
            const double Altura = 25;
            int linhas = (campos.Count + PorLinha - 1) / PorLinha;
            Secao("Identificação", linhas * Altura);
            double largura = Largura / PorLinha;
            var caneta = new XPen(Borda, .6);
            for (int i = 0; i < campos.Count; i++)
            {
                double x = Margem + i % PorLinha * largura, y = _y + i / PorLinha * Altura;
                G.DrawRectangle(caneta, x, y, largura, Altura);
                Escrever(campos[i].Rotulo.ToUpper(Brasil), x, y + 4, largura, 6.5, false, Cinza, XStringFormats.TopCenter);
                Escrever(Caber(campos[i].Valor, largura - 8, 8.5, false), x, y + 13, largura, 8.5, false, Texto1, XStringFormats.TopCenter);
            }

            _y += linhas * Altura;
        }

        private void Indicadores()
        {
            var t = r.Total;
            (string Rotulo, string Valor)[] numeros =
            [
                ("Contratado c/ aditamento", Reais(t.Contratado)), ("Medido acumulado", Reais(t.Medido)), ("Saldo a medir", Reais(t.Saldo)),
                ("% medido", Percentual(t.PercentualMedido)), ("Total pago", Reais(r.TotalPago)), ("Em trâmite", Reais(t.Tramite)),
            ];
            const double Altura = 38, Vao = 6;
            Secao("Execução financeira", Altura);
            double largura = (Largura - Vao * (numeros.Length - 1)) / numeros.Length;
            for (int i = 0; i < numeros.Length; i++)
            {
                double x = Margem + i * (largura + Vao);
                G.DrawRectangle(new XPen(Borda, .6), x, _y, largura, Altura);
                G.DrawRectangle(new XSolidBrush(Azul), x, _y, largura, 2.2);
                Escrever(numeros[i].Rotulo.ToUpper(Brasil), x, _y + 8, largura, 6.5, false, Cinza, XStringFormats.TopCenter);
                Escrever(numeros[i].Valor, x, _y + 19, largura, 11, true, Rgb(0x111827), XStringFormats.TopCenter);
            }

            _y += Altura;
        }

        private void Situacao()
        {
            bool comContrato = r.Contratos.Count > 1;
            var colunas = new List<(string Titulo, double Peso)> { ("Escola", 2.3) };
            if (comContrato) colunas.Add(("Contrato", 1.1));
            colunas.AddRange([("Valor original", 1.3), ("Aditivo", 1.1), ("% aditado", .8), ("Contratado c/ aditamento", 1.45),
                ("Medido acumulado", 1.3), ("Saldo a medir", 1.3), ("% medido", .8), ("Término", .9), ("Prazo restante", 1.45)]);
            var linhas = r.Situacao.Select(s =>
            {
                var celulas = new List<Celula> { s.Escola };
                if (comContrato) celulas.Add(s.Contrato);
                celulas.AddRange([Reais(s.Original), Reais(s.Aditivo), Percentual(s.PercentualAditado), Reais(s.Contratado), Reais(s.Medido),
                    Reais(s.Saldo), Percentual(s.PercentualMedido), Data(s.Termino), new Celula(s.Prazo, s.Vencido ? Vermelho : null, s.Vencido)]);
                return celulas.ToArray();
            }).ToList();

            Celula[]? total = null;
            if (r.Situacao.Count > 1)
            {
                var t = r.Total;
                var celulas = new List<Celula> { "Total" };
                if (comContrato) celulas.Add("");
                celulas.AddRange([Reais(t.Original), Reais(t.Aditivo), Percentual(t.PercentualAditado), Reais(t.Contratado), Reais(t.Medido),
                    Reais(t.Saldo), Percentual(t.PercentualMedido), "", ""]);
                total = [.. celulas];
            }

            Tabela(r.UmaEscola ? "Situação contratual" : "Situação por escola", colunas, linhas, total);
        }

        private void ResumoPorContrato()
        {
            (string, double)[] colunas =
            [
                ("Contrato", 1.1), ("Portaria", .8), ("Lote", .8), ("Escolas", .6), ("Contratado c/ aditamento", 1.45), ("Medido acumulado", 1.3),
                ("Saldo a medir", 1.3), ("% medido", .75), ("Total pago", 1.3), ("Em trâmite", 1.2),
            ];
            var linhas = r.Contratos.Select(c => new Celula[]
            {
                c.Contrato, Vazio(c.Portaria), c.Lote is { } l ? OpcaoContratoResumo.NomeLote(l) : "—", c.Escolas.ToString(Brasil), Reais(c.Contratado),
                Reais(c.Medido), Reais(c.Saldo), Percentual(c.PercentualMedido), Reais(c.Pago), Reais(c.Tramite),
            }).ToList();
            var t = r.Total;
            Celula[] total = ["Total", "", "", t.Escolas.ToString(Brasil), Reais(t.Contratado), Reais(t.Medido), Reais(t.Saldo),
                Percentual(t.PercentualMedido), Reais(t.Pago), Reais(t.Tramite)];
            Tabela("Resumo por contrato", colunas, linhas, total);
        }

        private void Historico()
        {
            bool comContrato = r.Contratos.Count > 1;
            var colunas = new List<(string Titulo, double Peso)>();
            if (comContrato) colunas.AddRange([("Portaria", .7), ("Contrato", 1.05)]);
            colunas.AddRange([("Escola", 2.2), ("Nº med.", .65), ("Início", .85), ("Fim", .85), ("Protocolo", .9), ("Valor da medição", 1.3),
                ("Valor pago", 1.3), ("Status", 1.55), ("Pagamento", .9)]);
            var linhas = r.Historico.Select(l =>
            {
                var celulas = new List<Celula>();
                if (comContrato) celulas.AddRange([Vazio(l.Portaria), l.Contrato]);
                celulas.AddRange([l.Escola, l.Numero, Data(l.Inicio), Data(l.Fim),
                    l.Protocolo is { } p ? Data(p) : new Celula("Sem protocolo", Laranja), Reais(l.Valor), l.Pago is { } pago ? Reais(pago) : "",
                    new Celula(l.Status, l.Paga ? Verde : Azul, true), l.Pagamento is { } d ? Data(d) : ""]);
                return celulas.ToArray();
            }).ToList();

            int antes = comContrato ? 7 : 5;
            var total = Enumerable.Repeat(new Celula(""), colunas.Count).ToArray();
            total[0] = "Total";
            total[antes] = Reais(r.TotalValor);
            total[antes + 1] = Reais(r.TotalPago);
            Tabela("Histórico de medições", colunas, linhas, linhas.Count > 0 ? total : null, "Nenhuma medição com esses filtros.");
        }

        private static string Vazio(string texto) => string.IsNullOrWhiteSpace(texto) ? "—" : texto;

        private void Tabela(string titulo, IReadOnlyList<(string Titulo, double Peso)> colunas, IReadOnlyList<Celula[]> linhas, Celula[]? total,
            string? semLinhas = null)
        {
            const double Altura = 15, Tamanho = 7.5;
            double soma = colunas.Sum(c => c.Peso);
            double[] larguras = [.. colunas.Select(c => c.Peso / soma * Largura)];
            var titulos = colunas.Select((c, i) => DuasLinhas(c.Titulo, larguras[i] - 6, Tamanho)).ToList();
            double Cabecalho = titulos.Any(t => t.Count > 1) ? 24 : 17;

            void Cabecalhos()
            {
                double x = Margem;
                G.DrawRectangle(new XSolidBrush(Azul), Margem, _y, Largura, Cabecalho);
                for (int i = 0; i < colunas.Count; i++)
                {
                    double topo = _y + (Cabecalho - titulos[i].Count * (Tamanho + 1.5)) / 2;
                    foreach (string parte in titulos[i])
                    {
                        Escrever(parte, x, topo, larguras[i], Tamanho, true, XColors.White, XStringFormats.TopCenter);
                        topo += Tamanho + 1.5;
                    }

                    x += larguras[i];
                }

                _y += Cabecalho;
            }

            void Linha(Celula[] celulas, bool zebra, bool ehTotal)
            {
                double x = Margem;
                if (ehTotal) G.DrawRectangle(new XSolidBrush(FundoTotal), Margem, _y, Largura, Altura);
                else if (zebra) G.DrawRectangle(new XSolidBrush(Zebra), Margem, _y, Largura, Altura);
                var caneta = new XPen(Borda, .5);
                for (int i = 0; i < celulas.Length; i++)
                {
                    G.DrawRectangle(caneta, x, _y, larguras[i], Altura);
                    var c = celulas[i];
                    bool forte = ehTotal || c.Forte;
                    double tamanho = Encolher(c.Texto, larguras[i] - 5, Tamanho, forte);
                    Escrever(Caber(c.Texto, larguras[i] - 5, tamanho, forte), x, _y + 4 + (Tamanho - tamanho) / 2, larguras[i], tamanho, forte,
                        c.Cor ?? Texto1, XStringFormats.TopCenter);
                    x += larguras[i];
                }

                if (ehTotal) G.DrawLine(new XPen(Azul, 1.4), Margem, _y, Margem + Largura, _y);
                _y += Altura;
            }

            Secao(titulo, Cabecalho + Altura * Math.Min(2, Math.Max(1, linhas.Count)));
            Cabecalhos();
            if (linhas.Count == 0 && semLinhas is not null)
            {
                G.DrawRectangle(new XPen(Borda, .5), Margem, _y, Largura, Altura);
                Escrever(semLinhas, Margem, _y + 4, Largura, Tamanho, false, Cinza, XStringFormats.TopCenter);
                _y += Altura;
                return;
            }

            for (int i = 0; i < linhas.Count; i++)
            {
                if (_y + Altura > FimDoConteudo)
                {
                    Pagina();
                    Secao(titulo + " (continuação)", Cabecalho + Altura);
                    Cabecalhos();
                }

                Linha(linhas[i], i % 2 == 1, false);
            }

            if (total is not null)
            {
                if (_y + Altura > FimDoConteudo)
                {
                    Pagina();
                    Secao(titulo + " (continuação)", Cabecalho + Altura);
                    Cabecalhos();
                }

                Linha(total, false, true);
            }
        }

        private void Rodapes()
        {
            _g?.Dispose();
            _g = null;
            for (int i = 0; i < doc.PageCount; i++)
            {
                using var g = XGraphics.FromPdfPage(doc.Pages[i], XGraphicsPdfPageOptions.Append);
                _g = g;
                double y = AlturaPagina - 30;
                g.DrawLine(new XPen(Borda, .6), Margem, y, LarguraPagina - Margem, y);
                Escrever(Caber("Relatório de medições · " + r.Recorte, 270, 7, false), Margem, y + 5, 270, 7, false, Cinza, XStringFormats.TopLeft);
                Escrever("Gerado em " + HoraDeBrasilia.Texto(agora), LarguraPagina / 2 - 120, y + 5, 240, 7, false, Cinza, XStringFormats.TopCenter);
                Escrever($"Página {i + 1} de {doc.PageCount}", LarguraPagina - Margem - 200, y + 5, 200, 7, false, Cinza, XStringFormats.TopRight);
                _g = null;
            }
        }
    }
}
