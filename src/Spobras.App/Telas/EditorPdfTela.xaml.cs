using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Spobras.App.ViewModels;
using Spobras.Documentos.Pdf;

namespace Spobras.App.Telas;

/// <summary>
/// Editar PDF: desenha por cima da pagina o que foi acrescentado (itens e campos de formulario) e transforma o mouse em
/// acoes do <see cref="EditorPdfVm"/>. O desenho aqui e so aproximado; a previa antes de salvar mostra o arquivo de verdade.
/// </summary>
public partial class EditorPdfTela : UserControl
{
    private enum Gesto
    {
        Nenhum,
        Clique,
        Desenhar,
        Livre,
        Mover,
        Redimensionar,
        MoverCampo,
    }

    private const string Redimensionador = "redimensionar";
    private const string ItemDesenhado = "item";

    private readonly Dictionary<string, FrameworkElement> _campos = [];
    private readonly Dictionary<string, ImageSource?> _imagens = new(StringComparer.OrdinalIgnoreCase);
    private EditorPdfVm? _vm;
    private Gesto _gesto;
    private Point _inicio;
    private Guid _alvo;
    private string? _campoAlvo;
    private Rect _lugarInicial;
    private readonly List<Point> _livre = [];
    private Shape? _rascunho;
    private bool _agendado;
    private bool _atualizandoCampos;

    /// <summary>Camada por cima da pagina grande: itens, campos e o mouse.</summary>
    private readonly Canvas Sobre = new() { Background = Brushes.Transparent, ClipToBounds = true };

    public EditorPdfTela()
    {
        InitializeComponent();
        Sobre.MouseLeftButtonDown += AoApertarPagina;
        Sobre.MouseMove += AoMoverNaPagina;
        Sobre.MouseLeftButtonUp += AoSoltarNaPagina;
        Visualizador.SobreAPagina = Sobre;
        DataContextChanged += (_, _) => Ligar();
    }

    private double Escala => _vm is null ? 1 : _vm.Visualizador.Zoom * _vm.Visualizador.Densidade;

    private void Ligar()
    {
        if (_vm is not null)
        {
            _vm.ItensDaPagina.CollectionChanged -= AoMudarLista;
            _vm.CamposDaPagina.CollectionChanged -= AoMudarLista;
            _vm.PropertyChanged -= AoMudarVm;
        }

        _vm = DataContext as EditorPdfVm;
        if (_vm is not null)
        {
            _vm.ItensDaPagina.CollectionChanged += AoMudarLista;
            _vm.CamposDaPagina.CollectionChanged += AoMudarLista;
            _vm.PropertyChanged += AoMudarVm;
        }

        Agendar();
    }

