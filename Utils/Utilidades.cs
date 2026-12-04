using System.Globalization;
using System.Text;
using Godot;
using LibroContable.Models;

namespace LibroContable.Utils;

/// <summary>
/// Punto único de toda la lógica transversal: paleta y estilos de la UI, formato y parseo de euros,
/// céntimos, fechas y períodos contables, validación de formularios, normalización de texto y rutas PC/Android.
/// </summary>
public static class Utilidades
{
    // =====================================================================================================
    // 1. PALETA CROMÁTICA Y MÉTRICAS DE LA INTERFAZ
    // =====================================================================================================

    /// <summary>Paleta ejecutiva de modo oscuro para la interfaz Godot.</summary>
    public static class Paleta
    {
        public static readonly Color FondoPrincipal = Color.FromHtml("#0F172A");
        public static readonly Color Panel = Color.FromHtml("#1E293B");
        public static readonly Color Borde = Color.FromHtml("#334155");
        public static readonly Color FilaPar = Color.FromHtml("#1E293B");
        public static readonly Color FilaImpar = Color.FromHtml("#263348");
        public static readonly Color FilaHover = Color.FromHtml("#334155");
        public static readonly Color Ingreso = Color.FromHtml("#10B981");
        public static readonly Color Gasto = Color.FromHtml("#EF4444");
        public static readonly Color Primario = Color.FromHtml("#3B82F6");
        public static readonly Color Cerrado = Color.FromHtml("#F59E0B");
        public static readonly Color TextoPrincipal = Color.FromHtml("#F1F5F9");
        public static readonly Color TextoSecundario = Color.FromHtml("#94A3B8");
        public static readonly Color TextoDeshabilitado = Color.FromHtml("#64748B");
        public static readonly Color TextoSobreColor = Color.FromHtml("#FFFFFF");
        public static readonly Color FondoInput = Color.FromHtml("#0F172A");
        public static readonly Color Seleccion = Color.FromHtml("#3B82F680");
        public static readonly Color VeloModal = Color.FromHtml("#020617B3");
        public static readonly Color Sombra = Color.FromHtml("#00000066");
        public static readonly Color AtenuadoInactivo = Color.FromHtml("#FFFFFF8C");
    }

    /// <summary>Paleta del libro Excel (hex RGB sin '#', formato que esperan NPOI/OpenXML).</summary>
    public static class PaletaExcel
    {
        public const string CabeceraPrincipal = "1E3A8A";
        public const string CabeceraIngresos = "065F46";
        public const string CabeceraGastos = "991B1B";
        public const string TextoCabecera = "FFFFFF";
        public const string FilaAlterna = "F8FAFC";
        public const string FilaBase = "FFFFFF";
        public const string BordeCelda = "CBD5E1";
        public const string FilaTotales = "E2E8F0";
        public const string SerieIngresos = "10B981";
        public const string SerieGastos = "EF4444";
        public const string SerieSaldo = "3B82F6";
        public const string Cerrado = "F59E0B";
        public const string FormatoMoneda = "#,##0.00 \"€\"";
        public const string FormatoFecha = "dd/mm/yyyy";
    }

    /// <summary>Métricas de diseño (píxeles lógicos). Todo control interactivo respeta el mínimo táctil de 48 px.</summary>
    public static class Metricas
    {
        public const int TamanoTactilMinimo = 48;
        public const int RadioEsquinas = 8;
        public const int GrosorBorde = 1;
        public const int GrosorAcentoKpi = 3;
        public const int MargenInterno = 12;
        public const int MargenTarjeta = 16;
        public const int Separacion = 12;
        public const int FuenteBase = 16;
        public const int FuenteAsiento = 17;
        public const int FuenteSecundaria = 14;
        public const int FuenteTituloSeccion = 20;
        public const int FuenteKpi = 26;
        public const int FuenteTituloKpi = 14;
        public const int FuenteTituloApp = 24;
        public const int AnchoColumnaImporte = 140;
        public const int AnchoColumnaFecha = 104;
        public const int AnchoColumnaAcciones = 176;
        public const int AltoFila = 56;
        public const int AnchoModal = 620;

        /// <summary>Por debajo de este ancho, o en vertical, la UI pasa a disposición compacta (KPI 2x2 y libros apilados).</summary>
        public const int AnchoCompacto = 1100;
    }

    /// <summary>Estado visual de un botón para la fábrica de estilos.</summary>
    public enum EstadoBoton
    {
        Normal,
        Hover,
        Pulsado,
        Deshabilitado,
        Foco,
    }

    // =====================================================================================================
    // 2. FÁBRICA DE StyleBoxFlat Y TEMA GLOBAL
    // =====================================================================================================

    /// <summary>Estilo base: fondo, borde de 1 px, esquinas de 8 px y márgenes internos.</summary>
    public static StyleBoxFlat CrearEstiloBase(Color fondo, Color borde, int grosorBorde = Metricas.GrosorBorde, int radio = Metricas.RadioEsquinas, int margen = Metricas.MargenInterno)
    {
        var estilo = new StyleBoxFlat
        {
            BgColor = fondo,
            BorderColor = borde,
            AntiAliasing = true,
        };
        estilo.SetBorderWidthAll(grosorBorde);
        estilo.SetCornerRadiusAll(radio);
        estilo.SetContentMarginAll(margen);
        return estilo;
    }

    /// <summary>Panel/tarjeta estándar (#1E293B con borde #334155).</summary>
    public static StyleBoxFlat CrearEstiloPanel() => CrearEstiloBase(Paleta.Panel, Paleta.Borde, margen: Metricas.MargenTarjeta);

    /// <summary>Fondo de la ventana principal, sin borde ni esquinas.</summary>
    public static StyleBoxFlat CrearEstiloFondoPrincipal() => CrearEstiloBase(Paleta.FondoPrincipal, Paleta.FondoPrincipal, grosorBorde: 0, radio: 0, margen: Metricas.MargenTarjeta);

    /// <summary>Tarjeta KPI con franja superior de acento semántico.</summary>
    public static StyleBoxFlat CrearEstiloTarjetaKpi(Color acento)
    {
        // StyleBoxFlat admite un único color de borde: la tarjeta usa solo la franja superior en el color
        // del acento, sobre el fondo de panel estándar y con sombra suave para separarla del fondo.
        StyleBoxFlat estilo = CrearEstiloPanel();
        estilo.BorderColor = acento;
        estilo.BorderWidthTop = Metricas.GrosorAcentoKpi;
        estilo.BorderWidthLeft = 0;
        estilo.BorderWidthRight = 0;
        estilo.BorderWidthBottom = 0;
        estilo.ShadowColor = Paleta.Sombra;
        estilo.ShadowSize = 4;
        estilo.ShadowOffset = new Vector2(0, 2);
        return estilo;
    }

