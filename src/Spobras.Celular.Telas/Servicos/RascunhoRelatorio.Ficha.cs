using Spobras.Core;
using Spobras.Core.Relatorio;
using Spobras.Documentos.Imagens;

namespace Spobras.Celular.Servicos;

/// <summary>Um item da vistoria no rascunho do celular. Local, datas e descricao sao opcionais.</summary>
public sealed record ItemDoRascunho(string Id, string Nome)
{
    public string Local { get; init; } = "";
    public string Inicio { get; init; } = "";
    public string Fim { get; init; } = "";
    public string Descricao { get; init; } = "";
}

/// <summary>Um grupo da ordenacao "por legenda ou item".</summary>
public sealed record GrupoDoRascunho(string Chave, string Nome, string Tipo, int Quantas);

/// <summary>
/// Modelo com ficha, texto unico com formatacao, itens da vistoria, foto de abertura, ordenacoes e campos apagados
/// de proposito. Tudo no mesmo rascunho: trocar de modelo so muda o que aparece.
/// </summary>
public sealed partial class RascunhoRelatorio
{
    private bool _daBase;

    /// <summary>Campos que a ultima atualizacao pela Base deixou apagados (o usuario tinha apagado).</summary>
    public IReadOnlyList<string> ApagadosMantidos { get; private set; } = [];

    // ---- Modelo e texto ----

    public bool ComFicha => Dados.Tipo == TipoRelatorio.Ficha;
    public bool Simplificado => Dados.Tipo == TipoRelatorio.Simplificado;

    /// <summary>Limite da descricao do modelo (450 no Fotografico, 700 no Simplificado; a ficha nao tem).</summary>
    public int? LimiteDoTexto => OpcoesRelatorio.MaximoDoTexto(Dados.Tipo);

    /// <summary>Os itens da vistoria como topicos ("Nome · Local"), em HTML, para o botao "+ Itens" do editor.</summary>
    public string ItensComoTopicos() => TextoRico.Html(Dados.Itens.Where(i => i.Nome.Trim().Length > 0)
        .Select(i => new BlocoRico(TipoDeBloco.Topico, 0, [new TrechoRico(i.Local.Trim().Length > 0 ? $"{i.Nome.Trim()} · {i.Local.Trim()}" : i.Nome.Trim())])));

    public void TrocarTipo(TipoRelatorio tipo) => Alterar(d => d with { Tipo = tipo });

    /// <summary>Grava o texto unico (HTML restrito) e a descricao geral, que e o mesmo texto sem formatacao.</summary>
    public void DefinirTexto(string html)
    {
        string limpo = TextoRico.Normalizar(html);
        if (limpo == Dados.Observacoes)
        {
            return;
        }

        Alterar(d => d with { Observacoes = limpo, Descricao = TextoRico.Plano(limpo) });
    }

    public int CaracteresDaDescricao => TextoRico.Caracteres(Dados.Observacoes);

    // ---- Campos apagados de proposito ----

    private static readonly (string Nome, Func<DadosRascunho, string> Valor)[] CamposDaBase =
    [
        ("Unidade", d => d.Unidade), ("Contrato", d => d.Contrato), ("Lote", d => d.Lote), ("Portaria", d => d.Portaria),
        ("Contratada", d => d.Contratada), ("Data da OS", d => d.DataOs), ("Objeto", d => d.Objeto), ("Processo SEI", d => d.ProcessoSei),
        ("Modalidade", d => d.Modalidade), ("Término previsto", d => d.TerminoPrevisto), ("Situação", d => d.Situacao),
    ];

    /// <summary>Campo da Base esvaziado pelo usuario fica marcado; escrito de novo, desmarca.</summary>
    private static DadosRascunho LembrarApagados(DadosRascunho antes, DadosRascunho depois)
    {
        var apagados = depois.CamposApagados.ToHashSet(StringComparer.Ordinal);
        bool mudou = false;
        foreach (var (nome, valor) in CamposDaBase)
        {
            string novo = valor(depois).Trim(), velho = valor(antes).Trim();
            if (novo.Length > 0)
            {
                mudou |= apagados.Remove(nome);
            }
            else if (velho.Length > 0)
            {
                mudou |= apagados.Add(nome);
            }
        }

        return mudou ? depois with { CamposApagados = [.. apagados] } : depois;
    }

    // ---- Itens da vistoria ----

    public ItemDoRascunho? Item(string id) => id.Length == 0 ? null : Dados.Itens.FirstOrDefault(i => i.Id == id);

    public int QuantasDoItem(string id) => Dados.Fotos.Count(f => f.Item == id);

