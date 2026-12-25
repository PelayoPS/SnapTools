# SnapTools

**Español** · [English](README.en.md)

App nativa de Windows para capturar, anotar, censurar y guardar capturas de pantalla.
Ligera, rápida, privada y siempre a mano en la bandeja del sistema. Gratuita, de código abierto y en español e inglés.

![Editor de SnapTools con una flecha, un rectángulo, dos contadores y una zona censurada](docs/img/editor.png)

> **Estado:** 1.0.0-alpha.1, versión de prueba. Aún no se ha probado en otros equipos y no está firmada.
> Las novedades de cada versión están en los [cambios](CHANGELOG.md).

[Qué hace](#qué-hace) · [Requisitos](#requisitos) · [Instalar](#instalar) · [Primeros pasos](#primeros-pasos) ·
[Privacidad](#privacidad) · [Ayuda](#ayuda-y-errores) · [Desarrollo](#desarrollo) · [Aviso legal](#aviso-legal)

## Qué hace

- **Captura** una región, una ventana (también tapada o minimizada), un monitor o todos, con temporizador si hace
  falta. Lupa con el color de cada píxel, imán a los bordes de las ventanas y repetición de la última región.
- **Anota** con flechas, formas, texto, resaltador, contadores numerados y foco. Todo se puede volver a editar.
- **Censura** con pixelado, desenfoque o caja sólida. En lo que copias o guardas no quedan los píxeles originales.
- **Guarda** en PNG, JPEG, WebP o BMP, copia, arrastra a otra aplicación o fija la imagen en pantalla.
- **Copia el texto** de una captura (OCR) sin enviar nada a ningún sitio.
- **Historial** con búsqueda y recuperación del trabajo tras un cierre inesperado.
- Se maneja entera **con el teclado** ([guía de atajos](docs/shortcuts.md)) y con lector de pantalla.

En reposo ocupa unos 6 MB de memoria: el editor es un proceso aparte que solo existe mientras se usa.

## Requisitos

- Windows 11, o Windows 10 desde la versión 2004 (compilación 19041). En Windows 10 aún no se ha probado.
- Procesador de 64 bits (x64).
- Para copiar texto, un idioma de Windows que tenga reconocimiento óptico de caracteres.

No necesita permisos de administrador ni instalar nada más.

## Instalar

1. Descarga `SnapTools-<versión>-portable-win-x64.zip` de la página de [versiones](../../releases). Si todavía no hay
   ninguna, se puede [compilar](#desarrollo).
2. Extráelo donde quieras y abre `SnapTools.exe`, dentro de la carpeta `SnapTools`.

**El programa no está firmado**, así que Windows puede avisar de que «protegió su PC» la primera vez. Antes de seguir,
comprueba que lo has bajado de esta página y que su SHA-256 es el que aparece en `SHA256SUMS.txt`:

```powershell
Get-FileHash .\SnapTools-*-portable-win-x64.zip
```

Si coincide, elige *Más información → Ejecutar de todas formas*. Con el *Control inteligente de aplicaciones*
activado, Windows puede bloquearlo sin dar esa opción.

La versión portable guarda todo en su propia carpeta. Si borras `portable.flag`, usa tu perfil de Windows.

**Actualizar:** sal de SnapTools, extrae la versión nueva en otra carpeta y copia en ella las carpetas `Data` y
`Captures` de la anterior.

**Desinstalar:** desactiva *Iniciar con Windows* si lo tenías activado, sal de SnapTools y borra su carpeta. Dentro
están también tu historial y las capturas de `Captures`: guarda antes las que quieras conservar.

## Primeros pasos

Al abrirla, una ventana pequeña elige qué capturar y con cuántos segundos de espera:

![Ventana principal, con los botones de nueva captura, tipo, espera y texto](docs/img/principal.png)

Al empezar una captura, la barra de arriba elige el modo:

![Inicio de una captura, con la barra de modos, la ayuda y la lupa](docs/img/modos.png)

Con algo seleccionado, otra barra copia, guarda, edita, extrae el texto o fija la imagen:

![Selección de una ventana, con la lupa, el tamaño y la barra de acciones](docs/img/overlay.png)

Los atajos más útiles, que se pueden cambiar en la configuración:

| Atajo | Qué hace |
|---|---|
| `Impr Pant` o `Ctrl+Mayús+S` | Capturar una región |
| `Alt+Impr Pant` | Capturar una ventana |
| `Ctrl+Impr Pant` | Capturar el monitor en el que está el ratón |
| `Ctrl+Mayús+O` | Copiar el texto de una región |
| `Ctrl+Mayús+H` | Abrir el historial |

El resto está en la [guía de atajos](docs/shortcuts.md).

## Privacidad

SnapTools no recoge datos: no hay cuentas, telemetría ni anuncios, y tus capturas no salen de tu equipo si tú no las
compartes. Solo se conecta a internet para buscar versiones nuevas en GitHub, una vez por semana, y se puede desactivar. Al hacerlo, GitHub
recibe tu dirección IP, como al visitar cualquier página.

El **historial** guarda en tu equipo las últimas capturas tal como se hicieron, sin censurar. Se puede limitar,
borrar o desactivar en *Configuración → Historial*.

Qué guarda, dónde y cómo borrarlo: [aviso de privacidad](docs/privacy.md).

## Ayuda y errores

- **Errores y sugerencias:** abre una [incidencia](../../issues/new/choose), en español o en inglés. Es pública: tapa
  antes lo que no quieras enseñar.
- **Fallos de seguridad:** no los publiques en una incidencia. Usa el
  [aviso privado](../../security/advisories/new).

Es un proyecto personal, sin soporte garantizado ni plazos de respuesta. Solo se corrige la última versión.

## Desarrollo

Hace falta:

- .NET SDK 10.0.405 (fijado en `global.json`);
- Visual Studio 2026 o sus Build Tools con la carga de trabajo **C++**, que necesita Native AOT.

```powershell
dotnet build src/SnapTools.App/SnapTools.App.csproj
dotnet test --project tests/SnapTools.Core.Tests
dotnet test --project tests/SnapTools.Effects.Tests
```

### Empaquetar

```powershell
pwsh packaging/build.ps1
```

Deja en `artifacts` el ZIP portable, el MSIX y `SHA256SUMS.txt`. Con `-Certificate` firma el ejecutable y el MSIX; sin
él, el MSIX solo sirve para revisarlo, porque Windows no deja instalarlo.

Las pruebas de humo usan el programa ya publicado, en un escritorio de Windows aparte que no se ve. No puede haber
otro SnapTools en marcha:

```powershell
$env:SNAPTOOLS_EXE = Resolve-Path artifacts/publish/SnapTools.exe
dotnet test --project tests/SnapTools.Smoke.Tests -c Release
```

### Publicar una versión

1. Cambiar la versión en `Directory.Build.props` y añadir su sección a `CHANGELOG.md`.
2. Subir la etiqueta `v<versión>`. `release.yml` prueba, empaqueta y crea un **borrador** en GitHub Releases.
3. Revisar el borrador y publicarlo. Si la versión va firmada, enviar también los manifiestos de winget que quedan
   como artefacto.

Para firmar hacen falta los secretos `SIGNING_PFX` (en Base64) y `SIGNING_PFX_PASSWORD` en el entorno `release`. Sin
ellos solo se publica el ZIP.

### Estructura

| Proyecto | Responsabilidad |
|---|---|
| `SnapTools.Core` | Documento, objetos, historial de cambios, geometría y textos (sin dependencias de Windows) |
| `SnapTools.Interop` | Declaraciones Win32 y ventana nativa base |
| `SnapTools.Capture` | Monitores, captura de pantalla y de ventanas |
| `SnapTools.Overlay` | Overlay de selección, avisos e imágenes fijadas (Win32 + GDI) |
| `SnapTools.Effects` | Efectos y renderizador final (Win2D) |
| `SnapTools.Editor` | Editor (WinUI 3 + Win2D) |
| `SnapTools.Services` | Atajos, bandeja, exportación, portapapeles, ajustes, historial, OCR |
| `SnapTools.App` | Ejecutable: proceso residente y proceso de UI |

### Contribuir

Se aceptan cambios. Para algo grande, abre antes una incidencia y lo hablamos. Los comentarios y los mensajes de los
commits van en español; los nombres del código, en inglés. Al enviar un cambio aceptas publicarlo con la
[licencia MIT](LICENSE) y confirmas que tienes derecho a hacerlo.

## Aviso legal

**Licencia.** El código de SnapTools se publica con licencia [MIT](LICENSE): se puede usar, modificar y repartir, también
con fines comerciales, si se conserva el aviso de copyright. Vale el texto en inglés de la licencia; esto es solo un
resumen.

**Componentes de terceros.** El programa compilado incluye componentes con su propia licencia, y Windows App SDK **no es de
código abierto**. Quien use o reparta el programa compilado debe respetar también esas condiciones:
[avisos de terceros](THIRD-PARTY-NOTICES.md). Los textos completos van en la carpeta `licenses` de la descarga.

**Sin garantía.** SnapTools se ofrece gratis y «tal cual», sin garantía de ningún tipo, y sus autores no responden de los
daños que cause su uso, hasta donde lo permita la ley. Nada de esto limita los derechos que la ley no deja excluir.

**Uso responsable.** Tú decides qué capturas y qué compartes. Las capturas pueden contener datos personales, contenido
con derechos de autor o información confidencial de otras personas: respeta la ley y sus derechos. Comprueba siempre
el resultado antes de compartir una imagen censurada.

**Marcas.** Windows, WinUI, .NET, Visual Studio y GitHub son marcas de Microsoft o de sus empresas; las demás
pertenecen a sus dueños y se citan solo para identificar sus productos. SnapTools es un proyecto independiente: no
está hecho, avalado ni patrocinado por ellos, ni tiene relación con otros productos que se llamen igual o parecido.
