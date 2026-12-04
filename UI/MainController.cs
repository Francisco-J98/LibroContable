using Godot;
using LibroContable.Database;
using LibroContable.Models;
using LibroContable.Services;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>
/// Pantalla principal: barra superior (navegación Año/Mes, búsqueda, filtros, cierre), cuatro tarjetas KPI
/// y los dos libros independientes INGRESOS | GASTOS. Solo gestiona eventos de interfaz y delega en los servicios.
/// </summary>
public partial class MainController : Control
{
    private const string RutaEscenaFila = "res://Scenes/FilaAsiento.tscn";
    private const int IdTodasLasCategorias = 0;
    private const int AniosAnterioresNavegables = 10;

    private readonly Dictionary<TipoMovimiento, LibroUi> _libros = new();
    private ContabilidadService _contabilidad = null!;
    private PackedScene _escenaFila = null!;
    private PeriodoContable _periodo;
    private AsientoContable? _asientoPendienteEliminar;

    private Button _botonMesAnterior = null!;
    private Button _botonMesSiguiente = null!;
    private OptionButton _selectorMes = null!;
    private OptionButton _selectorAnio = null!;
    private PanelContainer _indicadorCerrado = null!;
    private LineEdit _buscador = null!;
    private OptionButton _filtroCategoria = null!;
    private Godot.Timer _temporizadorBusqueda = null!;
    private GridContainer _bandaKpi = null!;
    private BoxContainer _areaLibros = null!;
    private Label _valorSaldoAnterior = null!;
    private Label _valorIngresos = null!;
    private Label _valorGastos = null!;
    private Label _valorSaldoActual = null!;
    private Label _balanceMes = null!;
    private ModalAsientoController _modalAsiento = null!;
    private ModalCategoriasController _modalCategorias = null!;
    private ModalExportarController _modalExportar = null!;
    private ConfirmationDialog _dialogoConfirmacion = null!;
    private AcceptDialog _dialogoAviso = null!;

    public override void _Ready()
    {
        Theme = Utilidades.CrearTemaGlobal();
        ObtenerNodos();
        AplicarEstilos();
        _periodo = Utilidades.PeriodoActual();
        RellenarSelectorMeses();

        string? errorBaseDatos = DatabaseManager.Instancia.ErrorInicializacion;
        if (errorBaseDatos is not null)
        {
            MostrarErrorArranque(errorBaseDatos);
            return;
        }

        _contabilidad = new ContabilidadService();
        _escenaFila = GD.Load<PackedScene>(RutaEscenaFila);
        _modalAsiento.Configurar(_contabilidad);
        _modalCategorias.Configurar(_contabilidad);
        _modalExportar.Configurar(_contabilidad, new ExcelExportService(_contabilidad));

        ConectarEventos();
        RecargarFiltroCategorias();
        AjustarDisposicion();
        Refrescar();
    }

    public override void _Notification(int what)
    {
        // Botón "Atrás" de Android: primero cierra el modal abierto; si no hay ninguno, sale de la app.
        if (what != NotificationWMGoBackRequest)
        {
            return;
        }

        ModalBase? abierto = new ModalBase[] { _modalAsiento, _modalCategorias, _modalExportar }.FirstOrDefault(m => m.EstaAbierto);
        if (abierto is not null)
        {
            abierto.CerrarModal();
        }
        else
        {
            GetTree().Quit();
        }
    }

    // =====================================================================================================
    // INICIALIZACIÓN
    // =====================================================================================================

