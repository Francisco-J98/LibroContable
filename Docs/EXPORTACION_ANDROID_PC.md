# Checklist de exportación · Godot 4.8 (.NET) · tablet Samsung (Android) y PC

## 0. Común (una sola vez)

- [ ] Godot **4.8 .NET**, la misma versión exacta (estable o beta) en el editor y en las plantillas de exportación.
- [ ] **SDK de .NET 10** instalado (`dotnet --list-sdks` debe mostrar `10.0.x`).
- [ ] *Editor → Manage Export Templates → Download and Install* (plantillas .NET de la misma versión).
- [ ] Abrir `LibroContable.sln` / el proyecto. Si Godot solo cambia la línea `Sdk="Godot.NET.Sdk/…"` del `.csproj`
      para igualarla a la versión de tu editor, **acéptalo**; no restaures la versión anterior de esa línea. El resto del
      `.csproj` (paquetes y el target `IncluirSqliteNativoAndroid`) debe mantenerse tal cual.
- [ ] Pulsar **Build** (martillo). Ejecutar con F5 y comprobar que la consola muestra
      `[DatabaseManager] Base de datos lista (esquema v1)`.
- [ ] *Project → Export…* → crea los presets (Godot genera `export_presets.cfg`; no lo subas a ningún sitio si
      contiene rutas o contraseñas del keystore).

## 1. Android · tablet Samsung

### Herramientas
- [ ] **JDK 17** (Temurin/OpenJDK).
- [ ] **Android SDK** con `platform-tools`, `build-tools` y `cmdline-tools` recientes (desde Android Studio → SDK Manager).
- [ ] *Editor Settings → Export → Android*: rutas de **Java SDK** y **Android SDK**.
- [ ] Keystore de depuración: Godot lo crea solo. Para una versión «release» propia:
      `keytool -genkeypair -v -keystore librocontable.keystore -alias librocontable -keyalg RSA -keysize 2048 -validity 10000`
      y configúralo en el preset (*Keystore → Release*).

### Preset «Android»
- [ ] **Architectures**: activar **arm64-v8a** y desactivar **armeabi-v7a** y x86. C# en Android solo admite 64 bits.
      Las tablets Samsung actuales son arm64.
- [ ] **Package → Unique Name**: un identificador propio, por ejemplo `org.librocontable.app` (no se puede cambiar
      después sin perder los datos de la app instalada).
- [ ] **Package → Name**: `Libro Contable`. **Version → Code** (entero que sube en cada versión) y **Name** (`1.0.0`).
- [ ] **Screen**: la orientación es *Sensor Landscape* (horizontal, girando 180° con la tablet; ya en `project.godot`).
      *Immersive Mode* opcional.
- [ ] **SQLite nativo**: el `.csproj` añade `libe_sqlite3.so` (arm64-v8a) al APK automáticamente. Puedes comprobarlo
      abriendo el APK como ZIP: debe existir `lib/arm64-v8a/libe_sqlite3.so`. Si falta, la app muestra al arrancar
      «No se pudo abrir la base de datos de la aplicación».
- [ ] **User Data Backup → Allow**: **activado**, para que la copia de seguridad de Android/Samsung Cloud incluya
      `libro_contable.db`.
- [ ] **Gradle Build**: no es necesario (se usa la plantilla precompilada).

### Permisos
| Permiso | ¿Necesario? | Motivo |
|---|---|---|
| Ninguno | — | **SQLite** vive en `user://` (`/data/data/<paquete>/files`), almacenamiento privado sin permisos. |
| `MANAGE_EXTERNAL_STORAGE` («Acceso a todos los archivos») | Recomendado | Para guardar los `.xlsx` en `Documentos/LibroContable`, visible desde *Mis archivos* de Samsung y para compartirlos por correo o Drive. Sin él, el Excel se guarda en la carpeta interna de la app y el modal ofrece concederlo. |
| `WRITE_EXTERNAL_STORAGE` / `READ_EXTERNAL_STORAGE` | No | Android 11+ los ignora para Documentos. |
| `INTERNET` | **No** | La app es 100 % offline. Mantenlo desactivado. |

- [ ] Marca **Permissions → Manage External Storage** en el preset.
- [ ] En la tablet, la primera vez: *Cerrar Contabilidad → Exportar…*. Si avisa de la carpeta interna, pulsa
      **Permitir guardar en Documentos**, activa el interruptor y vuelve a exportar.

### Instalación y pruebas en la tablet
- [ ] Activar *Opciones de desarrollador → Depuración USB* y conectar por USB (o usar *One-click deploy* de Godot).
- [ ] Exportar APK → `adb install -r LibroContable.apk`.
- [ ] Probar: alta, edición y borrado de asientos; cierre y reapertura de un mes; botón **Atrás** (debe cerrar el
      modal abierto antes de salir); teclado numérico al escribir importes; giro de pantalla (disposición compacta
      en vertical); exportar año e histórico y abrir el `.xlsx` en Excel para Android.
- [ ] **Importante**: desinstalar la app borra la base de datos. Antes de desinstalar o cambiar de tablet, exporta el
      histórico completo y copia `libro_contable.db` (con `adb backup` o desde la copia de seguridad del sistema).

## 2. PC (Windows / Linux)

- [ ] Preset **Windows Desktop** (x86_64) y/o **Linux** (x86_64).
- [ ] Al exportar, Godot crea junto al ejecutable la carpeta `data_LibroContable_<plataforma>_x86_64` con las DLL de
      .NET, SQLite (`e_sqlite3`) y Open XML. **Distribuye siempre el ejecutable junto con esa carpeta.**
- [ ] Base de datos: `%APPDATA%\Godot\app_userdata\Libro Contable\libro_contable.db` (Windows) o
      `~/.local/share/godot/app_userdata/Libro Contable/` (Linux). Si prefieres `%APPDATA%\LibroContable`, activa
      *Application → Config → Use Custom User Dir* en el proyecto **antes** de empezar a usar la app.
- [ ] Excel: se guarda en `Documentos\LibroContable\` y el botón **Abrir carpeta** la abre en el explorador.
- [ ] Windows SmartScreen puede avisar al ser un ejecutable sin firmar: *Más información → Ejecutar de todas formas*.

## 3. Verificación final

- [ ] Consola sin errores al arrancar.
- [ ] El saldo final de diciembre coincide con el saldo anterior de enero del año siguiente.
- [ ] Un mes cerrado muestra «MES CERRADO», bloquea Añadir/Editar/Borrar y su pestaña sale en ámbar en el Excel.
- [ ] El Excel abre sin avisos de reparación, las fórmulas recalculan y los gráficos se actualizan al editar un importe.
