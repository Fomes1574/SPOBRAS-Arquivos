using System.Text.Json;
using Spobras.Documentos.Pdf;

namespace Spobras.App.Servicos;

/// <summary>
/// "Meus carimbos": modelos de carimbo de identificacao guardados so neste computador, na pasta de dados do app.
/// Nunca vao para o historico (que guarda so nomes de arquivos), para relatorio de erro ou para outro lugar.
/// </summary>
public sealed class ServicoCarimbos
{
    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true };
    private readonly string _arquivo;
    private readonly Lock _trava = new();

    public ServicoCarimbos(string pastaDados)
    {
        _arquivo = Path.Combine(pastaDados, "carimbos.json");
    }

    public IReadOnlyList<CarimboIdentificacao> Listar()
    {
        lock (_trava)
        {
            try
            {
                return File.Exists(_arquivo)
                    ? JsonSerializer.Deserialize<List<CarimboIdentificacao>>(File.ReadAllText(_arquivo)) ?? []
                    : [];
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return []; // arquivo estragado: comeca sem modelos, sem travar o editor
            }
        }
    }

    /// <summary>Guarda (ou troca, pelo apelido) um modelo. Apelido vazio vira o nome ou "Carimbo".</summary>
    public CarimboIdentificacao Salvar(CarimboIdentificacao carimbo)
    {
        string apelido = carimbo.Apelido.Trim() is { Length: > 0 } a ? a : carimbo.Nome.Trim() is { Length: > 0 } n ? n : "Carimbo";
        var salvo = carimbo with { Apelido = apelido };
        lock (_trava)
        {
            var lista = Listar().Where(c => !c.Apelido.Equals(apelido, StringComparison.OrdinalIgnoreCase)).Append(salvo)
                .OrderBy(c => c.Apelido, StringComparer.CurrentCultureIgnoreCase).ToList();
            Gravar(lista);
        }

        return salvo;
    }

    public void Apagar(string apelido)
    {
        lock (_trava)
        {
            Gravar(Listar().Where(c => !c.Apelido.Equals(apelido, StringComparison.OrdinalIgnoreCase)).ToList());
        }
    }

    private void Gravar(List<CarimboIdentificacao> lista)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_arquivo)!);
        string temporario = _arquivo + ".novo";
        File.WriteAllText(temporario, JsonSerializer.Serialize(lista, Opcoes));
        File.Move(temporario, _arquivo, overwrite: true);
    }
}