    private void AoMudarVm(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditorPdfVm.MoverCampos):
                Agendar();
                break;
            case nameof(EditorPdfVm.Ferramenta):
                Sobre.Cursor = _vm!.Ferramenta == FerramentaEditor.Selecionar ? Cursors.Arrow : Cursors.Cross;
                break;
        }
    }

    private void AoMudarLista(object? sender, NotifyCollectionChangedEventArgs e) => Agendar();

    /// <summary>A lista muda em varios passos (limpa e enche): redesenha uma vez so, depois.</summary>
    private void Agendar()
    {
        if (_agendado)
        {
            return;
        }

        _agendado = true;
        Dispatcher.BeginInvoke(() =>
        {
            _agendado = false;
            Redesenhar();
        }, System.Windows.Threading.DispatcherPriority.Render);
    }

    // ---------------- Desenho ----------------

    private void Redesenhar()
    {
        for (int i = Sobre.Children.Count - 1; i >= 0; i--)
        {
            if (Sobre.Children[i] is FrameworkElement { Tag: ItemDesenhado or Redimensionador } || Sobre.Children[i] is FrameworkElement { Tag: Guid })
            {
                Sobre.Children.RemoveAt(i);
            }
        }

        if (_vm is null)
        {
            return;
        }

        double k = Escala;
        foreach (var item in _vm.ItensDaPagina)
        {
            var visual = Desenhar(item, k);
            var caixa = new Grid { Width = Math.Max(4, item.Largura), Height = Math.Max(4, item.Altura), Background = Brushes.Transparent, Tag = item.Id };
            caixa.Children.Add(visual);
            if (item.EmTodas)
            {
                caixa.ToolTip = "Em todas as páginas";
            }

            if (item.Selecionado)
            {
                caixa.Children.Add(new Rectangle
                {
                    Stroke = (Brush)FindResource("Azul"),
                    StrokeThickness = 1.5,
                    StrokeDashArray = [4, 3],
                    Margin = new Thickness(-3),
                    IsHitTestVisible = false,
                });
            }

            Canvas.SetLeft(caixa, item.X);
            Canvas.SetTop(caixa, item.Y);
            Sobre.Children.Add(caixa);

            if (item.Selecionado)
            {
                var alca = new Rectangle
                {
                    Width = 12,
                    Height = 12,
                    Fill = (Brush)FindResource("Azul"),
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5,
                    Cursor = Cursors.SizeNWSE,
                    Tag = Redimensionador,
                    ToolTip = "Arraste para mudar o tamanho",
                };
                Canvas.SetLeft(alca, item.X + item.Largura - 6);
                Canvas.SetTop(alca, item.Y + item.Altura - 6);
                Panel.SetZIndex(alca, 5);
                Sobre.Children.Add(alca);
            }
        }

        DesenharCampos(k);
        if (_rascunho is not null && !Sobre.Children.Contains(_rascunho))
        {
            Sobre.Children.Add(_rascunho);
        }
    }

    private static Brush Cor(string hex, byte alfa = 255)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString("#" + hex);
            var pincel = new SolidColorBrush(Color.FromArgb(alfa, c.R, c.G, c.B));
            pincel.Freeze();
            return pincel;
        }
        catch (FormatException)
        {
            return Brushes.Black;
        }
    }

    private UIElement Desenhar(ItemNaTela item, double k)
    {
        switch (item.Item)
        {
            case TextoSobre t:
                return new TextBlock
                {
                    Text = t.Texto,
                    FontSize = Math.Max(1, t.Tamanho * k),
                    FontWeight = t.Negrito ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = Cor(t.Cor),
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = t.Alinhamento switch { AlinhamentoTexto.Centro => TextAlignment.Center, AlinhamentoTexto.Direita => TextAlignment.Right, _ => TextAlignment.Left },
                    IsHitTestVisible = false,
                };
            case CorretivoSobre c:
                return new Border
                {
                    Background = Brushes.White,
                    BorderBrush = (Brush)FindResource("BordaClara"),
                    BorderThickness = new Thickness(0.5),
                    Child = new TextBlock { Text = c.Texto, FontSize = Math.Max(1, c.Tamanho * k), TextWrapping = TextWrapping.Wrap },
                    IsHitTestVisible = false,
                };
            case MarcaSobre m:
                return new Viewbox
                {
                    Child = new TextBlock
                    {
                        Text = m.Tipo switch { TipoMarca.Certo => "✓", TipoMarca.Errado => "✗", _ => "●" },
                        Foreground = Cor(m.Cor),
                        FontWeight = FontWeights.Bold,
                    },
                    IsHitTestVisible = false,
                };
            case ImagemSobre i:
                return new Image { Source = Imagem(i.Caminho), Stretch = Stretch.Fill, IsHitTestVisible = false };
            case CarimboSobre cs:
                return Carimbo(cs.Carimbo);
            case FormaSobre f:
                return Forma(f, k);
            default:
                return new Rectangle();
        }
    }

    private ImageSource? Imagem(string caminho)
    {
        if (_imagens.TryGetValue(caminho, out var pronta))
        {
            return pronta;
        }

        ImageSource? imagem = null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = 800;
            bmp.UriSource = new Uri(caminho);
            bmp.EndInit();
            bmp.Freeze();
            imagem = bmp;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or UnauthorizedAccessException)
        {
            // Sem desenho na tela; a previa mostra o aviso.
        }

        _imagens[caminho] = imagem;
        return imagem;
    }

    private static UIElement Carimbo(CarimboIdentificacao c)
    {
        double letra = c.TamanhoDaLetra;
        var pilha = new StackPanel { Margin = new Thickness(letra * 0.6) };
        if (c.LinhaAssinatura)
        {
            pilha.Children.Add(new Rectangle { Height = 0.8, Fill = Brushes.Black, Margin = new Thickness(0, letra * 2.2, 0, letra * 0.3) });
        }

        foreach (var (texto, negrito) in c.Linhas())
        {
            pilha.Children.Add(new TextBlock
            {
                Text = texto,
                FontSize = letra,
                FontWeight = negrito ? FontWeights.Bold : FontWeights.Normal,
                TextAlignment = c.Centralizado ? TextAlignment.Center : TextAlignment.Left,
                MinWidth = letra * 14,
            });
        }

        return new Viewbox
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
            Child = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = c.Moldura ? Brushes.Black : Brushes.Transparent,
                BorderThickness = new Thickness(0.8),
                Child = pilha,
            },
        };
    }

    private static UIElement Forma(FormaSobre f, double k)
    {
        var cor = Cor(f.Cor);
        double espessura = Math.Max(1, f.Espessura * k);
        switch (f.Tipo)
        {
            case TipoForma.Retangulo:
                return new Rectangle { Stroke = cor, StrokeThickness = espessura, IsHitTestVisible = false };
            case TipoForma.Elipse:
                return new Ellipse { Stroke = cor, StrokeThickness = espessura, IsHitTestVisible = false };
            case TipoForma.Realce:
                return new Rectangle { Fill = Cor(f.Cor, 90), IsHitTestVisible = false };
        }

        var pontos = new PointCollection(f.Pontos.Select(p => new Point((p.X - f.X) * k, (p.Y - f.Y) * k)));
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(new Polyline { Points = pontos, Stroke = cor, StrokeThickness = espessura, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        if (f.Tipo == TipoForma.Seta && pontos.Count >= 2)
        {
            Point a = pontos[^2], b = pontos[^1];
            var d = b - a;
            if (d.Length > 0.1)
            {
                d.Normalize();
                var n = new Vector(-d.Y, d.X);
                double tam = Math.Max(8, espessura * 4);
                canvas.Children.Add(new Polygon { Points = [b, b - d * tam + n * tam * 0.5, b - d * tam - n * tam * 0.5], Fill = cor });
            }
        }

        return canvas;
    }

    // ---------------- Campos de formulario ----------------

    private static string Chave(CampoNaTela c) => $"{c.Nome}|{c.Opcoes.FirstOrDefault()}|{c.X:F0}";

    private void DesenharCampos(double k)
    {
        if (_vm is null)
        {
            return;
        }

        _atualizandoCampos = true;
        try
        {
            var desejados = _vm.CamposDaPagina.ToDictionary(c => $"{c.Nome}|{c.Opcoes.FirstOrDefault()}|{c.Tipo}");
            foreach (var (chave, controle) in _campos.ToList())
            {
                if (!desejados.ContainsKey(chave))
                {
                    Sobre.Children.Remove(controle);
                    _campos.Remove(chave);
                }
            }

            for (int i = Sobre.Children.Count - 1; i >= 0; i--)
            {
                if (Sobre.Children[i] is FrameworkElement { Tag: string marca } && marca.StartsWith("campo:", StringComparison.Ordinal))
                {
                    Sobre.Children.RemoveAt(i);
                }
            }

            foreach (var (chave, campo) in desejados)
            {
                if (!_campos.TryGetValue(chave, out var controle))
                {
                    controle = CriarCampo(campo);
                    _campos[chave] = controle;
                    Panel.SetZIndex(controle, 10);
                    Sobre.Children.Add(controle);
                }

                controle.Width = Math.Max(10, campo.Largura);
                controle.Height = Math.Max(10, campo.Altura);
                Canvas.SetLeft(controle, campo.X);
                Canvas.SetTop(controle, campo.Y);
                controle.IsHitTestVisible = !_vm.MoverCampos;
                if (!controle.IsKeyboardFocusWithin)
                {
                    switch (controle)
                    {
                        case TextBox caixa when caixa.Text != campo.Valor:
                            caixa.Text = campo.Valor;
                            break;
                        case CheckBox marca:
                            marca.IsChecked = campo.Marcado;
                            break;
                        case ComboBox lista when (lista.Text ?? "") != campo.Valor:
                            lista.Text = campo.Valor;
                            break;
                    }
                }

                if (controle is TextBox t)
                {
                    t.FontSize = Math.Clamp(campo.Altura * 0.6, 6, 16);
                }

                if (_vm.MoverCampos && campo.Tipo != TipoCampo.Opcao)
                {
                    var moldura = new Rectangle
                    {
                        Width = controle.Width,
                        Height = controle.Height,
                        Stroke = (Brush)FindResource("Azul"),
                        StrokeThickness = 1.5,
                        StrokeDashArray = [3, 2],
                        Fill = new SolidColorBrush(Color.FromArgb(40, 21, 101, 192)),
                        Cursor = Cursors.SizeAll,
                        Tag = "campo:" + campo.Nome,
                        ToolTip = $"Arraste para mudar “{campo.Nome}” de lugar",
                    };
                    Canvas.SetLeft(moldura, campo.X);
                    Canvas.SetTop(moldura, campo.Y);
                    Panel.SetZIndex(moldura, 20);
                    Sobre.Children.Add(moldura);
                }
            }
        }
        finally
        {
            _atualizandoCampos = false;
        }
    }

    private FrameworkElement CriarCampo(CampoNaTela campo)
    {
        var fundo = new SolidColorBrush(Color.FromArgb(50, 21, 101, 192));
        string nome = campo.Nome;
        switch (campo.Tipo)
        {
            case TipoCampo.Caixa:
            case TipoCampo.Opcao:
                var marca = new CheckBox
                {
                    IsChecked = campo.Marcado,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = fundo,
                    ToolTip = campo.Tipo == TipoCampo.Opcao ? $"{nome}: {campo.Opcoes.FirstOrDefault()}" : nome,
                };
                AutomationPropertiesNome(marca, nome);
                string? opcao = campo.Tipo == TipoCampo.Opcao ? campo.Opcoes.FirstOrDefault() : null;
                marca.Checked += (_, _) => Preencher(nome, opcao, true);
                marca.Unchecked += (_, _) =>
                {
                    if (opcao is null)
                    {
                        Preencher(nome, null, false);
                    }
                    else if (!_atualizandoCampos)
                    {
                        marca.IsChecked = true; // botao de opcao: escolhe outra opcao para trocar
                    }
                };
                return marca;
            case TipoCampo.Escolha:
                var lista = new ComboBox { ItemsSource = campo.Opcoes, IsEditable = true, Text = campo.Valor, ToolTip = nome, FontSize = 11, Background = fundo };
                AutomationPropertiesNome(lista, nome);
                lista.SelectionChanged += (_, _) => Preencher(nome, lista.SelectedItem as string ?? lista.Text, null);
                lista.LostFocus += (_, _) => Preencher(nome, lista.Text, null);
                return lista;
            default:
                var caixa = new TextBox { Text = campo.Valor, Background = fundo, BorderThickness = new Thickness(0.5), Padding = new Thickness(1, 0, 1, 0), ToolTip = nome, VerticalContentAlignment = VerticalAlignment.Center };
                AutomationPropertiesNome(caixa, nome);
                caixa.TextChanged += (_, _) => Preencher(nome, caixa.Text, null);
                return caixa;
        }
    }

    private static void AutomationPropertiesNome(DependencyObject d, string nome) => System.Windows.Automation.AutomationProperties.SetName(d, "Campo " + nome);

    private void Preencher(string nome, string? valor, bool? marcado)
    {
        if (_atualizandoCampos || _vm is null)
        {
            return;
        }

        _vm.PreencherCampo(nome, valor, marcado);
    }

    // ---------------- Mouse ----------------

    private static FrameworkElement? AlvoDoClique(DependencyObject? origem, Canvas sobre)
    {
        for (var d = origem; d is not null && !ReferenceEquals(d, sobre); d = VisualTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement { Tag: Guid or Redimensionador } fe || (d is FrameworkElement { Tag: string s } fe2 && s.StartsWith("campo:", StringComparison.Ordinal) && (fe = fe2) is not null))
            {
                return fe;
            }
        }

        return null;
    }

    private void AoApertarPagina(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        Focus();
        _inicio = e.GetPosition(Sobre);
        double k = Escala;
        var alvo = AlvoDoClique(e.OriginalSource as DependencyObject, Sobre);
        _gesto = Gesto.Nenhum;

        if (alvo is { Tag: Redimensionador } && _vm.ItemSelecionado is { } sel)
        {
            _gesto = Gesto.Redimensionar;
            _alvo = sel.Id;
            _lugarInicial = new Rect(sel.Item.X, sel.Item.Y, sel.Item.Largura, sel.Item.Altura);
            _vm.ComecarGesto();
        }
        else if (alvo is { Tag: string marca } && marca.StartsWith("campo:", StringComparison.Ordinal))
        {
            _campoAlvo = marca["campo:".Length..];
            var campo = _vm.CamposDaPagina.First(c => c.Nome == _campoAlvo);
            _lugarInicial = new Rect(campo.X / k, campo.Y / k, campo.Largura / k, campo.Altura / k);
            _gesto = Gesto.MoverCampo;
            _vm.ComecarGesto();
        }
        else if (alvo is { Tag: Guid id } && (_vm.Ferramenta == FerramentaEditor.Selecionar || _vm.Selecionado == id))
        {
            _vm.Selecionar(id);
            var item = _vm.Estado.Itens.First(i => i.Id == id).Item;
            _alvo = id;
            _lugarInicial = new Rect(item.X, item.Y, item.Largura, item.Altura);
            _gesto = Gesto.Mover;
            _vm.ComecarGesto();
            if (e.ClickCount == 2 && item is TextoSobre or CorretivoSobre)
            {
                FocarTexto();
            }
        }
        else
        {
            switch (_vm.Ferramenta)
            {
                case FerramentaEditor.Livre:
                    _gesto = Gesto.Livre;
                    _livre.Clear();
                    _livre.Add(_inicio);
                    _rascunho = new Polyline { Stroke = Cor(_vm.CorForma), StrokeThickness = Math.Max(1, _vm.EspessuraForma * k), Points = [_inicio], IsHitTestVisible = false, Tag = ItemDesenhado };
                    Sobre.Children.Add(_rascunho);
                    break;
                case FerramentaEditor.Retangulo or FerramentaEditor.Elipse or FerramentaEditor.Realce or FerramentaEditor.Corretivo or FerramentaEditor.Texto:
                    _gesto = Gesto.Desenhar;
                    _rascunho = new Rectangle { Stroke = (Brush)FindResource("Azul"), StrokeDashArray = [4, 3], IsHitTestVisible = false, Tag = ItemDesenhado };
                    break;
                case FerramentaEditor.Linha or FerramentaEditor.Seta:
                    _gesto = Gesto.Desenhar;
                    _rascunho = new Line { Stroke = Cor(_vm.CorForma), StrokeThickness = Math.Max(1, _vm.EspessuraForma * k), X1 = _inicio.X, Y1 = _inicio.Y, X2 = _inicio.X, Y2 = _inicio.Y, IsHitTestVisible = false, Tag = ItemDesenhado };
                    Sobre.Children.Add(_rascunho);
                    break;
                default:
                    _gesto = Gesto.Clique;
                    break;
            }
        }

        Sobre.CaptureMouse();
        e.Handled = true;
    }

    private void AoMoverNaPagina(object sender, MouseEventArgs e)
    {
        if (_vm is null || _gesto is Gesto.Nenhum or Gesto.Clique || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var agora = e.GetPosition(Sobre);
        double k = Escala, dx = (agora.X - _inicio.X) / k, dy = (agora.Y - _inicio.Y) / k;
        switch (_gesto)
        {
            case Gesto.Mover:
                _vm.MoverItem(_alvo, _lugarInicial.X + dx, _lugarInicial.Y + dy);
                break;
            case Gesto.Redimensionar:
                _vm.RedimensionarItem(_alvo, _lugarInicial.Width + dx, _lugarInicial.Height + dy);
                break;
            case Gesto.MoverCampo:
                _vm.MoverCampo(_campoAlvo!, _lugarInicial.X + dx, _lugarInicial.Y + dy, _lugarInicial.Width, _lugarInicial.Height);
                break;
            case Gesto.Livre when _rascunho is Polyline linha:
                if ((agora - _livre[^1]).Length >= 2)
                {
                    _livre.Add(agora);
                    linha.Points.Add(agora);
                }

                break;
            case Gesto.Desenhar when _rascunho is Line reta:
                reta.X2 = agora.X;
                reta.Y2 = agora.Y;
                break;
            case Gesto.Desenhar when _rascunho is Rectangle caixa:
                if (!Sobre.Children.Contains(caixa))
                {
                    Sobre.Children.Add(caixa);
                }

                Canvas.SetLeft(caixa, Math.Min(_inicio.X, agora.X));
                Canvas.SetTop(caixa, Math.Min(_inicio.Y, agora.Y));
                caixa.Width = Math.Abs(agora.X - _inicio.X);
                caixa.Height = Math.Abs(agora.Y - _inicio.Y);
                break;
        }
    }

    private void AoSoltarNaPagina(object sender, MouseButtonEventArgs e)
    {
        Sobre.ReleaseMouseCapture();
        if (_vm is null)
        {
            return;
        }

        var fim = e.GetPosition(Sobre);
        double k = Escala;
        var gesto = _gesto;
        _gesto = Gesto.Nenhum;
        if (_rascunho is not null)
        {
            Sobre.Children.Remove(_rascunho);
            _rascunho = null;
        }

        switch (gesto)
        {
            case Gesto.Mover or Gesto.Redimensionar or Gesto.MoverCampo:
                _vm.TerminarGesto();
                break;
            case Gesto.Livre:
                _vm.DesenharLivre([.. _livre.Select(p => (p.X / k, p.Y / k))]);
                break;
            case Gesto.Desenhar:
                var antes = _vm.Ferramenta;
                _vm.ArrastarNaPagina(_inicio.X / k, _inicio.Y / k, fim.X / k, fim.Y / k);
                if (antes is FerramentaEditor.Texto or FerramentaEditor.Corretivo)
                {
                    FocarTexto();
                }

                break;
            case Gesto.Clique:
                var ferramenta = _vm.Ferramenta;
                _vm.ClicarNaPagina(fim.X / k, fim.Y / k);
                if (ferramenta is FerramentaEditor.Texto or FerramentaEditor.Data)
                {
                    FocarTexto();
                }

                break;
        }
    }

    private void FocarTexto() => Dispatcher.BeginInvoke(() =>
    {
        CaixaTexto.Focus();
        CaixaTexto.SelectAll();
    }, System.Windows.Threading.DispatcherPriority.Input);

    private void AoSoltarPaginas(object? sender, int destino) => _ = _vm?.MoverPara(destino);

    private void AoTeclar(object sender, KeyEventArgs e)
    {
        if (_vm is null || !_vm.TemArquivo)
        {
            return;
        }

        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool digitando = e.OriginalSource is TextBox or ComboBox;
        if (ctrl && e.Key == Key.Z && !digitando)
        {
            _ = _vm.DesfazerCommand.ExecuteAsync(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.Y && !digitando)
        {
            _ = _vm.RefazerCommand.ExecuteAsync(null);
            e.Handled = true;
            return;
        }

        if (digitando)
        {
            return;
        }

        double passo = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete when _vm.TemSelecionado:
                _vm.ApagarItemCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                _vm.Ferramenta = FerramentaEditor.Selecionar;
                _vm.Selecionado = null;
                e.Handled = true;
                break;
            case Key.Left when _vm.TemSelecionado:
                _vm.Empurrar(-passo, 0);
                e.Handled = true;
                break;
            case Key.Right when _vm.TemSelecionado:
                _vm.Empurrar(passo, 0);
                e.Handled = true;
                break;
            case Key.Up when _vm.TemSelecionado:
                _vm.Empurrar(0, -passo);
                e.Handled = true;
                break;
            case Key.Down when _vm.TemSelecionado:
                _vm.Empurrar(0, passo);
                e.Handled = true;
                break;
        }
    }
}