    /// <summary>Fila de tabla con efecto cebra contable y hover suave.</summary>
    public static StyleBoxFlat CrearEstiloFila(int indiceFila, bool resaltada)
    {
        Color fondo = resaltada ? Paleta.FilaHover : (indiceFila % 2 == 0 ? Paleta.FilaPar : Paleta.FilaImpar);
        StyleBoxFlat estilo = CrearEstiloBase(fondo, fondo, grosorBorde: 0, radio: 4, margen: Metricas.MargenInterno);
        estilo.ContentMarginTop = 6;
        estilo.ContentMarginBottom = 6;
        return estilo;
    }

    /// <summary>Cabecera de un libro (INGRESOS / GASTOS) con color semántico.</summary>
    public static StyleBoxFlat CrearEstiloCabeceraLibro(Color colorSemantico)
    {
        StyleBoxFlat estilo = CrearEstiloBase(colorSemantico.Darkened(0.55f), colorSemantico, margen: Metricas.MargenInterno);
        estilo.BorderWidthLeft = 0;
        estilo.BorderWidthRight = 0;
        estilo.BorderWidthTop = 0;
        estilo.BorderWidthBottom = 2;
        estilo.CornerRadiusBottomLeft = 0;
        estilo.CornerRadiusBottomRight = 0;
        return estilo;
    }

    /// <summary>Insignia ámbar para períodos cerrados/auditados.</summary>
    public static StyleBoxFlat CrearEstiloInsigniaCerrado()
    {
        StyleBoxFlat estilo = CrearEstiloBase(Paleta.Cerrado.Darkened(0.6f), Paleta.Cerrado, radio: 12, margen: 8);
        estilo.ContentMarginTop = 4;
        estilo.ContentMarginBottom = 4;
        return estilo;
    }

    /// <summary>Velo semitransparente detrás de los modales.</summary>
    public static StyleBoxFlat CrearEstiloVeloModal() => CrearEstiloBase(Paleta.VeloModal, Paleta.VeloModal, grosorBorde: 0, radio: 0, margen: 0);

    /// <summary>Ventana modal: panel elevado con sombra.</summary>
    public static StyleBoxFlat CrearEstiloModal()
    {
        StyleBoxFlat estilo = CrearEstiloBase(Paleta.Panel, Paleta.Borde, radio: 12, margen: 24);
        estilo.ShadowColor = Paleta.Sombra;
        estilo.ShadowSize = 16;
        estilo.ShadowOffset = new Vector2(0, 6);
        return estilo;
    }

    /// <summary>Estilo de botón relleno para cada estado interactivo.</summary>
    public static StyleBoxFlat CrearEstiloBoton(Color colorBase, EstadoBoton estado)
    {
        Color fondo = estado switch
        {
            EstadoBoton.Hover => colorBase.Lightened(0.12f),
            EstadoBoton.Pulsado => colorBase.Darkened(0.18f),
            EstadoBoton.Deshabilitado => Paleta.Borde,
            _ => colorBase,
        };
        Color borde = estado == EstadoBoton.Foco ? Paleta.TextoPrincipal : fondo;
        StyleBoxFlat estilo = CrearEstiloBase(fondo, borde, grosorBorde: estado == EstadoBoton.Foco ? 2 : Metricas.GrosorBorde, margen: 16);
        estilo.ContentMarginTop = 10;
        estilo.ContentMarginBottom = 10;
        if (estado == EstadoBoton.Foco)
        {
            estilo.DrawCenter = false;
        }

        return estilo;
    }

    /// <summary>Estilo de botón secundario (contorno) para acciones no principales.</summary>
    public static StyleBoxFlat CrearEstiloBotonSecundario(EstadoBoton estado)
    {
        Color fondo = estado switch
        {
            EstadoBoton.Hover => Paleta.FilaHover,
            EstadoBoton.Pulsado => Paleta.FondoPrincipal,
            _ => Paleta.Panel,
        };
        Color borde = estado == EstadoBoton.Foco ? Paleta.Primario : Paleta.Borde;
        StyleBoxFlat estilo = CrearEstiloBase(fondo, borde, margen: 16);
        estilo.ContentMarginTop = 10;
        estilo.ContentMarginBottom = 10;
        if (estado == EstadoBoton.Foco)
        {
            estilo.DrawCenter = false;
            estilo.SetBorderWidthAll(2);
        }

        return estilo;
    }

    /// <summary>Estilo de campo de texto (normal o con foco).</summary>
    public static StyleBoxFlat CrearEstiloInput(bool conFoco)
    {
        StyleBoxFlat estilo = CrearEstiloBase(Paleta.FondoInput, conFoco ? Paleta.Primario : Paleta.Borde, grosorBorde: conFoco ? 2 : Metricas.GrosorBorde, radio: 6, margen: Metricas.MargenInterno);
        estilo.ContentMarginTop = 8;
        estilo.ContentMarginBottom = 8;
        return estilo;
    }

    /// <summary>Aplica a un botón el estilo relleno completo, colores de texto y área táctil mínima.</summary>
    public static void AplicarEstiloBoton(Button boton, Color colorBase)
    {
        boton.AddThemeStyleboxOverride("normal", CrearEstiloBoton(colorBase, EstadoBoton.Normal));
        boton.AddThemeStyleboxOverride("hover", CrearEstiloBoton(colorBase, EstadoBoton.Hover));
        boton.AddThemeStyleboxOverride("pressed", CrearEstiloBoton(colorBase, EstadoBoton.Pulsado));
        boton.AddThemeStyleboxOverride("hover_pressed", CrearEstiloBoton(colorBase, EstadoBoton.Pulsado));
        boton.AddThemeStyleboxOverride("disabled", CrearEstiloBoton(colorBase, EstadoBoton.Deshabilitado));
        boton.AddThemeStyleboxOverride("focus", CrearEstiloBoton(colorBase, EstadoBoton.Foco));
        AplicarColoresTextoBoton(boton, Paleta.TextoSobreColor);
        AsegurarAreaTactil(boton);
        boton.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
    }

