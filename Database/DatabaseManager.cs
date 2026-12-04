using System.Globalization;
using System.Text;
using Godot;
using LibroContable.Models;
using LibroContable.Utils;
using Microsoft.Data.Sqlite;

namespace LibroContable.Database;

/// <summary>
/// Autoload Singleton de persistencia. Responsabilidad única: conexión SQLite, esquema versionado, índices,
/// transacciones ACID y consultas parametrizadas. No contiene reglas contables (viven en ContabilidadService).
/// Los importes se guardan como céntimos <c>INTEGER</c> y se reconstruyen siempre a <c>decimal</c>.
/// </summary>
public partial class DatabaseManager : Node
{
    /// <summary>Mensaje lanzado por los triggers cuando se intenta modificar un período cerrado.</summary>
    public const string CodigoErrorPeriodoCerrado = "PERIODO_CERRADO";

    /// <summary>Mensaje lanzado por los triggers cuando la categoría no coincide con el tipo del asiento.</summary>
    public const string CodigoErrorCategoriaIncoherente = "CATEGORIA_INCOHERENTE";

    private const int VersionEsquemaActual = 1;
    private const int CodigoErrorRestriccionSqlite = 19; // SQLITE_CONSTRAINT

    private const string SelectAsiento = """
        SELECT a.id, a.fecha, a.tipo, a.categoria_id, a.concepto, a.importe_centimos, a.notas, a.esta_cerrado, c.nombre
        FROM asientos a
        INNER JOIN categorias c ON c.id = a.categoria_id
        """;

    private const string SelectCategoria = "SELECT id, nombre, tipo, esta_activa, orden, es_predeterminada FROM categorias";

    private static readonly (string Nombre, TipoMovimiento Tipo)[] CategoriasPredeterminadas =
    {
        ("Nómina", TipoMovimiento.Ingreso),
        ("Saldo de Apertura", TipoMovimiento.Ingreso),
        ("Trabajos Extra", TipoMovimiento.Ingreso),
        ("Ventas", TipoMovimiento.Ingreso),
        ("Intereses y Rendimientos", TipoMovimiento.Ingreso),
        ("Reembolsos", TipoMovimiento.Ingreso),
        ("Regalos Recibidos", TipoMovimiento.Ingreso),
        ("Otros Ingresos", TipoMovimiento.Ingreso),
        ("Vivienda", TipoMovimiento.Gasto),
        ("Suministros", TipoMovimiento.Gasto),
        ("Alimentación", TipoMovimiento.Gasto),
        ("Transporte", TipoMovimiento.Gasto),
        ("Salud", TipoMovimiento.Gasto),
        ("Seguros", TipoMovimiento.Gasto),
        ("Educación", TipoMovimiento.Gasto),
        ("Ocio y Restauración", TipoMovimiento.Gasto),
        ("Suscripciones", TipoMovimiento.Gasto),
        ("Ropa y Calzado", TipoMovimiento.Gasto),
        ("Impuestos y Tasas", TipoMovimiento.Gasto),
        ("Otros Gastos", TipoMovimiento.Gasto),
    };

    private static DatabaseManager? _instancia;

    private readonly object _bloqueo = new();
    private SqliteConnection? _conexion;

    /// <summary>Instancia del autoload. Lanza si se accede antes de que Godot lo haya inicializado.</summary>
    public static DatabaseManager Instancia =>
        _instancia ?? throw new InvalidOperationException("DatabaseManager no está inicializado. Regístralo como Autoload en project.godot.");

    /// <summary>Ruta absoluta del archivo de base de datos abierto.</summary>
    public string RutaArchivo { get; private set; } = string.Empty;

    /// <summary>
    /// Motivo por el que la base de datos no pudo abrirse (p. ej. falta el motor SQLite nativo en el APK),
    /// o <c>null</c> si está lista. La interfaz lo muestra en lugar de arrancar a medias.
    /// </summary>
    public string? ErrorInicializacion { get; private set; }

    private SqliteConnection Conexion =>
        _conexion ?? throw new InvalidOperationException("La conexión SQLite no está abierta.");

    // =====================================================================================================
    // CICLO DE VIDA GODOT
    // =====================================================================================================

    public override void _EnterTree()
    {
        if (_instancia is not null && !ReferenceEquals(_instancia, this))
        {
            GD.PushWarning("Se ignoró una segunda instancia de DatabaseManager.");
            QueueFree();
            return;
        }

        _instancia = this;
        try
        {
            Inicializar();
        }
        catch (Exception ex)
        {
            // Captura amplia intencionada: cualquier fallo de arranque (librería nativa ausente, permisos, esquema)
            // debe quedar registrado y visible para el usuario, nunca dejar la app en un estado silencioso.
            ErrorInicializacion = $"{ex.GetType().Name}: {ex.GetBaseException().Message}";
            GD.PushError($"[DatabaseManager] No se pudo abrir la base de datos: {ErrorInicializacion}");
            _conexion?.Dispose();
            _conexion = null;
        }
    }

