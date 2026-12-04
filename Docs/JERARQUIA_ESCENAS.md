# Jerarquía de escenas · Libro Contable (Godot 4.8 .NET)

Los cinco archivos `.tscn` de `Scenes/` son la fuente de verdad: este documento los resume nodo a nodo.
Convenciones:

- **%único** = `unique_name_in_owner = true`; los scripts lo obtienen con `GetNode<T>("%Nombre")`, así que
  puedes mover nodos dentro de la escena sin romper el código.
- **Layout**: los nodos raíz y las superposiciones usan *Full Rect* (anchors 0→1); el resto vive dentro
  de contenedores (`layout_mode = 2`), que gestionan posición y tamaño.
- **Estilo**: las escenas no llevan colores ni StyleBox. Todo el aspecto (tema global, paneles, KPI,
  botones, cebra, anchos de columna y mínimo táctil de 48 px) se aplica desde `Utils/Utilidades.cs` en
  `_Ready()`, para que la paleta tenga un único punto de cambio.
- **Señales**: se conectan en C# (`+=`) dentro de cada controlador, no en el editor. Así quedan visibles en
  el código y el compilador las comprueba. La tabla final las enumera.

### Main.tscn

```
Main (Control) · Full Rect, script
    Fondo (Panel) · %único, Full Rect
    Margen (MarginContainer) · Full Rect
        Raiz (VBoxContainer)
            BarraSuperior (PanelContainer) · %único
                Filas (VBoxContainer)
                    Navegacion (HBoxContainer)
                        Titulo (Label) · %único, texto "Libro Contable"
                        Espaciador (Control) · H: Expand+Fill
                        BotonMesAnterior (Button) · %único, texto "<"
                        SelectorMes (OptionButton) · %único, min (170, 48)
                        SelectorAnio (OptionButton) · %único, min (110, 48)
                        BotonMesSiguiente (Button) · %único, texto ">"
                        BotonHoy (Button) · %único, texto "Hoy"
                        IndicadorCerrado (PanelContainer) · %único, oculto
                            EtiquetaCerrado (Label) · %único, texto "MES CERRADO"
                        BotonCerrarContabilidad (Button) · %único, texto "Cerrar Contabilidad"
                    Filtros (HBoxContainer)
                        Buscador (LineEdit) · %único, H: Expand+Fill
                        FiltroCategoria (OptionButton) · %único, min (280, 48)
                        BotonLimpiarFiltros (Button) · %único, texto "Limpiar filtros"
                        BotonCategorias (Button) · %único, texto "Categorías"
            BandaKpi (GridContainer) · %único, columns=4
                KpiSaldoAnterior (PanelContainer) · %único, H: Expand+Fill
                    Contenido (VBoxContainer)
                        TituloKpiSaldoAnterior (Label) · %único, texto "SALDO ANTERIOR"
                        ValorSaldoAnterior (Label) · %único, texto "0,00 €"
                KpiIngresos (PanelContainer) · %único, H: Expand+Fill
                    Contenido (VBoxContainer)
                        TituloKpiIngresos (Label) · %único, texto "INGRESOS DEL MES"
                        ValorIngresos (Label) · %único, texto "0,00 €"
                KpiGastos (PanelContainer) · %único, H: Expand+Fill
                    Contenido (VBoxContainer)
                        TituloKpiGastos (Label) · %único, texto "GASTOS DEL MES"
                        ValorGastos (Label) · %único, texto "0,00 €"
                KpiSaldoActual (PanelContainer) · %único, H: Expand+Fill
                    Contenido (VBoxContainer)
                        TituloKpiSaldoActual (Label) · %único, texto "SALDO ACTUAL"
                        ValorSaldoActual (Label) · %único, texto "0,00 €"
                        BalanceMes (Label) · %único, texto "Balance del mes: 0,00 €"
            AreaLibros (BoxContainer) · %único, V: Expand+Fill
                LibroIngresos (PanelContainer) · %único, H: Expand+Fill, V: Expand+Fill
                    Contenido (VBoxContainer)
                        CabeceraIngresos (PanelContainer) · %único
                            Fila (HBoxContainer)
                                TituloIngresos (Label) · %único, texto "INGRESOS (Debe)"
                                TotalIngresos (Label) · %único, H: Expand+Fill, texto "Total: 0,00 €"
                                BotonAnadirIngreso (Button) · %único, texto "+ Añadir Ingreso"
                        MargenColumnas (MarginContainer)
                            ColumnasIngresos (HBoxContainer) · %único
                                ColFecha (Label) · texto "Fecha"
                                ColConcepto (Label) · H: Expand+Fill, texto "Concepto · Categoría"
                                ColImporte (Label) · texto "Importe"
                                ColAcciones (Control)
                        Desplazamiento (ScrollContainer) · V: Expand+Fill
                            ListaIngresos (VBoxContainer) · %único, H: Expand+Fill
                LibroGastos (PanelContainer) · %único, H: Expand+Fill, V: Expand+Fill
                    Contenido (VBoxContainer)
                        CabeceraGastos (PanelContainer) · %único
                            Fila (HBoxContainer)
                                TituloGastos (Label) · %único, texto "GASTOS (Haber)"
                                TotalGastos (Label) · %único, H: Expand+Fill, texto "Total: 0,00 €"
                                BotonAnadirGasto (Button) · %único, texto "+ Añadir Gasto"
                        MargenColumnas (MarginContainer)
                            ColumnasGastos (HBoxContainer) · %único
                                ColFecha (Label) · texto "Fecha"
                                ColConcepto (Label) · H: Expand+Fill, texto "Concepto · Categoría"
                                ColImporte (Label) · texto "Importe"
                                ColAcciones (Control)
                        Desplazamiento (ScrollContainer) · V: Expand+Fill
                            ListaGastos (VBoxContainer) · %único, H: Expand+Fill
    TemporizadorBusqueda (Timer) · %único
    ModalAsiento (Instancia de Asiento.tscn) · %único, Full Rect, oculto
    ModalCategorias (Instancia de Categorias.tscn) · %único, Full Rect, oculto
    ModalExportar (Instancia de Exportar.tscn) · %único, Full Rect, oculto
    DialogoConfirmacion (ConfirmationDialog) · %único
    DialogoAviso (AcceptDialog) · %único
```

