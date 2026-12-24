# SnapTools

App nativa de Windows para capturar, anotar, censurar y guardar capturas de pantalla.
Ligera, rápida, privada y siempre a mano en la bandeja del sistema. En español y en inglés.

![Editor de SnapTools con una flecha, un rectángulo, dos contadores y una zona censurada](docs/img/editor.png)

> **Estado:** 1.0.0-alpha.1, versión de prueba todavía sin publicar. Las fases 0-5 del [plan](plan-desarrollo.md) están
> hechas; faltan la firma y las [pruebas manuales](docs/testing-matrix.md) en otros equipos.
> El detalle está en el [registro de avance](docs/progress.md) y en los [cambios](CHANGELOG.md).

## Qué hace

- **Captura** una región, una ventana (también tapada o minimizada), un monitor o todos, con temporizador si hace
  falta: se elige en una barra al empezar. Lupa con el color de cada píxel, imán a los bordes de las ventanas y
  repetición de la última región.
- **Anota** con flechas, formas, texto, resaltador, contadores numerados y foco. Todo se puede volver a editar.
- **Censura** con pixelado, desenfoque o caja sólida. En lo que copias o guardas no quedan los píxeles originales.
- **Guarda** en PNG, JPEG, WebP o BMP, copia, arrastra a otra aplicación o fija la imagen en pantalla.
- **Copia el texto** de una captura (OCR) sin enviar nada a ningún sitio.
- **Historial** con búsqueda y recuperación del trabajo tras un cierre inesperado.
- Se maneja entera **con el teclado** ([guía de atajos](docs/shortcuts.md)) y con lector de pantalla.

Al abrirla, una ventana pequeña elige qué capturar y con cuántos segundos de espera:

![Ventana principal, con los botones de nueva captura, tipo, espera y texto](docs/img/principal.png)

Al empezar una captura, la barra de arriba elige el modo:

![Inicio de una captura, con la barra de modos, la ayuda y la lupa](docs/img/modos.png)

Con algo seleccionado, otra barra copia, guarda, edita, extrae el texto o fija la imagen:

![Selección de una ventana, con la lupa, el tamaño y la barra de acciones](docs/img/overlay.png)

En reposo ocupa unos 6 MB de memoria: el editor es un proceso aparte que solo existe mientras se usa.

## Privacidad

SnapTools no recoge datos y solo se conecta a internet para buscar versiones nuevas en GitHub, algo que se puede
desactivar. Qué guarda en tu equipo, dónde y cómo borrarlo:
[aviso de privacidad](docs/privacy.md).

## Instalar

Aún no hay descargas. Mientras tanto se puede [compilar](#desarrollo): `packaging/build.ps1` deja en `artifacts` un
ZIP portable listo para usar: extráelo y abre `SnapTools.exe` dentro de la carpeta `SnapTools`. Es para Windows 11 y Windows 10 desde la versión 2004, de 64 bits (en Windows 10 aún
no se ha probado).

El programa no está firmado, así que Windows puede avisar de que «protegió su PC» la primera vez. Comprueba que lo
has bajado de la página oficial y que su SHA-256 es el de `SHA256SUMS.txt`; después, *Más información → Ejecutar de
todas formas*. Si tienes activado el *Control inteligente de aplicaciones*, Windows puede bloquearlo sin dar esa opción.

La versión portable guarda todo en su propia carpeta. Si borras `portable.flag`, usa tu perfil de Windows.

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

Crea el ZIP portable, el MSIX y `SHA256SUMS.txt`. Con `-Certificate` firma el ejecutable y el MSIX; sin él, el MSIX
solo sirve para revisarlo, porque Windows no deja instalarlo.

Las pruebas de humo usan el programa ya publicado, en un escritorio de Windows aparte que no se ve. No puede haber
otro SnapTools en marcha:

```powershell
$env:SNAPTOOLS_EXE = Resolve-Path artifacts/publish/SnapTools.exe
dotnet test --project tests/SnapTools.Smoke.Tests -c Release
```

### Publicar una versión

1. Cambiar la versión en `Directory.Build.props` y añadir su sección a `CHANGELOG.md`.
2. Subir la etiqueta `v<versión>`. `release.yml` prueba, empaqueta y crea un **borrador** en GitHub Releases.
3. Revisar el borrador, publicarlo y enviar los manifiestos de winget que quedan como artefacto.

Para firmar hacen falta los secretos `SIGNING_PFX` (en Base64) y `SIGNING_PFX_PASSWORD` en el entorno `release`.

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

Las decisiones de arquitectura están en [docs/adr](docs/adr/README.md).

## Licencia

[MIT](LICENSE). Componentes de terceros: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