    /// <summary>Aplica a un botón el estilo secundario de contorno.</summary>
    public static void AplicarEstiloBotonSecundario(Button boton)
    {
        boton.AddThemeStyleboxOverride("normal", CrearEstiloBotonSecundario(EstadoBoton.Normal));
        boton.AddThemeStyleboxOverride("hover", CrearEstiloBotonSecundario(EstadoBoton.Hover));
        boton.AddThemeStyleboxOverride("pressed", CrearEstiloBotonSecundario(EstadoBoton.Pulsado));
        boton.AddThemeStyleboxOverride("hover_pressed", CrearEstiloBotonSecundario(EstadoBoton.Pulsado));
        boton.AddThemeStyleboxOverride("disabled", CrearEstiloBotonSecundario(EstadoBoton.Deshabilitado));
        boton.AddThemeStyleboxOverride("focus", CrearEstiloBotonSecundario(EstadoBoton.Foco));
        AplicarColoresTextoBoton(boton, Paleta.TextoPrincipal);
        AsegurarAreaTactil(boton);
        boton.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
    }

    /// <summary>Aplica a un LineEdit el estilo de entrada y el área táctil mínima.</summary>
    public static void AplicarEstiloInput(LineEdit campo)
    {
        campo.AddThemeStyleboxOverride("normal", CrearEstiloInput(false));
        campo.AddThemeStyleboxOverride("focus", CrearEstiloInput(true));
        campo.AddThemeStyleboxOverride("read_only", CrearEstiloInput(false));
        campo.AddThemeColorOverride("font_color", Paleta.TextoPrincipal);
        campo.AddThemeColorOverride("font_placeholder_color", Paleta.TextoDeshabilitado);
        campo.AddThemeColorOverride("caret_color", Paleta.Primario);
        campo.AddThemeColorOverride("selection_color", Paleta.Seleccion);
        campo.AddThemeFontSizeOverride("font_size", Metricas.FuenteBase);
        AsegurarAreaTactil(campo);
    }

    /// <summary>Aplica el estilo de panel/tarjeta a un PanelContainer.</summary>
    public static void AplicarEstiloPanel(PanelContainer panel) => panel.AddThemeStyleboxOverride("panel", CrearEstiloPanel());

    /// <summary>Configura una etiqueta de importe: alineada a la derecha, color semántico y tamaño indicado.</summary>
    public static void AplicarEstiloImporte(Label etiqueta, decimal importe, TipoMovimiento? tipo = null, int tamanoFuente = Metricas.FuenteAsiento)
    {
        etiqueta.HorizontalAlignment = HorizontalAlignment.Right;
        etiqueta.AddThemeColorOverride("font_color", tipo.HasValue ? ColorPorTipo(tipo.Value) : ColorPorSigno(importe));
        etiqueta.AddThemeFontSizeOverride("font_size", tamanoFuente);
    }

    /// <summary>Color y tamaño de un texto.</summary>
    public static void AplicarEstiloTexto(Label etiqueta, Color color, int tamanoFuente)
    {
        etiqueta.AddThemeColorOverride("font_color", color);
        etiqueta.AddThemeFontSizeOverride("font_size", tamanoFuente);
    }

    /// <summary>Encabezado de sección o de columna: texto secundario pequeño.</summary>
    public static void AplicarEstiloEtiquetaSeccion(Label etiqueta) => AplicarEstiloTexto(etiqueta, Paleta.TextoSecundario, Metricas.FuenteSecundaria);

