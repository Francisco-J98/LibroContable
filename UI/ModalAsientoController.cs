using Godot;
using LibroContable.Models;
using LibroContable.Services;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>Formulario de alta y edición de asientos. Valida con Utilidades y persiste con ContabilidadService.</summary>
public partial class ModalAsientoController : ModalBase
{
    private Label _titulo = null!;
    private LineEdit _campoFecha = null!;
    private OptionButton _selectorCategoria = null!;
    private LineEdit _campoConcepto = null!;
    private LineEdit _campoImporte = null!;
    private TextEdit _campoNotas = null!;
    private Label _errores = null!;
    private Button _botonGuardar = null!;
    private ContabilidadService? _contabilidad;
    private TipoMovimiento _tipo;
    private long? _idEnEdicion;
    private PeriodoContable _periodo;

    /// <summary>Se emite con el asiento ya persistido (nuevo o modificado).</summary>
    public event Action<AsientoContable>? AsientoGuardado;

    public override void _Ready()
    {
        base._Ready();
        _titulo = GetNode<Label>("%Titulo");
        _campoFecha = GetNode<LineEdit>("%CampoFecha");
        _selectorCategoria = GetNode<OptionButton>("%SelectorCategoria");
        _campoConcepto = GetNode<LineEdit>("%CampoConcepto");
        _campoImporte = GetNode<LineEdit>("%CampoImporte");
        _campoNotas = GetNode<TextEdit>("%CampoNotas");
        _errores = GetNode<Label>("%Errores");
        _botonGuardar = GetNode<Button>("%BotonGuardar");
        Button botonHoy = GetNode<Button>("%BotonHoy");
        Button botonCancelar = GetNode<Button>("%BotonCancelar");

        foreach (Label etiqueta in GetNode<GridContainer>("%Formulario").GetChildren().OfType<Label>())
        {
            Utilidades.AplicarEstiloEtiquetaSeccion(etiqueta);
        }

        foreach (LineEdit campo in new[] { _campoFecha, _campoConcepto, _campoImporte })
        {
            Utilidades.AplicarEstiloInput(campo);
            campo.TextSubmitted += _ => Guardar();
        }

        _campoConcepto.MaxLength = Utilidades.LongitudMaximaConcepto;
        _campoImporte.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.NumberDecimal;
        _campoImporte.Alignment = HorizontalAlignment.Right;
        _campoNotas.CustomMinimumSize = new Vector2(0, Utilidades.Metricas.TamanoTactilMinimo * 2);
        Utilidades.AsegurarAreaTactil(_selectorCategoria);
        Utilidades.AplicarEstiloMensajeError(_errores);
        Utilidades.AplicarEstiloBotonSecundario(botonHoy);
        Utilidades.AplicarEstiloBotonSecundario(botonCancelar);
        Utilidades.AplicarEstiloBoton(_botonGuardar, Utilidades.Paleta.Primario);

        botonHoy.Pressed += () => _campoFecha.Text = Utilidades.FormatearFechaVisual(Utilidades.FechaPorDefectoParaPeriodo(_periodo));
        botonCancelar.Pressed += CerrarModal;
        _botonGuardar.Pressed += Guardar;
    }

    public void Configurar(ContabilidadService contabilidad) => _contabilidad = contabilidad;

    /// <summary>Abre el formulario vacío para un nuevo Ingreso o Gasto del mes visible.</summary>
    public void AbrirNuevo(TipoMovimiento tipo, PeriodoContable periodo)
    {
        _tipo = tipo;
        _idEnEdicion = null;
        _periodo = periodo;
        PrepararCabecera($"Nuevo {NombreTipo(tipo)}");
        _campoFecha.Text = Utilidades.FormatearFechaVisual(Utilidades.FechaPorDefectoParaPeriodo(periodo));
        _campoConcepto.Text = string.Empty;
        _campoImporte.Text = string.Empty;
        _campoNotas.Text = string.Empty;
        CargarCategorias(categoriaSeleccionada: null);
        AbrirConFoco(_campoConcepto);
    }

    /// <summary>Abre el formulario con los datos de un asiento existente.</summary>
    public void AbrirEdicion(AsientoContable asiento)
    {
        _tipo = asiento.Tipo;
        _idEnEdicion = asiento.Id;
        _periodo = asiento.Periodo;
        PrepararCabecera($"Editar {NombreTipo(asiento.Tipo)}");
        _campoFecha.Text = Utilidades.FormatearFechaVisual(asiento.Fecha);
        _campoConcepto.Text = asiento.Concepto;
        _campoImporte.Text = Utilidades.FormatearImporteEditable(asiento.Importe);
        _campoNotas.Text = asiento.Notas ?? string.Empty;
        CargarCategorias(asiento.CategoriaId);
        AbrirConFoco(_campoImporte);
    }

    private ContabilidadService Contabilidad =>
        _contabilidad ?? throw new InvalidOperationException("ModalAsiento no está configurado: llama a Configurar().");

    private static string NombreTipo(TipoMovimiento tipo) => tipo == TipoMovimiento.Ingreso ? "Ingreso" : "Gasto";

    private void PrepararCabecera(string texto)
    {
        _titulo.Text = texto;
        Utilidades.AplicarEstiloTexto(_titulo, Utilidades.ColorPorTipo(_tipo), Utilidades.Metricas.FuenteTituloSeccion);
        _errores.Visible = false;
    }

    private void AbrirConFoco(Control campo)
    {
        Mostrar();
        campo.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Categorías activas del tipo; en edición se conserva la actual aunque esté desactivada.</summary>
    private void CargarCategorias(long? categoriaSeleccionada)
    {
        _selectorCategoria.Clear();
        List<Categoria> categorias = Contabilidad.ObtenerCategorias(_tipo, incluirInactivas: true)
            .Where(c => c.EstaActiva || c.Id == categoriaSeleccionada)
            .ToList();

        foreach (Categoria categoria in categorias)
        {
            string texto = categoria.EstaActiva ? categoria.Nombre : $"{categoria.Nombre} (desactivada)";
            _selectorCategoria.AddItem(texto, checked((int)categoria.Id));
        }

        int indice = categoriaSeleccionada.HasValue ? categorias.FindIndex(c => c.Id == categoriaSeleccionada.Value) : 0;
        _selectorCategoria.Select(categorias.Count == 0 ? -1 : Math.Max(indice, 0));
    }

    private void Guardar()
    {
        long? categoriaId = _selectorCategoria.Selected >= 0 ? _selectorCategoria.GetSelectedId() : null;
        ResultadoValidacion validacion = Utilidades.ValidarFormularioAsiento(
            _campoFecha.Text, _campoConcepto.Text, _campoImporte.Text, categoriaId, _campoNotas.Text, out DatosFormularioAsiento? datos);

        if (!validacion.EsValido || datos is null)
        {
            MostrarErrores(validacion.MensajeUnificado);
            return;
        }

        try
        {
            AsientoContable guardado = _idEnEdicion is long id
                ? Contabilidad.ActualizarAsiento(id, datos)
                : Contabilidad.RegistrarAsiento(_tipo, datos);
            CerrarModal();
            AsientoGuardado?.Invoke(guardado);
        }
        catch (OperacionContableException ex)
        {
            MostrarErrores(ex.Message);
        }
    }

    private void MostrarErrores(string mensaje)
    {
        _errores.Text = mensaje;
        _errores.Visible = true;
    }
}