    private void ObtenerNodos()
    {
        _botonMesAnterior = GetNode<Button>("%BotonMesAnterior");
        _botonMesSiguiente = GetNode<Button>("%BotonMesSiguiente");
        _selectorMes = GetNode<OptionButton>("%SelectorMes");
        _selectorAnio = GetNode<OptionButton>("%SelectorAnio");
        _indicadorCerrado = GetNode<PanelContainer>("%IndicadorCerrado");
        _buscador = GetNode<LineEdit>("%Buscador");
        _filtroCategoria = GetNode<OptionButton>("%FiltroCategoria");
        _temporizadorBusqueda = GetNode<Godot.Timer>("%TemporizadorBusqueda");
        _bandaKpi = GetNode<GridContainer>("%BandaKpi");
        _areaLibros = GetNode<BoxContainer>("%AreaLibros");
        _valorSaldoAnterior = GetNode<Label>("%ValorSaldoAnterior");
        _valorIngresos = GetNode<Label>("%ValorIngresos");
        _valorGastos = GetNode<Label>("%ValorGastos");
        _valorSaldoActual = GetNode<Label>("%ValorSaldoActual");
        _balanceMes = GetNode<Label>("%BalanceMes");
        _modalAsiento = GetNode<ModalAsientoController>("%ModalAsiento");
        _modalCategorias = GetNode<ModalCategoriasController>("%ModalCategorias");
        _modalExportar = GetNode<ModalExportarController>("%ModalExportar");
        _dialogoConfirmacion = GetNode<ConfirmationDialog>("%DialogoConfirmacion");
        _dialogoAviso = GetNode<AcceptDialog>("%DialogoAviso");

        foreach (TipoMovimiento tipo in new[] { TipoMovimiento.Ingreso, TipoMovimiento.Gasto })
        {
            string sufijo = tipo == TipoMovimiento.Ingreso ? "Ingresos" : "Gastos";
            _libros[tipo] = new LibroUi(
                tipo,
                GetNode<PanelContainer>($"%Libro{sufijo}"),
                GetNode<PanelContainer>($"%Cabecera{sufijo}"),
                GetNode<Label>($"%Titulo{sufijo}"),
                GetNode<Label>($"%Total{sufijo}"),
                GetNode<Button>(tipo == TipoMovimiento.Ingreso ? "%BotonAnadirIngreso" : "%BotonAnadirGasto"),
                GetNode<HBoxContainer>($"%Columnas{sufijo}"),
                GetNode<VBoxContainer>($"%Lista{sufijo}"));
        }
    }

    private void AplicarEstilos()
    {
        GetNode<Panel>("%Fondo").AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloFondoPrincipal());
        Utilidades.AplicarEstiloPanel(GetNode<PanelContainer>("%BarraSuperior"));
        Utilidades.AplicarEstiloTexto(GetNode<Label>("%Titulo"), Utilidades.Paleta.TextoPrincipal, Utilidades.Metricas.FuenteTituloApp);

        foreach (Button boton in new[] { _botonMesAnterior, _botonMesSiguiente, GetNode<Button>("%BotonHoy"), GetNode<Button>("%BotonLimpiarFiltros"), GetNode<Button>("%BotonCategorias") })
        {
            Utilidades.AplicarEstiloBotonSecundario(boton);
        }

        foreach (OptionButton selector in new[] { _selectorMes, _selectorAnio, _filtroCategoria })
        {
            Utilidades.AsegurarAreaTactil(selector);
        }