    public override void _ExitTree()
    {
        if (!ReferenceEquals(_instancia, this))
        {
            return;
        }

        Cerrar();
        _instancia = null;
    }

    public override void _Notification(int what)
    {
        // En la tablet Android la app puede ser terminada en segundo plano: se vuelca el WAL al archivo principal.
        if (what == NotificationApplicationPaused || what == NotificationWMCloseRequest)
        {
            VolcarWal();
        }
    }

    // =====================================================================================================
    // CATEGORÍAS
    // =====================================================================================================

    /// <summary>Categorías ordenadas por tipo, orden y nombre. Por defecto solo las activas.</summary>
    public IReadOnlyList<Categoria> ObtenerCategorias(TipoMovimiento? tipo = null, bool incluirInactivas = false)
    {
        var sql = new StringBuilder(SelectCategoria).Append(" WHERE 1 = 1");
        var parametros = new List<SqliteParameter>();
        if (tipo.HasValue)
        {
            sql.Append(" AND tipo = @tipo");
            parametros.Add(new SqliteParameter("@tipo", Utilidades.TipoACodigo(tipo.Value)));
        }

        if (!incluirInactivas)
        {
            sql.Append(" AND esta_activa = 1");
        }

        sql.Append(" ORDER BY tipo, orden, nombre;");
        return ConsultarLista(sql.ToString(), MapearCategoria, parametros.ToArray());
    }

    /// <summary>Categoría por id, o <c>null</c> si no existe.</summary>
    public Categoria? ObtenerCategoria(long id) =>
        ConsultarLista(SelectCategoria + " WHERE id = @id;", MapearCategoria, new SqliteParameter("@id", id)).FirstOrDefault();

    /// <summary>Comprueba si ya existe una categoría con ese nombre (sin distinguir mayúsculas ni tildes) en el mismo tipo.</summary>
    public bool ExisteCategoria(string nombre, TipoMovimiento tipo, long? excluirId = null)
    {
        const string sql = "SELECT EXISTS (SELECT 1 FROM categorias WHERE tipo = @tipo AND normalizar(nombre) = normalizar(@nombre) AND id <> @excluir);";
        return ConsultarEscalarEntero(
            sql,
            new SqliteParameter("@tipo", Utilidades.TipoACodigo(tipo)),
            new SqliteParameter("@nombre", nombre),
            new SqliteParameter("@excluir", excluirId ?? 0L)) == 1L;
    }

    /// <summary>Inserta una categoría al final de su tipo y devuelve su id.</summary>
    public long InsertarCategoria(string nombre, TipoMovimiento tipo)
    {
        const string sql = """
            INSERT INTO categorias (nombre, tipo, esta_activa, orden, es_predeterminada)
            VALUES (@nombre, @tipo, 1, (SELECT IFNULL(MAX(orden), 0) + 1 FROM categorias WHERE tipo = @tipo), 0)
            RETURNING id;
            """;
        return EjecutarEnTransaccion(transaccion => EjecutarEscalarEntero(
            transaccion,
            sql,
            new SqliteParameter("@nombre", nombre),
            new SqliteParameter("@tipo", Utilidades.TipoACodigo(tipo))));
    }

    /// <summary>Renombra una categoría. Devuelve <c>false</c> si no existe.</summary>
    public bool RenombrarCategoria(long id, string nuevoNombre)
    {
        const string sql = "UPDATE categorias SET nombre = @nombre WHERE id = @id;";
        return EjecutarEnTransaccion(transaccion => EjecutarNoConsulta(
            transaccion,
            sql,
            new SqliteParameter("@nombre", nuevoNombre),
            new SqliteParameter("@id", id)) == 1);
    }

    /// <summary>Activa o desactiva una categoría (las desactivadas conservan sus asientos históricos).</summary>
    public bool EstablecerCategoriaActiva(long id, bool activa)
    {
        const string sql = "UPDATE categorias SET esta_activa = @activa WHERE id = @id;";
        return EjecutarEnTransaccion(transaccion => EjecutarNoConsulta(
            transaccion,
            sql,
            new SqliteParameter("@activa", activa ? 1 : 0),
            new SqliteParameter("@id", id)) == 1);
    }

    /// <summary>Número de asientos que usan una categoría.</summary>
    public int ContarAsientosDeCategoria(long categoriaId) =>
        (int)ConsultarEscalarEntero("SELECT COUNT(*) FROM asientos WHERE categoria_id = @id;", new SqliteParameter("@id", categoriaId));

