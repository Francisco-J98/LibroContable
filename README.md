# Libro Contable Personal · Godot 4.8 (.NET)

Contabilidad personal offline (PC + tablet Samsung Android): libro mayor de caja única con
**INGRESOS (Debe)** y **GASTOS (Haber)**, arrastre continuo de saldo entre meses y años, cierre
contable y exportación a Excel con gráficos nativos.

## Árbol de directorios

```
LibroContable/
├── project.godot                  ← Configuración Godot 4.8 (autoload DatabaseManager, tablet horizontal)
├── LibroContable.sln              ← Solución (Debug / ExportDebug / ExportRelease)
├── LibroContable.csproj           ← .NET 10, Nullable + ImplicitUsings, NuGet SQLite + OpenXML
├── README.md
├── .gitignore
├── Utils/
│   └── Utilidades.cs              ← Fase 1 · Paleta, StyleBoxFlat, tema, euros es-ES, parseo, fechas, validación, rutas
├── Models/
│   └── ModelosContables.cs        ← Fase 1 · Enums, PeriodoContable, AsientoContable, Categoria, ResumenMensual…
├── Database/
│   └── DatabaseManager.cs         ← Fase 1 · Autoload SQLite: esquema v1, índices, triggers, transacciones
├── Services/
│   ├── ContabilidadService.cs     ← Fase 2 · Saldos arrastrados, filtros, CRUD, cierre/reapertura
│   └── ExcelExportService.cs      ← Fase 2 · .xlsx por año o histórico, fórmulas y gráficos nativos
├── UI/
│   ├── ModalBase.cs               ← Fase 3 · Velo, apertura/cierre, Esc y Atrás comunes a los modales
│   ├── MainController.cs          ← Fase 3 · Barra superior, KPI, libros, navegación, filtros
│   ├── FilaAsientoController.cs   ← Fase 3 · Fila cebra con Editar/Borrar o candado
│   ├── ModalAsientoController.cs  ← Fase 3 · Alta/edición con validación
│   ├── ModalCategoriasController.cs ← Fase 3 · Crear, renombrar, activar/desactivar
│   └── ModalExportarController.cs ← Fase 3 · Cierre/reapertura y exportación Excel
├── Scenes/
│   ├── Main.tscn                  ← Fase 3 (escena principal)
│   ├── FilaAsiento.tscn
│   ├── ModalAsiento.tscn
│   ├── ModalCategorias.tscn
│   └── ModalExportar.tscn
└── Docs/
    ├── JERARQUIA_ESCENAS.md       ← Fase 3 · Árbol de nodos, layout y señales
    └── EXPORTACION_ANDROID_PC.md  ← Fase 3 · Checklist de exportación tablet Samsung y PC
```

En tiempo de ejecución la base de datos vive en `user://libro_contable.db`
(`OS.GetUserDataDir()`); en Windows es `%APPDATA%\Godot\app_userdata\Libro Contable\`.

## Puesta en marcha (Fase 1)

1. Instala **Godot 4.8 .NET** y el **SDK de .NET 10** (Godot 4.8 exige `net10.0`).
2. Copia esta carpeta y ábrela con *Importar* en el gestor de proyectos de Godot.
   Godot ajusta automáticamente la versión de `Godot.NET.Sdk` del `.csproj` a la de tu editor.
3. Pulsa **Build** (icono del martillo) o ejecuta `dotnet build` en la carpeta.
4. El autoload `DatabaseManager` ya está registrado en `project.godot`: al ejecutar cualquier escena
   crea la base de datos, el esquema y las 20 categorías iniciales.

## Fase 2: servicios

- `ContabilidadService`: categorías (crear, renombrar, activar/desactivar con al menos una activa por tipo),
  asientos (registrar, editar, eliminar solo en meses abiertos), filtros por mes/año/tipo/categoría/texto,
  resúmenes con arrastre continuo (`ObtenerResumenMensual`, `ObtenerResumenAnual`, `ObtenerResumenHistorico`),
  cierre/reapertura de mes o año completo y `PrepararDatosExportacion`.
- `ExcelExportService.Exportar(modo, anio)` devuelve la ruta del `.xlsx` generado:
  - Pestaña `Resumen Anual YYYY` / `Resumen General`: tabla mes a mes con fórmulas enlazadas a cada hoja
    mensual (`='2026-01'!$B$6`), saldo encadenado (`=F5`), fila de totales con `SUM` y gráfico combinado
    (columnas Ingresos/Gastos + línea de Saldo Acumulado).
  - Pestañas `YYYY-MM`: cuadro `Saldo Inicial + Ingresos − Gastos = Saldo Final` (el saldo inicial enlaza
    al saldo final de la hoja del mes anterior), tablas INGRESOS y GASTOS con totales `SUM`, desglose por
    categoría con `SUMIF` y dos gráficos nativos (Ingresos vs. Gastos y desglose por categoría).
  - Pestañas en ámbar para meses cerrados, sin líneas de cuadrícula, anchos de columna autoajustados.

## Fase 3: interfaz

- Modo oscuro ejecutivo aplicado íntegramente desde `Utilidades.cs` (tema global + overrides); las escenas no
  contienen colores.
- Disposición responsiva: en horizontal, 4 KPI y libros 50/50; con menos de 1100 px o en vertical, KPI 2×2 y libros
  apilados. Todos los controles táctiles miden al menos 48×48 px.
- Botón Atrás de Android y Esc en PC cierran el modal abierto. La exportación corre en segundo plano.
- Probado en Godot 4.8 beta 5 (.NET): flujo completo sin errores (alta con validación, edición, categorías,
  cierre de mes, búsqueda, exportación y disposición vertical).

## Decisiones técnicas clave

- **Dinero exacto:** importes como céntimos `INTEGER` en SQLite y `decimal` en C#. Open XML recibe los
  números como texto, así que celdas y gráficos se escriben con `Utilidades.ValorNumericoExcel` directamente
  desde `decimal`: la aplicación no convierte nunca un importe a `double`.
- **Integridad en el motor:** `CHECK` de fecha/mes/año coherentes, importes enteros positivos,
  triggers que bloquean altas/ediciones/borrados en meses cerrados y que impiden usar una categoría
  de Gastos en un Ingreso (y viceversa). Las categorías con asientos no se pueden borrar, solo desactivar.
- **Arrastre de saldo:** `ObtenerTotalesAcumuladosAntesDe(periodo)` suma todo lo anterior, sin
  importar el año; el saldo final de diciembre es siempre el inicial de enero siguiente.
  Para un saldo de partida, registra un ingreso en la categoría **Saldo de Apertura**.
- **Formato es-ES sin ICU:** el formato `1.234,56 €` y la búsqueda sin tildes están implementados en
  `Utilidades.cs`, así que el resultado es idéntico en PC y en Android.
- **Excel:** `DocumentFormat.OpenXml` (SDK oficial de Microsoft, MIT, 100 % gestionado) en lugar de
  NPOI, porque NPOI arrastra librerías de imagen con avisos de seguridad sin parche en su rama
  gestionada y depende de fuentes del sistema para autoajustar columnas, que fallan en Android.