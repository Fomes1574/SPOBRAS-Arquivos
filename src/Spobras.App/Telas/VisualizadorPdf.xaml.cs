using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spobras.App.ViewModels;

namespace Spobras.App.Telas;

/// <summary>Previa de PDF (DataContext: <see cref="VisualizadorVm"/>). O editor usa a mesma previa com o que vai por cima da pagina.</summary>
public partial class VisualizadorPdf : UserControl
{
    public static readonly DependencyProperty SobreAPaginaProperty = DependencyProperty.Register(
        nameof(SobreAPagina), typeof(object), typeof(VisualizadorPdf));

    public static readonly DependencyProperty PermiteContinuaProperty = DependencyProperty.Register(
        nameof(PermiteContinua), typeof(bool), typeof(VisualizadorPdf), new PropertyMetadata(true, (d, _) => ((VisualizadorPdf)d).Ajustar()));

    public static readonly DependencyProperty PermiteReordenarProperty = DependencyProperty.Register(
        nameof(PermiteReordenar), typeof(bool), typeof(VisualizadorPdf));

    private VisualizadorVm? _vm;
    private Point _inicioMiniatura;
    private PaginaVisualVm? _miniaturaApertada;
    private bool _adiouSelecao;

    public VisualizadorPdf()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar();
    }

    /// <summary>Conteudo desenhado por cima da pagina grande (itens do editor).</summary>
    public object? SobreAPagina
    {
        get => GetValue(SobreAPaginaProperty);
        set => SetValue(SobreAPaginaProperty, value);
    }

    public bool PermiteContinua
    {
        get => (bool)GetValue(PermiteContinuaProperty);
        set => SetValue(PermiteContinuaProperty, value);
    }

    /// <summary>Arrastar miniaturas muda a ordem (editor).</summary>
    public bool PermiteReordenar
    {
        get => (bool)GetValue(PermiteReordenarProperty);
        set => SetValue(PermiteReordenarProperty, value);
    }

    /// <summary>Miniaturas selecionadas soltas antes da posicao indicada.</summary>
    public event EventHandler<int>? PaginasSoltas;

    /// <summary>Area da pagina grande (o editor liga o mouse nela).</summary>
    public FrameworkElement AreaDaPagina => Unica;

    private void Ligar()
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= AoMudarVm;
        }

        _vm = DataContext as VisualizadorVm;
        if (_vm is not null)
        {
            _vm.PropertyChanged += AoMudarVm;
        }

        Ajustar();
    }

    private void AoMudarVm(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VisualizadorVm.Continua))
        {
            Ajustar();
        }
        else if (e.PropertyName is nameof(VisualizadorVm.PaginaAtual) && _vm is not null)
        {
            if (_vm.Atual is { } atual)
            {
                Miniaturas.ScrollIntoView(atual);
            }

            if (_vm.Continua && !_rolandoPeloUsuario)
            {
                // Leva a rolagem ate a pagina escolhida.
                double y = _vm.Paginas.Take(_vm.PaginaAtual).Sum(p => p.AlturaNaTela + 12);
                Rolagem.ScrollToVerticalOffset(y);
            }
            else if (!_vm.Continua)
            {
                Rolagem.ScrollToVerticalOffset(0);
            }
        }
    }

    private void Ajustar()
    {
        if (!PermiteContinua && _vm is { Continua: true })
        {
            _vm.Continua = false;
        }

        OpcaoContinua.Visibility = PermiteContinua ? Visibility.Visible : Visibility.Collapsed;
        bool continua = _vm?.Continua == true;
        Unica.Visibility = continua ? Visibility.Collapsed : Visibility.Visible;
        Continuas.Visibility = continua ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AoMudarTamanho(object sender, SizeChangedEventArgs e) => _vm?.DefinirArea(Rolagem.ActualWidth, Rolagem.ActualHeight);

    private void AoRolar(object sender, MouseWheelEventArgs e)
    {
        if (_vm is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        if (e.Delta > 0)
        {
            _vm.AumentarCommand.Execute(null);
        }
        else
        {
            _vm.DiminuirCommand.Execute(null);
        }

        e.Handled = true;
    }

    private bool _rolandoPeloUsuario;

    private void AoRolarPaginas(object sender, ScrollChangedEventArgs e)
    {
        if (_vm is not { Continua: true } || e.VerticalChange == 0)
        {
            return;
        }

        // Pagina atual = a que ocupa o meio da area visivel.
        double meio = Rolagem.VerticalOffset + Rolagem.ViewportHeight / 2, y = 12;
        int indice = 0;
        foreach (var p in _vm.Paginas)
        {
            y += p.AlturaNaTela + 12;
            if (y > meio)
            {
                break;
            }

            indice++;
        }

        indice = Math.Clamp(indice, 0, Math.Max(0, _vm.Paginas.Count - 1));
        if (indice != _vm.PaginaAtual)
        {
            _rolandoPeloUsuario = true;
            _vm.PaginaAtual = indice;
            _rolandoPeloUsuario = false;
        }
    }

    private void AoTeclar(object sender, KeyEventArgs e)
    {
        if (_vm is null || e.OriginalSource is TextBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.PageDown:
                _vm.ProximaCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.PageUp:
                _vm.AnteriorCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Home when Keyboard.Modifiers == ModifierKeys.Control:
                _vm.PrimeiraCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.End when Keyboard.Modifiers == ModifierKeys.Control:
                _vm.UltimaCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F when Keyboard.Modifiers == ModifierKeys.Control:
                CaixaBusca.Focus();
                CaixaBusca.SelectAll();
                e.Handled = true;
                break;
        }
    }

    private void AoIrPara(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _vm?.IrParaPaginaCommand.Execute(null);
        }
    }

    private void AoBuscar(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm is not null)
        {
            _ = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? _vm.BuscarAnteriorCommand.ExecuteAsync(null) : _vm.BuscarProximoCommand.ExecuteAsync(null);
        }
    }

    // ---------------- Area marcada (PDF para Excel) ----------------

    private Point? _inicioArea;

    private void AoComecarArea(object sender, MouseButtonEventArgs e)
    {
        _inicioArea = e.GetPosition(CamadaArea);
        CamadaArea.CaptureMouse();
        AreaArrastada.Visibility = Visibility.Visible;
        AreaArrastada.Width = AreaArrastada.Height = 0;
        e.Handled = true;
    }

    private void AoArrastarArea(object sender, MouseEventArgs e)
    {
        if (_inicioArea is not { } a)
        {
            return;
        }

        var b = e.GetPosition(CamadaArea);
        Canvas.SetLeft(AreaArrastada, Math.Min(a.X, b.X));
        Canvas.SetTop(AreaArrastada, Math.Min(a.Y, b.Y));
        AreaArrastada.Width = Math.Abs(b.X - a.X);
        AreaArrastada.Height = Math.Abs(b.Y - a.Y);
    }

    private void AoTerminarArea(object sender, MouseButtonEventArgs e)
    {
        CamadaArea.ReleaseMouseCapture();
        AreaArrastada.Visibility = Visibility.Collapsed;
        if (_inicioArea is { } a && _vm is not null)
        {
            var b = e.GetPosition(CamadaArea);
            _vm.MarcarArea(a.X, a.Y, b.X, b.Y);
        }

        _inicioArea = null;
    }

    // ---------------- Miniaturas: clicar, marcar e arrastar ----------------

    private static T? Subir<T>(DependencyObject? d)
        where T : DependencyObject
    {
        while (d is not null and not T)
        {
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }

        return d as T;
    }

    private void AoApertarMiniatura(object sender, MouseButtonEventArgs e)
    {
        _miniaturaApertada = Subir<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as PaginaVisualVm;
        _inicioMiniatura = e.GetPosition(Miniaturas);
        _adiouSelecao = false;
        if (_miniaturaApertada is null)
        {
            return;
        }

        // Clique numa miniatura ja selecionada (sem Ctrl/Shift): espera soltar para nao perder a selecao de varias ao arrastar.
        if (PermiteReordenar && _miniaturaApertada.Selecionada && Keyboard.Modifiers == ModifierKeys.None)
        {
            _adiouSelecao = true;
            e.Handled = true;
        }

        Miniaturas.PreviewMouseLeftButtonUp -= AoSoltarMouseMiniatura;
        Miniaturas.PreviewMouseLeftButtonUp += AoSoltarMouseMiniatura;
    }

    private void AoSoltarMouseMiniatura(object sender, MouseButtonEventArgs e)
    {
        Miniaturas.PreviewMouseLeftButtonUp -= AoSoltarMouseMiniatura;
        if (_miniaturaApertada is null || _vm is null)
        {
            return;
        }

        if (_adiouSelecao)
        {
            foreach (var p in _vm.Paginas)
            {
                p.Selecionada = ReferenceEquals(p, _miniaturaApertada);
            }
        }

        _vm.ClicarMiniaturaCommand.Execute(_miniaturaApertada);
        _miniaturaApertada = null;
    }

    private void AoMoverMiniatura(object sender, MouseEventArgs e)
    {
        if (!PermiteReordenar || _miniaturaApertada is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var agora = e.GetPosition(Miniaturas);
        if (Math.Abs(agora.Y - _inicioMiniatura.Y) < SystemParameters.MinimumVerticalDragDistance * 2)
        {
            return;
        }

        if (!_miniaturaApertada.Selecionada)
        {
            _miniaturaApertada.Selecionada = true;
        }

        Miniaturas.PreviewMouseLeftButtonUp -= AoSoltarMouseMiniatura;
        _miniaturaApertada = null;
        DragDrop.DoDragDrop(Miniaturas, new DataObject("spobras-paginas", true), DragDropEffects.Move);
    }

    private void AoArrastarMiniatura(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("spobras-paginas") ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void AoSoltarMiniatura(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("spobras-paginas") || _vm is null)
        {
            return;
        }

        e.Handled = true;
        var item = Subir<ListBoxItem>(e.OriginalSource as DependencyObject);
        int destino = _vm.Paginas.Count;
        if (item?.DataContext is PaginaVisualVm alvo)
        {
            bool metadeDeBaixo = e.GetPosition(item).Y > item.ActualHeight / 2;
            destino = alvo.Indice + (metadeDeBaixo ? 1 : 0);
        }

        PaginasSoltas?.Invoke(this, destino);
    }
}