### FilaAsiento.tscn

```
FilaAsiento (PanelContainer) · H: Expand+Fill, min (0, 56), script
    Columnas (HBoxContainer)
        Fecha (Label) · %único, texto "01/01/2026"
        Detalle (VBoxContainer) · H: Expand+Fill
            Concepto (Label) · %único, texto "Concepto"
            Categoria (Label) · %único, texto "Categoría"
        Importe (Label) · %único, texto "0,00 €"
        Acciones (HBoxContainer) · %único
            BotonEditar (Button) · %único, texto "Editar"
            BotonEliminar (Button) · %único, texto "Borrar"
            Candado (Label) · %único, H: Expand+Fill, oculto, texto "Cerrado"
```

### ModalAsiento.tscn

```
ModalAsiento (Control) · Full Rect, script
    Velo (Panel) · %único, Full Rect
    Centro (CenterContainer) · Full Rect
        Ventana (PanelContainer) · %único
            Contenido (VBoxContainer)
                Titulo (Label) · %único, texto "Nuevo asiento"
                Formulario (GridContainer) · %único, columns=2
                    EtiquetaFecha (Label) · texto "Fecha"
                    FilaFecha (HBoxContainer) · H: Expand+Fill
                        CampoFecha (LineEdit) · %único, H: Expand+Fill
                        BotonHoy (Button) · %único, texto "Hoy"
                    EtiquetaCategoria (Label) · texto "Categoría"
                    SelectorCategoria (OptionButton) · %único, H: Expand+Fill
                    EtiquetaConcepto (Label) · texto "Concepto"
                    CampoConcepto (LineEdit) · %único, H: Expand+Fill
                    EtiquetaImporte (Label) · texto "Importe (€)"
                    CampoImporte (LineEdit) · %único, H: Expand+Fill
                    EtiquetaNotas (Label) · texto "Notas"
                    CampoNotas (TextEdit) · %único, H: Expand+Fill
                Errores (Label) · %único, oculto
                Botones (HBoxContainer)
                    BotonCancelar (Button) · %único, texto "Cancelar"
                    BotonGuardar (Button) · %único, texto "Guardar"
```

