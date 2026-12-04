using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using LibroContable.Models;
using LibroContable.Utils;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace LibroContable.Services;

/// <summary>
/// Genera el libro <c>.xlsx</c> contable (ejercicio o histórico completo) con Open XML SDK:
/// pestaña de resumen con saldo arrastrado, una pestaña <c>YYYY-MM</c> por mes, fórmulas Excel reales
/// encadenadas entre hojas, estilo contable ejecutivo en euros y gráficos nativos vinculados a las celdas.
/// Cada celda calculada incluye además su valor en caché, para que el archivo se lea correctamente
/// incluso en visores que no recalculan (p. ej. vistas previas en Android).
/// </summary>
public sealed class ExcelExportService
{
    // Disposición fija de las hojas mensuales (filas 1-based, columnas 0-based).
    private const uint FilaTitulo = 1;
    private const uint FilaSubtitulo = 2;
    private const uint FilaCabeceraResumenMes = 4;
    private const uint FilaSaldoInicialMes = 5;
    private const uint FilaIngresosMes = 6;
    private const uint FilaGastosMes = 7;
    private const uint FilaSaldoFinalMes = 8;
    private const uint FilaBandaTablas = 10;
    private const int ColumnaTablaIngresos = 0;     // A..E
    private const int ColumnaTablaGastos = 6;       // G..K
    private const int ColumnaGraficosMes = 12;      // M
    private const int AnchoGraficosMes = 9;         // M..U
    private const int ColumnasTablaMovimientos = 5; // Fecha, Categoría, Concepto, Notas, Importe
    private const int ColumnaImporteRelativa = 4;

    // Disposición de la hoja de resumen.
    private const uint FilaCabeceraResumen = 4;
    private const int ColumnasResumen = 7;          // A..G

    private const int AnchoMinimoColumna = 10;
    private const int AnchoMaximoColumna = 60;
    private const int MargenAnchoColumna = 4;

    private const string FormatoEjeEuros = "#,##0 \"€\"";
    private const string UriGrafico = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private readonly ContabilidadService _contabilidad;

    public ExcelExportService(ContabilidadService contabilidad)
    {
        _contabilidad = contabilidad ?? throw new ArgumentNullException(nameof(contabilidad));
    }

    /// <summary>Índices de los formatos de celda definidos en <see cref="CrearHojaDeEstilos"/>.</summary>
    private enum Estilo : uint
    {
        Predeterminado = 0,
        Titulo = 1,
        Subtitulo = 2,
        CabeceraPrincipal = 3,
        CabeceraIngresos = 4,
        CabeceraGastos = 5,
        TextoPar = 6,
        TextoImpar = 7,
        MonedaPar = 8,
        MonedaImpar = 9,
        FechaPar = 10,
        FechaImpar = 11,
        TotalTexto = 12,
        TotalMoneda = 13,
        CerradoPar = 14,
        CerradoImpar = 15,
        AbiertoPar = 16,
        AbiertoImpar = 17,
        EtiquetaResumen = 18,
        AvisoVacio = 19,
    }

    /// <summary>
    /// Exporta el ámbito indicado y devuelve la ruta del archivo. La ruta se resuelve en el hilo que llama
    /// (usa la API OS de Godot) y la consulta y generación del libro se ejecutan en segundo plano para no
    /// congelar la interfaz en la tablet.
    /// </summary>
    public async Task<string> ExportarAsync(ModoExportacion modo, int anio)
    {
        string ruta = Utilidades.RutaArchivoExportacion(modo, anio);
        await Task.Run(() => GenerarLibro(_contabilidad.PrepararDatosExportacion(modo, anio), ruta));
        return ruta;
    }

