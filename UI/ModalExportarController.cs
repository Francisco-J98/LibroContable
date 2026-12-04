using Godot;
using LibroContable.Models;
using LibroContable.Services;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>
/// Modal "Cerrar Contabilidad / Exportar Excel": cierre o reapertura del mes y del ejercicio, y exportación
/// del libro del año seleccionado o del histórico completo. La exportación corre en segundo plano.
/// </summary>
public partial class ModalExportarController : ModalBase
{
    private const string PermisoTodosLosArchivos = "android.permission.MANAGE_EXTERNAL_STORAGE";

    private Label _subtitulo = null!;
    private Label _estadoMes = null!;
    private Label _estadoAnio = null!;
    private Button _botonAlternarMes = null!;
    private Button _botonAlternarAnio = null!;
    private Button _botonExportarAnio = null!;
    private Button _botonExportarHistorico = null!;
    private Label _descripcionAnio = null!;
    private Label _resultado = null!;
    private Button _botonAbrirCarpeta = null!;
    private Button _botonPermisoAndroid = null!;
    private ContabilidadService? _contabilidad;
    private ExcelExportService? _exportacion;
    private PeriodoContable _periodo;
    private string _ultimaRuta = string.Empty;
    private bool _exportando;

    /// <summary>Se emite al cerrar o reabrir un mes o un año (la vista principal debe refrescarse).</summary>
    public event Action? PeriodosCambiados;

    public override void _Ready()
    {
        base._Ready();
        _subtitulo = GetNode<Label>("%Subtitulo");
        _estadoMes = GetNode<Label>("%EstadoMes");
        _estadoAnio = GetNode<Label>("%EstadoAnio");
        _botonAlternarMes = GetNode<Button>("%BotonAlternarMes");
        _botonAlternarAnio = GetNode<Button>("%BotonAlternarAnio");
        _botonExportarAnio = GetNode<Button>("%BotonExportarAnio");
        _botonExportarHistorico = GetNode<Button>("%BotonExportarHistorico");
        _descripcionAnio = GetNode<Label>("%DescripcionAnio");
        _resultado = GetNode<Label>("%Resultado");
        _botonAbrirCarpeta = GetNode<Button>("%BotonAbrirCarpeta");
        _botonPermisoAndroid = GetNode<Button>("%BotonPermisoAndroid");
        Button botonCerrar = GetNode<Button>("%BotonCerrar");

        Utilidades.AplicarEstiloTexto(GetNode<Label>("%Titulo"), Utilidades.Paleta.TextoPrincipal, Utilidades.Metricas.FuenteTituloSeccion);
        Utilidades.AplicarEstiloEtiquetaSeccion(_subtitulo);
        Utilidades.AplicarEstiloEtiquetaSeccion(GetNode<Label>("%EncabezadoPeriodo"));
        Utilidades.AplicarEstiloEtiquetaSeccion(GetNode<Label>("%EncabezadoExportar"));
        Utilidades.AplicarEstiloEtiquetaSeccion(_descripcionAnio);
        Utilidades.AplicarEstiloEtiquetaSeccion(GetNode<Label>("%DescripcionHistorico"));
        Utilidades.AplicarEstiloBotonSecundario(_botonAlternarMes);
        Utilidades.AplicarEstiloBotonSecundario(_botonAlternarAnio);
        Utilidades.AplicarEstiloBoton(_botonExportarAnio, Utilidades.Paleta.Primario);
        Utilidades.AplicarEstiloBoton(_botonExportarHistorico, Utilidades.Paleta.Primario);
        Utilidades.AplicarEstiloBotonSecundario(_botonAbrirCarpeta);
        Utilidades.AplicarEstiloBotonSecundario(_botonPermisoAndroid);
        Utilidades.AplicarEstiloBotonSecundario(botonCerrar);
        _resultado.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        _botonAlternarMes.Pressed += AlternarMes;
        _botonAlternarAnio.Pressed += AlternarAnio;
        _botonExportarAnio.Pressed += () => Exportar(ModoExportacion.AnioSeleccionado);
        _botonExportarHistorico.Pressed += () => Exportar(ModoExportacion.HistoricoCompleto);
        _botonAbrirCarpeta.Pressed += () => OS.ShellShowInFileManager(_ultimaRuta);
        _botonPermisoAndroid.Pressed += () => OS.RequestPermission(PermisoTodosLosArchivos);
        botonCerrar.Pressed += CerrarModal;
    }

    public void Configurar(ContabilidadService contabilidad, ExcelExportService exportacion)
    {
        _contabilidad = contabilidad;
        _exportacion = exportacion;
    }

    public void Abrir(PeriodoContable periodo)
    {
        _periodo = periodo;
        _resultado.Visible = false;
        _botonAbrirCarpeta.Visible = false;
        _botonPermisoAndroid.Visible = false;
        ActualizarEstado();
        Mostrar();
    }

    private ContabilidadService Contabilidad =>
        _contabilidad ?? throw new InvalidOperationException("ModalExportar no está configurado: llama a Configurar().");