    // =====================================================================================================
    // ASIENTOS
    // =====================================================================================================

    /// <summary>Inserta un asiento y devuelve su id. Lanza <see cref="OperacionContableException"/> si el período está cerrado.</summary>
    public long InsertarAsiento(AsientoContable asiento)
    {
        const string sql = """
            INSERT INTO asientos (fecha, tipo, categoria_id, concepto, importe_centimos, notas, anio_contable, mes_contable, esta_cerrado)
            VALUES (@fecha, @tipo, @categoria, @concepto, @importe, @notas, @anio, @mes, 0)
            RETURNING id;
            """;
        return EjecutarEnTransaccion(transaccion => EjecutarEscalarEntero(transaccion, sql, ParametrosAsiento(asiento)));
    }

    /// <summary>Actualiza los datos de un asiento de un período abierto. Devuelve <c>false</c> si no existe.</summary>
    public bool ActualizarAsiento(AsientoContable asiento)
    {
        const string sql = """
            UPDATE asientos
            SET fecha = @fecha, tipo = @tipo, categoria_id = @categoria, concepto = @concepto,
                importe_centimos = @importe, notas = @notas, anio_contable = @anio, mes_contable = @mes,
                actualizado_en = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
            WHERE id = @id;
            """;
        SqliteParameter[] parametros = ParametrosAsiento(asiento).Append(new SqliteParameter("@id", asiento.Id)).ToArray();
        return EjecutarEnTransaccion(transaccion => EjecutarNoConsulta(transaccion, sql, parametros) == 1);
    }

    /// <summary>Elimina un asiento de un período abierto. Devuelve <c>false</c> si no existe.</summary>
    public bool EliminarAsiento(long id) =>
        EjecutarEnTransaccion(transaccion => EjecutarNoConsulta(transaccion, "DELETE FROM asientos WHERE id = @id;", new SqliteParameter("@id", id)) == 1);

    /// <summary>Asiento por id con el nombre de su categoría, o <c>null</c>.</summary>
    public AsientoContable? ObtenerAsiento(long id) =>
        ConsultarLista(SelectAsiento + " WHERE a.id = @id;", MapearAsiento, new SqliteParameter("@id", id)).FirstOrDefault();

    /// <summary>Asientos que cumplen todos los criterios del filtro, en orden cronológico.</summary>
    public IReadOnlyList<AsientoContable> ObtenerAsientos(FiltroAsientos filtro)
    {
        var sql = new StringBuilder(SelectAsiento).Append(" WHERE 1 = 1");
        var parametros = new List<SqliteParameter>();

        if (filtro.Periodo.HasValue)
        {
            sql.Append(" AND a.mes_contable = @mes");
            parametros.Add(new SqliteParameter("@mes", filtro.Periodo.Value.Clave));
        }

        if (filtro.Anio.HasValue)
        {
            sql.Append(" AND a.anio_contable = @anio");
            parametros.Add(new SqliteParameter("@anio", filtro.Anio.Value));
        }

        if (filtro.Tipo.HasValue)
        {
            sql.Append(" AND a.tipo = @tipo");
            parametros.Add(new SqliteParameter("@tipo", Utilidades.TipoACodigo(filtro.Tipo.Value)));
        }

        if (filtro.CategoriaId.HasValue)
        {
            sql.Append(" AND a.categoria_id = @categoria");
            parametros.Add(new SqliteParameter("@categoria", filtro.CategoriaId.Value));
        }

        string busqueda = Utilidades.NormalizarParaBusqueda(Utilidades.NormalizarTexto(filtro.TextoBusqueda));
        if (busqueda.Length > 0)
        {
            sql.Append("""
                 AND (normalizar(a.concepto) LIKE @busqueda ESCAPE '\'
                   OR normalizar(IFNULL(a.notas, '')) LIKE @busqueda ESCAPE '\'
                   OR normalizar(c.nombre) LIKE @busqueda ESCAPE '\')
                """);
            parametros.Add(new SqliteParameter("@busqueda", "%" + EscaparLike(busqueda) + "%"));
        }

        sql.Append(" ORDER BY a.fecha, a.id;");
        return ConsultarLista(sql.ToString(), MapearAsiento, parametros.ToArray());
    }

    // =====================================================================================================
    // AGREGADOS PARA SALDOS, KPI Y EXPORTACIÓN
    // =====================================================================================================