### ModalCategorias.tscn

```
ModalCategorias (Control) · Full Rect, script
    Velo (Panel) · %único, Full Rect
    Centro (CenterContainer) · Full Rect
        Ventana (PanelContainer) · %único
            Contenido (VBoxContainer)
                Titulo (Label) · %único, texto "Gestionar Categorías"
                SelectorTipo (HBoxContainer)
                    BotonTipoIngresos (Button) · %único, H: Expand+Fill, texto "Ingresos"
                    BotonTipoGastos (Button) · %único, H: Expand+Fill, texto "Gastos"
                Desplazamiento (ScrollContainer) · min (0, 380)
                    Lista (VBoxContainer) · %único, H: Expand+Fill
                NuevaCategoria (HBoxContainer)
                    CampoNuevaCategoria (LineEdit) · %único, H: Expand+Fill
                    BotonCrear (Button) · %único, texto "+ Añadir"
                Errores (Label) · %único, oculto
                Pie (HBoxContainer)
                    BotonCerrar (Button) · %único, texto "Cerrar"
```

### ModalExportar.tscn

```
ModalExportar (Control) · Full Rect, script
    Velo (Panel) · %único, Full Rect
    Centro (CenterContainer) · Full Rect
        Ventana (PanelContainer) · %único
            Contenido (VBoxContainer)
                Titulo (Label) · %único, texto "Cerrar Contabilidad / Exportar Excel"
                Subtitulo (Label) · %único, texto "Período seleccionado"
                Separador1 (HSeparator)
                EncabezadoPeriodo (Label) · %único, texto "ESTADO DEL PERÍODO (CIERRE / AUDITORÍA)"
                FilaMes (HBoxContainer)
                    EstadoMes (Label) · %único, H: Expand+Fill
                    BotonAlternarMes (Button) · %único, texto "Cerrar mes"
                FilaAnio (HBoxContainer)
                    EstadoAnio (Label) · %único, H: Expand+Fill
                    BotonAlternarAnio (Button) · %único, texto "Cerrar año"
                Separador2 (HSeparator)
                EncabezadoExportar (Label) · %único, texto "EXPORTAR A EXCEL (.xlsx)"
                BotonExportarAnio (Button) · %único, min (0, 56), texto "Exportar Libro del Año"
                DescripcionAnio (Label) · %único
                BotonExportarHistorico (Button) · %único, min (0, 56), texto "Exportar Histórico Completo"
                DescripcionHistorico (Label) · %único, texto "Contabilidad_Historico_Completo.xlsx · Resumen general y una pestaña por cada mes registrado."
                Resultado (Label) · %único, oculto
                FilaResultado (HBoxContainer)
                    BotonAbrirCarpeta (Button) · %único, oculto, texto "Abrir carpeta"
                    BotonPermisoAndroid (Button) · %único, oculto, texto "Permitir guardar en Documentos"
                Pie (HBoxContainer)
                    BotonCerrar (Button) · %único, texto "Cerrar"
```

## Señales y eventos