    public int FotosSemItem => Dados.Fotos.Count(f => f.Item.Length == 0 || Item(f.Item) is null);

    /// <summary>Cria o item (so com nome) e devolve o id. Sem nome, nao cria.</summary>
    public string? CriarItem(string nome, string local = "")
    {
        nome = nome.Trim();
        if (nome.Length == 0)
        {
            return null;
        }

        string id = Guid.NewGuid().ToString("N")[..12];
        Alterar(d => d with { Itens = [.. d.Itens, new ItemDoRascunho(id, nome) { Local = local.Trim() }] });
        return id;
    }

    public void AlterarItem(string id, Func<ItemDoRascunho, ItemDoRascunho> mudar) =>
        Alterar(d => d with { Itens = [.. d.Itens.Select(i => i.Id == id ? mudar(i) with { Id = id } : i)] });

    private Func<DadosRascunho, DadosRascunho>? _desfazerItens;

    /// <summary>Apaga o item: as fotos dele ficam sem item, com as legendas. Devolve quantas fotos eram dele.</summary>
    public int ApagarItem(string id)
    {
        if (Item(id) is not { } item)
        {
            return 0;
        }

        int posicao = Dados.Itens.FindIndex(i => i.Id == id);
        var dele = Dados.Fotos.Where(f => f.Item == id).Select(f => f.Arquivo).ToHashSet(StringComparer.Ordinal);
        Alterar(d => d with
        {
            Itens = [.. d.Itens.Where(i => i.Id != id)],
            Fotos = [.. d.Fotos.Select(f => f.Item == id ? f with { Item = "" } : f)],
            ItemDaCamera = d.ItemDaCamera == id ? "" : d.ItemDaCamera,
        });
        _desfazerItens = d =>
        {
            var itens = d.Itens.ToList();
            if (!itens.Any(i => i.Id == id))
            {
                itens.Insert(Math.Min(posicao, itens.Count), item);
            }

            return d with { Itens = itens, Fotos = [.. d.Fotos.Select(f => dele.Contains(f.Arquivo) ? f with { Item = id } : f)] };
        };
        return dele.Count;
    }

    /// <summary>Vincula as fotos ao item (id vazio = tirar do item). Devolve quantas mudaram. Tem Desfazer.</summary>
    public int Vincular(IEnumerable<int> indices, string id)
    {
        var alvo = indices.Where(i => i >= 0 && i < Dados.Fotos.Count).Select(i => Dados.Fotos[i].Arquivo).ToHashSet(StringComparer.Ordinal);
        if (id.Length > 0 && Item(id) is null)
        {
            return 0;
        }

        var antes = Dados.Fotos.Where(f => alvo.Contains(f.Arquivo)).ToDictionary(f => f.Arquivo, f => f.Item, StringComparer.Ordinal);
        int mudaram = antes.Count(x => x.Value != id);
        Alterar(d => d with { Fotos = [.. d.Fotos.Select(f => alvo.Contains(f.Arquivo) ? f with { Item = id } : f)] });
        _desfazerItens = d => d with { Fotos = [.. d.Fotos.Select(f => antes.TryGetValue(f.Arquivo, out string? velho) ? f with { Item = velho } : f)] };
        return mudaram;
    }

    /// <summary>Muda o item de uma foto so (na folha da foto), sem Desfazer.</summary>
    public void VincularFoto(int i, string id) => Trocar(i, f => f with { Item = id.Length == 0 || Item(id) is not null ? id : f.Item });

    /// <summary>Desfaz o ultimo apagar item ou vincular. Devolve false se nao havia o que desfazer.</summary>
    public bool DesfazerItens()
    {
        if (_desfazerItens is not { } desfazer)
        {
            return false;
        }

        _desfazerItens = null;
        Alterar(desfazer);
        return true;
    }

    public void EsquecerDesfazerItens() => _desfazerItens = null;

    /// <summary>Item em que as proximas fotos da camera entram (vazio = sem item).</summary>
    public void UsarItemNaCamera(string id) => Alterar(d => d with { ItemDaCamera = id.Length == 0 || d.Itens.Any(i => i.Id == id) ? id : "" });

    private Dictionary<string, ItemRelatorio> ItensDoRelatorio()
    {
        var itens = new Dictionary<string, ItemRelatorio>(StringComparer.Ordinal);
        foreach (var i in Dados.Itens.Where(i => i.Nome.Trim().Length > 0))
        {
            itens[i.Id] = new ItemRelatorio(i.Nome.Trim())
            {
                Local = i.Local.Trim(), Inicio = Formato.LerData(i.Inicio).Data, Fim = Formato.LerData(i.Fim).Data, Descricao = i.Descricao.Trim(),
            };
        }

        return itens;
    }

