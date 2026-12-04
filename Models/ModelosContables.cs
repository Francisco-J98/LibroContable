using LibroContable.Utils;

namespace LibroContable.Models;

/// <summary>Naturaleza de un asiento en el libro mayor de caja única.</summary>
public enum TipoMovimiento
{
    /// <summary>Entrada de dinero (columna Debe).</summary>
    Ingreso = 1,

    /// <summary>Salida de dinero (columna Haber).</summary>
    Gasto = 2,
}

/// <summary>Ámbito del libro Excel generado al cerrar/exportar la contabilidad.</summary>
public enum ModoExportacion
{
    /// <summary>Genera <c>Contabilidad_YYYY.xlsx</c> con el ejercicio seleccionado y su saldo inicial arrastrado.</summary>
    AnioSeleccionado = 1,

    /// <summary>Genera <c>Contabilidad_Historico_Completo.xlsx</c> con todos los años y meses registrados.</summary>
    HistoricoCompleto = 2,
}

/// <summary>
/// Mes contable inmutable (año + mes). Ordenable cronológicamente y convertible a la clave <c>yyyy-MM</c>.
/// </summary>
public readonly record struct PeriodoContable : IComparable<PeriodoContable>
{
    public PeriodoContable(int anio, int mes)
    {
        Utilidades.ValidarAnioMes(anio, mes);
        Anio = anio;
        Mes = mes;
    }

    public int Anio { get; }

    public int Mes { get; }

    /// <summary>Clave persistida en <c>MesContable</c> (formato <c>yyyy-MM</c>).</summary>
    public string Clave => Utilidades.MesContable(Anio, Mes);

    public int CompareTo(PeriodoContable other)
    {
        int comparacionAnio = Anio.CompareTo(other.Anio);
        return comparacionAnio != 0 ? comparacionAnio : Mes.CompareTo(other.Mes);
    }

    public static bool operator <(PeriodoContable izquierda, PeriodoContable derecha) => izquierda.CompareTo(derecha) < 0;

    public static bool operator >(PeriodoContable izquierda, PeriodoContable derecha) => izquierda.CompareTo(derecha) > 0;

    public static bool operator <=(PeriodoContable izquierda, PeriodoContable derecha) => izquierda.CompareTo(derecha) <= 0;

    public static bool operator >=(PeriodoContable izquierda, PeriodoContable derecha) => izquierda.CompareTo(derecha) >= 0;

    public override string ToString() => Clave;
}

/// <summary>
/// Asiento del libro mayor. <see cref="AnioContable"/> y <see cref="MesContable"/> se derivan siempre de
/// <see cref="Fecha"/>, por lo que nunca pueden quedar desincronizados.
/// </summary>
public sealed record AsientoContable
{
    /// <summary>Identificador SQLite; 0 indica un asiento aún no persistido.</summary>
    public long Id { get; init; }

    public required DateOnly Fecha { get; init; }

    public required TipoMovimiento Tipo { get; init; }

    public required long CategoriaId { get; init; }

    public required string Concepto { get; init; }

    /// <summary>Importe positivo en euros con precisión de céntimo.</summary>
    public required decimal Importe { get; init; }

    public string? Notas { get; init; }

    public bool EstaCerrado { get; init; }

    /// <summary>Nombre de la categoría resuelto por la consulta (solo lectura, para presentación).</summary>
    public string NombreCategoria { get; init; } = string.Empty;

    public int AnioContable => Fecha.Year;

    public string MesContable => Utilidades.FechaAMesContable(Fecha);

    public PeriodoContable Periodo => new(Fecha.Year, Fecha.Month);
}

/// <summary>Categoría dinámica de Ingresos o Gastos. Las categorías se desactivan, nunca se borran con asientos asociados.</summary>
public sealed record Categoria
{
    public long Id { get; init; }

    public required string Nombre { get; init; }

    public required TipoMovimiento Tipo { get; init; }

    public bool EstaActiva { get; init; } = true;