    /// <summary>Totales de ingresos y gastos por mes con movimientos (opcionalmente de un solo año), en orden cronológico.</summary>
    public IReadOnlyList<TotalesPeriodo> ObtenerTotalesPorPeriodo(int? anio = null)
    {
        string sql = $"""
            SELECT mes_contable,
                   IFNULL(SUM(CASE WHEN tipo = '{Utilidades.CodigoIngreso}' THEN importe_centimos END), 0),
                   IFNULL(SUM(CASE WHEN tipo = '{Utilidades.CodigoGasto}' THEN importe_centimos END), 0),
                   COUNT(*)
            FROM asientos
            {(anio.HasValue ? "WHERE anio_contable = @anio" : string.Empty)}
            GROUP BY mes_contable
            ORDER BY mes_contable;
            """;
        SqliteParameter[] parametros = anio.HasValue ? new[] { new SqliteParameter("@anio", anio.Value) } : Array.Empty<SqliteParameter>();
        return ConsultarLista(
            sql,
            lector => new TotalesPeriodo(
                ParsearPeriodoPersistido(lector.GetString(0)),
                Utilidades.DesdeCentimos(lector.GetInt64(1)),
                Utilidades.DesdeCentimos(lector.GetInt64(2)),
                lector.GetInt32(3)),
            parametros);
    }

    /// <summary>
    /// Suma de todos los ingresos y gastos registrados ANTES del período indicado (cualquier año anterior incluido).
    /// Es la base del arrastre ininterrumpido: Saldo inicial(período) = Ingresos previos − Gastos previos.
    /// </summary>
    public TotalesAcumulados ObtenerTotalesAcumuladosAntesDe(PeriodoContable periodo)
    {
        string sql = $"""
            SELECT IFNULL(SUM(CASE WHEN tipo = '{Utilidades.CodigoIngreso}' THEN importe_centimos END), 0),
                   IFNULL(SUM(CASE WHEN tipo = '{Utilidades.CodigoGasto}' THEN importe_centimos END), 0)
            FROM asientos
            WHERE mes_contable < @mes;
            """;
        return ConsultarLista(
            sql,
            lector => new TotalesAcumulados(Utilidades.DesdeCentimos(lector.GetInt64(0)), Utilidades.DesdeCentimos(lector.GetInt64(1))),
            new SqliteParameter("@mes", periodo.Clave)).FirstOrDefault() ?? TotalesAcumulados.Cero;
    }

    /// <summary>Desglose por categoría de un mes (o de un año completo si <paramref name="periodo"/> es nulo).</summary>
    public IReadOnlyList<TotalCategoria> ObtenerTotalesPorCategoria(int anio, PeriodoContable? periodo = null)
    {
        string sql = $"""
            SELECT c.id, c.nombre, a.tipo, SUM(a.importe_centimos), COUNT(*)
            FROM asientos a
            INNER JOIN categorias c ON c.id = a.categoria_id
            WHERE a.anio_contable = @anio {(periodo.HasValue ? "AND a.mes_contable = @mes" : string.Empty)}
            GROUP BY c.id, c.nombre, a.tipo
            ORDER BY a.tipo, SUM(a.importe_centimos) DESC, c.nombre;
            """;
        var parametros = new List<SqliteParameter> { new("@anio", anio) };
        if (periodo.HasValue)
        {
            parametros.Add(new SqliteParameter("@mes", periodo.Value.Clave));
        }

        return ConsultarLista(
            sql,
            lector => new TotalCategoria(
                lector.GetInt64(0),
                lector.GetString(1),
                Utilidades.TipoDesdeCodigo(lector.GetString(2)),
                Utilidades.DesdeCentimos(lector.GetInt64(3)),
                lector.GetInt32(4)),
            parametros.ToArray());
    }

    /// <summary>Años con asientos o con períodos registrados (cerrados/abiertos), ascendentes.</summary>
    public IReadOnlyList<int> ObtenerAniosRegistrados()
    {
        const string sql = """
            SELECT anio_contable FROM asientos
            UNION
            SELECT anio_contable FROM periodos_contables
            ORDER BY 1;
            """;
        return ConsultarLista(sql, lector => lector.GetInt32(0));
    }

    /// <summary>Primer y último mes con datos en toda la base, o <c>null</c> si está vacía (para el histórico completo).</summary>
    public (PeriodoContable Primero, PeriodoContable Ultimo)? ObtenerRangoPeriodosRegistrados()
    {
        const string sql = """
            SELECT MIN(mes_contable), MAX(mes_contable)
            FROM (SELECT mes_contable FROM asientos UNION ALL SELECT mes_contable FROM periodos_contables);
            """;
        lock (_bloqueo)
        {
            using SqliteCommand comando = CrearComando(sql, null);
            using SqliteDataReader lector = comando.ExecuteReader();
            if (!lector.Read() || lector.IsDBNull(0) || lector.IsDBNull(1))
            {
                return null;
            }

            return (ParsearPeriodoPersistido(lector.GetString(0)), ParsearPeriodoPersistido(lector.GetString(1)));
        }
    }