    /// <summary>
    /// Escribe el libro completo en <paramref name="rutaDestino"/>. Se genera primero en un archivo temporal
    /// y después se reemplaza el destino, de modo que nunca queda un .xlsx a medio escribir.
    /// </summary>
    public static void GenerarLibro(DatosExportacion datos, string rutaDestino)
    {
        if (datos.Meses.Count == 0)
        {
            throw new OperacionContableException("No hay meses que exportar.");
        }

        string rutaTemporal = rutaDestino + ".tmp";
        try
        {
            using (SpreadsheetDocument documento = SpreadsheetDocument.Create(rutaTemporal, SpreadsheetDocumentType.Workbook))
            {
                ConstruirLibro(documento, datos);
            }

            File.Move(rutaTemporal, rutaDestino, overwrite: true);
        }
        catch (IOException ex)
        {
            BorrarSiExiste(rutaTemporal);
            throw new OperacionContableException(
                $"No se pudo guardar «{Path.GetFileName(rutaDestino)}». Si está abierto en Excel, ciérralo y vuelve a exportar.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            BorrarSiExiste(rutaTemporal);
            throw new OperacionContableException($"Sin permiso de escritura en «{Path.GetDirectoryName(rutaDestino)}».", ex);
        }
    }

    // =====================================================================================================
    // ESTRUCTURA DEL LIBRO
    // =====================================================================================================

    private static void ConstruirLibro(SpreadsheetDocument documento, DatosExportacion datos)
    {
        WorkbookPart libro = documento.AddWorkbookPart();
        WorkbookStylesPart estilos = libro.AddNewPart<WorkbookStylesPart>();
        estilos.Stylesheet = CrearHojaDeEstilos();

        var hojas = new Sheets();
        string nombreResumen = datos.Modo == ModoExportacion.AnioSeleccionado
            ? string.Create(CultureInfo.InvariantCulture, $"Resumen Anual {datos.Anio:D4}")
            : "Resumen General";

        HojaEnConstruccion resumen = ConstruirHojaResumen(nombreResumen, datos, out GraficoAnclado graficoResumen);
        AgregarHoja(libro, hojas, resumen, new[] { graficoResumen }, Utilidades.PaletaExcel.CabeceraPrincipal, seleccionada: true);

        for (int indice = 0; indice < datos.Meses.Count; indice++)
        {
            DatosMesExportacion mes = datos.Meses[indice];
            string? hojaMesAnterior = indice == 0 ? null : datos.Meses[indice - 1].Resumen.Periodo.Clave;
            HojaEnConstruccion hojaMes = ConstruirHojaMensual(mes, hojaMesAnterior, datos.FechaGeneracion, out IReadOnlyList<GraficoAnclado> graficosMes);
            string colorPestana = mes.Resumen.EstaCerrado ? Utilidades.PaletaExcel.Cerrado : Utilidades.PaletaExcel.BordeCelda;
            AgregarHoja(libro, hojas, hojaMes, graficosMes, colorPestana, seleccionada: false);
        }

        libro.Workbook = new Workbook(
            new BookViews(new WorkbookView { ActiveTab = 0U }),
            hojas,
            new CalculationProperties { CalculationId = 191029U, FullCalculationOnLoad = true });
        libro.Workbook.Save();
    }

    private static void AgregarHoja(WorkbookPart libro, Sheets hojas, HojaEnConstruccion hoja, IEnumerable<GraficoAnclado> graficos, string colorPestana, bool seleccionada)
    {
        WorksheetPart parteHoja = libro.AddNewPart<WorksheetPart>();
        var worksheet = new Worksheet(
            new SheetProperties(new TabColor { Rgb = Argb(colorPestana) }),
            new SheetViews(new SheetView { WorkbookViewId = 0U, ShowGridLines = false, TabSelected = seleccionada, ZoomScale = 100U }),
            new SheetFormatProperties { DefaultRowHeight = 18, CustomHeight = true },
            hoja.ConstruirColumnas(),
            hoja.ConstruirDatos());

        MergeCells? combinadas = hoja.ConstruirCeldasCombinadas();
        if (combinadas is not null)
        {
            worksheet.Append(combinadas);
        }

        GraficoAnclado[] listaGraficos = graficos.ToArray();
        if (listaGraficos.Length > 0)
        {
            DrawingsPart dibujos = parteHoja.AddNewPart<DrawingsPart>();
            dibujos.WorksheetDrawing = new Xdr.WorksheetDrawing();
            uint idObjeto = 2U;
            foreach (GraficoAnclado grafico in listaGraficos)
            {
                ChartPart parteGrafico = dibujos.AddNewPart<ChartPart>();
                parteGrafico.ChartSpace = grafico.Grafico;
                dibujos.WorksheetDrawing.Append(CrearAnclaje(grafico.Anclaje, dibujos.GetIdOfPart(parteGrafico), idObjeto, grafico.Nombre));
                idObjeto++;
            }

            worksheet.Append(new Drawing { Id = parteHoja.GetIdOfPart(dibujos) });
        }

        parteHoja.Worksheet = worksheet;
        hojas.Append(new Sheet
        {
            Id = libro.GetIdOfPart(parteHoja),
            SheetId = (uint)hojas.ChildElements.Count + 1U,
            Name = hoja.Nombre,
        });
    }

    // =====================================================================================================
    // HOJA DE RESUMEN (ANUAL O GENERAL)
    // =====================================================================================================

    private static HojaEnConstruccion ConstruirHojaResumen(string nombre, DatosExportacion datos, out GraficoAnclado grafico)
    {
        var hoja = new HojaEnConstruccion(nombre);
        IReadOnlyList<DatosMesExportacion> meses = datos.Meses;
        PeriodoContable primero = meses[0].Resumen.Periodo;
        PeriodoContable ultimo = meses[^1].Resumen.Periodo;

        string titulo = datos.Modo == ModoExportacion.AnioSeleccionado
            ? string.Create(CultureInfo.InvariantCulture, $"Libro Contable · Resumen Anual {datos.Anio:D4}")
            : "Libro Contable · Resumen General Histórico";
        string origenSaldo = datos.Modo == ModoExportacion.AnioSeleccionado
            ? string.Create(CultureInfo.InvariantCulture, $"Saldo inicial arrastrado de {datos.Anio - 1:D4}")
            : "Saldo inicial";
        string subtitulo = $"{Utilidades.EtiquetaPeriodo(primero)} – {Utilidades.EtiquetaPeriodo(ultimo)} · "
            + $"{origenSaldo}: {Utilidades.FormatearEuros(datos.SaldoInicial)} · Generado el {Utilidades.FormatearFechaVisual(datos.FechaGeneracion)}";

        hoja.Texto(0, FilaTitulo, titulo, Estilo.Titulo, medirAncho: false);
        hoja.Combinar(0, FilaTitulo, ColumnasResumen - 1, FilaTitulo, Estilo.Titulo);
        hoja.Texto(0, FilaSubtitulo, subtitulo, Estilo.Subtitulo, medirAncho: false);
        hoja.Combinar(0, FilaSubtitulo, ColumnasResumen - 1, FilaSubtitulo, Estilo.Subtitulo);

        string[] cabeceras =
        {
            "Mes", "Saldo Inicial (€)", "Total Ingresos (€)", "Total Gastos (€)",
            "Balance del Mes (€)", "Saldo Final Acumulado (€)", "Estado",
        };
        for (int columna = 0; columna < cabeceras.Length; columna++)
        {
            hoja.Texto(columna, FilaCabeceraResumen, cabeceras[columna], Estilo.CabeceraPrincipal);
        }

        uint primeraFila = FilaCabeceraResumen + 1;
        for (int indice = 0; indice < meses.Count; indice++)
        {
            ResumenMensual mes = meses[indice].Resumen;
            uint fila = primeraFila + (uint)indice;
            bool par = indice % 2 == 0;
            string hojaMes = ReferenciaHoja(mes.Periodo.Clave);

            hoja.Texto(0, fila, Utilidades.EtiquetaPeriodo(mes.Periodo), par ? Estilo.TextoPar : Estilo.TextoImpar);
            if (indice == 0)
            {
                hoja.Importe(1, fila, mes.SaldoInicial, Moneda(par));
            }
            else
            {
                hoja.FormulaImporte(1, fila, $"F{fila - 1}", mes.SaldoInicial, Moneda(par));
            }

            hoja.FormulaImporte(2, fila, $"{hojaMes}!$B${FilaIngresosMes}", mes.TotalIngresos, Moneda(par));
            hoja.FormulaImporte(3, fila, $"{hojaMes}!$B${FilaGastosMes}", mes.TotalGastos, Moneda(par));
            hoja.FormulaImporte(4, fila, $"C{fila}-D{fila}", mes.Balance, Moneda(par));
            hoja.FormulaImporte(5, fila, $"B{fila}+E{fila}", mes.SaldoFinal, Moneda(par));
            hoja.Texto(6, fila, TextoEstado(mes.EstaCerrado), EstiloEstado(mes.EstaCerrado, par));
        }

        uint ultimaFila = primeraFila + (uint)meses.Count - 1;
        uint filaTotal = ultimaFila + 1;
        hoja.Texto(0, filaTotal, "TOTAL PERÍODO", Estilo.TotalTexto);
        hoja.FormulaImporte(1, filaTotal, $"B{primeraFila}", datos.SaldoInicial, Estilo.TotalMoneda);
        hoja.FormulaImporte(2, filaTotal, $"SUM(C{primeraFila}:C{ultimaFila})", meses.Sum(m => m.Resumen.TotalIngresos), Estilo.TotalMoneda);
        hoja.FormulaImporte(3, filaTotal, $"SUM(D{primeraFila}:D{ultimaFila})", meses.Sum(m => m.Resumen.TotalGastos), Estilo.TotalMoneda);
        hoja.FormulaImporte(4, filaTotal, $"SUM(E{primeraFila}:E{ultimaFila})", meses.Sum(m => m.Resumen.Balance), Estilo.TotalMoneda);
        hoja.FormulaImporte(5, filaTotal, $"F{ultimaFila}", meses[^1].Resumen.SaldoFinal, Estilo.TotalMoneda);
        hoja.Texto(6, filaTotal, string.Empty, Estilo.TotalTexto);

        // Gráfico combinado (columnas Ingresos/Gastos + línea de Saldo Acumulado) debajo de la tabla.
        string[] etiquetas = meses.Select(m => Utilidades.EtiquetaPeriodo(m.Resumen.Periodo)).ToArray();
        string rangoMeses = RangoAbsoluto(nombre, 0, primeraFila, ultimaFila);
        var series = new[]
        {
            new SerieGrafico(0U, Celda(nombre, 2, FilaCabeceraResumen), cabeceras[2], rangoMeses, etiquetas,
                RangoAbsoluto(nombre, 2, primeraFila, ultimaFila), meses.Select(m => m.Resumen.TotalIngresos).ToArray(), Utilidades.PaletaExcel.SerieIngresos),
            new SerieGrafico(1U, Celda(nombre, 3, FilaCabeceraResumen), cabeceras[3], rangoMeses, etiquetas,
                RangoAbsoluto(nombre, 3, primeraFila, ultimaFila), meses.Select(m => m.Resumen.TotalGastos).ToArray(), Utilidades.PaletaExcel.SerieGastos),
            new SerieGrafico(2U, Celda(nombre, 5, FilaCabeceraResumen), cabeceras[5], rangoMeses, etiquetas,
                RangoAbsoluto(nombre, 5, primeraFila, ultimaFila), meses.Select(m => m.Resumen.SaldoFinal).ToArray(), Utilidades.PaletaExcel.SerieSaldo),
        };

        uint filaGrafico = filaTotal + 2; // fila 1-based; el anclaje usa índices 0-based
        grafico = new GraficoAnclado(
            CrearGraficoCombinado("Evolución mensual: Ingresos, Gastos y Saldo Acumulado", series[0], series[1], series[2]),
            new Anclaje(0, filaGrafico - 1, ColumnasResumen, filaGrafico + 21),
            "Evolucion mensual");
        return hoja;
    }

    // =====================================================================================================
    // HOJAS MENSUALES (YYYY-MM)
    // =====================================================================================================

    private static HojaEnConstruccion ConstruirHojaMensual(DatosMesExportacion datosMes, string? hojaMesAnterior, DateOnly fechaGeneracion, out IReadOnlyList<GraficoAnclado> graficos)
    {
        ResumenMensual resumen = datosMes.Resumen;
        string nombre = resumen.Periodo.Clave;
        var hoja = new HojaEnConstruccion(nombre);
        int ultimaColumnaTablas = ColumnaTablaGastos + ColumnasTablaMovimientos - 1;

        hoja.Texto(0, FilaTitulo, $"Libro Mensual · {Utilidades.EtiquetaPeriodo(resumen.Periodo)}", Estilo.Titulo, medirAncho: false);
        hoja.Combinar(0, FilaTitulo, ultimaColumnaTablas, FilaTitulo, Estilo.Titulo);
        string subtitulo = $"Estado: {TextoEstado(resumen.EstaCerrado)} · {resumen.NumeroAsientos} asientos · Generado el {Utilidades.FormatearFechaVisual(fechaGeneracion)}";
        hoja.Texto(0, FilaSubtitulo, subtitulo, Estilo.Subtitulo, medirAncho: false);
        hoja.Combinar(0, FilaSubtitulo, ultimaColumnaTablas, FilaSubtitulo, Estilo.Subtitulo);

        TablaEscrita ingresos = EscribirTablaMovimientos(hoja, ColumnaTablaIngresos, TipoMovimiento.Ingreso, datosMes.Ingresos);
        TablaEscrita gastos = EscribirTablaMovimientos(hoja, ColumnaTablaGastos, TipoMovimiento.Gasto, datosMes.Gastos);

        // Cuadro resumen: Saldo Inicial + Ingresos − Gastos = Saldo Final (encadenado con el mes anterior).
        hoja.Texto(0, FilaCabeceraResumenMes, "RESUMEN DEL MES", Estilo.CabeceraPrincipal);
        hoja.Combinar(0, FilaCabeceraResumenMes, 1, FilaCabeceraResumenMes, Estilo.CabeceraPrincipal);
        hoja.Texto(0, FilaSaldoInicialMes, "Saldo Inicial (€)", Estilo.EtiquetaResumen);
        if (hojaMesAnterior is null)
        {
            hoja.Importe(1, FilaSaldoInicialMes, resumen.SaldoInicial, Estilo.MonedaPar);
        }
        else
        {
            hoja.FormulaImporte(1, FilaSaldoInicialMes, $"{ReferenciaHoja(hojaMesAnterior)}!$B${FilaSaldoFinalMes}", resumen.SaldoInicial, Estilo.MonedaPar);
        }

        hoja.Texto(0, FilaIngresosMes, "Total Ingresos (€)", Estilo.EtiquetaResumen);
        hoja.FormulaImporte(1, FilaIngresosMes, ingresos.CeldaTotal, resumen.TotalIngresos, Estilo.MonedaPar);
        hoja.Texto(0, FilaGastosMes, "Total Gastos (€)", Estilo.EtiquetaResumen);
        hoja.FormulaImporte(1, FilaGastosMes, gastos.CeldaTotal, resumen.TotalGastos, Estilo.MonedaPar);
        hoja.Texto(0, FilaSaldoFinalMes, "Saldo Final (€)", Estilo.TotalTexto);
        hoja.FormulaImporte(1, FilaSaldoFinalMes, $"B{FilaSaldoInicialMes}+B{FilaIngresosMes}-B{FilaGastosMes}", resumen.SaldoFinal, Estilo.TotalMoneda);

        // Desglose por categoría con SUMIF sobre ambas tablas (se actualiza al editar el Excel).
        uint filaBandaDesglose = Math.Max(ingresos.FilaTotal, gastos.FilaTotal) + 3;
        uint filaCabeceraDesglose = filaBandaDesglose + 1;
        uint primeraFilaDesglose = filaCabeceraDesglose + 1;
        hoja.Texto(0, filaBandaDesglose, "DESGLOSE POR CATEGORÍA", Estilo.CabeceraPrincipal);
        hoja.Combinar(0, filaBandaDesglose, 2, filaBandaDesglose, Estilo.CabeceraPrincipal);
        hoja.Texto(0, filaCabeceraDesglose, "Categoría", Estilo.CabeceraPrincipal);
        hoja.Texto(1, filaCabeceraDesglose, "Ingresos (€)", Estilo.CabeceraIngresos);
        hoja.Texto(2, filaCabeceraDesglose, "Gastos (€)", Estilo.CabeceraGastos);

        var categorias = datosMes.Ingresos.Concat(datosMes.Gastos)
            .GroupBy(a => a.NombreCategoria, StringComparer.Ordinal)
            .Select(g => new
            {
                Nombre = g.Key,
                Ingresos = g.Where(a => a.Tipo == TipoMovimiento.Ingreso).Sum(a => a.Importe),
                Gastos = g.Where(a => a.Tipo == TipoMovimiento.Gasto).Sum(a => a.Importe),
            })
            .OrderByDescending(c => c.Ingresos + c.Gastos)
            .ThenBy(c => c.Nombre, StringComparer.Ordinal)
            .ToArray();

        uint ultimaFilaDesglose = primeraFilaDesglose - 1;
        for (int indice = 0; indice < categorias.Length; indice++)
        {
            uint fila = primeraFilaDesglose + (uint)indice;
            bool par = indice % 2 == 0;
            hoja.Texto(0, fila, categorias[indice].Nombre, par ? Estilo.TextoPar : Estilo.TextoImpar);
            hoja.FormulaImporte(1, fila, SumarSi(ingresos, fila), categorias[indice].Ingresos, Moneda(par));
            hoja.FormulaImporte(2, fila, SumarSi(gastos, fila), categorias[indice].Gastos, Moneda(par));
            ultimaFilaDesglose = fila;
        }

        if (categorias.Length == 0)
        {
            ultimaFilaDesglose = primeraFilaDesglose;
            hoja.Texto(0, primeraFilaDesglose, "Sin movimientos en este mes", Estilo.AvisoVacio);
            hoja.Combinar(0, primeraFilaDesglose, 2, primeraFilaDesglose, Estilo.AvisoVacio);
        }

        uint filaTotalDesglose = ultimaFilaDesglose + 1;
        hoja.Texto(0, filaTotalDesglose, "TOTAL", Estilo.TotalTexto);
        hoja.FormulaImporte(1, filaTotalDesglose, $"SUM(B{primeraFilaDesglose}:B{ultimaFilaDesglose})", resumen.TotalIngresos, Estilo.TotalMoneda);
        hoja.FormulaImporte(2, filaTotalDesglose, $"SUM(C{primeraFilaDesglose}:C{ultimaFilaDesglose})", resumen.TotalGastos, Estilo.TotalMoneda);

        // Gráficos a la derecha de las tablas (columna M en adelante), sin solaparse con datos.
        string etiquetaMes = Utilidades.EtiquetaPeriodo(resumen.Periodo);
        var serieComparativa = new SerieGrafico(
            0U,
            Celda(nombre, 0, FilaCabeceraResumenMes),
            etiquetaMes,
            RangoAbsoluto(nombre, 0, FilaIngresosMes, FilaGastosMes),
            new[] { "Total Ingresos (€)", "Total Gastos (€)" },
            RangoAbsoluto(nombre, 1, FilaIngresosMes, FilaGastosMes),
            new[] { resumen.TotalIngresos, resumen.TotalGastos },
            Utilidades.PaletaExcel.SerieSaldo);

        var lista = new List<GraficoAnclado>
        {
            new(
                CrearGraficoComparativo($"Ingresos vs. Gastos · {etiquetaMes}", serieComparativa),
                new Anclaje(ColumnaGraficosMes, FilaCabeceraResumenMes - 1, ColumnaGraficosMes + AnchoGraficosMes, FilaCabeceraResumenMes + 17),
                "Ingresos vs Gastos"),
        };

        if (categorias.Length > 0)
        {
            string[] nombres = categorias.Select(c => c.Nombre).ToArray();
            string rangoCategorias = RangoAbsoluto(nombre, 0, primeraFilaDesglose, ultimaFilaDesglose);
            var serieIngresos = new SerieGrafico(0U, Celda(nombre, 1, filaCabeceraDesglose), "Ingresos (€)", rangoCategorias, nombres,
                RangoAbsoluto(nombre, 1, primeraFilaDesglose, ultimaFilaDesglose), categorias.Select(c => c.Ingresos).ToArray(), Utilidades.PaletaExcel.SerieIngresos);
            var serieGastos = new SerieGrafico(1U, Celda(nombre, 2, filaCabeceraDesglose), "Gastos (€)", rangoCategorias, nombres,
                RangoAbsoluto(nombre, 2, primeraFilaDesglose, ultimaFilaDesglose), categorias.Select(c => c.Gastos).ToArray(), Utilidades.PaletaExcel.SerieGastos);

            uint filaInicioDesglose = FilaCabeceraResumenMes + 19;
            uint altoDesglose = (uint)Math.Max(18, (categorias.Length * 2) + 6);
            lista.Add(new GraficoAnclado(
                CrearGraficoDesglose($"Desglose por categoría · {etiquetaMes}", serieIngresos, serieGastos),
                new Anclaje(ColumnaGraficosMes, filaInicioDesglose, ColumnaGraficosMes + AnchoGraficosMes, filaInicioDesglose + altoDesglose),
                "Desglose por categoria"));
        }

        graficos = lista;
        return hoja;
    }

    /// <summary>Escribe una tabla de libro (banda, cabeceras, filas cebra y fila de total con SUM).</summary>
    private static TablaEscrita EscribirTablaMovimientos(HojaEnConstruccion hoja, int columnaInicio, TipoMovimiento tipo, IReadOnlyList<AsientoContable> asientos)
    {
        bool esIngreso = tipo == TipoMovimiento.Ingreso;
        Estilo cabecera = esIngreso ? Estilo.CabeceraIngresos : Estilo.CabeceraGastos;
        int ultimaColumna = columnaInicio + ColumnasTablaMovimientos - 1;
        int columnaImporte = columnaInicio + ColumnaImporteRelativa;

        hoja.Texto(columnaInicio, FilaBandaTablas, esIngreso ? "INGRESOS (Debe)" : "GASTOS (Haber)", cabecera, medirAncho: false);
        hoja.Combinar(columnaInicio, FilaBandaTablas, ultimaColumna, FilaBandaTablas, cabecera);

        uint filaCabecera = FilaBandaTablas + 1;
        string[] cabeceras = { "Fecha", "Categoría", "Concepto", "Notas", "Importe (€)" };
        for (int indice = 0; indice < cabeceras.Length; indice++)
        {
            hoja.Texto(columnaInicio + indice, filaCabecera, cabeceras[indice], cabecera);
        }

        uint primeraFila = filaCabecera + 1;
        uint ultimaFila = primeraFila;
        if (asientos.Count == 0)
        {
            hoja.Texto(columnaInicio, primeraFila, esIngreso ? "Sin ingresos registrados" : "Sin gastos registrados", Estilo.AvisoVacio, medirAncho: false);
            hoja.Combinar(columnaInicio, primeraFila, columnaImporte - 1, primeraFila, Estilo.AvisoVacio);
            hoja.Vacia(columnaImporte, primeraFila, Estilo.MonedaPar);
        }

        for (int indice = 0; indice < asientos.Count; indice++)
        {
            AsientoContable asiento = asientos[indice];
            uint fila = primeraFila + (uint)indice;
            bool par = indice % 2 == 0;
            Estilo texto = par ? Estilo.TextoPar : Estilo.TextoImpar;
            hoja.Fecha(columnaInicio, fila, asiento.Fecha, par ? Estilo.FechaPar : Estilo.FechaImpar);
            hoja.Texto(columnaInicio + 1, fila, asiento.NombreCategoria, texto);
            hoja.Texto(columnaInicio + 2, fila, asiento.Concepto, texto);
            hoja.Texto(columnaInicio + 3, fila, asiento.Notas ?? string.Empty, texto);
            hoja.Importe(columnaImporte, fila, asiento.Importe, Moneda(par));
            ultimaFila = fila;
        }

        uint filaTotal = ultimaFila + 1;
        hoja.Texto(columnaInicio, filaTotal, esIngreso ? "TOTAL INGRESOS" : "TOTAL GASTOS", Estilo.TotalTexto, medirAncho: false);
        hoja.Combinar(columnaInicio, filaTotal, columnaImporte - 1, filaTotal, Estilo.TotalTexto);
        string letraImporte = HojaEnConstruccion.LetraColumna(columnaImporte);
        hoja.FormulaImporte(columnaImporte, filaTotal, $"SUM({letraImporte}{primeraFila}:{letraImporte}{ultimaFila})", asientos.Sum(a => a.Importe), Estilo.TotalMoneda);

        return new TablaEscrita(columnaInicio, primeraFila, ultimaFila, filaTotal);
    }

    private static string SumarSi(TablaEscrita tabla, uint filaDesglose)
    {
        string categoria = HojaEnConstruccion.LetraColumna(tabla.ColumnaInicio + 1);
        string importe = HojaEnConstruccion.LetraColumna(tabla.ColumnaInicio + ColumnaImporteRelativa);
        return $"SUMIF(${categoria}${tabla.PrimeraFila}:${categoria}${tabla.UltimaFila},$A{filaDesglose},${importe}${tabla.PrimeraFila}:${importe}${tabla.UltimaFila})";
    }

    // =====================================================================================================
    // GRÁFICOS NATIVOS
    // =====================================================================================================

    private static C.ChartSpace CrearGraficoCombinado(string titulo, SerieGrafico ingresos, SerieGrafico gastos, SerieGrafico saldo)
    {
        const uint ejeCategorias = 48650001U;
        const uint ejeValores = 48650002U;
        var barras = new C.BarChart(
            new C.BarDirection { Val = C.BarDirectionValues.Column },
            new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
            new C.VaryColors { Val = false },
            CrearSerieBarras(ingresos),
            CrearSerieBarras(gastos),
            new C.GapWidth { Val = (UInt16Value)(ushort)80 },
            new C.AxisId { Val = ejeCategorias },
            new C.AxisId { Val = ejeValores });
        var lineas = new C.LineChart(
            new C.Grouping { Val = C.GroupingValues.Standard },
            new C.VaryColors { Val = false },
            CrearSerieLinea(saldo),
            new C.ShowMarker { Val = true },
            new C.AxisId { Val = ejeCategorias },
            new C.AxisId { Val = ejeValores });

        return CrearEspacioGrafico(
            titulo,
            mostrarLeyenda: true,
            barras,
            lineas,
            CrearEjeCategorias(ejeCategorias, ejeValores, C.AxisPositionValues.Bottom),
            CrearEjeValores(ejeValores, ejeCategorias, C.AxisPositionValues.Left));
    }

    private static C.ChartSpace CrearGraficoComparativo(string titulo, SerieGrafico serie)
    {
        const uint ejeCategorias = 48650011U;
        const uint ejeValores = 48650012U;
        C.BarChartSeries serieBarras = CrearSerieBarras(serie);

        // Cada barra con su color semántico: verde para Ingresos, rojo para Gastos.
        string[] colores = { Utilidades.PaletaExcel.SerieIngresos, Utilidades.PaletaExcel.SerieGastos };
        OpenXmlElement anterior = serieBarras.GetFirstChild<C.InvertIfNegative>()!;
        for (uint indice = 0; indice < colores.Length; indice++)
        {
            var punto = new C.DataPoint(
                new C.Index { Val = indice },
                new C.InvertIfNegative { Val = false },
                new C.Bubble3D { Val = false },
                new C.ChartShapeProperties(Relleno(colores[indice])));
            serieBarras.InsertAfter(punto, anterior);
            anterior = punto;
        }

        serieBarras.InsertAfter(EtiquetasDeDatos(), anterior);

        var barras = new C.BarChart(
            new C.BarDirection { Val = C.BarDirectionValues.Column },
            new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
            new C.VaryColors { Val = false },
            serieBarras,
            new C.GapWidth { Val = (UInt16Value)(ushort)60 },
            new C.AxisId { Val = ejeCategorias },
            new C.AxisId { Val = ejeValores });

        return CrearEspacioGrafico(
            titulo,
            mostrarLeyenda: false,
            barras,
            CrearEjeCategorias(ejeCategorias, ejeValores, C.AxisPositionValues.Bottom),
            CrearEjeValores(ejeValores, ejeCategorias, C.AxisPositionValues.Left));
    }

    private static C.ChartSpace CrearGraficoDesglose(string titulo, SerieGrafico ingresos, SerieGrafico gastos)
    {
        const uint ejeCategorias = 48650021U;
        const uint ejeValores = 48650022U;
        var barras = new C.BarChart(
            new C.BarDirection { Val = C.BarDirectionValues.Bar },
            new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
            new C.VaryColors { Val = false },
            CrearSerieBarras(ingresos),
            CrearSerieBarras(gastos),
            new C.GapWidth { Val = (UInt16Value)(ushort)60 },
            new C.Overlap { Val = (SByteValue)(sbyte)100 }, // cada categoría suele ser solo de un tipo: una barra limpia por fila
            new C.AxisId { Val = ejeCategorias },
            new C.AxisId { Val = ejeValores });

        C.CategoryAxis eje = CrearEjeCategorias(ejeCategorias, ejeValores, C.AxisPositionValues.Left);
        eje.GetFirstChild<C.Scaling>()!.GetFirstChild<C.Orientation>()!.Val = C.OrientationValues.MaxMin; // primera categoría arriba

        return CrearEspacioGrafico(
            titulo,
            mostrarLeyenda: true,
            barras,
            eje,
            CrearEjeValores(ejeValores, ejeCategorias, C.AxisPositionValues.Bottom));
    }

    private static C.ChartSpace CrearEspacioGrafico(string titulo, bool mostrarLeyenda, params OpenXmlElement[] contenidoAreaTrazado)
    {
        var areaTrazado = new C.PlotArea(new C.Layout());
        areaTrazado.Append(contenidoAreaTrazado);
        areaTrazado.Append(new C.ShapeProperties(new A.NoFill()));

        var grafico = new C.Chart(
            CrearTitulo(titulo),
            new C.AutoTitleDeleted { Val = false },
            areaTrazado);
        if (mostrarLeyenda)
        {
            grafico.Append(new C.Legend(
                new C.LegendPosition { Val = C.LegendPositionValues.Bottom },
                new C.Overlay { Val = false },
                PropiedadesTexto(900, bold: false, Utilidades.PaletaExcel.CabeceraPrincipal)));
        }

        grafico.Append(new C.PlotVisibleOnly { Val = true });
        grafico.Append(new C.DisplayBlanksAs { Val = C.DisplayBlanksAsValues.Gap });

        return new C.ChartSpace(
            new C.Date1904 { Val = false },
            new C.EditingLanguage { Val = "es-ES" },
            new C.RoundedCorners { Val = false },
            grafico,
            new C.ChartShapeProperties(
                Relleno(Utilidades.PaletaExcel.FilaBase),
                new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = Utilidades.PaletaExcel.BordeCelda })) { Width = 9525 }));
    }

    private static C.BarChartSeries CrearSerieBarras(SerieGrafico serie) => new(
        new C.Index { Val = serie.Indice },
        new C.Order { Val = serie.Indice },
        TextoSerie(serie),
        new C.ChartShapeProperties(Relleno(serie.ColorHex)),
        new C.InvertIfNegative { Val = false },
        DatosCategorias(serie),
        ValoresSerie(serie));

    private static C.LineChartSeries CrearSerieLinea(SerieGrafico serie) => new(
        new C.Index { Val = serie.Indice },
        new C.Order { Val = serie.Indice },
        TextoSerie(serie),
        new C.ChartShapeProperties(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = serie.ColorHex })) { Width = 31750, CapType = A.LineCapValues.Round }),
        new C.Marker(
            new C.Symbol { Val = C.MarkerStyleValues.Circle },
            new C.Size { Val = (ByteValue)(byte)7 },
            new C.ChartShapeProperties(Relleno(serie.ColorHex), new A.Outline(Relleno(Utilidades.PaletaExcel.FilaBase)) { Width = 9525 })),
        DatosCategorias(serie),
        ValoresSerie(serie),
        new C.Smooth { Val = false });

    private static C.SeriesText TextoSerie(SerieGrafico serie) => new(
        new C.StringReference(
            new C.Formula(serie.ReferenciaNombre),
            new C.StringCache(new C.PointCount { Val = 1U }, new C.StringPoint(new C.NumericValue(serie.Nombre)) { Index = 0U })));

    private static C.CategoryAxisData DatosCategorias(SerieGrafico serie)
    {
        var cache = new C.StringCache(new C.PointCount { Val = (uint)serie.Categorias.Count });
        for (int indice = 0; indice < serie.Categorias.Count; indice++)
        {
            cache.Append(new C.StringPoint(new C.NumericValue(serie.Categorias[indice])) { Index = (uint)indice });
        }

        return new C.CategoryAxisData(new C.StringReference(new C.Formula(serie.ReferenciaCategorias), cache));
    }

    private static C.Values ValoresSerie(SerieGrafico serie)
    {
        var cache = new C.NumberingCache(new C.FormatCode(Utilidades.PaletaExcel.FormatoMoneda), new C.PointCount { Val = (uint)serie.Valores.Count });
        for (int indice = 0; indice < serie.Valores.Count; indice++)
        {
            cache.Append(new C.NumericPoint(new C.NumericValue(Utilidades.ValorNumericoExcel(serie.Valores[indice]))) { Index = (uint)indice });
        }

        return new C.Values(new C.NumberReference(new C.Formula(serie.ReferenciaValores), cache));
    }

    private static C.DataLabels EtiquetasDeDatos() => new(
        new C.NumberingFormat { FormatCode = Utilidades.PaletaExcel.FormatoMoneda, SourceLinked = false },
        new C.ChartShapeProperties(new A.NoFill(), new A.Outline(new A.NoFill())),
        PropiedadesTexto(1000, bold: true, Utilidades.PaletaExcel.CabeceraPrincipal),
        new C.DataLabelPosition { Val = C.DataLabelPositionValues.OutsideEnd },
        new C.ShowLegendKey { Val = false },
        new C.ShowValue { Val = true },
        new C.ShowCategoryName { Val = false },
        new C.ShowSeriesName { Val = false },
        new C.ShowPercent { Val = false },
        new C.ShowBubbleSize { Val = false });

    private static C.CategoryAxis CrearEjeCategorias(uint id, uint ejeCruce, C.AxisPositionValues posicion) => new(
        new C.AxisId { Val = id },
        new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
        new C.Delete { Val = false },
        new C.AxisPosition { Val = posicion },
        new C.NumberingFormat { FormatCode = "General", SourceLinked = true },
        new C.MajorTickMark { Val = C.TickMarkValues.None },
        new C.MinorTickMark { Val = C.TickMarkValues.None },
        new C.TickLabelPosition { Val = C.TickLabelPositionValues.Low },
        new C.ChartShapeProperties(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = Utilidades.PaletaExcel.BordeCelda })) { Width = 9525 }),
        PropiedadesTexto(900, bold: false, "334155"),
        new C.CrossingAxis { Val = ejeCruce },
        new C.Crosses { Val = C.CrossesValues.AutoZero },
        new C.AutoLabeled { Val = true },
        new C.LabelAlignment { Val = C.LabelAlignmentValues.Center },
        new C.LabelOffset { Val = (UInt16Value)(ushort)100 },
        new C.NoMultiLevelLabels { Val = false });

    private static C.ValueAxis CrearEjeValores(uint id, uint ejeCruce, C.AxisPositionValues posicion) => new(
        new C.AxisId { Val = id },
        new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
        new C.Delete { Val = false },
        new C.AxisPosition { Val = posicion },
        new C.MajorGridlines(new C.ChartShapeProperties(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = Utilidades.PaletaExcel.FilaTotales })) { Width = 6350 })),
        new C.NumberingFormat { FormatCode = FormatoEjeEuros, SourceLinked = false },
        new C.MajorTickMark { Val = C.TickMarkValues.None },
        new C.MinorTickMark { Val = C.TickMarkValues.None },
        new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
        new C.ChartShapeProperties(new A.Outline(new A.NoFill())),
        PropiedadesTexto(900, bold: false, "334155"),
        new C.CrossingAxis { Val = ejeCruce },
        new C.Crosses { Val = C.CrossesValues.AutoZero },
        new C.CrossBetween { Val = C.CrossBetweenValues.Between });

    private static C.Title CrearTitulo(string texto) => new(
        new C.ChartText(new C.RichText(
            new A.BodyProperties(),
            new A.ListStyle(),
            new A.Paragraph(
                new A.ParagraphProperties(new A.DefaultRunProperties(Relleno(Utilidades.PaletaExcel.CabeceraPrincipal)) { FontSize = 1400, Bold = true }),
                new A.Run(
                    new A.RunProperties(Relleno(Utilidades.PaletaExcel.CabeceraPrincipal)) { Language = "es-ES", FontSize = 1400, Bold = true },
                    new A.Text(texto))))),
        new C.Overlay { Val = false });

    private static C.TextProperties PropiedadesTexto(int tamanoCentesimas, bool bold, string colorHex) => new(
        new A.BodyProperties(),
        new A.ListStyle(),
        new A.Paragraph(
            new A.ParagraphProperties(new A.DefaultRunProperties(Relleno(colorHex)) { FontSize = tamanoCentesimas, Bold = bold }),
            new A.EndParagraphRunProperties { Language = "es-ES" }));

    private static A.SolidFill Relleno(string colorHex) => new(new A.RgbColorModelHex { Val = colorHex });

    private static Xdr.TwoCellAnchor CrearAnclaje(Anclaje anclaje, string idRelacion, uint idObjeto, string nombre) => new(
        new Xdr.FromMarker(
            new Xdr.ColumnId(anclaje.ColumnaDesde.ToString(CultureInfo.InvariantCulture)),
            new Xdr.ColumnOffset("0"),
            new Xdr.RowId(anclaje.FilaDesde.ToString(CultureInfo.InvariantCulture)),
            new Xdr.RowOffset("0")),
        new Xdr.ToMarker(
            new Xdr.ColumnId(anclaje.ColumnaHasta.ToString(CultureInfo.InvariantCulture)),
            new Xdr.ColumnOffset("0"),
            new Xdr.RowId(anclaje.FilaHasta.ToString(CultureInfo.InvariantCulture)),
            new Xdr.RowOffset("0")),
        new Xdr.GraphicFrame(
            new Xdr.NonVisualGraphicFrameProperties(
                new Xdr.NonVisualDrawingProperties { Id = idObjeto, Name = nombre },
                new Xdr.NonVisualGraphicFrameDrawingProperties()),
            new Xdr.Transform(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = 0L, Cy = 0L }),
            new A.Graphic(new A.GraphicData(new C.ChartReference { Id = idRelacion }) { Uri = UriGrafico }))
        { Macro = string.Empty },
        new Xdr.ClientData())
    { EditAs = Xdr.EditAsValues.OneCell };

    // =====================================================================================================
    // HOJA DE ESTILOS CONTABLE EJECUTIVA
    // =====================================================================================================

    private static Stylesheet CrearHojaDeEstilos()
    {
        const uint formatoMoneda = 164U;
        const uint formatoFecha = 165U;
        const string colorTexto = "1E293B";
        const string colorSubtitulo = "64748B";
        const string colorDobleBorde = "1E293B";

        var formatos = new NumberingFormats(
            new NumberingFormat { NumberFormatId = formatoMoneda, FormatCode = Utilidades.PaletaExcel.FormatoMoneda },
            new NumberingFormat { NumberFormatId = formatoFecha, FormatCode = Utilidades.PaletaExcel.FormatoFecha })
        { Count = 2U };

        // 0 normal · 1 cabecera blanca negrita · 2 título · 3 subtítulo/aviso · 4 negrita · 5 estado cerrado
        var fuentes = new Fonts(
            CrearFuente(11, colorTexto, bold: false, italic: false),
            CrearFuente(11, Utilidades.PaletaExcel.TextoCabecera, bold: true, italic: false),
            CrearFuente(16, Utilidades.PaletaExcel.CabeceraPrincipal, bold: true, italic: false),
            CrearFuente(10, colorSubtitulo, bold: false, italic: true),
            CrearFuente(11, colorTexto, bold: true, italic: false),
            CrearFuente(11, Utilidades.PaletaExcel.Cerrado, bold: true, italic: false))
        { Count = 6U };

        // 0 none · 1 gray125 (obligatorios) · 2 azul marino · 3 verde bosque · 4 granate · 5 alterna · 6 base · 7 totales
        var rellenos = new Fills(
            new Fill(new PatternFill { PatternType = PatternValues.None }),
            new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
            CrearRelleno(Utilidades.PaletaExcel.CabeceraPrincipal),
            CrearRelleno(Utilidades.PaletaExcel.CabeceraIngresos),
            CrearRelleno(Utilidades.PaletaExcel.CabeceraGastos),
            CrearRelleno(Utilidades.PaletaExcel.FilaAlterna),
            CrearRelleno(Utilidades.PaletaExcel.FilaBase),
            CrearRelleno(Utilidades.PaletaExcel.FilaTotales))
        { Count = 8U };

        // 0 sin borde · 1 fino gris en todo el contorno · 2 fino + doble borde contable inferior
        var bordes = new Borders(
            new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder()),
            CrearBorde(BorderStyleValues.Thin, Utilidades.PaletaExcel.BordeCelda),
            CrearBorde(BorderStyleValues.Double, colorDobleBorde))
        { Count = 3U };

        var formatosCelda = new CellFormats(
            Xf(0, 0, 0, 0),                                                                 // Predeterminado
            Xf(0, 2, 0, 0, HorizontalAlignmentValues.Left),                                 // Titulo
            Xf(0, 3, 0, 0, HorizontalAlignmentValues.Left),                                 // Subtitulo
            Xf(0, 1, 2, 1, HorizontalAlignmentValues.Center, ajustarTexto: true),          // CabeceraPrincipal
            Xf(0, 1, 3, 1, HorizontalAlignmentValues.Center, ajustarTexto: true),          // CabeceraIngresos
            Xf(0, 1, 4, 1, HorizontalAlignmentValues.Center, ajustarTexto: true),          // CabeceraGastos
            Xf(0, 0, 6, 1, HorizontalAlignmentValues.Left),                                 // TextoPar
            Xf(0, 0, 5, 1, HorizontalAlignmentValues.Left),                                 // TextoImpar
            Xf(formatoMoneda, 0, 6, 1, HorizontalAlignmentValues.Right),                    // MonedaPar
            Xf(formatoMoneda, 0, 5, 1, HorizontalAlignmentValues.Right),                    // MonedaImpar
            Xf(formatoFecha, 0, 6, 1, HorizontalAlignmentValues.Center),                    // FechaPar
            Xf(formatoFecha, 0, 5, 1, HorizontalAlignmentValues.Center),                    // FechaImpar
            Xf(0, 4, 7, 2, HorizontalAlignmentValues.Left),                                 // TotalTexto
            Xf(formatoMoneda, 4, 7, 2, HorizontalAlignmentValues.Right),                    // TotalMoneda
            Xf(0, 5, 6, 1, HorizontalAlignmentValues.Center),                               // CerradoPar
            Xf(0, 5, 5, 1, HorizontalAlignmentValues.Center),                               // CerradoImpar
            Xf(0, 0, 6, 1, HorizontalAlignmentValues.Center),                               // AbiertoPar
            Xf(0, 0, 5, 1, HorizontalAlignmentValues.Center),                               // AbiertoImpar
            Xf(0, 4, 5, 1, HorizontalAlignmentValues.Left),                                 // EtiquetaResumen
            Xf(0, 3, 6, 1, HorizontalAlignmentValues.Center))                               // AvisoVacio
        { Count = 20U };

        return new Stylesheet(
            formatos,
            fuentes,
            rellenos,
            bordes,
            new CellStyleFormats(new CellFormat { NumberFormatId = 0U, FontId = 0U, FillId = 0U, BorderId = 0U }) { Count = 1U },
            formatosCelda,
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0U, BuiltinId = 0U }) { Count = 1U });
    }

    private static Font CrearFuente(int tamano, string colorHex, bool bold, bool italic)
    {
        var fuente = new Font();
        if (bold)
        {
            fuente.Append(new Bold());
        }

        if (italic)
        {
            fuente.Append(new Italic());
        }

        fuente.Append(new FontSize { Val = tamano });
        fuente.Append(new Color { Rgb = Argb(colorHex) });
        fuente.Append(new FontName { Val = "Calibri" });
        fuente.Append(new FontFamilyNumbering { Val = 2 });
        return fuente;
    }

    private static Fill CrearRelleno(string colorHex) => new(
        new PatternFill(new ForegroundColor { Rgb = Argb(colorHex) }, new BackgroundColor { Indexed = 64U }) { PatternType = PatternValues.Solid });

    private static Border CrearBorde(BorderStyleValues estiloInferior, string colorInferior)
    {
        string gris = Argb(Utilidades.PaletaExcel.BordeCelda);
        return new Border(
            new LeftBorder(new Color { Rgb = gris }) { Style = BorderStyleValues.Thin },
            new RightBorder(new Color { Rgb = gris }) { Style = BorderStyleValues.Thin },
            new TopBorder(new Color { Rgb = gris }) { Style = BorderStyleValues.Thin },
            new BottomBorder(new Color { Rgb = Argb(colorInferior) }) { Style = estiloInferior },
            new DiagonalBorder());
    }

    private static CellFormat Xf(uint formatoNumero, uint fuente, uint relleno, uint borde, HorizontalAlignmentValues? alineacion = null, bool ajustarTexto = false)
    {
        var formato = new CellFormat
        {
            NumberFormatId = formatoNumero,
            FontId = fuente,
            FillId = relleno,
            BorderId = borde,
            FormatId = 0U,
            ApplyNumberFormat = formatoNumero != 0U,
            ApplyFont = fuente != 0U,
            ApplyFill = relleno != 0U,
            ApplyBorder = borde != 0U,
        };

        if (alineacion.HasValue)
        {
            formato.ApplyAlignment = true;
            formato.Append(new Alignment { Horizontal = alineacion.Value, Vertical = VerticalAlignmentValues.Center, WrapText = ajustarTexto });
        }

        return formato;
    }

    // =====================================================================================================
    // AUXILIARES
    // =====================================================================================================

    private static Estilo Moneda(bool par) => par ? Estilo.MonedaPar : Estilo.MonedaImpar;

    private static Estilo EstiloEstado(bool cerrado, bool par) => cerrado
        ? (par ? Estilo.CerradoPar : Estilo.CerradoImpar)
        : (par ? Estilo.AbiertoPar : Estilo.AbiertoImpar);

    private static string TextoEstado(bool cerrado) => cerrado ? "Cerrado" : "Abierto";

    private static string Argb(string hexRgb) => "FF" + hexRgb;

    private static string ReferenciaHoja(string nombreHoja) => "'" + nombreHoja.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Celda(string hoja, int columna, uint fila) =>
        $"{ReferenciaHoja(hoja)}!${HojaEnConstruccion.LetraColumna(columna)}${fila}";

    private static string RangoAbsoluto(string hoja, int columna, uint filaDesde, uint filaHasta)
    {
        string letra = HojaEnConstruccion.LetraColumna(columna);
        return $"{ReferenciaHoja(hoja)}!${letra}${filaDesde}:${letra}${filaHasta}";
    }

    private static void BorrarSiExiste(string ruta)
    {
        if (File.Exists(ruta))
        {
            File.Delete(ruta);
        }
    }

    private sealed record SerieGrafico(
        uint Indice,
        string ReferenciaNombre,
        string Nombre,
        string ReferenciaCategorias,
        IReadOnlyList<string> Categorias,
        string ReferenciaValores,
        IReadOnlyList<decimal> Valores,
        string ColorHex);

    /// <summary>Posición de un gráfico en celdas (índices 0-based, extremo final exclusivo).</summary>
    private sealed record Anclaje(int ColumnaDesde, uint FilaDesde, int ColumnaHasta, uint FilaHasta);

    private sealed record GraficoAnclado(C.ChartSpace Grafico, Anclaje Anclaje, string Nombre);

    private sealed record TablaEscrita(int ColumnaInicio, uint PrimeraFila, uint UltimaFila, uint FilaTotal)
    {
        public string CeldaTotal => $"{HojaEnConstruccion.LetraColumna(ColumnaInicio + ColumnaImporteRelativa)}{FilaTotal}";
    }

    /// <summary>
    /// Acumula las celdas de una hoja en cualquier orden y las emite ordenadas como exige Open XML.
    /// Mide el texto visible de cada columna para autoajustar anchos con margen y evitar el error "###".
    /// </summary>
    private sealed class HojaEnConstruccion
    {
        private readonly SortedDictionary<uint, SortedDictionary<int, Cell>> _filas = new();
        private readonly Dictionary<int, int> _anchos = new();
        private readonly List<string> _combinadas = new();

        public HojaEnConstruccion(string nombre)
        {
            Nombre = nombre;
        }

        public string Nombre { get; }

        public static string LetraColumna(int columna)
        {
            var letras = new StringBuilder();
            for (int resto = columna + 1; resto > 0; resto = (resto - 1) / 26)
            {
                letras.Insert(0, (char)('A' + ((resto - 1) % 26)));
            }

            return letras.ToString();
        }

        public void Texto(int columna, uint fila, string texto, Estilo estilo, bool medirAncho = true)
        {
            string limpio = LimpiarTextoXml(texto);
            Cell celda = NuevaCelda(columna, fila, estilo);
            celda.DataType = CellValues.InlineString;
            celda.InlineString = new InlineString(new Text(limpio) { Space = SpaceProcessingModeValues.Preserve });
            if (medirAncho)
            {
                Medir(columna, limpio.Length);
            }
        }

        public void Importe(int columna, uint fila, decimal valor, Estilo estilo)
        {
            Cell celda = NuevaCelda(columna, fila, estilo);
            celda.CellValue = new CellValue(Utilidades.ValorNumericoExcel(valor));
            Medir(columna, Utilidades.FormatearEuros(valor).Length);
        }

        public void FormulaImporte(int columna, uint fila, string formula, decimal valorCalculado, Estilo estilo)
        {
            Cell celda = NuevaCelda(columna, fila, estilo);
            celda.CellFormula = new CellFormula(formula);
            celda.CellValue = new CellValue(Utilidades.ValorNumericoExcel(valorCalculado));
            Medir(columna, Utilidades.FormatearEuros(valorCalculado).Length);
        }

        public void Fecha(int columna, uint fila, DateOnly fecha, Estilo estilo)
        {
            // Número de serie de Excel (días desde 30/12/1899), entero y sin pasar por coma flotante.
            int serie = fecha.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
            Cell celda = NuevaCelda(columna, fila, estilo);
            celda.CellValue = new CellValue(serie);
            Medir(columna, Utilidades.FormatoFechaVisual.Length);
        }

        public void Vacia(int columna, uint fila, Estilo estilo)
        {
            if (!(_filas.TryGetValue(fila, out SortedDictionary<int, Cell>? celdas) && celdas.ContainsKey(columna)))
            {
                NuevaCelda(columna, fila, estilo);
            }
        }

        /// <summary>Combina un rango y aplica el estilo a todas sus celdas para que los bordes se dibujen completos.</summary>
        public void Combinar(int columnaDesde, uint filaDesde, int columnaHasta, uint filaHasta, Estilo estilo)
        {
            for (uint fila = filaDesde; fila <= filaHasta; fila++)
            {
                for (int columna = columnaDesde; columna <= columnaHasta; columna++)
                {
                    Vacia(columna, fila, estilo);
                }
            }

            _combinadas.Add($"{LetraColumna(columnaDesde)}{filaDesde}:{LetraColumna(columnaHasta)}{filaHasta}");
        }

        public Columns ConstruirColumnas()
        {
            var columnas = new Columns();
            int ultimaColumna = _filas.Values.SelectMany(f => f.Keys).DefaultIfEmpty(0).Max();
            for (int columna = 0; columna <= ultimaColumna; columna++)
            {
                int ancho = _anchos.TryGetValue(columna, out int medido)
                    ? Math.Clamp(medido + MargenAnchoColumna, AnchoMinimoColumna, AnchoMaximoColumna)
                    : AnchoMinimoColumna;
                columnas.Append(new Column { Min = (uint)columna + 1, Max = (uint)columna + 1, Width = ancho, CustomWidth = true });
            }

            return columnas;
        }

        public SheetData ConstruirDatos()
        {
            var datos = new SheetData();
            foreach ((uint indiceFila, SortedDictionary<int, Cell> celdas) in _filas)
            {
                var fila = new Row { RowIndex = indiceFila };
                if (indiceFila == FilaTitulo)
                {
                    fila.Height = 28;
                    fila.CustomHeight = true;
                }

                fila.Append(celdas.Values);
                datos.Append(fila);
            }

            return datos;
        }

        public MergeCells? ConstruirCeldasCombinadas()
        {
            if (_combinadas.Count == 0)
            {
                return null;
            }

            var combinadas = new MergeCells { Count = (uint)_combinadas.Count };
            combinadas.Append(_combinadas.Select(rango => new MergeCell { Reference = rango }));
            return combinadas;
        }

        private static string LimpiarTextoXml(string texto) =>
            string.Concat(texto.Where(c => c is '\t' or '\n' or '\r' || !char.IsControl(c)));

        private Cell NuevaCelda(int columna, uint fila, Estilo estilo)
        {
            if (!_filas.TryGetValue(fila, out SortedDictionary<int, Cell>? celdas))
            {
                celdas = new SortedDictionary<int, Cell>();
                _filas[fila] = celdas;
            }

            var celda = new Cell { CellReference = $"{LetraColumna(columna)}{fila}", StyleIndex = (uint)estilo };
            celdas[columna] = celda;
            return celda;
        }

        private void Medir(int columna, int longitud)
        {
            _anchos[columna] = Math.Max(_anchos.GetValueOrDefault(columna), longitud);
        }
    }
}