    public int Orden { get; init; }

    public bool EsPredeterminada { get; init; }
}

/// <summary>Totales brutos de un mes tal como los agrega la base de datos (sin arrastre de saldo).</summary>
public sealed record TotalesPeriodo(PeriodoContable Periodo, decimal TotalIngresos, decimal TotalGastos, int NumeroAsientos)
{
    public decimal Balance => TotalIngresos - TotalGastos;
}

/// <summary>Suma de todos los movimientos anteriores a un período: base del saldo arrastrado.</summary>
public sealed record TotalesAcumulados(decimal TotalIngresos, decimal TotalGastos)
{
    public static TotalesAcumulados Cero { get; } = new(0m, 0m);

    public decimal Saldo => TotalIngresos - TotalGastos;
}

/// <summary>Resumen contable de un mes con saldo inicial arrastrado y saldo final acumulado.</summary>
public sealed record ResumenMensual
{
    public required PeriodoContable Periodo { get; init; }

    public required decimal SaldoInicial { get; init; }

    public required decimal TotalIngresos { get; init; }

    public required decimal TotalGastos { get; init; }

    public int NumeroAsientos { get; init; }

    public bool EstaCerrado { get; init; }

    public decimal Balance => TotalIngresos - TotalGastos;

    public decimal SaldoFinal => SaldoInicial + Balance;
}

/// <summary>Total de un tipo de movimiento agrupado por categoría (desglose de gráficos y KPI).</summary>
public sealed record TotalCategoria(long CategoriaId, string NombreCategoria, TipoMovimiento Tipo, decimal Total, int NumeroAsientos);

/// <summary>Criterios combinables para listar asientos. Todo criterio nulo se ignora.</summary>
public sealed record FiltroAsientos
{
    public PeriodoContable? Periodo { get; init; }

    public int? Anio { get; init; }

    public TipoMovimiento? Tipo { get; init; }

    public long? CategoriaId { get; init; }

    /// <summary>Texto buscado en concepto, notas y categoría (insensible a mayúsculas y tildes).</summary>
    public string? TextoBusqueda { get; init; }

    public static FiltroAsientos DelPeriodo(PeriodoContable periodo) => new() { Periodo = periodo };
}

/// <summary>Contenido de un mes para el libro Excel: resumen con saldo arrastrado y los dos libros de movimientos.</summary>
public sealed record DatosMesExportacion(ResumenMensual Resumen, IReadOnlyList<AsientoContable> Ingresos, IReadOnlyList<AsientoContable> Gastos);

/// <summary>Instantánea completa e inmutable del ámbito exportado (un año o el histórico), en orden cronológico.</summary>
public sealed record DatosExportacion(ModoExportacion Modo, int Anio, IReadOnlyList<DatosMesExportacion> Meses, DateOnly FechaGeneracion)
{
    /// <summary>Saldo arrastrado de todos los movimientos anteriores al primer mes exportado.</summary>
    public decimal SaldoInicial => Meses.Count == 0 ? 0m : Meses[0].Resumen.SaldoInicial;
}

/// <summary>Datos de un formulario de asiento ya validados y convertidos a tipos de dominio.</summary>
public sealed record DatosFormularioAsiento(DateOnly Fecha, string Concepto, decimal Importe, long CategoriaId, string? Notas);

/// <summary>Resultado de una validación con todos los mensajes de error legibles para el usuario.</summary>
public sealed record ResultadoValidacion(IReadOnlyList<string> Errores)
{
    public static ResultadoValidacion Correcto { get; } = new(Array.Empty<string>());

    public bool EsValido => Errores.Count == 0;

    public string MensajeUnificado => string.Join(Environment.NewLine, Errores);
}

/// <summary>Violación de una regla contable (período cerrado, categoría incoherente, datos inválidos...).</summary>
public sealed class OperacionContableException : Exception
{
    public OperacionContableException(string message)
        : base(message)
    {
    }

    public OperacionContableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
