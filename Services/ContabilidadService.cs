using LibroContable.Database;
using LibroContable.Models;
using LibroContable.Utils;

namespace LibroContable.Services;

/// <summary>
/// Lógica contable pura del libro mayor de caja única: arrastre ininterrumpido de saldos entre meses y años,
/// filtros flexibles, CRUD de asientos y categorías con sus reglas de negocio, y cierre/reapertura de períodos.
/// No conoce la interfaz ni el formato Excel; toda la persistencia la delega en <see cref="DatabaseManager"/>.
/// </summary>
public sealed class ContabilidadService
{
    private readonly DatabaseManager _baseDatos;

    public ContabilidadService(DatabaseManager baseDatos)
    {
        _baseDatos = baseDatos ?? throw new ArgumentNullException(nameof(baseDatos));
    }

    /// <summary>Crea el servicio sobre el Autoload <see cref="DatabaseManager"/> de la aplicación.</summary>
    public ContabilidadService()
        : this(DatabaseManager.Instancia)
    {
    }

    // =====================================================================================================
    // CATEGORÍAS
    // =====================================================================================================

    /// <summary>Categorías de un tipo (o todas), por defecto solo las activas.</summary>
    public IReadOnlyList<Categoria> ObtenerCategorias(TipoMovimiento? tipo = null, bool incluirInactivas = false) =>
        _baseDatos.ObtenerCategorias(tipo, incluirInactivas);

    /// <summary>Crea una categoría nueva tras validar el nombre y que no exista ya en ese tipo.</summary>
    public Categoria CrearCategoria(string? nombre, TipoMovimiento tipo)
    {
        string nombreNormalizado = ValidarNombreCategoriaDisponible(nombre, tipo, excluirId: null);
        long id = _baseDatos.InsertarCategoria(nombreNormalizado, tipo);
        return ObtenerCategoriaExistente(id);
    }

    /// <summary>Renombra una categoría existente (también las predeterminadas).</summary>
    public Categoria RenombrarCategoria(long id, string? nuevoNombre)
    {
        Categoria categoria = ObtenerCategoriaExistente(id);
        string nombreNormalizado = ValidarNombreCategoriaDisponible(nuevoNombre, categoria.Tipo, excluirId: id);
        _baseDatos.RenombrarCategoria(id, nombreNormalizado);
        return ObtenerCategoriaExistente(id);
    }

    /// <summary>
    /// Activa o desactiva una categoría. Las desactivadas conservan su histórico pero no se ofrecen para
    /// nuevos asientos. Siempre debe quedar al menos una categoría activa por tipo.
    /// </summary>
    public Categoria EstablecerCategoriaActiva(long id, bool activa)
    {
        Categoria categoria = ObtenerCategoriaExistente(id);
        if (categoria.EstaActiva == activa)
        {
            return categoria;
        }

        if (!activa && _baseDatos.ObtenerCategorias(categoria.Tipo).Count <= 1)
        {
            throw new OperacionContableException(
                $"No se puede desactivar «{categoria.Nombre}»: debe quedar al menos una categoría activa de {Utilidades.EtiquetaLibro(categoria.Tipo)}.");
        }

        _baseDatos.EstablecerCategoriaActiva(id, activa);
        return ObtenerCategoriaExistente(id);
    }

    /// <summary>Número de asientos que usan la categoría (para avisar antes de desactivarla).</summary>
    public int ContarAsientosDeCategoria(long categoriaId) => _baseDatos.ContarAsientosDeCategoria(categoriaId);

    // =====================================================================================================
    // ASIENTOS
    // =====================================================================================================

    /// <summary>Registra un asiento nuevo en el libro indicado (Ingresos o Gastos) y lo devuelve persistido.</summary>
    public AsientoContable RegistrarAsiento(TipoMovimiento tipo, DatosFormularioAsiento datos)
    {
        var asiento = new AsientoContable
        {
            Fecha = datos.Fecha,
            Tipo = tipo,
            CategoriaId = datos.CategoriaId,
            Concepto = datos.Concepto,
            Importe = datos.Importe,
            Notas = datos.Notas,
        };

        ExigirAsientoValido(asiento);
        ExigirCategoriaUtilizable(asiento.CategoriaId, tipo, categoriaActualDelAsiento: null);
        ExigirPeriodoAbierto(asiento.Periodo);

        long id = _baseDatos.InsertarAsiento(asiento);
        return ObtenerAsiento(id);
    }

