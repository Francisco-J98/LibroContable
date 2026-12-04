using Godot;
using LibroContable.Models;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>Fila de un libro (Ingresos o Gastos): datos del asiento, efecto cebra/hover y acciones Editar/Borrar.</summary>
public partial class FilaAsientoController : PanelContainer
{
    private Label _fecha = null!;
    private Label _categoria = null!;
    private Label _concepto = null!;
    private Label _importe = null!;
    private Button _botonEditar = null!;
    private Button _botonEliminar = null!;
    private Label _candado = null!;
    private AsientoContable? _asiento;
    private int _indice;

    public event Action<AsientoContable>? EditarSolicitado;

    public event Action<AsientoContable>? EliminarSolicitado;

    public override void _Ready()
    {
        _fecha = GetNode<Label>("%Fecha");
        _categoria = GetNode<Label>("%Categoria");
        _concepto = GetNode<Label>("%Concepto");
        _importe = GetNode<Label>("%Importe");
        _botonEditar = GetNode<Button>("%BotonEditar");
        _botonEliminar = GetNode<Button>("%BotonEliminar");
        _candado = GetNode<Label>("%Candado");

        CustomMinimumSize = new Vector2(0, Utilidades.Metricas.AltoFila);
        Utilidades.FijarAnchoColumna(_fecha, Utilidades.Metricas.AnchoColumnaFecha);
        Utilidades.FijarAnchoColumna(_importe, Utilidades.Metricas.AnchoColumnaImporte);
        Utilidades.FijarAnchoColumna(GetNode<Control>("%Acciones"), Utilidades.Metricas.AnchoColumnaAcciones);

        Utilidades.AplicarEstiloTexto(_fecha, Utilidades.Paleta.TextoSecundario, Utilidades.Metricas.FuenteSecundaria);
        Utilidades.AplicarEstiloTexto(_categoria, Utilidades.Paleta.TextoSecundario, Utilidades.Metricas.FuenteSecundaria);
        Utilidades.AplicarEstiloTexto(_concepto, Utilidades.Paleta.TextoPrincipal, Utilidades.Metricas.FuenteAsiento);
        Utilidades.AplicarEstiloTexto(_candado, Utilidades.Paleta.Cerrado, Utilidades.Metricas.FuenteSecundaria);
        Utilidades.AplicarEstiloBotonSecundario(_botonEditar);
        Utilidades.AplicarEstiloBotonSecundario(_botonEliminar);
        _botonEliminar.AddThemeColorOverride("font_color", Utilidades.Paleta.Gasto);
        _botonEliminar.AddThemeColorOverride("font_hover_color", Utilidades.Paleta.Gasto);

        _botonEditar.Pressed += () => Notificar(EditarSolicitado);
        _botonEliminar.Pressed += () => Notificar(EliminarSolicitado);
        MouseEntered += () => PintarFondo(resaltada: true);
        MouseExited += () => PintarFondo(resaltada: false);
    }

    /// <summary>Carga el asiento en la fila. Llamar después de añadir la fila al árbol.</summary>
    public void Configurar(AsientoContable asiento, int indice)
    {
        _asiento = asiento;
        _indice = indice;
        _fecha.Text = Utilidades.FormatearFechaVisual(asiento.Fecha);
        _categoria.Text = asiento.NombreCategoria;
        _concepto.Text = asiento.Concepto;
        _concepto.TooltipText = asiento.Notas ?? string.Empty;
        _importe.Text = Utilidades.FormatearEuros(asiento.Importe);
        Utilidades.AplicarEstiloImporte(_importe, asiento.Importe, asiento.Tipo);

        _botonEditar.Visible = !asiento.EstaCerrado;
        _botonEliminar.Visible = !asiento.EstaCerrado;
        _candado.Visible = asiento.EstaCerrado;
        PintarFondo(resaltada: false);
    }

    private void Notificar(Action<AsientoContable>? evento)
    {
        if (_asiento is not null)
        {
            evento?.Invoke(_asiento);
        }
    }

    private void PintarFondo(bool resaltada) => AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloFila(_indice, resaltada));
}