    // =====================================================================================================
    // PERÍODOS CONTABLES (CIERRE / REAPERTURA)
    // =====================================================================================================

    /// <summary>Indica si el mes está cerrado/auditado.</summary>
    public bool EstaPeriodoCerrado(PeriodoContable periodo) =>
        ConsultarEscalarEntero(
            "SELECT EXISTS (SELECT 1 FROM periodos_contables WHERE mes_contable = @mes AND esta_cerrado = 1);",
            new SqliteParameter("@mes", periodo.Clave)) == 1L;

    /// <summary>Meses cerrados (opcionalmente de un año), en orden cronológico.</summary>
    public IReadOnlyList<PeriodoContable> ObtenerPeriodosCerrados(int? anio = null)
    {
        string sql = $"""
            SELECT mes_contable FROM periodos_contables
            WHERE esta_cerrado = 1 {(anio.HasValue ? "AND anio_contable = @anio" : string.Empty)}
            ORDER BY mes_contable;
            """;
        SqliteParameter[] parametros = anio.HasValue ? new[] { new SqliteParameter("@anio", anio.Value) } : Array.Empty<SqliteParameter>();
        return ConsultarLista(sql, lector => ParsearPeriodoPersistido(lector.GetString(0)), parametros);
    }

    /// <summary>
    /// Cierra o reabre uno o varios meses en una única transacción ACID: registra el estado del período y
    /// sincroniza la marca <c>esta_cerrado</c> de todos sus asientos.
    /// </summary>
    public void EstablecerEstadoPeriodos(IEnumerable<PeriodoContable> periodos, bool cerrado)
    {
        const string sqlPeriodo = """
            INSERT INTO periodos_contables (mes_contable, anio_contable, esta_cerrado, fecha_cierre)
            VALUES (@mes, @anio, @cerrado, CASE WHEN @cerrado = 1 THEN strftime('%Y-%m-%dT%H:%M:%fZ', 'now') END)
            ON CONFLICT (mes_contable) DO UPDATE SET
                esta_cerrado = excluded.esta_cerrado,
                fecha_cierre = excluded.fecha_cierre;
            """;
        const string sqlAsientos = "UPDATE asientos SET esta_cerrado = @cerrado WHERE mes_contable = @mes;";

        PeriodoContable[] lista = periodos.Distinct().ToArray();
        EjecutarEnTransaccion(transaccion =>
        {
            foreach (PeriodoContable periodo in lista)
            {
                int valorCerrado = cerrado ? 1 : 0;
                EjecutarNoConsulta(
                    transaccion,
                    sqlPeriodo,
                    new SqliteParameter("@mes", periodo.Clave),
                    new SqliteParameter("@anio", periodo.Anio),
                    new SqliteParameter("@cerrado", valorCerrado));
                EjecutarNoConsulta(
                    transaccion,
                    sqlAsientos,
                    new SqliteParameter("@mes", periodo.Clave),
                    new SqliteParameter("@cerrado", valorCerrado));
            }

            return lista.Length;
        });
    }

    // =====================================================================================================
    // TRANSACCIONES Y EJECUCIÓN PARAMETRIZADA
    // =====================================================================================================

    /// <summary>
    /// Ejecuta una unidad de trabajo dentro de una transacción. Confirma si termina sin errores y revierte en
    /// caso contrario. Los errores de reglas de integridad se traducen a <see cref="OperacionContableException"/>.
    /// </summary>
    public T EjecutarEnTransaccion<T>(Func<SqliteTransaction, T> unidadDeTrabajo)
    {
        lock (_bloqueo)
        {
            using SqliteTransaction transaccion = Conexion.BeginTransaction();
            try
            {
                T resultado = unidadDeTrabajo(transaccion);
                transaccion.Commit();
                return resultado;
            }
            catch (SqliteException ex)
            {
                transaccion.Rollback();
                throw TraducirError(ex);
            }
            catch
            {
                transaccion.Rollback();
                throw;
            }
        }
    }

    /// <summary>Ejecuta una sentencia sin resultado dentro de una transacción abierta y devuelve las filas afectadas.</summary>
    public int EjecutarNoConsulta(SqliteTransaction transaccion, string sql, params SqliteParameter[] parametros)
    {
        using SqliteCommand comando = CrearComando(sql, transaccion, parametros);
        return comando.ExecuteNonQuery();
    }

    /// <summary>Ejecuta una sentencia que devuelve un entero (p. ej. <c>RETURNING id</c>) dentro de una transacción abierta.</summary>
    public long EjecutarEscalarEntero(SqliteTransaction transaccion, string sql, params SqliteParameter[] parametros)
    {
        using SqliteCommand comando = CrearComando(sql, transaccion, parametros);
        object? valor = comando.ExecuteScalar();
        return valor is null or DBNull
            ? throw new InvalidOperationException("La sentencia no devolvió ningún valor.")
            : Convert.ToInt64(valor, CultureInfo.InvariantCulture);
    }