| Emisor (nodo / clase) | Señal o evento | Receptor | Acción |
|---|---|---|---|
| `%BotonMesAnterior` / `%BotonMesSiguiente` | `pressed` | MainController | Mes anterior/siguiente, cruzando el año |
| `%BotonHoy` | `pressed` | MainController | Vuelve al mes en curso |
| `%SelectorMes` / `%SelectorAnio` | `item_selected` | MainController | Cambia el período visible |
| `%Buscador` | `text_changed` | MainController | Reinicia `%TemporizadorBusqueda` (0,3 s, para no consultar en cada tecla) |
| `%TemporizadorBusqueda` | `timeout` | MainController | Refresca los libros con el texto buscado |
| `%FiltroCategoria` | `item_selected` | MainController | Filtra ambos libros por categoría |
| `%BotonLimpiarFiltros` | `pressed` | MainController | Vacía la búsqueda y el filtro |
| `%BotonCategorias` | `pressed` | MainController | Abre `ModalCategorias` |
| `%BotonCerrarContabilidad` | `pressed` | MainController | Abre `ModalExportar` con el período visible |
| `%BotonAnadirIngreso` / `%BotonAnadirGasto` | `pressed` | MainController | Abre `ModalAsiento` en modo alta |
| `Main` (Control) | `resized` | MainController | Disposición compacta (< 1100 px o vertical): KPI 2×2 y libros apilados |
| `Main` | `NOTIFICATION_WM_GO_BACK_REQUEST` | MainController | Botón Atrás de Android: cierra el modal abierto o sale |
| `FilaAsiento` | `EditarSolicitado(AsientoContable)` (evento C#) | MainController | Abre `ModalAsiento` en modo edición |
| `FilaAsiento` | `EliminarSolicitado(AsientoContable)` (evento C#) | MainController | Pide confirmación en `%DialogoConfirmacion` |
| `FilaAsiento` | `mouse_entered` / `mouse_exited` | FilaAsientoController | Resalta la fila (hover) |
| `%DialogoConfirmacion` | `confirmed` | MainController | Elimina el asiento y refresca |
| `ModalAsiento` | `AsientoGuardado(AsientoContable)` (evento C#) | MainController | Navega al mes del asiento y refresca |
| `ModalAsiento` · `%CampoFecha`, `%CampoConcepto`, `%CampoImporte` | `text_submitted` | ModalAsientoController | Intro = Guardar |
| `ModalAsiento` · `%BotonHoy` / `%BotonGuardar` / `%BotonCancelar` | `pressed` | ModalAsientoController | Fecha por defecto / validar y guardar / cerrar |
| `ModalCategorias` | `CategoriasCambiadas` (evento C#) | MainController | Recarga el filtro de categorías y los libros |
| `ModalCategorias` · `%BotonTipoIngresos` / `%BotonTipoGastos` | `pressed` | ModalCategoriasController | Cambia la lista mostrada |
| `ModalCategorias` · fila dinámica (LineEdit, Guardar, Activar/Desactivar) | `text_changed`, `text_submitted`, `pressed` | ModalCategoriasController | Renombrar y activar/desactivar |
| `ModalCategorias` · `%BotonCrear` / `%CampoNuevaCategoria` | `pressed` / `text_submitted` | ModalCategoriasController | Crea la categoría |
| `ModalExportar` | `PeriodosCambiados` (evento C#) | MainController | Refresca KPI, candados y botones |
| `ModalExportar` · `%BotonAlternarMes` / `%BotonAlternarAnio` | `pressed` | ModalExportarController | Cierra o reabre el mes o el año |
| `ModalExportar` · `%BotonExportarAnio` / `%BotonExportarHistorico` | `pressed` | ModalExportarController | Genera el `.xlsx` en segundo plano |
| `ModalExportar` · `%BotonAbrirCarpeta` (solo PC) | `pressed` | ModalExportarController | `OS.ShellShowInFileManager` |
| `ModalExportar` · `%BotonPermisoAndroid` (solo Android) | `pressed` | ModalExportarController | Solicita «Acceso a todos los archivos» |
| Cualquier modal | acción `ui_cancel` (Esc) | ModalBase | Cierra el modal |