    /// <summary>
    /// Modifica un asiento de un mes abierto. El tipo (libro) no cambia; la fecha puede moverlo a otro mes
    /// siempre que ese mes también esté abierto.
    /// </summary>
    public AsientoContable ActualizarAsiento(long id, DatosFormularioAsiento datos)
    {
        AsientoContable actual = ObtenerAsiento(id);
        ExigirPeriodoAbierto(actual.Periodo);

        AsientoContable modificado = actual with
        {
            Fecha = datos.Fecha,
            CategoriaId = datos.CategoriaId,
            Concepto = datos.Concepto,
            Importe = datos.Importe,
            Notas = datos.Notas,
        };

        ExigirAsientoValido(modificado);
        ExigirCategoriaUtilizable(modificado.CategoriaId, actual.Tipo, actual.CategoriaId);
        ExigirPeriodoAbierto(modificado.Periodo);

        if (!_baseDatos.ActualizarAsiento(modificado))
        {
            throw new OperacionContableException("El asiento ya no existe; recarga el mes.");
        }

        return ObtenerAsiento(id);
    }

    /// <summary>Elimina un asiento de un mes abierto.</summary>
    public void EliminarAsiento(long id)
    {
        AsientoContable asiento = ObtenerAsiento(id);
        ExigirPeriodoAbierto(asiento.Periodo);
        if (!_baseDatos.EliminarAsiento(id))
        {
            throw new OperacionContableException("El asiento ya no existe; recarga el mes.");
        }
    }

    /// <summary>Asiento por id; lanza si no existe.</summary>
    public AsientoContable ObtenerAsiento(long id) =>
        _baseDatos.ObtenerAsiento(id) ?? throw new OperacionContableException("El asiento solicitado no existe.");

    /// <summary>Búsqueda libre combinando período, año, tipo, categoría y texto.</summary>
    public IReadOnlyList<AsientoContable> BuscarAsientos(FiltroAsientos filtro) => _baseDatos.ObtenerAsientos(filtro);

    /// <summary>Asientos de un libro (Ingresos o Gastos) de un mes, con filtro opcional de categoría y texto.</summary>
    public IReadOnlyList<AsientoContable> ObtenerLibroDelMes(PeriodoContable periodo, TipoMovimiento tipo, long? categoriaId = null, string? textoBusqueda = null) =>
        _baseDatos.ObtenerAsientos(new FiltroAsientos
        {
            Periodo = periodo,
            Tipo = tipo,
            CategoriaId = categoriaId,
            TextoBusqueda = textoBusqueda,
        });

    // =====================================================================================================
    // SALDOS Y RESÚMENES CON ARRASTRE CONTINUO
    // =====================================================================================================

    /// <summary>Saldo inicial del mes = todos los ingresos − todos los gastos anteriores, de cualquier año.</summary>
    public decimal ObtenerSaldoInicial(PeriodoContable periodo) => _baseDatos.ObtenerTotalesAcumuladosAntesDe(periodo).Saldo;

    /// <summary>Resumen de un mes para las tarjetas KPI (Saldo Anterior, Ingresos, Gastos, Saldo Actual).</summary>
    public ResumenMensual ObtenerResumenMensual(PeriodoContable periodo) => ObtenerResumenRango(periodo, periodo)[0];

    /// <summary>Los 12 meses de un ejercicio con el saldo arrastrado del año anterior.</summary>
    public IReadOnlyList<ResumenMensual> ObtenerResumenAnual(int anio) =>
        ObtenerResumenRango(new PeriodoContable(anio, 1), new PeriodoContable(anio, 12));

    /// <summary>Todos los meses desde el primer al último mes con datos; vacío si no hay registros.</summary>
    public IReadOnlyList<ResumenMensual> ObtenerResumenHistorico()
    {
        (PeriodoContable Primero, PeriodoContable Ultimo)? rango = _baseDatos.ObtenerRangoPeriodosRegistrados();
        return rango is null ? Array.Empty<ResumenMensual>() : ObtenerResumenRango(rango.Value.Primero, rango.Value.Ultimo);
    }