    // =====================================================================================================
    // INICIALIZACIÓN, ESQUEMA Y MIGRACIONES
    // =====================================================================================================

    private void Inicializar()
    {
        SQLitePCL.Batteries_V2.Init();

        RutaArchivo = Utilidades.RutaBaseDatos();
        string? directorio = Path.GetDirectoryName(RutaArchivo);
        if (!string.IsNullOrEmpty(directorio))
        {
            Directory.CreateDirectory(directorio);
        }

        var cadena = new SqliteConnectionStringBuilder
        {
            DataSource = RutaArchivo,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            ForeignKeys = true,
            Pooling = false,
            DefaultTimeout = 30,
        };

        _conexion = new SqliteConnection(cadena.ToString());
        _conexion.Open();
        _conexion.CreateFunction<string?, string>("normalizar", Utilidades.NormalizarParaBusqueda, isDeterministic: true);

        EjecutarPragma("PRAGMA journal_mode = WAL;");
        EjecutarPragma("PRAGMA synchronous = NORMAL;");
        EjecutarPragma("PRAGMA foreign_keys = ON;");
        EjecutarPragma("PRAGMA busy_timeout = 5000;");
        EjecutarPragma("PRAGMA temp_store = MEMORY;");

        AplicarMigraciones();
        GD.Print($"[DatabaseManager] Base de datos lista (esquema v{VersionEsquemaActual}): {RutaArchivo}");
    }

    private void AplicarMigraciones()
    {
        long versionActual = ConsultarEscalarEntero("PRAGMA user_version;");
        if (versionActual > VersionEsquemaActual)
        {
            throw new InvalidOperationException(
                $"La base de datos usa el esquema v{versionActual}, más reciente que el soportado (v{VersionEsquemaActual}). Actualiza la aplicación.");
        }

        if (versionActual < 1)
        {
            EjecutarEnTransaccion(transaccion =>
            {
                EjecutarNoConsulta(transaccion, EsquemaVersion1);
                SembrarCategoriasPredeterminadas(transaccion);
                EjecutarNoConsulta(transaccion, "PRAGMA user_version = 1;");
                return 1;
            });
        }
    }

    private void SembrarCategoriasPredeterminadas(SqliteTransaction transaccion)
    {
        const string sql = """
            INSERT OR IGNORE INTO categorias (nombre, tipo, esta_activa, orden, es_predeterminada)
            VALUES (@nombre, @tipo, 1, @orden, 1);
            """;
        var ordenPorTipo = new Dictionary<TipoMovimiento, int>();
        foreach ((string nombre, TipoMovimiento tipo) in CategoriasPredeterminadas)
        {
            int orden = ordenPorTipo.TryGetValue(tipo, out int previo) ? previo + 1 : 1;
            ordenPorTipo[tipo] = orden;
            EjecutarNoConsulta(
                transaccion,
                sql,
                new SqliteParameter("@nombre", nombre),
                new SqliteParameter("@tipo", Utilidades.TipoACodigo(tipo)),
                new SqliteParameter("@orden", orden));
        }
    }