    /// <summary>Mensaje de error de formulario: rojo coral, con salto de línea automático.</summary>
    public static void AplicarEstiloMensajeError(Label etiqueta)
    {
        AplicarEstiloTexto(etiqueta, Paleta.Gasto, Metricas.FuenteSecundaria);
        etiqueta.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    /// <summary>Tarjeta KPI completa: panel con acento, título secundario y valor grande.</summary>
    public static void AplicarEstiloKpi(PanelContainer tarjeta, Label titulo, Label valor, Color acento)
    {
        tarjeta.AddThemeStyleboxOverride("panel", CrearEstiloTarjetaKpi(acento));
        AplicarEstiloTexto(titulo, Paleta.TextoSecundario, Metricas.FuenteTituloKpi);
        AplicarEstiloTexto(valor, Paleta.TextoPrincipal, Metricas.FuenteKpi);
        valor.HorizontalAlignment = HorizontalAlignment.Right;
    }

    /// <summary>Ancho mínimo fijo de una columna de tabla (cabecera y filas comparten la misma métrica).</summary>
    public static void FijarAnchoColumna(Control columna, int ancho) => columna.CustomMinimumSize = new Vector2(ancho, columna.CustomMinimumSize.Y);

    /// <summary>Garantiza el mínimo táctil de 48x48 px sin reducir un tamaño mínimo mayor ya definido.</summary>
    public static void AsegurarAreaTactil(Control control)
    {
        Vector2 actual = control.CustomMinimumSize;
        control.CustomMinimumSize = new Vector2(
            Math.Max(actual.X, Metricas.TamanoTactilMinimo),
            Math.Max(actual.Y, Metricas.TamanoTactilMinimo));
    }

    /// <summary>Color semántico según el tipo de movimiento.</summary>
    public static Color ColorPorTipo(TipoMovimiento tipo) => tipo == TipoMovimiento.Ingreso ? Paleta.Ingreso : Paleta.Gasto;

    /// <summary>Verde para saldos/balances positivos o nulos; rojo para negativos.</summary>
    public static Color ColorPorSigno(decimal valor) => valor >= 0m ? Paleta.Ingreso : Paleta.Gasto;

    /// <summary>Tema global de la aplicación: se asigna al nodo raíz de Main para que lo hereden todos los controles.</summary>
    public static Theme CrearTemaGlobal()
    {
        var tema = new Theme { DefaultFontSize = Metricas.FuenteBase };

        // Botones y botones desplegables.
        foreach (string tipoControl in new[] { "Button", "OptionButton", "MenuButton" })
        {
            tema.SetStylebox("normal", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Normal));
            tema.SetStylebox("hover", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Hover));
            tema.SetStylebox("pressed", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Pulsado));
            tema.SetStylebox("hover_pressed", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Pulsado));
            tema.SetStylebox("disabled", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Deshabilitado));
            tema.SetStylebox("focus", tipoControl, CrearEstiloBotonSecundario(EstadoBoton.Foco));
            tema.SetColor("font_color", tipoControl, Paleta.TextoPrincipal);
            tema.SetColor("font_hover_color", tipoControl, Paleta.TextoPrincipal);
            tema.SetColor("font_pressed_color", tipoControl, Paleta.TextoPrincipal);
            tema.SetColor("font_hover_pressed_color", tipoControl, Paleta.TextoPrincipal);
            tema.SetColor("font_focus_color", tipoControl, Paleta.TextoPrincipal);
            tema.SetColor("font_disabled_color", tipoControl, Paleta.TextoDeshabilitado);
            tema.SetFontSize("font_size", tipoControl, Metricas.FuenteBase);
        }

        // Campos de texto.
        tema.SetStylebox("normal", "LineEdit", CrearEstiloInput(false));
        tema.SetStylebox("focus", "LineEdit", CrearEstiloInput(true));
        tema.SetStylebox("read_only", "LineEdit", CrearEstiloInput(false));
        tema.SetColor("font_color", "LineEdit", Paleta.TextoPrincipal);
        tema.SetColor("font_placeholder_color", "LineEdit", Paleta.TextoDeshabilitado);
        tema.SetColor("caret_color", "LineEdit", Paleta.Primario);
        tema.SetColor("selection_color", "LineEdit", Paleta.Seleccion);

        tema.SetStylebox("normal", "TextEdit", CrearEstiloInput(false));
        tema.SetStylebox("focus", "TextEdit", CrearEstiloInput(true));
        tema.SetStylebox("read_only", "TextEdit", CrearEstiloInput(false));
        tema.SetColor("font_color", "TextEdit", Paleta.TextoPrincipal);
        tema.SetColor("font_placeholder_color", "TextEdit", Paleta.TextoDeshabilitado);
        tema.SetColor("caret_color", "TextEdit", Paleta.Primario);
        tema.SetColor("selection_color", "TextEdit", Paleta.Seleccion);

        // Contenedores y textos.
        tema.SetStylebox("panel", "PanelContainer", CrearEstiloPanel());
        tema.SetStylebox("panel", "Panel", CrearEstiloPanel());
        tema.SetColor("font_color", "Label", Paleta.TextoPrincipal);
        tema.SetFontSize("font_size", "Label", Metricas.FuenteBase);
        tema.SetConstant("separation", "HBoxContainer", Metricas.Separacion);
        tema.SetConstant("separation", "VBoxContainer", Metricas.Separacion);
        tema.SetConstant("h_separation", "GridContainer", Metricas.Separacion);
        tema.SetConstant("v_separation", "GridContainer", Metricas.Separacion);

        // Menús emergentes de OptionButton y casillas.
        StyleBoxFlat panelMenu = CrearEstiloBase(Paleta.Panel, Paleta.Borde, margen: 8);
        tema.SetStylebox("panel", "PopupMenu", panelMenu);
        tema.SetStylebox("hover", "PopupMenu", CrearEstiloBase(Paleta.FilaHover, Paleta.FilaHover, grosorBorde: 0, radio: 4, margen: 8));
        tema.SetColor("font_color", "PopupMenu", Paleta.TextoPrincipal);
        tema.SetColor("font_hover_color", "PopupMenu", Paleta.TextoPrincipal);
        tema.SetConstant("v_separation", "PopupMenu", 14);
        tema.SetFontSize("font_size", "PopupMenu", Metricas.FuenteBase);
        tema.SetColor("font_color", "CheckBox", Paleta.TextoPrincipal);
        tema.SetColor("font_color", "CheckButton", Paleta.TextoPrincipal);

        // Ventanas y diálogos nativos.
        tema.SetStylebox("panel", "AcceptDialog", CrearEstiloModal());
        tema.SetStylebox("embedded_border", "Window", CrearEstiloModal());
        tema.SetColor("title_color", "Window", Paleta.TextoPrincipal);

        // Barras de desplazamiento anchas para uso táctil.
        StyleBoxFlat carril = CrearEstiloBase(Paleta.FondoPrincipal, Paleta.FondoPrincipal, grosorBorde: 0, radio: 6, margen: 6);
        StyleBoxFlat pulgar = CrearEstiloBase(Paleta.Borde, Paleta.Borde, grosorBorde: 0, radio: 6, margen: 6);
        StyleBoxFlat pulgarActivo = CrearEstiloBase(Paleta.TextoDeshabilitado, Paleta.TextoDeshabilitado, grosorBorde: 0, radio: 6, margen: 6);
        foreach (string barra in new[] { "VScrollBar", "HScrollBar" })
        {
            tema.SetStylebox("scroll", barra, carril);
            tema.SetStylebox("grabber", barra, pulgar);
            tema.SetStylebox("grabber_highlight", barra, pulgarActivo);
            tema.SetStylebox("grabber_pressed", barra, pulgarActivo);
        }

        tema.SetStylebox("panel", "ScrollContainer", CrearEstiloBase(Paleta.Panel, Paleta.Panel, grosorBorde: 0, radio: 0, margen: 0));
        tema.SetStylebox("separator", "HSeparator", CrearEstiloBase(Paleta.Borde, Paleta.Borde, grosorBorde: 0, radio: 0, margen: 0));
        tema.SetStylebox("separator", "VSeparator", CrearEstiloBase(Paleta.Borde, Paleta.Borde, grosorBorde: 0, radio: 0, margen: 0));
        tema.SetStylebox("panel", "TooltipPanel", CrearEstiloBase(Paleta.FilaHover, Paleta.Borde, radio: 6, margen: 8));
        tema.SetColor("font_color", "TooltipLabel", Paleta.TextoPrincipal);
        return tema;
    }

    private static void AplicarColoresTextoBoton(Button boton, Color color)
    {
        boton.AddThemeColorOverride("font_color", color);
        boton.AddThemeColorOverride("font_hover_color", color);
        boton.AddThemeColorOverride("font_pressed_color", color);
        boton.AddThemeColorOverride("font_hover_pressed_color", color);
        boton.AddThemeColorOverride("font_focus_color", color);
        boton.AddThemeColorOverride("font_disabled_color", Paleta.TextoDeshabilitado);
        boton.AddThemeFontSizeOverride("font_size", Metricas.FuenteBase);
    }

    // =====================================================================================================
    // 3. MONEDA (EUROS, es-ES), CÉNTIMOS Y PARSEO SEGURO
    // =====================================================================================================

    /// <summary>Importe máximo admitido por asiento (cabe holgadamente en céntimos <c>long</c>).</summary>
    public const decimal ImporteMaximo = 999_999_999.99m;

    private const int DecimalesMoneda = 2;
    private const decimal CentimosPorEuro = 100m;

    /// <summary>
    /// Formato numérico es-ES definido explícitamente (no depende de ICU, idéntico en PC y Android):
    /// separador de miles '.', decimal ',', símbolo '€' detrás con espacio.
    /// </summary>
    public static NumberFormatInfo FormatoNumeroEspanol { get; } = CrearFormatoNumeroEspanol();

    /// <summary>Cultura es-ES con el formato numérico garantizado de <see cref="FormatoNumeroEspanol"/>.</summary>
    public static CultureInfo CulturaEspanola { get; } = CrearCulturaEspanola();

    /// <summary>Redondeo contable a céntimos (mitades alejándose de cero).</summary>
    public static decimal RedondearMoneda(decimal valor) => decimal.Round(valor, DecimalesMoneda, MidpointRounding.AwayFromZero);

    /// <summary><c>1234.5m</c> → <c>"1.234,50 €"</c>; negativos → <c>"-1.234,50 €"</c>.</summary>
    public static string FormatearEuros(decimal valor) => RedondearMoneda(valor).ToString("C2", FormatoNumeroEspanol);

    /// <summary>Igual que <see cref="FormatearEuros"/> pero con signo explícito para balances (<c>"+1.234,50 €"</c>).</summary>
    public static string FormatearEurosConSigno(decimal valor) => valor > 0m ? "+" + FormatearEuros(valor) : FormatearEuros(valor);

    /// <summary>Formato para precargar un campo editable: sin miles ni símbolo (<c>"1234,50"</c>).</summary>
    public static string FormatearImporteEditable(decimal valor) => RedondearMoneda(valor).ToString("0.00", FormatoNumeroEspanol);

    /// <summary>
    /// Parseo tolerante de importes escritos por el usuario. Acepta coma o punto como separador decimal,
    /// separadores de miles válidos, símbolo € y espacios: "1.234,56", "1234.56", "1,234.56", "12,5", "1.234 €".
    /// Rechaza más de 2 decimales, agrupaciones de miles incorrectas y cualquier carácter no numérico.
    /// </summary>
    public static bool TryParseImporte(string? texto, out decimal importe)
    {
        importe = 0m;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        var limpio = new StringBuilder(texto.Length);
        foreach (char caracter in texto)
        {
            if (char.IsWhiteSpace(caracter) || caracter is '€' or ' ' or ' ' or '\'')
            {
                continue;
            }

            limpio.Append(caracter);
        }

        string cadena = limpio.ToString();
        bool negativo = false;
        if (cadena.Length > 0 && cadena[0] is '-' or '+')
        {
            negativo = cadena[0] == '-';
            cadena = cadena[1..];
        }

        if (cadena.Length == 0 || !cadena.All(c => char.IsAsciiDigit(c) || c is ',' or '.') || !char.IsAsciiDigit(cadena[0]))
        {
            return false;
        }

        char? separadorDecimal = DetectarSeparadorDecimal(cadena);
        string parteEntera = cadena;
        string parteDecimal = string.Empty;
        if (separadorDecimal.HasValue)
        {
            int posicion = cadena.LastIndexOf(separadorDecimal.Value);
            parteEntera = cadena[..posicion];
            parteDecimal = cadena[(posicion + 1)..];
            if (parteEntera.Contains(separadorDecimal.Value) || parteDecimal.Length > DecimalesMoneda || !parteDecimal.All(char.IsAsciiDigit))
            {
                return false;
            }
        }

        if (!TryNormalizarParteEntera(parteEntera, out string enteraSinMiles))
        {
            return false;
        }

        string normalizado = parteDecimal.Length > 0 ? $"{enteraSinMiles}.{parteDecimal}" : enteraSinMiles;
        if (!decimal.TryParse(normalizado, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal valor))
        {
            return false;
        }

        importe = negativo ? -valor : valor;
        return true;
    }

    /// <summary>Euros → céntimos enteros para persistencia exacta en SQLite.</summary>
    public static long ACentimos(decimal euros) => checked((long)(RedondearMoneda(euros) * CentimosPorEuro));

    /// <summary>Céntimos persistidos → euros <c>decimal</c> exactos.</summary>
    public static decimal DesdeCentimos(long centimos) => centimos / CentimosPorEuro;

    /// <summary>
    /// Representación numérica exacta para el XML de Excel (celdas y cachés de gráficos): texto invariante
    /// con punto decimal generado directamente desde <c>decimal</c>. Open XML recibe los números como texto,
    /// por lo que la aplicación no necesita convertir nunca a <c>double</c>.
    /// </summary>
    public static string ValorNumericoExcel(decimal valor) => RedondearMoneda(valor).ToString("0.00", CultureInfo.InvariantCulture);

    private static char? DetectarSeparadorDecimal(string cadena)
    {
        int ultimaComa = cadena.LastIndexOf(',');
        int ultimoPunto = cadena.LastIndexOf('.');
        if (ultimaComa >= 0 && ultimoPunto >= 0)
        {
            return ultimaComa > ultimoPunto ? ',' : '.';
        }

        if (ultimaComa >= 0)
        {
            // Convención española: una sola coma es decimal; varias comas solo pueden ser miles.
            return cadena.Count(c => c == ',') == 1 ? ',' : null;
        }

        if (ultimoPunto >= 0)
        {
            // Un único punto seguido de exactamente 3 dígitos se interpreta como miles ("1.234" = 1234 €),
            // ya que un importe en euros nunca tiene 3 decimales; en otro caso es separador decimal ("12.5").
            int digitosTrasPunto = cadena.Length - ultimoPunto - 1;
            return cadena.Count(c => c == '.') == 1 && digitosTrasPunto != 3 ? '.' : null;
        }

        return null;
    }

    private static bool TryNormalizarParteEntera(string parteEntera, out string resultado)
    {
        resultado = string.Empty;
        if (parteEntera.Length == 0)
        {
            return false;
        }

        char[] separadoresMiles = parteEntera.Where(c => c is ',' or '.').Distinct().ToArray();
        if (separadoresMiles.Length == 0)
        {
            resultado = parteEntera;
            return true;
        }

        if (separadoresMiles.Length > 1)
        {
            return false;
        }

        string[] grupos = parteEntera.Split(separadoresMiles[0]);
        if (grupos[0].Length is < 1 or > 3 || grupos.Skip(1).Any(g => g.Length != 3))
        {
            return false;
        }

        resultado = string.Concat(grupos);
        return true;
    }

    private static NumberFormatInfo CrearFormatoNumeroEspanol()
    {
        var formato = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        formato.CurrencySymbol = "€";
        formato.CurrencyDecimalDigits = DecimalesMoneda;
        formato.CurrencyDecimalSeparator = ",";
        formato.CurrencyGroupSeparator = ".";
        formato.CurrencyGroupSizes = new[] { 3 };
        formato.CurrencyPositivePattern = 3; // "n €"
        formato.CurrencyNegativePattern = 8; // "-n €"
        formato.NumberDecimalDigits = DecimalesMoneda;
        formato.NumberDecimalSeparator = ",";
        formato.NumberGroupSeparator = ".";
        formato.NumberGroupSizes = new[] { 3 };
        formato.NegativeSign = "-";
        formato.PositiveSign = "+";
        return NumberFormatInfo.ReadOnly(formato);
    }

    private static CultureInfo CrearCulturaEspanola()
    {
        CultureInfo cultura;
        try
        {
            cultura = (CultureInfo)CultureInfo.GetCultureInfo("es-ES").Clone();
        }
        catch (CultureNotFoundException)
        {
            cultura = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        }

        cultura.NumberFormat = (NumberFormatInfo)FormatoNumeroEspanol.Clone();
        return CultureInfo.ReadOnly(cultura);
    }

    // =====================================================================================================
    // 4. TIPOS DE MOVIMIENTO (CÓDIGOS PERSISTIDOS)
    // =====================================================================================================

    public const string CodigoIngreso = "Ingreso";
    public const string CodigoGasto = "Gasto";

    /// <summary>Código textual persistido en SQLite para un tipo de movimiento.</summary>
    public static string TipoACodigo(TipoMovimiento tipo) => tipo switch
    {
        TipoMovimiento.Ingreso => CodigoIngreso,
        TipoMovimiento.Gasto => CodigoGasto,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de movimiento desconocido."),
    };

    /// <summary>Tipo de movimiento a partir de su código persistido.</summary>
    public static TipoMovimiento TipoDesdeCodigo(string codigo) => codigo switch
    {
        CodigoIngreso => TipoMovimiento.Ingreso,
        CodigoGasto => TipoMovimiento.Gasto,
        _ => throw new FormatException($"Código de tipo de movimiento no válido: '{codigo}'."),
    };

    /// <summary>Etiqueta en mayúsculas para cabeceras de libro.</summary>
    public static string EtiquetaLibro(TipoMovimiento tipo) => tipo == TipoMovimiento.Ingreso ? "INGRESOS" : "GASTOS";

    // =====================================================================================================
    // 5. FECHAS, AÑOS Y PERÍODOS CONTABLES
    // =====================================================================================================

    public const string FormatoFechaIso = "yyyy-MM-dd";
    public const string FormatoMesContable = "yyyy-MM";
    public const string FormatoFechaVisual = "dd/MM/yyyy";
    public const int AnioMinimo = 1970;
    public const int AnioMaximo = 2100;

    private static readonly string[] NombresMeses =
    {
        "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre",
    };

    private static readonly string[] FormatosFechaAceptados = { FormatoFechaVisual, "d/M/yyyy", FormatoFechaIso, "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy" };

    /// <summary>Fecha local de hoy.</summary>
    public static DateOnly FechaHoy() => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Período contable del mes en curso.</summary>
    public static PeriodoContable PeriodoActual()
    {
        DateOnly hoy = FechaHoy();
        return new PeriodoContable(hoy.Year, hoy.Month);
    }

    /// <summary>Lanza si el año o el mes están fuera de rango.</summary>
    public static void ValidarAnioMes(int anio, int mes)
    {
        if (anio is < AnioMinimo or > AnioMaximo)
        {
            throw new ArgumentOutOfRangeException(nameof(anio), anio, $"El año debe estar entre {AnioMinimo} y {AnioMaximo}.");
        }

        if (mes is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(mes), mes, "El mes debe estar entre 1 y 12.");
        }
    }

    /// <summary>Clave <c>yyyy-MM</c> de un año y mes.</summary>
    public static string MesContable(int anio, int mes)
    {
        ValidarAnioMes(anio, mes);
        return string.Create(CultureInfo.InvariantCulture, $"{anio:D4}-{mes:D2}");
    }

    /// <summary>Clave <c>yyyy-MM</c> de una fecha.</summary>
    public static string FechaAMesContable(DateOnly fecha) => MesContable(fecha.Year, fecha.Month);

    /// <summary>Fecha → texto ISO <c>yyyy-MM-dd</c> (formato persistido).</summary>
    public static string FechaAIso(DateOnly fecha) => fecha.ToString(FormatoFechaIso, CultureInfo.InvariantCulture);

    /// <summary>Texto ISO persistido → fecha (estricto).</summary>
    public static DateOnly FechaDesdeIso(string iso) => DateOnly.ParseExact(iso, FormatoFechaIso, CultureInfo.InvariantCulture, DateTimeStyles.None);

    /// <summary>Fecha → texto visual <c>dd/MM/yyyy</c>.</summary>
    public static string FormatearFechaVisual(DateOnly fecha) => fecha.ToString(FormatoFechaVisual, CultureInfo.InvariantCulture);

    /// <summary>Parseo seguro de fechas escritas por el usuario (dd/MM/yyyy, d/M/yyyy, yyyy-MM-dd, dd-MM-yyyy, dd.MM.yyyy).</summary>
    public static bool TryParseFecha(string? texto, out DateOnly fecha)
    {
        fecha = default;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        bool correcto = DateOnly.TryParseExact(texto.Trim(), FormatosFechaAceptados, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha);
        return correcto && fecha.Year is >= AnioMinimo and <= AnioMaximo;
    }

    /// <summary>Clave <c>yyyy-MM</c> → período (estricto).</summary>
    public static bool TryParseMesContable(string? clave, out PeriodoContable periodo)
    {
        periodo = default;
        if (clave is null || clave.Length != 7 || clave[4] != '-'
            || !int.TryParse(clave.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int anio)
            || !int.TryParse(clave.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int mes)
            || anio is < AnioMinimo or > AnioMaximo
            || mes is < 1 or > 12)
        {
            return false;
        }

        periodo = new PeriodoContable(anio, mes);
        return true;
    }

    /// <summary>Nombre del mes en español (1 = "Enero").</summary>
    public static string NombreMes(int mes)
    {
        ValidarAnioMes(AnioMinimo, mes);
        return NombresMeses[mes - 1];
    }

    /// <summary>Etiqueta legible del período ("Noviembre 2026").</summary>
    public static string EtiquetaPeriodo(PeriodoContable periodo) => $"{NombreMes(periodo.Mes)} {periodo.Anio}";

    /// <summary>Mes anterior con cambio de año (enero → diciembre del año previo).</summary>
    public static PeriodoContable PeriodoAnterior(PeriodoContable periodo) =>
        periodo.Mes == 1 ? new PeriodoContable(periodo.Anio - 1, 12) : new PeriodoContable(periodo.Anio, periodo.Mes - 1);

    /// <summary>Mes siguiente con cambio de año (diciembre → enero del año siguiente).</summary>
    public static PeriodoContable PeriodoSiguiente(PeriodoContable periodo) =>
        periodo.Mes == 12 ? new PeriodoContable(periodo.Anio + 1, 1) : new PeriodoContable(periodo.Anio, periodo.Mes + 1);

    /// <summary>Primer día natural del período.</summary>
    public static DateOnly PrimerDiaDelPeriodo(PeriodoContable periodo) => new(periodo.Anio, periodo.Mes, 1);

    /// <summary>Último día natural del período (tiene en cuenta bisiestos).</summary>
    public static DateOnly UltimoDiaDelPeriodo(PeriodoContable periodo) => new(periodo.Anio, periodo.Mes, DateTime.DaysInMonth(periodo.Anio, periodo.Mes));

    /// <summary>Indica si una fecha cae dentro del período.</summary>
    public static bool FechaPerteneceAPeriodo(DateOnly fecha, PeriodoContable periodo) => fecha.Year == periodo.Anio && fecha.Month == periodo.Mes;

    /// <summary>Fecha por defecto para un nuevo asiento: hoy si el período es el actual; si no, el día 1 del período.</summary>
    public static DateOnly FechaPorDefectoParaPeriodo(PeriodoContable periodo)
    {
        DateOnly hoy = FechaHoy();
        return FechaPerteneceAPeriodo(hoy, periodo) ? hoy : PrimerDiaDelPeriodo(periodo);
    }

    /// <summary>Los 12 períodos de un año, en orden.</summary>
    public static IReadOnlyList<PeriodoContable> PeriodosDelAnio(int anio) =>
        Enumerable.Range(1, 12).Select(mes => new PeriodoContable(anio, mes)).ToArray();

    /// <summary>Todos los períodos consecutivos entre dos meses, ambos incluidos (cruza años).</summary>
    public static IReadOnlyList<PeriodoContable> RangoPeriodos(PeriodoContable desde, PeriodoContable hasta)
    {
        if (desde > hasta)
        {
            throw new ArgumentException("El período inicial no puede ser posterior al final.", nameof(desde));
        }

        var periodos = new List<PeriodoContable>();
        for (PeriodoContable actual = desde; actual <= hasta; actual = PeriodoSiguiente(actual))
        {
            periodos.Add(actual);
        }

        return periodos;
    }

    // =====================================================================================================
    // 6. TEXTO Y VALIDACIÓN DE FORMULARIOS
    // =====================================================================================================

    public const int LongitudMaximaConcepto = 120;
    public const int LongitudMaximaNotas = 500;
    public const int LongitudMaximaNombreCategoria = 40;

    /// <summary>Recorta y colapsa espacios internos; devuelve cadena vacía si es nulo.</summary>
    public static string NormalizarTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        return string.Join(' ', texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Texto normalizado o <c>null</c> si queda vacío (campos opcionales como Notas).</summary>
    public static string? TextoONulo(string? texto)
    {
        string normalizado = NormalizarTexto(texto);
        return normalizado.Length == 0 ? null : normalizado;
    }

    /// <summary>
    /// Clave de búsqueda insensible a mayúsculas y tildes ("Nómina" → "nomina"). Implementación explícita
    /// del alfabeto español/europeo occidental para no depender de ICU en Android.
    /// </summary>
    public static string NormalizarParaBusqueda(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        var resultado = new StringBuilder(texto.Length);
        foreach (char caracter in texto)
        {
            char minuscula = char.ToLowerInvariant(caracter);
            resultado.Append(minuscula switch
            {
                'á' or 'à' or 'ä' or 'â' or 'ã' or 'å' => 'a',
                'é' or 'è' or 'ë' or 'ê' => 'e',
                'í' or 'ì' or 'ï' or 'î' => 'i',
                'ó' or 'ò' or 'ö' or 'ô' or 'õ' => 'o',
                'ú' or 'ù' or 'ü' or 'û' => 'u',
                'ñ' => 'n',
                'ç' => 'c',
                _ => minuscula,
            });
        }

        return resultado.ToString();
    }

    /// <summary>Valida y convierte el formulario de asiento. Devuelve todos los errores a la vez.</summary>
    public static ResultadoValidacion ValidarFormularioAsiento(string? textoFecha, string? concepto, string? textoImporte, long? categoriaId, string? notas, out DatosFormularioAsiento? datos)
    {
        datos = null;
        var errores = new List<string>();

        if (!TryParseFecha(textoFecha, out DateOnly fecha))
        {
            errores.Add($"La fecha no es válida. Usa el formato dd/mm/aaaa (años {AnioMinimo}-{AnioMaximo}).");
        }

        string conceptoNormalizado = NormalizarTexto(concepto);
        if (conceptoNormalizado.Length == 0)
        {
            errores.Add("El concepto es obligatorio.");
        }
        else if (conceptoNormalizado.Length > LongitudMaximaConcepto)
        {
            errores.Add($"El concepto no puede superar {LongitudMaximaConcepto} caracteres.");
        }

        if (!TryParseImporte(textoImporte, out decimal importe))
        {
            errores.Add("El importe no es válido. Ejemplos: 1.234,56 · 1234,56 · 1234.56 (máximo 2 decimales).");
        }
        else
        {
            errores.AddRange(ValidarImporte(importe).Errores);
        }

        if (categoriaId is null or <= 0)
        {
            errores.Add("Selecciona una categoría.");
        }

        string? notasNormalizadas = TextoONulo(notas);
        if (notasNormalizadas is { Length: > LongitudMaximaNotas })
        {
            errores.Add($"Las notas no pueden superar {LongitudMaximaNotas} caracteres.");
        }

        if (errores.Count > 0)
        {
            return new ResultadoValidacion(errores);
        }

        datos = new DatosFormularioAsiento(fecha, conceptoNormalizado, RedondearMoneda(importe), categoriaId!.Value, notasNormalizadas);
        return ResultadoValidacion.Correcto;
    }

    /// <summary>Reglas de dominio del importe: positivo, máximo 2 decimales y dentro del límite.</summary>
    public static ResultadoValidacion ValidarImporte(decimal importe)
    {
        var errores = new List<string>();
        if (importe <= 0m)
        {
            errores.Add("El importe debe ser mayor que 0,00 €.");
        }

        if (importe > ImporteMaximo)
        {
            errores.Add($"El importe no puede superar {FormatearEuros(ImporteMaximo)}.");
        }

        if (decimal.Round(importe, DecimalesMoneda) != importe)
        {
            errores.Add("El importe admite como máximo 2 decimales.");
        }

        return errores.Count == 0 ? ResultadoValidacion.Correcto : new ResultadoValidacion(errores);
    }

    /// <summary>Validación de un asiento completo antes de persistirlo (defensa en profundidad).</summary>
    public static ResultadoValidacion ValidarAsiento(AsientoContable asiento)
    {
        var errores = new List<string>();
        if (asiento.Fecha.Year is < AnioMinimo or > AnioMaximo)
        {
            errores.Add($"La fecha debe estar entre los años {AnioMinimo} y {AnioMaximo}.");
        }

        if (!Enum.IsDefined(asiento.Tipo))
        {
            errores.Add("El tipo de movimiento no es válido.");
        }

        if (asiento.CategoriaId <= 0)
        {
            errores.Add("El asiento debe tener una categoría.");
        }

        string concepto = NormalizarTexto(asiento.Concepto);
        if (concepto.Length == 0 || concepto.Length > LongitudMaximaConcepto)
        {
            errores.Add($"El concepto es obligatorio y no puede superar {LongitudMaximaConcepto} caracteres.");
        }

        if (asiento.Notas is { Length: > LongitudMaximaNotas })
        {
            errores.Add($"Las notas no pueden superar {LongitudMaximaNotas} caracteres.");
        }

        errores.AddRange(ValidarImporte(asiento.Importe).Errores);
        return errores.Count == 0 ? ResultadoValidacion.Correcto : new ResultadoValidacion(errores);
    }

    /// <summary>Valida el nombre de una categoría nueva o renombrada.</summary>
    public static ResultadoValidacion ValidarNombreCategoria(string? nombre)
    {
        string normalizado = NormalizarTexto(nombre);
        if (normalizado.Length == 0)
        {
            return new ResultadoValidacion(new[] { "El nombre de la categoría es obligatorio." });
        }

        return normalizado.Length > LongitudMaximaNombreCategoria
            ? new ResultadoValidacion(new[] { $"El nombre de la categoría no puede superar {LongitudMaximaNombreCategoria} caracteres." })
            : ResultadoValidacion.Correcto;
    }

    // =====================================================================================================
    // 7. RUTAS PC / ANDROID
    // =====================================================================================================

    public const string NombreArchivoBaseDatos = "libro_contable.db";
    public const string RutaBaseDatosGodot = "user://" + NombreArchivoBaseDatos;
    private const string NombreCarpetaExportacion = "LibroContable";
    private const string NombreCarpetaExportacionInterna = "Exportaciones";

    /// <summary>Indica si la aplicación se ejecuta en Android.</summary>
    public static bool EsAndroid => OS.HasFeature("android");

    /// <summary>Ruta absoluta del archivo SQLite dentro de <c>OS.GetUserDataDir()</c> (equivale a <c>user://libro_contable.db</c>).</summary>
    public static string RutaBaseDatos() => Path.Combine(OS.GetUserDataDir(), NombreArchivoBaseDatos);

    /// <summary>
    /// Carpeta de exportación con escritura verificada. Orden de preferencia:
    /// Documentos/LibroContable (PC y Android con permiso de almacenamiento) → Descargas/LibroContable
    /// → carpeta interna de la app (<c>user://Exportaciones</c>), que siempre es escribible.
    /// </summary>
    public static string ResolverDirectorioExportacion()
    {
        var candidatos = new List<string>();
        foreach (OS.SystemDir directorioSistema in new[] { OS.SystemDir.Documents, OS.SystemDir.Downloads })
        {
            string ruta = OS.GetSystemDir(directorioSistema);
            if (!string.IsNullOrWhiteSpace(ruta))
            {
                candidatos.Add(Path.Combine(ruta, NombreCarpetaExportacion));
            }
        }

        candidatos.Add(Path.Combine(OS.GetUserDataDir(), NombreCarpetaExportacionInterna));
        foreach (string candidato in candidatos)
        {
            if (EsDirectorioEscribible(candidato))
            {
                return candidato;
            }
        }

        throw new IOException("No se encontró ninguna carpeta con permisos de escritura para exportar el libro Excel.");
    }

    /// <summary>Nombre de archivo según el modo de exportación.</summary>
    public static string NombreArchivoExportacion(ModoExportacion modo, int anio) => modo switch
    {
        ModoExportacion.AnioSeleccionado => string.Create(CultureInfo.InvariantCulture, $"Contabilidad_{anio:D4}.xlsx"),
        ModoExportacion.HistoricoCompleto => "Contabilidad_Historico_Completo.xlsx",
        _ => throw new ArgumentOutOfRangeException(nameof(modo), modo, "Modo de exportación desconocido."),
    };

    /// <summary>Ruta completa del archivo de exportación en la carpeta resuelta.</summary>
    public static string RutaArchivoExportacion(ModoExportacion modo, int anio) =>
        Path.Combine(ResolverDirectorioExportacion(), NombreArchivoExportacion(modo, anio));

    private static bool EsDirectorioEscribible(string ruta)
    {
        try
        {
            Directory.CreateDirectory(ruta);
            string sonda = Path.Combine(ruta, $".sonda_{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(sonda, Array.Empty<byte>());
            File.Delete(sonda);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
