using Godot;
using LibroContable.Models;
using LibroContable.Services;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>Gestión dinámica de categorías: crear, renombrar y activar/desactivar, por tipo de movimiento.</summary>
public partial class ModalCategoriasController : ModalBase
{
    private Button _botonTipoIngresos = null!;
    private Button _botonTipoGastos = null!;
    private VBoxContainer _lista = null!;
    private LineEdit _campoNueva = null!;
    private Label _errores = null!;
    private ContabilidadService? _contabilidad;
    private TipoMovimiento _tipo = TipoMovimiento.Ingreso;

    /// <summary>Se emite tras cualquier alta, renombrado o cambio de estado.</summary>
    public event Action? CategoriasCambiadas;

    public override void _Ready()
    {
        base._Ready();
        _botonTipoIngresos = GetNode<Button>("%BotonTipoIngresos");
        _botonTipoGastos = GetNode<Button>("%BotonTipoGastos");
        _lista = GetNode<VBoxContainer>("%Lista");
        _campoNueva = GetNode<LineEdit>("%CampoNuevaCategoria");
        _errores = GetNode<Label>("%Errores");
        Button botonCrear = GetNode<Button>("%BotonCrear");
        Button botonCerrar = GetNode<Button>("%BotonCerrar");

        Utilidades.AplicarEstiloTexto(GetNode<Label>("%Titulo"), Utilidades.Paleta.TextoPrincipal, Utilidades.Metricas.FuenteTituloSeccion);
        Utilidades.AplicarEstiloInput(_campoNueva);
        _campoNueva.MaxLength = Utilidades.LongitudMaximaNombreCategoria;
        Utilidades.AplicarEstiloMensajeError(_errores);
        Utilidades.AplicarEstiloBoton(botonCrear, Utilidades.Paleta.Primario);
        Utilidades.AplicarEstiloBotonSecundario(botonCerrar);

        _botonTipoIngresos.Pressed += () => CambiarTipo(TipoMovimiento.Ingreso);
        _botonTipoGastos.Pressed += () => CambiarTipo(TipoMovimiento.Gasto);
        botonCrear.Pressed += CrearCategoria;
        _campoNueva.TextSubmitted += _ => CrearCategoria();
        botonCerrar.Pressed += CerrarModal;
    }

    public void Configurar(ContabilidadService contabilidad) => _contabilidad = contabilidad;

    public void Abrir(TipoMovimiento tipoInicial)
    {
        _campoNueva.Text = string.Empty;
        CambiarTipo(tipoInicial);
        Mostrar();
    }

    private ContabilidadService Contabilidad =>
        _contabilidad ?? throw new InvalidOperationException("ModalCategorias no está configurado: llama a Configurar().");

    private void CambiarTipo(TipoMovimiento tipo)
    {
        _tipo = tipo;
        PintarSelectorTipo(_botonTipoIngresos, TipoMovimiento.Ingreso);
        PintarSelectorTipo(_botonTipoGastos, TipoMovimiento.Gasto);
        _campoNueva.PlaceholderText = $"Nueva categoría de {Utilidades.EtiquetaLibro(tipo)}…";
        _errores.Visible = false;
        RefrescarLista();
    }

    private void PintarSelectorTipo(Button boton, TipoMovimiento tipoBoton)
    {
        if (tipoBoton == _tipo)
        {
            Utilidades.AplicarEstiloBoton(boton, Utilidades.ColorPorTipo(tipoBoton));
        }
        else
        {
            Utilidades.AplicarEstiloBotonSecundario(boton);
        }
    }

    private void RefrescarLista()
    {
        foreach (Node hijo in _lista.GetChildren())
        {
            _lista.RemoveChild(hijo);
            hijo.QueueFree();
        }

        IReadOnlyList<Categoria> categorias = Contabilidad.ObtenerCategorias(_tipo, incluirInactivas: true);
        for (int indice = 0; indice < categorias.Count; indice++)
        {
            _lista.AddChild(CrearFila(categorias[indice], indice));
        }
    }

    private PanelContainer CrearFila(Categoria categoria, int indice)
    {
        var fila = new PanelContainer();
        fila.AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloFila(indice, resaltada: false));
        if (!categoria.EstaActiva)
        {
            fila.Modulate = Utilidades.Paleta.AtenuadoInactivo;
        }

        var columnas = new HBoxContainer();
        fila.AddChild(columnas);

        var nombre = new LineEdit
        {
            Text = categoria.Nombre,
            MaxLength = Utilidades.LongitudMaximaNombreCategoria,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        Utilidades.AplicarEstiloInput(nombre);

        int usos = Contabilidad.ContarAsientosDeCategoria(categoria.Id);
        var etiquetaUsos = new Label { Text = usos == 1 ? "1 asiento" : $"{usos} asientos", VerticalAlignment = VerticalAlignment.Center };
        Utilidades.AplicarEstiloEtiquetaSeccion(etiquetaUsos);

        var botonGuardar = new Button { Text = "Guardar", Disabled = true };
        Utilidades.AplicarEstiloBotonSecundario(botonGuardar);
        var botonEstado = new Button { Text = categoria.EstaActiva ? "Desactivar" : "Activar" };
        Utilidades.AplicarEstiloBotonSecundario(botonEstado);

        nombre.TextChanged += texto => botonGuardar.Disabled = Utilidades.NormalizarTexto(texto) == categoria.Nombre;
        botonGuardar.Pressed += () => Ejecutar(() => Contabilidad.RenombrarCategoria(categoria.Id, nombre.Text));
        nombre.TextSubmitted += _ => Ejecutar(() => Contabilidad.RenombrarCategoria(categoria.Id, nombre.Text));
        botonEstado.Pressed += () => Ejecutar(() => Contabilidad.EstablecerCategoriaActiva(categoria.Id, !categoria.EstaActiva));

        columnas.AddChild(nombre);
        columnas.AddChild(etiquetaUsos);
        columnas.AddChild(botonGuardar);
        columnas.AddChild(botonEstado);
        return fila;
    }

    private void CrearCategoria()
    {
        if (Ejecutar(() => Contabilidad.CrearCategoria(_campoNueva.Text, _tipo)))
        {
            _campoNueva.Text = string.Empty;
        }
    }

    /// <summary>Ejecuta una operación del servicio; si tiene éxito refresca la lista y notifica el cambio.</summary>
    private bool Ejecutar(Func<Categoria> operacion)
    {
        try
        {
            operacion();
            _errores.Visible = false;
            RefrescarLista();
            CategoriasCambiadas?.Invoke();
            return true;
        }
        catch (OperacionContableException ex)
        {
            _errores.Text = ex.Message;
            _errores.Visible = true;
            return false;
        }
    }
}