    private const string EsquemaVersion1 = """
        CREATE TABLE IF NOT EXISTS categorias (
            id                INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre            TEXT    NOT NULL COLLATE NOCASE CHECK (length(trim(nombre)) > 0),
            tipo              TEXT    NOT NULL CHECK (tipo IN ('Ingreso', 'Gasto')),
            esta_activa       INTEGER NOT NULL DEFAULT 1 CHECK (esta_activa IN (0, 1)),
            orden             INTEGER NOT NULL DEFAULT 0,
            es_predeterminada INTEGER NOT NULL DEFAULT 0 CHECK (es_predeterminada IN (0, 1)),
            UNIQUE (tipo, nombre)
        );

        CREATE TABLE IF NOT EXISTS asientos (
            id               INTEGER PRIMARY KEY AUTOINCREMENT,
            fecha            TEXT    NOT NULL CHECK (fecha GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]' AND date(fecha) = fecha),
            tipo             TEXT    NOT NULL CHECK (tipo IN ('Ingreso', 'Gasto')),
            categoria_id     INTEGER NOT NULL REFERENCES categorias (id) ON UPDATE CASCADE ON DELETE RESTRICT,
            concepto         TEXT    NOT NULL CHECK (length(trim(concepto)) > 0),
            importe_centimos INTEGER NOT NULL CHECK (typeof(importe_centimos) = 'integer' AND importe_centimos > 0),
            notas            TEXT    NULL,
            anio_contable    INTEGER NOT NULL,
            mes_contable     TEXT    NOT NULL,
            esta_cerrado     INTEGER NOT NULL DEFAULT 0 CHECK (esta_cerrado IN (0, 1)),
            creado_en        TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            actualizado_en   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            CHECK (mes_contable = substr(fecha, 1, 7)),
            CHECK (anio_contable = CAST(substr(fecha, 1, 4) AS INTEGER))
        );

        CREATE TABLE IF NOT EXISTS periodos_contables (
            mes_contable  TEXT    PRIMARY KEY CHECK (mes_contable GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]'),
            anio_contable INTEGER NOT NULL CHECK (anio_contable = CAST(substr(mes_contable, 1, 4) AS INTEGER)),
            esta_cerrado  INTEGER NOT NULL DEFAULT 0 CHECK (esta_cerrado IN (0, 1)),
            fecha_cierre  TEXT    NULL
        );

        CREATE INDEX IF NOT EXISTS ix_asientos_anio       ON asientos (anio_contable);
        CREATE INDEX IF NOT EXISTS ix_asientos_mes_tipo   ON asientos (mes_contable, tipo);
        CREATE INDEX IF NOT EXISTS ix_asientos_fecha      ON asientos (fecha, id);
        CREATE INDEX IF NOT EXISTS ix_asientos_categoria  ON asientos (categoria_id);
        CREATE INDEX IF NOT EXISTS ix_periodos_anio       ON periodos_contables (anio_contable, esta_cerrado);
        CREATE INDEX IF NOT EXISTS ix_categorias_tipo     ON categorias (tipo, esta_activa, orden);

        -- Coherencia tipo de asiento / tipo de categoría.
        CREATE TRIGGER IF NOT EXISTS trg_asientos_categoria_ins
        BEFORE INSERT ON asientos
        WHEN (SELECT tipo FROM categorias WHERE id = NEW.categoria_id) IS NOT NEW.tipo
        BEGIN
            SELECT RAISE(ABORT, 'CATEGORIA_INCOHERENTE');
        END;

        CREATE TRIGGER IF NOT EXISTS trg_asientos_categoria_upd
        BEFORE UPDATE OF tipo, categoria_id ON asientos
        WHEN (SELECT tipo FROM categorias WHERE id = NEW.categoria_id) IS NOT NEW.tipo
        BEGIN
            SELECT RAISE(ABORT, 'CATEGORIA_INCOHERENTE');
        END;

        -- Bloqueo de períodos cerrados a nivel de motor (defensa en profundidad).
        CREATE TRIGGER IF NOT EXISTS trg_asientos_bloqueo_ins
        BEFORE INSERT ON asientos
        WHEN EXISTS (SELECT 1 FROM periodos_contables WHERE mes_contable = NEW.mes_contable AND esta_cerrado = 1)
        BEGIN
            SELECT RAISE(ABORT, 'PERIODO_CERRADO');
        END;

        CREATE TRIGGER IF NOT EXISTS trg_asientos_bloqueo_upd
        BEFORE UPDATE OF fecha, tipo, categoria_id, concepto, importe_centimos, notas, anio_contable, mes_contable ON asientos
        WHEN EXISTS (SELECT 1 FROM periodos_contables
                     WHERE mes_contable IN (OLD.mes_contable, NEW.mes_contable) AND esta_cerrado = 1)
        BEGIN
            SELECT RAISE(ABORT, 'PERIODO_CERRADO');
        END;

        CREATE TRIGGER IF NOT EXISTS trg_asientos_bloqueo_del
        BEFORE DELETE ON asientos
        WHEN EXISTS (SELECT 1 FROM periodos_contables WHERE mes_contable = OLD.mes_contable AND esta_cerrado = 1)
        BEGIN
            SELECT RAISE(ABORT, 'PERIODO_CERRADO');
        END;
        """;

    // =====================================================================================================
    // AUXILIARES PRIVADOS
    // =====================================================================================================

    private void Cerrar()
    {
        lock (_bloqueo)
        {
            if (_conexion is null)
            {
                return;
            }

            VolcarWal();
            _conexion.Close();
            _conexion.Dispose();
            _conexion = null;
            SqliteConnection.ClearAllPools();
        }
    }

    private void VolcarWal()
    {
        lock (_bloqueo)
        {
            if (_conexion is null)
            {
                return;
            }

            try
            {
                EjecutarPragma("PRAGMA wal_checkpoint(TRUNCATE);");
            }
            catch (SqliteException ex)
            {
                GD.PushWarning($"[DatabaseManager] No se pudo volcar el WAL: {ex.Message}");
            }
        }
    }

    private void EjecutarPragma(string pragma)
    {
        lock (_bloqueo)
        {
            using SqliteCommand comando = CrearComando(pragma, null);
            comando.ExecuteNonQuery();
        }
    }

