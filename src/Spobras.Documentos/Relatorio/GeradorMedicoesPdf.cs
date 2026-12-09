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
/// quando valem para o contrato todo) e medicoes. Cada tabela fecha so com a linha Total. Tudo centralizado.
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
            var subtitulo = Ajustar(r.Subtitulo, larguraTitulo, 9, false, 8);
            Linhas(subtitulo, x, 45, larguraTitulo, false, Rgb(0x4B5563), XStringFormats.TopLeft);
            string posicao = leitura is { } l ? "Posição em " + HoraDeBrasilia.De(l).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
            Escrever(posicao, LarguraPagina - Margem - 180, 27, 180, 8, false, Rgb(0x4B5563), XStringFormats.TopRight);
            Linhas(Ajustar(r.Contratada, 180, 8, false, 7), LarguraPagina - Margem - 180, 39, 180, false, Rgb(0x4B5563), XStringFormats.TopRight);
            G.DrawLine(new XPen(Azul, 2.2), Margem, 70, LarguraPagina - Margem, 70);
            _y = 78;
        }

        private void Escrever(string texto, double x, double y, double largura, double tamanho, bool forte, XColor cor, XStringFormat formato) =>
            G.DrawString(texto, Fonte(tamanho, forte), new XSolidBrush(cor), new XRect(x, y, largura, tamanho + 3), formato);

        /// <summary>Texto ja dividido em linhas, num tamanho de letra.</summary>
        private readonly record struct Bloco(List<string> Partes, double Tamanho)
        {
            public double Altura => Partes.Count * (Tamanho + 1.6);
        }

        /// <summary>
        /// Nada e cortado nem vira reticencias: o texto diminui um pouco (ate <paramref name="minimo"/>) para caber numa linha;
        /// se ainda nao couber, quebra em quantas linhas precisar, nas palavras (palavra maior que a coluna e partida).
        /// </summary>
        private Bloco Ajustar(string texto, double largura, double tamanho, bool forte, double minimo = 6.5)
        {
            // Valor em reais nao quebra ("R$" sozinho numa linha): so diminui.
            if (texto.StartsWith("R$", StringComparison.Ordinal)) minimo = Math.Min(minimo, 5);
            for (double t = tamanho; t >= minimo - .001; t -= .25)
            {
                if (G.MeasureString(texto, Fonte(t, forte)).Width <= largura) return new([texto], t);
            }

            return new(Quebrar(texto, largura, tamanho, forte), tamanho);
        }

        private List<string> Quebrar(string texto, double largura, double tamanho, bool forte)
        {
            var fonte = Fonte(tamanho, forte);
            bool Cabe(string s) => G.MeasureString(s, fonte).Width <= largura;
            var linhas = new List<string>();
            string atual = "";
            foreach (string palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string tentativa = atual.Length == 0 ? palavra : atual + " " + palavra;
                if (Cabe(tentativa))
                {
                    atual = tentativa;
                    continue;
                }

                if (atual.Length > 0) linhas.Add(atual);
                atual = palavra;
                while (atual.Length > 1 && !Cabe(atual))
                {
                    int n = atual.Length - 1;
                    while (n > 1 && !Cabe(atual[..n])) n--;
                    linhas.Add(atual[..n]);
                    atual = atual[n..];
                }
            }

            if (atual.Length > 0 || linhas.Count == 0) linhas.Add(atual);
            return linhas;
        }

        /// <summary>Escreve as linhas de um bloco a partir de <paramref name="topo"/>; devolve onde terminou.</summary>
        private double Linhas(Bloco b, double x, double topo, double largura, bool forte, XColor cor, XStringFormat formato)
        {
            foreach (string parte in b.Partes)
            {
                Escrever(parte, x, topo, largura, b.Tamanho, forte, cor, formato);
                topo += b.Tamanho + 1.6;
            }

            return topo;
        }

        /// <summary>Titulos de coluna quebrados nas palavras; a faixa cresce se algum precisar de mais linhas.</summary>
        private (List<Bloco> Titulos, double Altura) Titulos(IEnumerable<string> titulos, double[] larguras, double tamanho)
        {
            var blocos = titulos.Select((t, i) => new Bloco(Quebrar(t, larguras[i] - 6, tamanho, true), tamanho)).ToList();
            return (blocos, Math.Max(17, blocos.Max(b => b.Altura) + 7));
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
            double largura = Largura / PorLinha;
            var valores = campos.Select(c => Ajustar(c.Valor, largura - 8, 8.5, false, 7.5)).ToList();
            var alturas = Enumerable.Range(0, (campos.Count + PorLinha - 1) / PorLinha)
                .Select(l => Math.Max(25, valores.Skip(l * PorLinha).Take(PorLinha).Max(v => v.Altura) + 16)).ToList();
            Secao("Identificação", alturas.Sum());
            var caneta = new XPen(Borda, .6);
            double y = _y;
            for (int i = 0; i < campos.Count; i++)
            {
                if (i > 0 && i % PorLinha == 0) y += alturas[i / PorLinha - 1];
                double x = Margem + i % PorLinha * largura, altura = alturas[i / PorLinha];
                G.DrawRectangle(caneta, x, y, largura, altura);
                Escrever(campos[i].Rotulo.ToUpper(Brasil), x, y + 4, largura, 6.5, false, Cinza, XStringFormats.TopCenter);
                Linhas(valores[i], x, y + 13, largura, false, Texto1, XStringFormats.TopCenter);
            }

            _y += alturas.Sum();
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
        /// Quadro "Contratos": uma linha por escola, agrupadas por contrato. O contrato fica numa celula mesclada, em tres
        /// linhas (numero, "Portaria 3", "Lote 12"); termino, prazo e status do contrato tambem, quando sao iguais em todas as
        /// escolas dele. Texto que nao cabe quebra em linhas e a linha cresce. Sem subtotal.
        /// </summary>
        private void Contratos()
        {
            const double Linha = 15, Tamanho = 7.5;
            (string Titulo, double Peso)[] colunas =
            [
                ("Contrato", 1.3), ("Escola", 1.75), ("Valor P0", 1.2), ("Aditado", 1.05), ("adit %", .62), ("Valor Total", 1.2), ("Pago", 1.2),
                ("Saldo a pagar", 1.2), ("Em trâmite", 1.1), ("Término", .95), ("Prazo", 1.4), ("Status do contrato", 1.3),
            ];
            double soma = colunas.Sum(c => c.Peso);
            double[] larguras = [.. colunas.Select(c => c.Peso / soma * Largura)];
            double[] xs = new double[larguras.Length];
            for (int i = 1; i < xs.Length; i++) xs[i] = xs[i - 1] + larguras[i - 1];
            var (titulos, cabecalho) = Titulos(colunas.Select(c => c.Titulo), larguras, Tamanho);
            string titulo = r.Contratos.Count > 1 ? "Contratos" : "Contrato";
            var fina = new XPen(Borda, .5);

            Celula[] Meio(SituacaoObra o) =>
            [
                o.Escola, Reais(o.Original), Reais(o.Aditivo), Percentual(o.PercentualAditado), Reais(o.Contratado), Reais(o.Pago), Reais(o.Saldo),
                Reais(o.Tramite),
            ];
            Celula[] Direita(SituacaoObra o) => [Data(o.Termino), new Celula(o.Prazo, o.Vencido ? Vermelho : null, o.Vencido), Vazio(o.StatusContrato ?? "")];

            void Topo()
            {
                Secao(titulo, cabecalho + 2 * Linha);
                Cabecalhos(titulos, larguras, cabecalho);
            }

            var grupos = new List<List<SituacaoObra>>();
            foreach (var s in r.Situacao)
            {
                if (grupos.Count > 0 && string.Equals(grupos[^1][0].Contrato, s.Contrato, StringComparison.OrdinalIgnoreCase)) grupos[^1].Add(s);
                else grupos.Add([s]);
            }

            Topo();
            int zebra = 0;
            foreach (var grupo in grupos)
            {
                var primeira = grupo[0];
                var blocosContrato = new List<(Bloco Bloco, XColor Cor)> { (Ajustar(primeira.Contrato, larguras[0] - 5, Tamanho, false), Texto1) };
                if (primeira.Portaria.Length > 0) blocosContrato.Add((Ajustar("Portaria " + primeira.Portaria, larguras[0] - 5, 6.8, false, 6.5), Rgb(0x5B6B7C)));
                if (!string.IsNullOrWhiteSpace(primeira.Lote))
                {
                    blocosContrato.Add((Ajustar(OpcaoContratoResumo.NomeLote(primeira.Lote), larguras[0] - 5, 6.8, false, 6.5), Rgb(0x5B6B7C)));
                }

                double precisaContrato = blocosContrato.Sum(b => b.Bloco.Altura) + 2 * (blocosContrato.Count - 1) + 8;
                double[] alturas = [.. grupo.Select(o => Math.Max(Linha, Meio(o).Select((c, i) => AlturaCelula(c, larguras[i + 1], Tamanho, false))
                    .Concat(Direita(o).Select((c, i) => AlturaCelula(c, larguras[9 + i], Tamanho, false))).Max()))];
                double Precisa(int de, int quantas) => Math.Max(alturas.Skip(de).Take(quantas).Sum(), precisaContrato);
                int Cabem(int de, double livre)
                {
                    int n = 0;
                    while (de + n < grupo.Count && Precisa(de, n + 1) <= livre) n++;
                    return n;
                }

                for (int inicio = 0; inicio < grupo.Count;)
                {
                    // Um contrato so quebra de pagina se nao couber numa pagina inteira.
                    int quantas = grupo.Count - inicio;
                    double livre = FimDoConteudo - _y;
                    if (Precisa(inicio, quantas) > livre)
                    {
                        double paginaInteira = FimDoConteudo - (78 + 22 + cabecalho);
                        if ((inicio == 0 && Precisa(inicio, quantas) <= paginaInteira) || Cabem(inicio, livre) == 0)
                        {
                            Pagina();
                            Topo();
                            continue;
                        }

                        quantas = Cabem(inicio, livre);
                    }

                    var parte = grupo.GetRange(inicio, quantas);
                    double[] h = alturas[inicio..(inicio + quantas)];
                    double sobra = Precisa(inicio, quantas) - h.Sum();
                    for (int i = 0; i < h.Length; i++) h[i] += sobra / h.Length;
                    double topo = _y, altura = h.Sum();

                    G.DrawRectangle(new XSolidBrush(FundoContrato), Margem, topo, larguras[0], altura);
                    G.DrawRectangle(fina, Margem, topo, larguras[0], altura);
                    double yTexto = topo + (altura - (precisaContrato - 8)) / 2;
                    foreach (var (bloco, cor) in blocosContrato) yTexto = Linhas(bloco, Margem, yTexto, larguras[0], false, cor, XStringFormats.TopCenter) + 2;

                    var mesclar = Enumerable.Range(0, 3).Select(c => parte.Select(o => Direita(o)[c]).Distinct().Count() == 1).ToArray();
                    double y = topo;
                    for (int i = 0; i < parte.Count; i++)
                    {
                        var o = parte[i];
                        bool listrada = zebra++ % 2 == 1;
                        if (listrada) G.DrawRectangle(new XSolidBrush(Zebra), Margem + larguras[0], y, xs[9] - larguras[0], h[i]);
                        var meio = Meio(o);
                        for (int c = 0; c < meio.Length; c++) Celula(meio[c], Margem + xs[c + 1], y, larguras[c + 1], h[i], Tamanho, false, fina);
                        var direita = Direita(o);
                        for (int c = 0; c < direita.Length; c++)
                        {
                            if (mesclar[c] && i > 0) continue;
                            double alturaCelula = mesclar[c] ? altura : h[i];
                            if (mesclar[c]) G.DrawRectangle(new XSolidBrush(FundoContrato), Margem + xs[9 + c], y, larguras[9 + c], alturaCelula);
                            else if (listrada) G.DrawRectangle(new XSolidBrush(Zebra), Margem + xs[9 + c], y, larguras[9 + c], alturaCelula);
                            Celula(direita[c], Margem + xs[9 + c], y, larguras[9 + c], alturaCelula, Tamanho, false, fina);
                        }

                        y += h[i];
                    }

                    G.DrawLine(new XPen(LinhaContrato, 1), Margem, topo + altura, Margem + Largura, topo + altura);
                    _y = topo + altura;
                    inicio += quantas;
                }
            }

            if (r.Situacao.Count > 1)
            {
                var t = r.Total;
                Celula[] valores = [Reais(t.Original), Reais(t.Aditivo), Percentual(t.PercentualAditado), Reais(t.Contratado), Reais(t.Pago), Reais(t.Saldo), Reais(t.Tramite)];
                double altura = Math.Max(Linha, valores.Select((c, i) => AlturaCelula(c, larguras[i + 2], Tamanho, true)).Max());
                if (_y + altura > FimDoConteudo)
                {
                    Pagina();
                    Topo();
                }

                G.DrawRectangle(new XSolidBrush(FundoTotal), Margem, _y, Largura, altura);
                Celula(new Celula("Total", null, true), Margem, _y, larguras[0] + larguras[1], altura, Tamanho, true, fina);
                for (int c = 0; c < valores.Length; c++) Celula(valores[c], Margem + xs[c + 2], _y, larguras[c + 2], altura, Tamanho, true, fina);
                Celula("", Margem + xs[9], _y, Largura - xs[9], altura, Tamanho, true, fina);
                G.DrawLine(new XPen(Azul, 1.4), Margem, _y, Margem + Largura, _y);
                _y += altura;
            }
        }

        /// <summary>Faixa azul com os titulos das colunas.</summary>
        private void Cabecalhos(IReadOnlyList<Bloco> titulos, double[] larguras, double altura)
        {
            double x = Margem;
            G.DrawRectangle(new XSolidBrush(Azul), Margem, _y, Largura, altura);
            for (int i = 0; i < titulos.Count; i++)
            {
                Linhas(titulos[i], x, _y + (altura - titulos[i].Altura) / 2, larguras[i], true, XColors.White, XStringFormats.TopCenter);
                x += larguras[i];
            }

            _y += altura;
        }

        /// <summary>Altura que a celula precisa para o texto inteiro (minimo de uma linha de tabela).</summary>
        private double AlturaCelula(Celula c, double largura, double tamanho, bool total) =>
            c.Texto.Length == 0 ? 0 : Math.Max(15, Ajustar(c.Texto, largura - 5, tamanho, total || c.Forte).Altura + 5.5);

        /// <summary>Celula com borda e o texto inteiro, centralizado (diminui um pouco ou quebra em linhas; nunca corta).</summary>
        private void Celula(Celula c, double x, double y, double largura, double altura, double tamanho, bool total, XPen caneta)
        {
            G.DrawRectangle(caneta, x, y, largura, altura);
            if (c.Texto.Length == 0) return;
            bool forte = total || c.Forte;
            var bloco = Ajustar(c.Texto, largura - 5, tamanho, forte);
            Linhas(bloco, x, y + (altura - bloco.Altura) / 2 + .2, largura, forte, c.Cor ?? Texto1, XStringFormats.TopCenter);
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
            Tabela("Medições", colunas, linhas, linhas.Count > 0 ? total : null, "Nenhuma medição com esses filtros.", minimas);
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
            var (titulos, cabecalho) = Titulos(colunas.Select(c => c.Titulo), larguras, Tamanho);
            var caneta = new XPen(Borda, .5);

            void Topo(double seguinte)
            {
                Secao(titulo, cabecalho + seguinte);
                Cabecalhos(titulos, larguras, cabecalho);
            }

            double AlturaLinha(Celula[] celulas, bool ehTotal) =>
                Math.Max(Altura, celulas.Select((c, i) => AlturaCelula(c, larguras[i], Tamanho, ehTotal)).Max());

            void Linha(Celula[] celulas, bool zebra, bool ehTotal, double altura)
            {
                if (ehTotal) G.DrawRectangle(new XSolidBrush(FundoTotal), Margem, _y, Largura, altura);
                else if (zebra) G.DrawRectangle(new XSolidBrush(Zebra), Margem, _y, Largura, altura);
                double x = Margem;
                for (int i = 0; i < celulas.Length; i++)
                {
                    Celula(celulas[i], x, _y, larguras[i], altura, Tamanho, ehTotal, caneta);
                    x += larguras[i];
                }

                if (ehTotal) G.DrawLine(new XPen(Azul, 1.4), Margem, _y, Margem + Largura, _y);
                _y += altura;
            }

            Topo(Altura * Math.Min(2, Math.Max(1, linhas.Count)));
            if (linhas.Count == 0 && semLinhas is not null)
            {
                G.DrawRectangle(caneta, Margem, _y, Largura, Altura);
                Escrever(semLinhas, Margem, _y + 4, Largura, Tamanho, false, Cinza, XStringFormats.TopCenter);
                _y += Altura;
                return;
            }

            for (int i = 0; i < linhas.Count; i++)
            {
                double altura = AlturaLinha(linhas[i], false);
                if (_y + altura > FimDoConteudo)
                {
                    Pagina();
                    Topo(altura);
                }

                Linha(linhas[i], i % 2 == 1, false, altura);
            }

            if (total is not null)
            {
                double altura = AlturaLinha(total, true);
                if (_y + altura > FimDoConteudo)
                {
                    Pagina();
                    Topo(altura);
                }

                Linha(total, false, true, altura);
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
                Linhas(Ajustar("Relatório de medições · " + r.Recorte, 270, 7, false, 5.5), Margem, y + 5, 270, false, Cinza, XStringFormats.TopLeft);
                Escrever("Gerado em " + HoraDeBrasilia.Texto(agora), LarguraPagina / 2 - 120, y + 5, 240, 7, false, Cinza, XStringFormats.TopCenter);
                Escrever($"Página {i + 1} de {doc.PageCount}", LarguraPagina - Margem - 200, y + 5, 200, 7, false, Cinza, XStringFormats.TopRight);
                _g = null;
            }
        }
    }
}