    private ExcelExportService Exportacion =>
        _exportacion ?? throw new InvalidOperationException("ModalExportar no está configurado: llama a Configurar().");

    private void ActualizarEstado()
    {
        string etiquetaMes = Utilidades.EtiquetaPeriodo(_periodo);
        int anio = _periodo.Anio;
        bool mesCerrado = Contabilidad.EstaPeriodoCerrado(_periodo);
        bool anioCerrado = Contabilidad.EstaAnioCerrado(anio);

        _subtitulo.Text = $"Período seleccionado: {etiquetaMes}";
        PintarEstado(_estadoMes, $"{etiquetaMes}: {(mesCerrado ? "CERRADO" : "abierto")}", mesCerrado);
        PintarEstado(_estadoAnio, $"Ejercicio {anio}: {(anioCerrado ? "CERRADO" : "con meses abiertos")}", anioCerrado);
        _botonAlternarMes.Text = mesCerrado ? $"Reabrir {etiquetaMes}" : $"Cerrar {etiquetaMes}";
        _botonAlternarAnio.Text = anioCerrado ? $"Reabrir año {anio}" : $"Cerrar año {anio} completo";

        _botonExportarAnio.Text = $"Exportar Libro del Año {anio}";
        _descripcionAnio.Text = $"{Utilidades.NombreArchivoExportacion(ModoExportacion.AnioSeleccionado, anio)} · Resumen anual con el saldo arrastrado de {anio - 1} y una pestaña por mes.";
    }

    private static void PintarEstado(Label etiqueta, string texto, bool cerrado)
    {
        etiqueta.Text = texto;
        Utilidades.AplicarEstiloTexto(etiqueta, cerrado ? Utilidades.Paleta.Cerrado : Utilidades.Paleta.Ingreso, Utilidades.Metricas.FuenteBase);
    }

    private void AlternarMes() => CambiarPeriodos(() =>
    {
        if (Contabilidad.EstaPeriodoCerrado(_periodo))
        {
            Contabilidad.ReabrirPeriodo(_periodo);
        }
        else
        {
            Contabilidad.CerrarPeriodo(_periodo);
        }
    });

    private void AlternarAnio() => CambiarPeriodos(() =>
    {
        if (Contabilidad.EstaAnioCerrado(_periodo.Anio))
        {
            Contabilidad.ReabrirAnio(_periodo.Anio);
        }
        else
        {
            Contabilidad.CerrarAnio(_periodo.Anio);
        }
    });

    private void CambiarPeriodos(Action operacion)
    {
        try
        {
            operacion();
            ActualizarEstado();
            PeriodosCambiados?.Invoke();
        }
        catch (OperacionContableException ex)
        {
            MostrarResultado(ex.Message, Utilidades.Paleta.Gasto);
        }
    }

    private async void Exportar(ModoExportacion modo)
    {
        if (_exportando)
        {
            return;
        }

        BloquearAcciones(true);
        MostrarResultado("Generando el libro Excel…", Utilidades.Paleta.TextoSecundario);
        try
        {
            _ultimaRuta = await Exportacion.ExportarAsync(modo, _periodo.Anio);
            MostrarResultado($"Archivo generado:\n{_ultimaRuta}", Utilidades.Paleta.Ingreso);
            _botonAbrirCarpeta.Visible = !Utilidades.EsAndroid;
            MostrarAvisoCarpetaInternaAndroid();
        }
        catch (OperacionContableException ex)
        {
            MostrarResultado(ex.Message, Utilidades.Paleta.Gasto);
        }
        catch (IOException ex)
        {
            MostrarResultado($"No se pudo escribir el archivo: {ex.Message}", Utilidades.Paleta.Gasto);
        }
        finally
        {
            BloquearAcciones(false);
        }
    }

    /// <summary>
    /// En Android sin "Acceso a todos los archivos" el libro se guarda en la carpeta privada de la app.
    /// Se ofrece conceder el permiso para que las siguientes exportaciones vayan a Documentos/LibroContable.
    /// </summary>
    private void MostrarAvisoCarpetaInternaAndroid()
    {
        bool enCarpetaInterna = _ultimaRuta.StartsWith(OS.GetUserDataDir(), StringComparison.Ordinal);
        if (!Utilidades.EsAndroid || !enCarpetaInterna)
        {
            return;
        }

        _resultado.Text += "\n\nSe guardó en la carpeta interna de la app. Concede «Acceso a todos los archivos» para exportar a Documentos/LibroContable.";
        _botonPermisoAndroid.Visible = true;
    }

    private void MostrarResultado(string texto, Color color)
    {
        _resultado.Text = texto;
        Utilidades.AplicarEstiloTexto(_resultado, color, Utilidades.Metricas.FuenteBase);
        _resultado.Visible = true;
    }

    private void BloquearAcciones(bool bloquear)
    {
        _exportando = bloquear;
        _botonExportarAnio.Disabled = bloquear;
        _botonExportarHistorico.Disabled = bloquear;
        _botonAlternarMes.Disabled = bloquear;
        _botonAlternarAnio.Disabled = bloquear;
    }
}
