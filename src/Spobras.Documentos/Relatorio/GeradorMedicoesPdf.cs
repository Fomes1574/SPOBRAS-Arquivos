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
/// financeira, quadro "Contratos" (contrato em celula mesclada a esquerda; termino, prazo e status mesclados a direita
/// quando valem para o contrato todo) e historico. Cada tabela fecha so com a linha Total. Tudo centralizado.
/// Modelo aprovado: docs/interface/MedicoesPdf.dc.html.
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
    private static readonly XColor CinzaClaro = Rgb(0x9CA3AF);
    private static readonly XColor FundoContrato = Rgb(0xF4F7FB);
    private static readonly XColor LinhaContrato = Rgb(0x8FA6BE);
    private static XColor Rgb(int rgb) => XColor.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    private const double LarguraPagina = 841.89;
    private const double AlturaPagina = 595.28;
    private const double Margem = 30;
    private const double Largura = LarguraPagina - 2 * Margem;
    private const double FimDoConteudo = AlturaPagina - 40;

    public static string Reais(decimal? valor) => valor is { } v ? v.ToString("C2", Brasil) : "—";
    public static string Percentual(decimal? valor) => valor is { } v ? v.ToString("0.00", Brasil) + "%" : "—";
    public static string Data(DateOnly? data) => data?.ToString("dd/MM/yyyy", Brasil) ?? "—";

    /// <summary>Protocolo vazio de medicao nao paga: ainda na analise fiscal.</summary>
    public const string TextoSemProtocolo = "Análise fiscal";

    /// <summary>Texto da coluna Protocolo: data, "—" (paga sem protocolo) ou "Análise fiscal".</summary>
    public static string TextoProtocolo(LinhaMedicao l) => l.Protocolo is { } p ? Data(p) : l.Paga ? "—" : TextoSemProtocolo;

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
            Contratos();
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
            (string Rotulo, string Valor, XColor Cor)[] numeros =
            [
                ("Valor Total", Reais(t.Contratado), Rgb(0x111827)), ("Pago", Reais(t.Pago), Rgb(0x111827)), ("Saldo a pagar", Reais(t.Saldo), Rgb(0x111827)),
                ("% pago", Percentual(t.PercentualPago), Rgb(0x111827)), ("Em trâmite", Reais(t.Tramite), Laranja),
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
                Escrever(numeros[i].Valor, x, _y + 19, largura, 11, true, numeros[i].Cor, XStringFormats.TopCenter);
            }

            _y += Altura;
        }

        /// <summary>
        /// Quadro "Contratos": uma linha por escola, agrupadas por contrato. O contrato (com portaria e lote) fica numa celula
        /// mesclada; termino, prazo e status do contrato tambem, quando sao iguais em todas as escolas dele. Sem subtotal.
        /// </summary>
        private void Contratos()
        {
            const double Linha = 15, Tamanho = 7.5;
            (string Titulo, double Peso)[] colunas =
            [
                ("Contrato", 1.3), ("Escola", 1.8), ("Valor P0", 1.2), ("Aditado", 1.05), ("adit %", .62), ("Valor Total", 1.2), ("Pago", 1.2),
                ("Saldo a pagar", 1.2), ("Em trâmite", 1.1), ("Término", .95), ("Prazo", 1.35), ("Status do contrato", 1.3),
            ];
            double soma = colunas.Sum(c => c.Peso);
            double[] larguras = [.. colunas.Select(c => c.Peso / soma * Largura)];
            double[] xs = new double[larguras.Length];
            for (int i = 1; i < xs.Length; i++) xs[i] = xs[i - 1] + larguras[i - 1];
            var titulos = colunas.Select((c, i) => DuasLinhas(c.Titulo, larguras[i] - 6, Tamanho)).ToList();
            double cabecalho = titulos.Any(t => t.Count > 1) ? 24 : 17;
            string titulo = r.Contratos.Count > 1 ? "Contratos" : "Contrato";

            var grupos = new List<List<SituacaoObra>>();
            foreach (var s in r.Situacao)
            {
                if (grupos.Count > 0 && string.Equals(grupos[^1][0].Contrato, s.Contrato, StringComparison.OrdinalIgnoreCase)) grupos[^1].Add(s);
                else grupos.Add([s]);
            }

            Secao(titulo, cabecalho + 2 * Linha);
            Cabecalhos(titulos, larguras, cabecalho, Tamanho);
            var fina = new XPen(Borda, .5);
            int restantes = 0;
            foreach (var grupo in grupos)
            {
                for (int inicio = 0; inicio < grupo.Count;)
                {
                    // Um contrato so quebra de pagina se nao couber numa pagina inteira.
                    double alturaLinha = Math.Max(Linha, 26d / (grupo.Count - inicio));
                    int cabem = (int)Math.Floor((FimDoConteudo - _y) / Linha);
                    int quantas = grupo.Count - inicio;
                    if (quantas * alturaLinha > FimDoConteudo - _y)
                    {
                        if (inicio > 0 || _y > 140 || cabem < 2)
                        {
                            Pagina();
                            Secao(titulo, cabecalho + 2 * Linha);
                            Cabecalhos(titulos, larguras, cabecalho, Tamanho);
                            continue;
                        }

                        quantas = cabem;
                        alturaLinha = Linha;
                    }

                    var parte = grupo.GetRange(inicio, quantas);
                    double topo = _y, altura = quantas * alturaLinha;
                    var primeira = parte[0];

                    // Celula mesclada do contrato: numero e, embaixo, portaria e lote.
                    G.DrawRectangle(new XSolidBrush(FundoContrato), Margem, topo, larguras[0], altura);
                    G.DrawRectangle(fina, Margem, topo, larguras[0], altura);
                    string detalhe = string.Join(" · ", new[]
                    {
                        primeira.Portaria.Length > 0 ? "Portaria " + primeira.Portaria : null,
                        string.IsNullOrWhiteSpace(primeira.Lote) ? null : OpcaoContratoResumo.NomeLote(primeira.Lote),
                    }.Where(p => p is not null));
                    double meio = topo + altura / 2;
                    if (detalhe.Length > 0)
                    {
                        Escrever(Caber(primeira.Contrato, larguras[0] - 5, Tamanho, false), Margem, meio - 9.5, larguras[0], Tamanho, false, Texto1, XStringFormats.TopCenter);
                        double t2 = Encolher(detalhe, larguras[0] - 5, 6.3, false);
                        Escrever(Caber(detalhe, larguras[0] - 5, t2, false), Margem, meio + 1.5, larguras[0], t2, false, Rgb(0x5B6B7C), XStringFormats.TopCenter);
                    }
                    else
                    {
                        Escrever(Caber(primeira.Contrato, larguras[0] - 5, Tamanho, false), Margem, meio - 4.5, larguras[0], Tamanho, false, Texto1, XStringFormats.TopCenter);
                    }

                    // Colunas da direita: mescladas quando iguais no contrato todo.
                    Func<SituacaoObra, Celula>[] direita =
                    [
                        o => Data(o.Termino),
                        o => new Celula(o.Prazo, o.Vencido ? Vermelho : null, o.Vencido),
                        o => Vazio(o.StatusContrato ?? ""),
                    ];
                    var mesclar = direita.Select(f => parte.Select(f).Distinct().Count() == 1).ToArray();

                    for (int i = 0; i < parte.Count; i++)
                    {
                        var o = parte[i];
                        double y = topo + i * alturaLinha;
                        if (restantes++ % 2 == 1) G.DrawRectangle(new XSolidBrush(Zebra), Margem + larguras[0], y, xs[9] - larguras[0], alturaLinha);
                        Celula[] meioCelulas =
                        [
                            o.Escola, Reais(o.Original), Reais(o.Aditivo), Percentual(o.PercentualAditado), Reais(o.Contratado), Reais(o.Pago),
                            Reais(o.Saldo), Reais(o.Tramite),
                        ];
                        for (int c = 0; c < meioCelulas.Length; c++) Celula(meioCelulas[c], Margem + xs[c + 1], y, larguras[c + 1], alturaLinha, Tamanho, false, fina);
                        for (int c = 0; c < direita.Length; c++)
                        {
                            if (mesclar[c] && i > 0) continue;
                            double h = mesclar[c] ? altura : alturaLinha;
                            if (mesclar[c]) G.DrawRectangle(new XSolidBrush(FundoContrato), Margem + xs[9 + c], y, larguras[9 + c], h);
                            else if ((restantes - 1) % 2 == 1) G.DrawRectangle(new XSolidBrush(Zebra), Margem + xs[9 + c], y, larguras[9 + c], h);
                            Celula(direita[c](o), Margem + xs[9 + c], y, larguras[9 + c], h, Tamanho, false, fina);
                        }
                    }

                    G.DrawLine(new XPen(LinhaContrato, 1), Margem, topo + altura, Margem + Largura, topo + altura);
                    _y = topo + altura;
                    inicio += quantas;
                }
            }

            if (r.Situacao.Count > 1)
            {
                if (_y + Linha > FimDoConteudo)
                {
                    Pagina();
                    Secao(titulo, cabecalho + Linha);
                    Cabecalhos(titulos, larguras, cabecalho, Tamanho);
                }

                var t = r.Total;
                G.DrawRectangle(new XSolidBrush(FundoTotal), Margem, _y, Largura, Linha);
                Celula(new Celula("Total", null, true), Margem, _y, larguras[0] + larguras[1], Linha, Tamanho, true, fina);
                Celula[] valores = [Reais(t.Original), Reais(t.Aditivo), Percentual(t.PercentualAditado), Reais(t.Contratado), Reais(t.Pago), Reais(t.Saldo), Reais(t.Tramite)];
                for (int c = 0; c < valores.Length; c++) Celula(valores[c], Margem + xs[c + 2], _y, larguras[c + 2], Linha, Tamanho, true, fina);
                Celula("", Margem + xs[9], _y, Largura - xs[9], Linha, Tamanho, true, fina);
                G.DrawLine(new XPen(Azul, 1.4), Margem, _y, Margem + Largura, _y);
                _y += Linha;
            }
        }

        /// <summary>Faixa azul com os titulos das colunas (em ate duas linhas).</summary>
        private void Cabecalhos(IReadOnlyList<List<string>> titulos, double[] larguras, double altura, double tamanho)
        {
            double x = Margem;
            G.DrawRectangle(new XSolidBrush(Azul), Margem, _y, Largura, altura);
            for (int i = 0; i < titulos.Count; i++)
            {
                double topo = _y + (altura - titulos[i].Count * (tamanho + 1.5)) / 2;
                foreach (string parte in titulos[i])
                {
                    Escrever(parte, x, topo, larguras[i], tamanho, true, XColors.White, XStringFormats.TopCenter);
                    topo += tamanho + 1.5;
                }

                x += larguras[i];
            }

            _y += altura;
        }

        /// <summary>
        /// Celula com borda e texto centralizado. O texto encolhe ate 6 pt; se ainda nao couber e houver altura, quebra em duas
        /// linhas; so depois disso e cortado.
        /// </summary>
        private void Celula(Celula c, double x, double y, double largura, double altura, double tamanho, bool total, XPen caneta)
        {
            G.DrawRectangle(caneta, x, y, largura, altura);
            if (c.Texto.Length == 0) return;
            bool forte = total || c.Forte;
            double util = largura - 5;
            double t = Encolher(c.Texto, util, tamanho, forte);
            var cor = c.Cor ?? Texto1;
            if (G.MeasureString(c.Texto, Fonte(t, forte)).Width > util && altura >= 2 * (6.5 + 1.5) + 3)
            {
                var linhas = QuebrarEmDuas(c.Texto, util, 6.5, forte);
                double topoTexto = y + (altura - linhas.Count * 8) / 2;
                foreach (string linha in linhas)
                {
                    Escrever(linha, x, topoTexto, largura, 6.5, forte, cor, XStringFormats.TopCenter);
                    topoTexto += 8;
                }

                return;
            }

            Escrever(Caber(c.Texto, util, t, forte), x, y + (altura - t) / 2 - .5, largura, t, forte, cor, XStringFormats.TopCenter);
        }

        private List<string> QuebrarEmDuas(string texto, double largura, double tamanho, bool forte)
        {
            var fonte = Fonte(tamanho, forte);
            string[] palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int corte = palavras.Length - 1; corte > 0; corte--)
            {
                string primeira = string.Join(' ', palavras[..corte]);
                if (G.MeasureString(primeira, fonte).Width <= largura)
                {
                    return [primeira, Caber(string.Join(' ', palavras[corte..]), largura, tamanho, forte)];
                }
            }

            return [Caber(texto, largura, tamanho, forte)];
        }

        private void Historico()
        {
            bool comContrato = r.Contratos.Count > 1;
            var colunas = new List<(string Titulo, double Peso)>();
            if (comContrato) colunas.AddRange([("Portaria", .7), ("Contrato", 1.05)]);
            colunas.AddRange([("Escola", 2.2), ("Nº med.", .65), ("Início", .85), ("Fim", .85), ("Protocolo", .9), ("Valor da medição", 1.3),
                ("Valor pago", 1.3), ("Status", 1.55), ("Pagamento", .9)]);
            // A coluna Status cabe o status mais comprido do recorte (ex.: "CADASTRADO PARA FATURAMENTO") em 7,5 pt.
            var minimas = new double[colunas.Count];
            var negrito = Fonte(7.5, true);
            minimas[^2] = r.Historico.Select(l => G.MeasureString(l.Status, negrito).Width + 8).DefaultIfEmpty(0).Max();
            var linhas = r.Historico.Select(l =>
            {
                var celulas = new List<Celula>();
                if (comContrato) celulas.AddRange([Vazio(l.Portaria), l.Contrato]);
                celulas.AddRange([l.Escola, l.Numero, Data(l.Inicio), Data(l.Fim),
                    Protocolo(l), Reais(l.Valor), l.Pago is { } pago ? Reais(pago) : "",
                    new Celula(l.Status, l.Paga ? Verde : Azul, true), l.Pagamento is { } d ? Data(d) : ""]);
                return celulas.ToArray();
            }).ToList();

            int antes = comContrato ? 7 : 5;
            var total = Enumerable.Repeat(new Celula(""), colunas.Count).ToArray();
            total[0] = "Total";
            total[antes] = Reais(r.TotalValor);
            total[antes + 1] = Reais(r.TotalPago);
            Tabela("Histórico de medições", colunas, linhas, linhas.Count > 0 ? total : null, "Nenhuma medição com esses filtros.", minimas);
        }

        /// <summary>
        /// Sem data de protocolo: medicao paga (contratos antigos, de antes do sistema) mostra "—"; nao paga ainda esta na
        /// analise fiscal (nao subiu para a GEC).
        /// </summary>
        private static Celula Protocolo(LinhaMedicao l) =>
            l.Protocolo is { } p ? Data(p) : l.Paga ? new Celula("—", CinzaClaro) : new Celula(TextoSemProtocolo, Laranja, true);

        private static string Vazio(string texto) => string.IsNullOrWhiteSpace(texto) ? "—" : texto;

        private void Tabela(string titulo, IReadOnlyList<(string Titulo, double Peso)> colunas, IReadOnlyList<Celula[]> linhas, Celula[]? total,
            string? semLinhas = null, double[]? minimas = null)
        {
            const double Altura = 15, Tamanho = 7.5;
            double soma = colunas.Sum(c => c.Peso);
            double[] larguras = [.. colunas.Select(c => c.Peso / soma * Largura)];
            // Nenhuma coluna fica mais estreita que a palavra mais longa do seu titulo nem que a minima pedida
            // (ex.: o status mais comprido); a diferenca sai das colunas que tem folga, na proporcao da folga.
            var negritoTitulo = Fonte(Tamanho, true);
            double[] piso = [.. colunas.Select((c, i) => Math.Min(Largura * .3, Math.Max(minimas?[i] ?? 0,
                c.Titulo.Split(' ').Max(p => G.MeasureString(p, negritoTitulo).Width) + 8)))];
            for (int i = 0; i < larguras.Length; i++) larguras[i] = Math.Max(larguras[i], piso[i]);
            for (int volta = 0; volta < 5; volta++)
            {
                double excesso = larguras.Sum() - Largura;
                double folga = larguras.Select((l, i) => l - piso[i]).Sum();
                if (excesso <= .01 || folga <= .01) break;
                for (int i = 0; i < larguras.Length; i++) larguras[i] -= Math.Min(excesso, folga) * (larguras[i] - piso[i]) / folga;
            }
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
                    Secao(titulo, Cabecalho + Altura);
                    Cabecalhos();
                }

                Linha(linhas[i], i % 2 == 1, false);
            }

            if (total is not null)
            {
                if (_y + Altura > FimDoConteudo)
                {
                    Pagina();
                    Secao(titulo, Cabecalho + Altura);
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