        Utilidades.AplicarEstiloInput(_buscador);
        Utilidades.AplicarEstiloBoton(GetNode<Button>("%BotonCerrarContabilidad"), Utilidades.Paleta.Primario);
        _indicadorCerrado.AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloInsigniaCerrado());
        Utilidades.AplicarEstiloTexto(GetNode<Label>("%EtiquetaCerrado"), Utilidades.Paleta.Cerrado, Utilidades.Metricas.FuenteSecundaria);

        AplicarEstiloKpi("SaldoAnterior", _valorSaldoAnterior, Utilidades.Paleta.Primario);
        AplicarEstiloKpi("Ingresos", _valorIngresos, Utilidades.Paleta.Ingreso);
        AplicarEstiloKpi("Gastos", _valorGastos, Utilidades.Paleta.Gasto);
        AplicarEstiloKpi("SaldoActual", _valorSaldoActual, Utilidades.Paleta.Primario);
        Utilidades.AplicarEstiloEtiquetaSeccion(_balanceMes);
        _balanceMes.HorizontalAlignment = HorizontalAlignment.Right;

        foreach (LibroUi libro in _libros.Values)
        {
            Color color = Utilidades.ColorPorTipo(libro.Tipo);
            Utilidades.AplicarEstiloPanel(libro.Panel);
            libro.Cabecera.AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloCabeceraLibro(color));
            Utilidades.AplicarEstiloTexto(libro.Titulo, color, Utilidades.Metricas.FuenteTituloSeccion);
            Utilidades.AplicarEstiloTexto(libro.Total, Utilidades.Paleta.TextoPrincipal, Utilidades.Metricas.FuenteAsiento);
            Utilidades.AplicarEstiloBoton(libro.BotonAnadir, color);
            AplicarEstiloCabeceraColumnas(libro.Columnas);
        }
    }

    private void AplicarEstiloKpi(string nombre, Label valor, Color acento) =>
        Utilidades.AplicarEstiloKpi(GetNode<PanelContainer>($"%Kpi{nombre}"), GetNode<Label>($"%TituloKpi{nombre}"), valor, acento);

    /// <summary>Las cabeceras usan las mismas métricas de ancho que FilaAsiento para alinear las columnas.</summary>
    private static void AplicarEstiloCabeceraColumnas(HBoxContainer columnas)
    {
        int[] anchos =
        {
            Utilidades.Metricas.AnchoColumnaFecha,
            0,
            Utilidades.Metricas.AnchoColumnaImporte,
            Utilidades.Metricas.AnchoColumnaAcciones,
        };

        Control[] hijos = columnas.GetChildren().OfType<Control>().ToArray();
        for (int indice = 0; indice < hijos.Length && indice < anchos.Length; indice++)
        {
            if (anchos[indice] > 0)
            {
                Utilidades.FijarAnchoColumna(hijos[indice], anchos[indice]);
            }

            if (hijos[indice] is Label etiqueta)
            {
                Utilidades.AplicarEstiloEtiquetaSeccion(etiqueta);
            }
        }
    }

    private void ConectarEventos()
    {
        _botonMesAnterior.Pressed += () => IrAPeriodo(Utilidades.PeriodoAnterior(_periodo));
        _botonMesSiguiente.Pressed += () => IrAPeriodo(Utilidades.PeriodoSiguiente(_periodo));
        GetNode<Button>("%BotonHoy").Pressed += () => IrAPeriodo(Utilidades.PeriodoActual());
        _selectorMes.ItemSelected += _ => IrAPeriodo(new PeriodoContable(_periodo.Anio, _selectorMes.GetSelectedId()));
        _selectorAnio.ItemSelected += _ => IrAPeriodo(new PeriodoContable(_selectorAnio.GetSelectedId(), _periodo.Mes));

        _buscador.TextChanged += _ => _temporizadorBusqueda.Start();
        _temporizadorBusqueda.Timeout += Refrescar;
        _filtroCategoria.ItemSelected += _ => Refrescar();
        GetNode<Button>("%BotonLimpiarFiltros").Pressed += LimpiarFiltros;
        GetNode<Button>("%BotonCategorias").Pressed += () => _modalCategorias.Abrir(TipoMovimiento.Ingreso);
        GetNode<Button>("%BotonCerrarContabilidad").Pressed += () => _modalExportar.Abrir(_periodo);

        foreach (LibroUi libro in _libros.Values)
        {
            libro.BotonAnadir.Pressed += () => _modalAsiento.AbrirNuevo(libro.Tipo, _periodo);
        }

        _modalAsiento.AsientoGuardado += asiento => IrAPeriodo(asiento.Periodo);
        _modalCategorias.CategoriasCambiadas += () =>
        {
            RecargarFiltroCategorias();
            Refrescar();
        };
        _modalExportar.PeriodosCambiados += Refrescar;
        _dialogoConfirmacion.Confirmed += ConfirmarEliminacion;
        Resized += AjustarDisposicion;
    }

    // =====================================================================================================
    // NAVEGACIÓN Y REFRESCO
    // =====================================================================================================

    private void IrAPeriodo(PeriodoContable periodo)
    {
        _periodo = periodo;
        Refrescar();
    }

    private void Refrescar()
    {
        SincronizarSelectoresPeriodo();
        ResumenMensual resumen = _contabilidad.ObtenerResumenMensual(_periodo);
        ActualizarKpis(resumen);
        _indicadorCerrado.Visible = resumen.EstaCerrado;

        int idCategoria = _filtroCategoria.GetSelectedId();
        long? categoria = idCategoria == IdTodasLasCategorias ? null : idCategoria;
        string busqueda = _buscador.Text;
        bool hayFiltro = categoria.HasValue || !string.IsNullOrWhiteSpace(busqueda);

        foreach (LibroUi libro in _libros.Values)
        {
            IReadOnlyList<AsientoContable> asientos = _contabilidad.ObtenerLibroDelMes(_periodo, libro.Tipo, categoria, busqueda);
            PoblarLibro(libro, asientos, hayFiltro);
            libro.BotonAnadir.Disabled = resumen.EstaCerrado;
            libro.BotonAnadir.TooltipText = resumen.EstaCerrado ? "El mes está cerrado. Reábrelo desde «Cerrar Contabilidad»." : string.Empty;
        }
    }

    private void ActualizarKpis(ResumenMensual resumen)
    {
        PintarKpi(_valorSaldoAnterior, resumen.SaldoInicial, Utilidades.ColorPorSigno(resumen.SaldoInicial));
        PintarKpi(_valorIngresos, resumen.TotalIngresos, Utilidades.Paleta.Ingreso);
        PintarKpi(_valorGastos, resumen.TotalGastos, Utilidades.Paleta.Gasto);
        PintarKpi(_valorSaldoActual, resumen.SaldoFinal, Utilidades.ColorPorSigno(resumen.SaldoFinal));
        _balanceMes.Text = $"Balance del mes: {Utilidades.FormatearEurosConSigno(resumen.Balance)}";
    }

    private static void PintarKpi(Label valor, decimal importe, Color color)
    {
        valor.Text = Utilidades.FormatearEuros(importe);
        valor.AddThemeColorOverride("font_color", color);
    }

    private void PoblarLibro(LibroUi libro, IReadOnlyList<AsientoContable> asientos, bool hayFiltro)
    {
        foreach (Node hijo in libro.Lista.GetChildren())
        {
            libro.Lista.RemoveChild(hijo);
            hijo.QueueFree();
        }

        decimal total = asientos.Sum(a => a.Importe);
        libro.Total.Text = hayFiltro ? $"Filtrado: {Utilidades.FormatearEuros(total)}" : $"Total: {Utilidades.FormatearEuros(total)}";

        if (asientos.Count == 0)
        {
            string texto = hayFiltro
                ? "Ningún asiento coincide con el filtro."
                : $"Sin {Utilidades.EtiquetaLibro(libro.Tipo).ToLowerInvariant()} en {Utilidades.EtiquetaPeriodo(_periodo)}.";
            var vacio = new Label { Text = texto, HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(0, Utilidades.Metricas.AltoFila * 2) };
            vacio.VerticalAlignment = VerticalAlignment.Center;
            Utilidades.AplicarEstiloEtiquetaSeccion(vacio);
            libro.Lista.AddChild(vacio);
            return;
        }

        for (int indice = 0; indice < asientos.Count; indice++)
        {
            var fila = _escenaFila.Instantiate<FilaAsientoController>();
            libro.Lista.AddChild(fila);
            fila.Configurar(asientos[indice], indice);
            fila.EditarSolicitado += _modalAsiento.AbrirEdicion;
            fila.EliminarSolicitado += SolicitarEliminacion;
        }
    }

    /// <summary>Mes y año visibles en los selectores; el rango de años crece con el histórico registrado.</summary>
    private void SincronizarSelectoresPeriodo()
    {
        IReadOnlyList<int> registrados = _contabilidad.ObtenerAniosDisponibles();
        int actual = Utilidades.PeriodoActual().Anio;
        int desde = Math.Max(Utilidades.AnioMinimo, Math.Min(Math.Min(registrados[0], actual - AniosAnterioresNavegables), _periodo.Anio));
        int hasta = Math.Min(Utilidades.AnioMaximo, Math.Max(Math.Max(registrados[^1], actual + 1), _periodo.Anio));
        if (_selectorAnio.ItemCount != hasta - desde + 1 || _selectorAnio.GetItemId(0) != desde)
        {
            _selectorAnio.Clear();
            for (int anio = desde; anio <= hasta; anio++)
            {
                _selectorAnio.AddItem(anio.ToString(Utilidades.CulturaEspanola), anio);
            }
        }

        _selectorMes.Select(_selectorMes.GetItemIndex(_periodo.Mes));
        _selectorAnio.Select(_selectorAnio.GetItemIndex(_periodo.Anio));
        _botonMesAnterior.Disabled = _periodo == new PeriodoContable(Utilidades.AnioMinimo, 1);
        _botonMesSiguiente.Disabled = _periodo == new PeriodoContable(Utilidades.AnioMaximo, 12);
    }

    /// <summary>Los 12 meses no dependen de la base de datos: se cargan antes que nada.</summary>
    private void RellenarSelectorMeses()
    {
        for (int mes = 1; mes <= 12; mes++)
        {
            _selectorMes.AddItem(Utilidades.NombreMes(mes), mes);
        }

        _selectorMes.Select(_selectorMes.GetItemIndex(_periodo.Mes));
    }

    /// <summary>Si la base de datos no abrió, se muestra el motivo y se bloquea la edición en vez de arrancar a medias.</summary>
    private void MostrarErrorArranque(string detalle)
    {
        _selectorAnio.AddItem(_periodo.Anio.ToString(Utilidades.CulturaEspanola), _periodo.Anio);
        _selectorAnio.Select(0);
        _buscador.Editable = false;
        IEnumerable<BaseButton> controles = new BaseButton[]
        {
            _selectorMes, _selectorAnio, _botonMesAnterior, _botonMesSiguiente, _filtroCategoria,
            GetNode<Button>("%BotonHoy"), GetNode<Button>("%BotonLimpiarFiltros"),
            GetNode<Button>("%BotonCategorias"), GetNode<Button>("%BotonCerrarContabilidad"),
        }.Concat(_libros.Values.Select(l => l.BotonAnadir));
        foreach (BaseButton control in controles)
        {
            control.Disabled = true;
        }

        MostrarAviso($"No se pudo abrir la base de datos de la aplicación.\n\nDetalle: {detalle}\n\nReinstala la versión más reciente del APK. Si el problema continúa, envía este mensaje.");
    }

    private void RecargarFiltroCategorias()
    {
        int seleccionAnterior = _filtroCategoria.ItemCount > 0 ? _filtroCategoria.GetSelectedId() : IdTodasLasCategorias;
        _filtroCategoria.Clear();
        _filtroCategoria.AddItem("Todas las categorías", IdTodasLasCategorias);
        foreach (Categoria categoria in _contabilidad.ObtenerCategorias(incluirInactivas: true))
        {
            string prefijo = categoria.Tipo == TipoMovimiento.Ingreso ? "Ingreso" : "Gasto";
            _filtroCategoria.AddItem($"{prefijo} · {categoria.Nombre}", checked((int)categoria.Id));
        }

        int indice = _filtroCategoria.GetItemIndex(seleccionAnterior);
        _filtroCategoria.Select(indice >= 0 ? indice : 0);
    }

    private void LimpiarFiltros()
    {
        _buscador.Text = string.Empty;
        _filtroCategoria.Select(0);
        Refrescar();
    }

    private void AjustarDisposicion()
    {
        bool compacto = Size.X < Utilidades.Metricas.AnchoCompacto || Size.Y > Size.X;
        _bandaKpi.Columns = compacto ? 2 : 4;
        _areaLibros.Vertical = compacto;
    }

    // =====================================================================================================
    // ELIMINACIÓN Y AVISOS
    // =====================================================================================================

    private void SolicitarEliminacion(AsientoContable asiento)
    {
        _asientoPendienteEliminar = asiento;
        _dialogoConfirmacion.DialogText =
            $"¿Eliminar «{asiento.Concepto}» ({Utilidades.FormatearEuros(asiento.Importe)}) del {Utilidades.FormatearFechaVisual(asiento.Fecha)}?\nEsta acción no se puede deshacer.";
        _dialogoConfirmacion.PopupCentered();
    }

    private void ConfirmarEliminacion()
    {
        if (_asientoPendienteEliminar is null)
        {
            return;
        }

        try
        {
            _contabilidad.EliminarAsiento(_asientoPendienteEliminar.Id);
        }
        catch (OperacionContableException ex)
        {
            MostrarAviso(ex.Message);
        }
        finally
        {
            _asientoPendienteEliminar = null;
            Refrescar();
        }
    }

    private void MostrarAviso(string mensaje)
    {
        _dialogoAviso.DialogText = mensaje;
        _dialogoAviso.PopupCentered();
    }

    /// <summary>Referencias a los nodos de un libro (Ingresos o Gastos).</summary>
    private sealed record LibroUi(
        TipoMovimiento Tipo,
        PanelContainer Panel,
        PanelContainer Cabecera,
        Label Titulo,
        Label Total,
        Button BotonAnadir,
        HBoxContainer Columnas,
        VBoxContainer Lista);
}
