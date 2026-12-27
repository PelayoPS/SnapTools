# SnapTools

**Español** · [English](README.en.md)

[![CI](https://github.com/PelayoPS/SnapTools/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/PelayoPS/SnapTools/actions/workflows/ci.yml)
[![Última versión](https://img.shields.io/github/v/release/PelayoPS/SnapTools?include_prereleases&label=versi%C3%B3n)](https://github.com/PelayoPS/SnapTools/releases)

App nativa de Windows para capturar, anotar, censurar y guardar capturas de pantalla.
Ligera, rápida, privada y siempre a mano en la bandeja del sistema. Gratuita, de código abierto y en español e inglés.

![Editor de SnapTools con una flecha, un texto, un rectángulo, un resaltado y dos datos censurados](docs/img/editor.png)

> **Estado:** candidata a la 1.0.0: solo se corregirán fallos hasta la definitiva.
> Aún no se ha probado en otros equipos y no está firmada.
> Las novedades de cada versión están en los [cambios](CHANGELOG.md).

[Qué hace](#qué-hace) · [Requisitos](#requisitos) · [Instalar](#instalar) · [Actualizar](#actualizar) ·
[Guía de uso](#guía-de-uso) · [Privacidad](#privacidad) · [Ayuda](#ayuda-y-errores) · [Desarrollo](#desarrollo) ·
[Aviso legal](#aviso-legal)

## Qué hace

- **Captura** una región, una ventana (también tapada o minimizada), un monitor o todos, con temporizador si hace
  falta. Lupa con el color de cada píxel, imán a los bordes de las ventanas y repetición de la última región.
- **Anota** con flechas, formas, texto, resaltador, contadores numerados y foco. Todo se puede volver a editar.
- **Censura** con caja sólida, mosaico o difuminado. Ninguno se calcula a partir de lo que tapa: en lo que copias o guardas
  no queda ningún rastro.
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

En la página de [versiones](../../releases), en la marcada como *Latest* (o la primera, si no hay ninguna), descarga de
*Assets* uno de estos dos archivos:

| | Instalador | Portable |
|---|---|---|
| Archivo | `SnapTools-<versión>-setup-win-x64.exe` | `SnapTools-<versión>-portable-win-x64.zip` |
| Para empezar | Ábrelo. Queda en el menú Inicio | Extráelo donde quieras y abre `SnapTools.exe`, dentro de la carpeta `SnapTools` |
| Dónde guarda la configuración y el historial | En tu perfil de Windows | En su propia carpeta: se puede llevar en una memoria USB |
| Versiones nuevas | Con el botón *Actualizar* | A mano |

Ninguno necesita permisos de administrador. El instalador solo instala SnapTools para tu usuario.

**El programa no está firmado**, así que Windows puede avisar de que «protegió su PC» la primera vez. Antes de seguir,
comprueba que lo has bajado de esta página y que su SHA-256 es el que aparece en `SHA256SUMS.txt`:

```powershell
Get-FileHash .\SnapTools-*-win-x64.*
```

Si coincide, elige *Más información → Ejecutar de todas formas*. Con el *Control inteligente de aplicaciones*
activado, Windows puede bloquearlo sin dar esa opción.

**Pasar de la portable a la instalada:** desactiva *Iniciar con Windows* en la portable si lo tenías activado y ejecuta
el instalador, que la cerrará si está abierta. La instalada empieza con su propia configuración; la portable sigue en su
carpeta, con su historial, hasta que la borres.

**Desinstalar:**

- **Instalada:** *Configuración de Windows → Aplicaciones → Aplicaciones instaladas*. Pregunta si quieres borrar también
  la configuración y el historial. Las capturas que guardaste se conservan.
- **Portable:** desactiva *Iniciar con Windows* si lo tenías activado, sal de SnapTools y borra su carpeta. Dentro están
  también tu historial y las capturas de `Captures`: guarda antes las que quieras conservar.

## Actualizar

SnapTools mira al abrirse, y como mucho una vez al día, si hay una versión nueva en GitHub y te avisa, pero **no
descarga ni instala nada si no se lo pides**. En la configuración puedes mirarlo en el momento, con *Buscar ahora*, o
desactivar *Buscar versiones nuevas una vez al día*. Con una versión de prueba te avisa también de las demás de prueba;
con una definitiva, solo de las definitivas.

**Instalada:** pulsa *Actualizar* en el aviso, en el icono de la bandeja o en la configuración. SnapTools descarga el
instalador, comprueba que lleva la firma del proyecto, se cierra, se actualiza y se vuelve a abrir. Si tienes algo sin
guardar en el editor, pregunta antes. Conserva la configuración, el historial e *Iniciar con Windows*. También puedes
descargar el instalador nuevo y abrirlo tú.

**Portable:** para pasar a la versión nueva sin perder nada:

1. Descarga su ZIP y extráelo en otra carpeta.
2. Sal de SnapTools desde el icono de la bandeja.
3. Copia las carpetas `Data` (configuración e historial) y `Captures` de la versión anterior a la nueva.
4. Cambia el nombre de la carpeta anterior, por ejemplo a `SnapTools-anterior`. Así, si tenías activado *Iniciar con
   Windows*, pasará a abrir la versión nueva.
5. Abre el `SnapTools.exe` nuevo. Cuando veas que todo está, borra la carpeta anterior.

## Guía de uso

[Empezar](#1-empezar-una-captura) · [Elegir qué capturar](#2-elegir-qué-capturar) · [Con la selección hecha](#3-decidir-qué-hacer-con-ella) ·
[Editor](#4-anotar-en-el-editor) · [Censurar](#5-censurar-datos) · [Guardar](#6-guardar-copiar-y-compartir) ·
[Copiar texto](#7-copiar-el-texto-de-una-imagen) · [Fijar](#8-fijar-una-imagen-en-pantalla) · [Historial](#9-recuperar-capturas-anteriores) ·
[Configuración](#10-ajustarlo-a-tu-gusto)

Las imágenes usan datos inventados. Los números rojos corresponden a la lista que hay debajo de cada una.

### 1. Empezar una captura

Lo más rápido es un atajo, que funciona desde cualquier programa:

| Atajo | Qué hace |
|---|---|
| `Impr Pant` o `Ctrl+Mayús+S` | Capturar una región |
| `Alt+Impr Pant` | Capturar una ventana |
| `Ctrl+Impr Pant` | Capturar el monitor en el que está el ratón |
| `Mayús+Impr Pant` | Repetir la última región |
| `Ctrl+Mayús+T` | Capturar con temporizador |
| `Ctrl+Mayús+O` | Copiar el texto de una región |
| `Ctrl+Mayús+H` | Abrir el historial |

Si `Impr Pant` abre la Herramienta Recortes, pulsa *Usar la tecla Impr Pant…* en la configuración: te lleva a la opción
de Windows que hay que desactivar.

También puedes usar la ventana que aparece al abrir SnapTools:

![Ventana principal con cinco números: tipos de captura, espera, extraer texto, Nueva y más opciones](docs/img/principal.png)

1. **Qué capturar:** una región, una ventana o la pantalla completa. Con varios monitores aparece también *Todos los
   monitores*.
2. **Espera:** segundos antes de empezar. Sirve para abrir un menú que se cerraría al pulsar otra cosa.
3. **Extraer texto:** marca una zona de la pantalla y copia lo que pone.
4. **Nueva:** empieza la captura (`Ctrl+N`). La ventana se minimiza para no salir en la imagen.
5. **Más opciones:** abrir una imagen, editar la del portapapeles, el historial, la carpeta de capturas y la configuración.

Al cerrar la ventana, SnapTools sigue junto al reloj para que funcionen los atajos. Un **clic en su icono** captura una
región; el **botón derecho** abre el menú completo, que también puede capturar una ventana minimizada desde *Capturar
ventana de la lista*.

### 2. Elegir qué capturar

La pantalla se queda congelada y aparece esto:

![Inicio de una captura, con números en los seis botones de la barra de modos, la ayuda y la lupa](docs/img/modos.png)

| | Qué es | Tecla |
|---|---|---|
| 1 | **Región:** arrastra para marcarla, o haz clic en una ventana para seleccionarla entera | `1` |
| 2 | **Ventana:** haz clic en una y se captura, aunque otra la tape en parte | `2` |
| 3 | **Este monitor** completo | `3` |
| 4 | **Todos los monitores.** Solo sale si tienes más de uno | `4` |
| 5 | **Temporizador:** espera unos segundos y vuelve a esta pantalla | `5` |
| 6 | **Cancelar** | `Esc` |
| 7 | **Ayuda:** lo que puedes hacer en cada momento | |
| 8 | **Lupa:** los píxeles ampliados, la posición y el color. `C` copia el color | `C` |

Al arrastrar, la selección se pega a los bordes de las ventanas. Mantén `Alt` para evitarlo.

### 3. Decidir qué hacer con ella

Con la región marcada todavía puedes ajustarla antes de terminar:

![Una región seleccionada, con números en el tamaño, los tiradores y los seis botones de acciones](docs/img/overlay.png)

1. **Tamaño** en píxeles.
2. **Tiradores:** arrástralos para cambiar el tamaño, o arrastra por dentro para mover la selección. Con el teclado, las
   flechas la mueven y `Ctrl`+flechas cambian su tamaño.
3. **Copiar** al portapapeles (`Ctrl+C`).
4. **Guardar** en la carpeta de capturas (`Ctrl+S`).
5. **Editar** (`E`).
6. **Extraer texto** (`T`).
7. **Fijar** en pantalla (`P`).
8. **Cancelar** (`Esc`).

`Intro` o un doble clic confirman y abren el editor. En *Configuración → Captura → Después de capturar* puedes
hacer que copien, guarden o las dos cosas. El clic derecho quita la selección para volver a empezar.

Al copiar o guardar sin pasar por el editor sale un aviso. Este es el de guardar; el de copiar
ofrece *Editar* y *Fijar en pantalla*:

![Aviso de captura guardada, con números en la miniatura y en los botones Abrir, Editar y Carpeta](docs/img/aviso.png)

1. Un clic en el aviso muestra el archivo en su carpeta.
2. **Abrir** la imagen con tu visor.
3. **Editar** la captura.
4. **Carpeta:** igual que el clic en el aviso.

### 4. Anotar en el editor

![Editor con ocho números: Nueva, deshacer, borde y arrastre, guardar y copiar, herramientas, propiedades, imagen y zoom](docs/img/editor-partes.png)

1. **Nueva** captura.
2. **Deshacer** y **Rehacer** (`Ctrl+Z` y `Ctrl+Y`).
3. **Borde y sombra**, **arrastrar** la imagen a otra aplicación y **más opciones:** abrir, guardar como, fijar, extraer
   texto, girar, voltear, cambiar el tamaño y el tema.
4. **Guardar** (`Ctrl+S`) y **Copiar** (`Ctrl+C`) la imagen terminada.
5. **Herramientas.** Al pasar el ratón se ve el nombre y la tecla de cada una.
6. **Propiedades** de la herramienta elegida: color, grosor, opacidad… Se recuerdan para la próxima vez.
7. **Imagen:** dibuja directamente encima.
8. **Zoom** (`Ctrl`+rueda). Un clic en el porcentaje la pone a tamaño real.

Elige una herramienta y arrastra sobre la imagen. Para el texto y los contadores, haz clic donde los quieras:

![Resultado de las herramientas flecha, rectángulo y elipse, línea y lápiz, texto, resaltador y contador, con su tecla](docs/img/herramientas.png)

- Con `Mayús`, las líneas van en ángulos de 45° y salen cuadrados y círculos perfectos.
- Los **contadores** se numeran solos: son útiles para explicar algo paso a paso.
- **Para corregir algo**, elige *Seleccionar* (`V`) y haz clic en el objeto. Puedes moverlo, cambiar su tamaño, su
  color o borrarlo con `Supr`. Doble clic en un texto para reescribirlo.
- **Recortar** (`C`) no destruye nada mientras editas: puedes volver a ampliar el recorte. `Intro` lo aplica.
- El **cuentagotas** (`I`) toma un color de la imagen y el **borrador** (`X`) quita objetos dibujados, no la captura.

Para dirigir la atención hay dos ayudas más. El **foco** oscurece todo menos la zona que marques, y **Borde y sombra**
prepara la imagen para un documento o una presentación:

![A la izquierda, el foco ilumina solo el total de un pedido; a la derecha, la imagen con borde, esquinas redondeadas y sombra](docs/img/foco.png)

### 5. Censurar datos

Elige *Censurar* (`B`) y arrastra sobre lo que quieras ocultar. Hay tres estilos:

![Los mismos datos sin censurar y con caja sólida, pixelados y desenfocados](docs/img/censura.png)

Los tres son igual de seguros: el mosaico y el difuminado se pintan con el color que elijas, no a partir de lo que tapan.
En la imagen que copias o guardas, los píxeles originales ya no están.

> **Dos cosas que sí conservan el original:** el [historial](#9-recuperar-capturas-anteriores), que guarda la captura sin
> censurar en tu equipo, y los proyectos `.snapt` editables. Al guardar un proyecto con censuras, SnapTools te avisa y
> puede guardarlo con la censura ya aplicada. Usa esa opción si lo vas a compartir.

### 6. Guardar, copiar y compartir

| Quiero… | Cómo |
|---|---|
| Pegarla en un chat o un documento | *Copiar* (`Ctrl+C`) y después `Ctrl+V` en el otro programa |
| Guardarla sin preguntas | *Guardar* (`Ctrl+S`): va a `Imágenes\SnapTools`, o a `Captures` en la portable |
| Elegir nombre, carpeta o formato | *Más opciones → Guardar como…* (`F12`): PNG, JPEG, WebP o BMP |
| Soltarla en otro programa | Arrastra desde el botón de la hoja, junto a *Más opciones* |
| Seguir editándola otro día | *Guardar como…* y elige *Proyecto de SnapTools* (`.snapt`) |

Si cierras el editor con cambios sin guardar ni copiar, pregunta antes. Si se cierra de golpe, al volver a abrir SnapTools te
ofrece recuperar lo que estabas haciendo.

### 7. Copiar el texto de una imagen

1. Pulsa `Ctrl+Mayús+O` y marca la zona con el texto.
2. Suelta el ratón. El texto queda en el portapapeles.
3. Pégalo donde quieras con `Ctrl+V`.

También funciona con una región ya marcada (`T`) o desde el editor, en *Más opciones*. Lo reconoce Windows en tu equipo,
con los idiomas que tengas instalados. Repásalo: con letra pequeña o poco contraste puede equivocarse.

### 8. Fijar una imagen en pantalla

Pulsa `P` con una región marcada, o *Más opciones → Fijar en pantalla* en el editor. La imagen se queda encima de las
demás ventanas, por ejemplo para copiar unos datos o comparar dos versiones.

- **Mover:** arrástrala. **Ampliar o reducir:** rueda del ratón. **Transparencia:** `Ctrl`+rueda.
- El botón derecho permite copiarla, guardarla o abrirla en el editor.
- **Cerrar:** doble clic o `Esc`. Para quitarlas todas, *Cerrar todas las fijadas* en el icono de la bandeja.

### 9. Recuperar capturas anteriores

`Ctrl+Mayús+H` abre el historial:

![Historial con números en la búsqueda, una captura y el botón Eliminar todo](docs/img/historial.png)

1. **Busca** por programa, título de la ventana o fecha.
2. **Haz clic** en una captura para abrirla en el editor. El botón derecho permite copiarla, verla en su carpeta o
   eliminarla.
3. **Eliminar todo** borra el historial entero, después de confirmarlo. No se puede deshacer.

Guarda hasta 200 capturas o 500 MB y después quita las más antiguas. Puedes cambiar esos límites o
desactivarlo en *Configuración → Historial*.

### 10. Ajustarlo a tu gusto

![Configuración con números en el índice, el idioma y un atajo](docs/img/configuracion.png)

1. **Secciones:** un clic te lleva a cada una.
2. **Opciones:** se aplican al momento, sin botón de guardar.
3. **Atajos:** haz clic en uno y pulsa la combinación nueva. `Esc` lo deja como estaba y `Retroceso` lo quita.

Algunos cambios útiles:

| Para… | Cambia |
|---|---|
| Copiar directamente, sin abrir el editor | *Captura → Después de capturar* |
| Capturar en cuanto sueltas el ratón | *Captura → Confirmar la región al soltar el ratón* |
| Que se vea el puntero | *Captura → Incluir el puntero del ratón* |
| Tener siempre una copia en la carpeta | *Guardado → Guardar también una copia de cada captura automáticamente* |
| Poner el programa o la fecha en el nombre de los archivos | *Guardado → Nombre de archivo*, con variables como `{app}` y `{fecha}` |
| Tenerlo listo al encender el equipo | *General → Iniciar con Windows* |

Todas las teclas, también las del editor y la línea de órdenes, están en la [guía de atajos](docs/shortcuts.md).

## Privacidad

SnapTools no recoge datos: no hay cuentas, telemetría ni anuncios, y tus capturas no salen de tu equipo si tú no las
compartes. Solo se conecta a internet para buscar versiones nuevas en GitHub, como mucho una vez al día, y se puede desactivar. También para descargarlas si pulsas *Actualizar*. Al hacerlo, GitHub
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
- Visual Studio 2026 o sus Build Tools con la carga de trabajo **C++**, que necesita Native AOT;
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), solo para generar el instalador: `winget install JRSoftware.InnoSetup`.

```powershell
dotnet build src/SnapTools.App/SnapTools.App.csproj
dotnet test --project tests/SnapTools.Core.Tests
dotnet test --project tests/SnapTools.Effects.Tests
```

### Empaquetar

```powershell
pwsh packaging/build.ps1
```

Deja en `artifacts` el ZIP portable, el instalador, el MSIX y `SHA256SUMS.txt`. Con `-SkipInstaller` no hace falta Inno Setup. Con `-Certificate` firma el ejecutable y el MSIX; sin
él, el MSIX solo sirve para revisarlo, porque Windows no deja instalarlo.

Las pruebas de humo usan el programa ya publicado, en un escritorio de Windows aparte que no se ve. No puede haber
otro SnapTools en marcha:

```powershell
$env:SNAPTOOLS_EXE = Resolve-Path artifacts/publish/SnapTools.exe
dotnet test --project tests/SnapTools.Smoke.Tests -c Release
```

El instalador se prueba instalando, actualizando y desinstalando de verdad. Si ya usas SnapTools en ese usuario de
Windows, la prueba no empieza, para no tocar tus datos:

```powershell
pwsh packaging/test-installer.ps1 -Installer (Get-Item artifacts/SnapTools-*-setup-win-x64.exe)
```

### Integración y publicación (CI/CD)

GitHub Actions compila, prueba y publica. No hay que subir ningún archivo a mano.

| Cuándo | Qué hace |
|---|---|
| Al subir a `main` o abrir un pull request ([`ci.yml`](.github/workflows/ci.yml)) | Busca dependencias con vulnerabilidades conocidas, pasa todas las pruebas, empaqueta y prueba el instalador. Deja el resultado como artefacto |
| Al subir una etiqueta `v*` ([`release.yml`](.github/workflows/release.yml)) | Prueba, empaqueta, abre la app sacada del ZIP y prueba el instalador. Después espera la aprobación y, en otra máquina, lo firma para *Actualizar*, comprueba el SHA-256 de la descarga y **publica la versión** |
| Cada semana ([Dependabot](.github/dependabot.yml)) | Propone actualizar las dependencias con un pull request |

**Para publicar una versión**, sube su etiqueta desde `main` y aprueba la publicación:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

Cuando termina de probar y empaquetar, GitHub se queda esperando. En *Actions*, abre esa ejecución de *Release*, pulsa *Review deployments*,
marca `release` y aprueba. Sin aprobación no se publica nada, y la espera caduca a los 30 días.

- **El número sale de la etiqueta**: no se cambia en ningún archivo. Lo que se compila a mano se llama `1.0.0-dev`.
- Con guion, como `v1.2.0-beta.1`, sale marcada como versión de prueba.
- **Los cambios** salen de la sección `## [1.2.0] - fecha` de `CHANGELOG.md`, si la has escrito antes de etiquetar. Si
  no, de los commits `feat`, `fix` y `perf` desde la etiqueta anterior, y de los incompatibles (`feat!`, `refactor!`…). Los
  de una definitiva se cuentan desde la definitiva anterior.
- Si algo falla, no se publica nada. Lo que no detectan las pruebas sí puede salir: prueba la app antes de etiquetar.
- Para ensayarlo sin publicar: *Actions → Release → Run workflow*. También hay que aprobarlo.

Para firmar hacen falta los secretos `SIGNING_PFX` (en Base64) y `SIGNING_PFX_PASSWORD` en el entorno
`build-signing`, y quitar de este README el aviso de que el programa no está firmado; de las notas de cada versión se quita solo. Sin ellos se
publican el instalador y el ZIP, sin firmar. Con firma, las definitivas llevan también el MSIX, y quedan los manifiestos de winget como artefacto, para enviarlos a mano.

#### La clave de «Actualizar»

El botón *Actualizar* solo abre instaladores firmados con una clave propia del proyecto, que no tiene nada que ver con el
certificado de Windows. Se crea una vez:

```powershell
pwsh packaging/new-update-key.ps1 -PrivateKey "$HOME\snaptools-update-key.pem"
```

- La pública queda en `packaging/update-key.pub`: súbela al repositorio **antes** de publicar. Las versiones compiladas sin
  ella no muestran el botón.
- La privada va en el secreto `UPDATE_SIGNING_KEY` del entorno `release`; el script dice cómo. Guarda además una copia fuera
  del equipo. Si la pierdes, quien ya tenga SnapTools instalado tendrá que descargar a mano la versión siguiente.
- Protege de que alguien cambie los archivos de una versión, no de que entre en la cuenta de GitHub: quien pueda publicar,
  puede firmar. Protege la cuenta con verificación en dos pasos.

### Estructura

**Qué proyecto usa a cuál.** Cada flecha significa «usa». Para que se lea bien, faltan los atajos: `App` usa todos los
proyectos, `Overlay` también usa `Interop`, y todos usan `Core`.

```mermaid
flowchart TD
    App["<b>SnapTools.App</b><br/>ejecutable"]
    Overlay["<b>Overlay</b><br/>selección, avisos e imágenes fijadas"]
    Editor["<b>Editor</b><br/>ventana y herramientas"]
    Services["<b>Services</b><br/>atajos, bandeja, guardado, historial, OCR"]
    Capture["<b>Capture</b><br/>monitores y ventanas"]
    Effects["<b>Effects</b><br/>efectos e imagen final"]
    Interop["<b>Interop</b><br/>llamadas a Windows"]
    Core["<b>Core</b><br/>documento, geometría, ajustes y textos"]

    App --> Overlay & Services & Editor
    Overlay --> Capture
    Capture --> Interop
    Services --> Interop
    Editor --> Effects
    Interop --> Core
    Effects --> Core
```

**Qué procesos hay.** Es un solo `SnapTools.exe` que trabaja en varios procesos. El residente ocupa poco y está siempre en
marcha; los demás solo gastan memoria mientras están abiertos.

```mermaid
flowchart TD
    Resident["<b>Residente</b> · Win32<br/>ResidentApp, CaptureController<br/>siempre en la bandeja"]
    Editor["<b>Editor</b> · WinUI 3<br/>EditorWindow, EditorHost<br/>un proceso por cada editor"]
    Windows["<b>Ventanas</b> · WinUI 3<br/>MainWindow, SettingsWindow,<br/>HistoryWindow, WelcomeWindow"]
    Update["<b>Versiones nuevas</b><br/>UpdateCheck, UpdateInstall<br/>termina al responder"]
    GitHub([GitHub])

    Resident ==>|"imagen<br/>(ImageChannel)"| Editor
    Resident -->|abre| Windows
    Resident -->|"cada día o al<br/>pulsar Actualizar"| Update
    Update --> GitHub
    Editor -.->|"órdenes<br/>(SingleInstance)"| Resident
    Windows -.->|"órdenes<br/>(SingleInstance)"| Resident
```

Las líneas de puntos son órdenes que vuelven al residente, como fijar una imagen o empezar otra captura. Todos leen el
mismo archivo de configuración y se enteran cuando cambia.

**Qué pasa en una captura**, si está configurada para abrir el editor al terminar. Para no hacer esperar, el editor
arranca mientras eliges la región:

```mermaid
sequenceDiagram
    participant R as ResidentApp
    participant C as CaptureController
    participant S as ScreenCapturer
    participant O as SelectionOverlay
    participant L as EditorLauncher
    participant E as EditorWindow

    R->>C: atajo, bandeja u orden
    C->>S: congela la pantalla
    S-->>C: ScreenSnapshot
    C->>O: muestra la selección
    C->>L: prepara el editor
    L->>E: arranca el proceso
    O-->>C: región y acción
    alt Editar
        C->>L: abre la captura
        L->>E: imagen por ImageChannel
        Note over E: DocumentRenderer pinta<br/>y aplana la imagen
    else Copiar, guardar, fijar o texto
        C->>L: cancela el editor preparado
        Note over C: ClipboardService, QuickSave,<br/>PinWindow u OcrService
    end
    Note over C: HistoryStore la guarda, si está<br/>activado y no era solo texto
```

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