    /// <summary>Resúmenes consecutivos de un rango (puede cruzar años) con saldo encadenado mes a mes.</summary>
    public IReadOnlyList<ResumenMensual> ObtenerResumenRango(PeriodoContable desde, PeriodoContable hasta)
    {
        int? anioConsulta = desde.Anio == hasta.Anio ? desde.Anio : null;
        TotalesAcumulados previos = _baseDatos.ObtenerTotalesAcumuladosAntesDe(desde);
        IReadOnlyList<TotalesPeriodo> totales = _baseDatos.ObtenerTotalesPorPeriodo(anioConsulta);
        IReadOnlyList<PeriodoContable> cerrados = _baseDatos.ObtenerPeriodosCerrados(anioConsulta);
        return ConstruirResumenes(desde, hasta, previos.Saldo, totales, cerrados);
    }

    /// <summary>
    /// Núcleo del arrastre contable (función pura): recorre cada mes del rango, incluidos los meses sin
    /// movimientos, y encadena Saldo final(mes) = Saldo inicial(mes) + Ingresos − Gastos = Saldo inicial(mes + 1).
    /// </summary>
    public static IReadOnlyList<ResumenMensual> ConstruirResumenes(
        PeriodoContable desde,
        PeriodoContable hasta,
        decimal saldoArrastrado,
        IEnumerable<TotalesPeriodo> totalesPorPeriodo,
        IEnumerable<PeriodoContable> periodosCerrados)
    {
        Dictionary<PeriodoContable, TotalesPeriodo> totales = totalesPorPeriodo.ToDictionary(t => t.Periodo);
        var cerrados = new HashSet<PeriodoContable>(periodosCerrados);
        var resumenes = new List<ResumenMensual>();
        decimal saldo = saldoArrastrado;

        foreach (PeriodoContable periodo in Utilidades.RangoPeriodos(desde, hasta))
        {
            TotalesPeriodo? delMes = totales.GetValueOrDefault(periodo);
            var resumen = new ResumenMensual
            {
                Periodo = periodo,
                SaldoInicial = saldo,
                TotalIngresos = delMes?.TotalIngresos ?? 0m,
                TotalGastos = delMes?.TotalGastos ?? 0m,
                NumeroAsientos = delMes?.NumeroAsientos ?? 0,
                EstaCerrado = cerrados.Contains(periodo),
            };
            resumenes.Add(resumen);
            saldo = resumen.SaldoFinal;
        }

        return resumenes;
    }

    /// <summary>Desglose por categoría de un mes o, si <paramref name="periodo"/> es nulo, del año completo.</summary>
    public IReadOnlyList<TotalCategoria> ObtenerDesgloseCategorias(int anio, PeriodoContable? periodo = null) =>
        _baseDatos.ObtenerTotalesPorCategoria(anio, periodo);

    /// <summary>Años navegables: los registrados más el año en curso, ascendentes.</summary>
    public IReadOnlyList<int> ObtenerAniosDisponibles() =>
        _baseDatos.ObtenerAniosRegistrados()
            .Append(Utilidades.PeriodoActual().Anio)
            .Distinct()
            .Order()
            .ToArray();

    // =====================================================================================================
    // CIERRE Y REAPERTURA DE PERÍODOS
    // =====================================================================================================

    public bool EstaPeriodoCerrado(PeriodoContable periodo) => _baseDatos.EstaPeriodoCerrado(periodo);

    /// <summary>Marca el mes como cerrado/auditado: sus asientos quedan bloqueados.</summary>
    public void CerrarPeriodo(PeriodoContable periodo) => _baseDatos.EstablecerEstadoPeriodos(new[] { periodo }, cerrado: true);

    /// <summary>Reabre el mes para permitir de nuevo altas, ediciones y borrados.</summary>
    public void ReabrirPeriodo(PeriodoContable periodo) => _baseDatos.EstablecerEstadoPeriodos(new[] { periodo }, cerrado: false);

    /// <summary>Cierra los 12 meses del ejercicio en una sola transacción.</summary>
    public void CerrarAnio(int anio) => _baseDatos.EstablecerEstadoPeriodos(Utilidades.PeriodosDelAnio(anio), cerrado: true);

    /// <summary>Reabre los 12 meses del ejercicio en una sola transacción.</summary>
    public void ReabrirAnio(int anio) => _baseDatos.EstablecerEstadoPeriodos(Utilidades.PeriodosDelAnio(anio), cerrado: false);