    // ---- Ordenar ----

    /// <summary>Em pe primeiro, deitadas e quadradas depois. Devolve false se ja estava assim.</summary>
    public bool EmPePrimeiro() => Reordenar(fotos => OrdemDasFotos.EmPePrimeiro(fotos, FormatoGirado));

    private string ChaveDoGrupo(FotoRascunho f) => OrdemDasFotos.ChaveDoGrupo(Item(f.Item) is null ? "" : f.Item, f.Legenda);

    /// <summary>Os grupos (item ou, sem item, a legenda) na ordem em que aparecem.</summary>
    public IReadOnlyList<GrupoDoRascunho> Grupos()
    {
        var fotos = Dados.Fotos;
        return [.. OrdemDasFotos.Grupos(fotos, ChaveDoGrupo).Select(chave =>
        {
            var exemplo = fotos.First(f => ChaveDoGrupo(f) == chave);
            bool porItem = Item(exemplo.Item) is not null;
            string nome = porItem ? Item(exemplo.Item)!.Nome.Trim() : exemplo.Legenda.Trim();
            return new GrupoDoRascunho(chave, nome.Length > 0 ? nome : "(sem legenda)", porItem ? "item" : "legenda", fotos.Count(f => ChaveDoGrupo(f) == chave));
        })];
    }

    /// <summary>Ordena pelos grupos na ordem escolhida (estavel). Devolve false se ja estava assim.</summary>
    public bool PorGrupos(IReadOnlyList<string> ordem) => Reordenar(fotos => OrdemDasFotos.PorGrupos(fotos, ChaveDoGrupo, ordem));

    // ---- Foto de abertura ----

    public static string LegendaDoTipo(string tipo) => tipo switch { "placa" => "Placa da obra", "fachada" => "Fachada da escola", _ => "" };

    /// <summary>
    /// A foto sai da lista e vira a foto de abertura da ficha. Se ja havia outra, ela volta para o fim da lista
    /// (nada se perde, nenhuma copia e apagada).
    /// </summary>
    public void UsarComoAbertura(int i)
    {
        if (i < 0 || i >= Dados.Fotos.Count)
        {
            return;
        }

        string arquivo = Dados.Fotos[i].Arquivo;
        Alterar(d =>
        {
            var foto = d.Fotos.FirstOrDefault(f => f.Arquivo == arquivo);
            if (foto is null)
            {
                return d;
            }

            var fotos = d.Fotos.Where(f => f.Arquivo != arquivo).ToList();
            if (d.Abertura is { } antiga)
            {
                fotos.Add(antiga);
            }

            return d with
            {
                Fotos = fotos,
                Abertura = foto with { Item = "" },
                IncluirAbertura = true,
                LegendaAbertura = d.LegendaAbertura.Trim().Length > 0 ? d.LegendaAbertura : LegendaDoTipo(d.TipoAbertura),
            };
        });
    }

    /// <summary>A foto de abertura volta para o fim da lista de fotos.</summary>
    public void DevolverAbertura() => Alterar(d => d.Abertura is { } a ? d with { Fotos = [.. d.Fotos, a], Abertura = null, IncluirAbertura = false } : d);

    /// <summary>Borracha: tira a foto e a legenda da ficha e desliga o interruptor. A copia continua guardada no app.</summary>
    public void TirarAbertura() => Alterar(d => d with { IncluirAbertura = false, LegendaAbertura = "" });

    public void LigarAbertura(bool ligar) =>
        Alterar(d => d with { IncluirAbertura = ligar && d.Abertura is not null, LegendaAbertura = ligar && d.LegendaAbertura.Trim().Length == 0 ? LegendaDoTipo(d.TipoAbertura) : d.LegendaAbertura });

    public void TrocarTipoAbertura(string tipo) => Alterar(d => d with { TipoAbertura = tipo, LegendaAbertura = LegendaDoTipo(tipo) });

    private FotoRelatorio? FotoDeAbertura()
    {
        if (!ComFicha || !Dados.IncluirAbertura || Dados.Abertura is not { } a)
        {
            return null;
        }

        var (l, at) = a.Largura is { } lg && a.Altura is { } al ? (lg, al) : LerTamanho(a);
        if (a.Rotacao % 180 != 0)
        {
            (l, at) = (at, l);
        }

        return new FotoRelatorio(Caminho(a), l, at) { Rotacao = a.Rotacao };
    }
}