    private SqliteCommand CrearComando(string sql, SqliteTransaction? transaccion, params SqliteParameter[] parametros)
    {
        SqliteCommand comando = Conexion.CreateCommand();
        comando.CommandText = sql;
        comando.Transaction = transaccion;
        foreach (SqliteParameter parametro in parametros)
        {
            parametro.Value ??= DBNull.Value;
            comando.Parameters.Add(parametro);
        }

        return comando;
    }

    private IReadOnlyList<T> ConsultarLista<T>(string sql, Func<SqliteDataReader, T> mapear, params SqliteParameter[] parametros)
    {
        lock (_bloqueo)
        {
            using SqliteCommand comando = CrearComando(sql, null, parametros);
            using SqliteDataReader lector = comando.ExecuteReader();
            var resultado = new List<T>();
            while (lector.Read())
            {
                resultado.Add(mapear(lector));
            }

            return resultado;
        }
    }

    private long ConsultarEscalarEntero(string sql, params SqliteParameter[] parametros)
    {
        lock (_bloqueo)
        {
            using SqliteCommand comando = CrearComando(sql, null, parametros);
            object? valor = comando.ExecuteScalar();
            return valor is null or DBNull ? 0L : Convert.ToInt64(valor, CultureInfo.InvariantCulture);
        }
    }

    private static SqliteParameter[] ParametrosAsiento(AsientoContable asiento) => new[]
    {
        new SqliteParameter("@fecha", Utilidades.FechaAIso(asiento.Fecha)),
        new SqliteParameter("@tipo", Utilidades.TipoACodigo(asiento.Tipo)),
        new SqliteParameter("@categoria", asiento.CategoriaId),
        new SqliteParameter("@concepto", Utilidades.NormalizarTexto(asiento.Concepto)),
        new SqliteParameter("@importe", Utilidades.ACentimos(asiento.Importe)),
        new SqliteParameter("@notas", (object?)Utilidades.TextoONulo(asiento.Notas) ?? DBNull.Value),
        new SqliteParameter("@anio", asiento.AnioContable),
        new SqliteParameter("@mes", asiento.MesContable),
    };

    private static AsientoContable MapearAsiento(SqliteDataReader lector) => new()
    {
        Id = lector.GetInt64(0),
        Fecha = Utilidades.FechaDesdeIso(lector.GetString(1)),
        Tipo = Utilidades.TipoDesdeCodigo(lector.GetString(2)),
        CategoriaId = lector.GetInt64(3),
        Concepto = lector.GetString(4),
        Importe = Utilidades.DesdeCentimos(lector.GetInt64(5)),
        Notas = lector.IsDBNull(6) ? null : lector.GetString(6),
        EstaCerrado = lector.GetInt64(7) == 1L,
        NombreCategoria = lector.GetString(8),
    };

    private static Categoria MapearCategoria(SqliteDataReader lector) => new()
    {
        Id = lector.GetInt64(0),
        Nombre = lector.GetString(1),
        Tipo = Utilidades.TipoDesdeCodigo(lector.GetString(2)),
        EstaActiva = lector.GetInt64(3) == 1L,
        Orden = lector.GetInt32(4),
        EsPredeterminada = lector.GetInt64(5) == 1L,
    };

    private static PeriodoContable ParsearPeriodoPersistido(string clave) =>
        Utilidades.TryParseMesContable(clave, out PeriodoContable periodo)
            ? periodo
            : throw new FormatException($"Mes contable persistido no válido: '{clave}'.");

    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\", StringComparison.Ordinal)
             .Replace("%", @"\%", StringComparison.Ordinal)
             .Replace("_", @"\_", StringComparison.Ordinal);

    private static Exception TraducirError(SqliteException ex)
    {
        if (ex.Message.Contains(CodigoErrorPeriodoCerrado, StringComparison.Ordinal))
        {
            return new OperacionContableException("El período está cerrado: reábrelo antes de añadir, editar o eliminar asientos.", ex);
        }

        if (ex.Message.Contains(CodigoErrorCategoriaIncoherente, StringComparison.Ordinal))
        {
            return new OperacionContableException("La categoría seleccionada no corresponde al tipo de movimiento (Ingreso/Gasto).", ex);
        }

        if (ex.SqliteErrorCode == CodigoErrorRestriccionSqlite)
        {
            if (ex.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))
            {
                return new OperacionContableException("Ya existe una categoría con ese nombre para este tipo de movimiento.", ex);
            }

            if (ex.Message.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase))
            {
                return new OperacionContableException("La operación rompe una referencia: la categoría no existe o tiene asientos asociados.", ex);
            }

            return new OperacionContableException("Los datos no cumplen las reglas de integridad del libro contable.", ex);
        }

        return ex;
    }
}