    /// <summary>Indica si los 12 meses del ejercicio están cerrados.</summary>
    public bool EstaAnioCerrado(int anio) => _baseDatos.ObtenerPeriodosCerrados(anio).Count == 12;

    // =====================================================================================================
    // DATOS PARA LA EXPORTACIÓN
    // =====================================================================================================

    /// <summary>
    /// Reúne en una instantánea coherente todo lo que necesita el libro Excel: resúmenes encadenados y los
    /// asientos de cada mes separados en Ingresos y Gastos.
    /// </summary>
    public DatosExportacion PrepararDatosExportacion(ModoExportacion modo, int anio)
    {
        IReadOnlyList<ResumenMensual> resumenes;
        IReadOnlyList<AsientoContable> asientos;
        switch (modo)
        {
            case ModoExportacion.AnioSeleccionado:
                resumenes = ObtenerResumenAnual(anio);
                asientos = _baseDatos.ObtenerAsientos(new FiltroAsientos { Anio = anio });
                break;
            case ModoExportacion.HistoricoCompleto:
                resumenes = ObtenerResumenHistorico();
                asientos = _baseDatos.ObtenerAsientos(new FiltroAsientos());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(modo), modo, "Modo de exportación desconocido.");
        }

        if (resumenes.Count == 0)
        {
            throw new OperacionContableException("No hay movimientos registrados que exportar.");
        }

        ILookup<PeriodoContable, AsientoContable> porPeriodo = asientos.ToLookup(a => a.Periodo);
        DatosMesExportacion[] meses = resumenes
            .Select(resumen => new DatosMesExportacion(
                resumen,
                porPeriodo[resumen.Periodo].Where(a => a.Tipo == TipoMovimiento.Ingreso).ToArray(),
                porPeriodo[resumen.Periodo].Where(a => a.Tipo == TipoMovimiento.Gasto).ToArray()))
            .ToArray();

        return new DatosExportacion(modo, anio, meses, Utilidades.FechaHoy());
    }

    // =====================================================================================================
    // REGLAS PRIVADAS
    // =====================================================================================================

    private Categoria ObtenerCategoriaExistente(long id) =>
        _baseDatos.ObtenerCategoria(id) ?? throw new OperacionContableException("La categoría seleccionada no existe.");

    private string ValidarNombreCategoriaDisponible(string? nombre, TipoMovimiento tipo, long? excluirId)
    {
        ResultadoValidacion validacion = Utilidades.ValidarNombreCategoria(nombre);
        if (!validacion.EsValido)
        {
            throw new OperacionContableException(validacion.MensajeUnificado);
        }

        string nombreNormalizado = Utilidades.NormalizarTexto(nombre);
        if (_baseDatos.ExisteCategoria(nombreNormalizado, tipo, excluirId))
        {
            throw new OperacionContableException($"Ya existe la categoría «{nombreNormalizado}» en {Utilidades.EtiquetaLibro(tipo)}.");
        }

        return nombreNormalizado;
    }

    private static void ExigirAsientoValido(AsientoContable asiento)
    {
        ResultadoValidacion validacion = Utilidades.ValidarAsiento(asiento);
        if (!validacion.EsValido)
        {
            throw new OperacionContableException(validacion.MensajeUnificado);
        }
    }

    /// <summary>La categoría debe existir, ser del mismo tipo y estar activa (salvo que el asiento ya la usara).</summary>
    private void ExigirCategoriaUtilizable(long categoriaId, TipoMovimiento tipo, long? categoriaActualDelAsiento)
    {
        Categoria categoria = ObtenerCategoriaExistente(categoriaId);
        if (categoria.Tipo != tipo)
        {
            throw new OperacionContableException(
                $"La categoría «{categoria.Nombre}» pertenece a {Utilidades.EtiquetaLibro(categoria.Tipo)} y no puede usarse en {Utilidades.EtiquetaLibro(tipo)}.");
        }

        if (!categoria.EstaActiva && categoria.Id != categoriaActualDelAsiento)
        {
            throw new OperacionContableException($"La categoría «{categoria.Nombre}» está desactivada.");
        }
    }

    private void ExigirPeriodoAbierto(PeriodoContable periodo)
    {
        if (_baseDatos.EstaPeriodoCerrado(periodo))
        {
            throw new OperacionContableException($"{Utilidades.EtiquetaPeriodo(periodo)} está cerrado. Reábrelo para modificar sus asientos.");
        }
    }
}
