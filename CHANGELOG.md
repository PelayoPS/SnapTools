# Cambios

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [versionado semántico](https://semver.org/lang/es/).

## [Sin publicar]

## [1.0.0] - 2026-12-28

Primera versión estable de SnapTools: capturar, anotar, censurar y compartir la pantalla, sin cuentas ni telemetría.

### Añadido

- **Captura** de una región, una ventana (también tapada o minimizada), un monitor o todos, con temporizador si hace falta.
  Incluye lupa con el color de cada píxel, imán a los bordes de las ventanas y repetición de la última región.
- **Editor** con flechas, líneas, formas, lápiz, resaltador, texto, contadores numerados y foco. Lo que dibujas se puede mover,
  cambiar o borrar después. También recorta, gira, voltea, cambia el tamaño y añade borde, esquinas redondeadas y sombra.
- **Censura** con caja sólida, mosaico o difuminado. Ninguno se calcula a partir de lo que tapa: en la imagen que copias o
  guardas, los píxeles originales ya no están.
- **Guardar y compartir** en PNG, JPEG, WebP o BMP, copiar, arrastrar a otra aplicación o fijar la imagen en pantalla. Los
  proyectos `.snapt` permiten seguir editando otro día.
- **Copiar el texto** de una captura (OCR), sin enviar nada a internet.
- **Historial** con búsqueda, que se puede limitar o desactivar, y recuperación del trabajo tras un cierre inesperado. Guarda en
  tu equipo las capturas sin censurar.
- **Atajos globales** configurables, icono en la bandeja e *Iniciar con Windows*. Se maneja también solo con el teclado y con
  lector de pantalla.
- **Instalador y versión portable**, en español e inglés y sin permisos de administrador.
- **Aviso de versiones nuevas**, como mucho una vez al día y desactivable. La versión instalada se actualiza con un botón; la
  portable, a mano.

### Corregido desde la 1.0.0-rc.1

- `Impr Pant` funciona en SnapTools en cuanto se desactiva en Windows la opción que la reserva para la Herramienta Recortes.
  Antes había que reiniciar SnapTools.
- El botón *Usar la tecla Impr Pant…* abre la página en la que las versiones más recientes de Windows 11 tienen ahora esa
  opción: *Bluetooth y dispositivos → Teclado*.
- Con monitores de distinto tamaño, la barra de acciones ya no queda fuera de la pantalla al seleccionar una región que pasa
  de uno a otro.
- *Repetir la última región* ya no crea una imagen vacía si se ha quitado o movido el monitor en el que estaba.

### Conviene saber

- Para copiar texto hace falta un idioma de Windows con reconocimiento óptico de caracteres.
- Los proyectos `.snapt` editables conservan lo que hay debajo de las censuras. Al guardarlos, SnapTools avisa y permite
  aplicarlas antes de compartirlos.

### Si vienes de una versión de prueba

- La versión instalada conserva tu configuración y tu historial; en la portable hay que copiarlos.
  Desde ahora, SnapTools solo te avisará de las versiones definitivas.
- Los cambios de cada versión de prueba están en el archivo de cambios.

## [1.0.0-rc.1] - 2026-12-28

### Cambiado

- Interfaz renovada. En el editor, las herramientas pasan a una barra vertical a la izquierda y las órdenes, a la barra de
  título: queda más sitio para la imagen. La ventana principal enseña a la vez los tipos de captura y las esperas, y se
  adapta al espacio al acoplarla o agrandarla. La configuración se agrupa en tarjetas con un índice.
- Las barras, las etiquetas y la lupa de la captura, y los avisos, tienen esquinas redondeadas y usan
  el color de acento de Windows. Los avisos siguen además el tema claro u oscuro.
- El README incluye una guía de uso completa, en español y en inglés, con capturas anotadas.
- Censurar es más rápido en imágenes grandes.

### Corregido

- En Windows 11, `Impr Pant` abre la Herramienta Recortes de serie y SnapTools no lo decía. Ahora lo explica al empezar y
  lleva a la opción de Windows para cambiarlo.
- Al capturar una ventana tapada por otra ya no sale la que tiene encima.
- El clic derecho en una imagen fijada abre su menú.
- *Salir* cierra también la ventana principal.
- En el editor, el tamaño del título y el porcentaje de zoom se actualizan al recortar y al deshacer, se pueden seleccionar
  los objetos que quedan dentro de un foco, y cambiar el estilo de censura ya no lleva el teclado al botón *Nueva*.
- Los enlaces del selector de color se leen con el tema oscuro, y el índice de la configuración marca la sección correcta
  al cambiar de idioma.

## [1.0.0-alpha.8] - 2026-12-27

### Cambiado

- El pixelado y el desenfoque de la censura ya no se calculan a partir de lo que tapan: pintan un mosaico o un difuminado
  del color que elijas. Antes conservaban la forma aproximada, y a veces bastaba para adivinar un número o una palabra. Las
  imágenes que ya hayas compartido no cambian.
- La herramienta de censura empieza con la caja sólida. Si ya la habías usado, se conserva el modo que tenías.
- Los proyectos `.snapt` que guardas ya no llevan el título de la ventana capturada.

### Seguridad

- Los proyectos `.snapt` solo pueden usar fuentes instaladas en el equipo. Se recomienda actualizar antes de abrir
  proyectos de otras personas.
- Un proyecto `.snapt` manipulado ya no puede ocupar toda la memoria con sus anotaciones.
- Una ventana titulada con un nombre reservado por Windows, como `NUL`, ya no hace que se pierda la captura guardada.
- Las bibliotecas de Windows se cargan solo de la carpeta del sistema.

## [1.0.0-alpha.7] - 2026-12-27

### Cambiado

- SnapTools busca versiones nuevas al abrirse, como mucho una vez al día. Antes lo hacía una vez por semana. Se sigue
  pudiendo desactivar, y no descarga ni instala nada si no se lo pides.
- Redimensionar imágenes, crear miniaturas, añadir la sombra a las ventanas y pegar como PNG es más rápido.

### Corregido

- Los colores semitransparentes ya no se oscurecen un nivel al copiarlos, guardarlos en el historial o tomarlos con el
  cuentagotas.
- Copiar una imagen enorme con poca memoria libre avisa del fallo en vez de cerrar la app.

## [1.0.0-alpha.6] - 2026-12-26

### Corregido

- Al cerrar un trabajo recuperado sin haberlo guardado, el editor pregunta antes. Hasta ahora se cerraba sin avisar.
- El buscador del historial encuentra también las capturas de pantalla completa, de todos los monitores y las demás que no
  tienen título de ventana, por el nombre que se ve en su tarjeta.
- Un doble clic en una captura del historial abre un solo editor.
- Guardar varias capturas casi a la vez ya no falla en ocasiones con un error de acceso denegado.

## [1.0.0-alpha.5] - 2026-12-26

### Cambiado

- **Menos memoria.** Una imagen fijada ocupa más o menos la mitad y ampliarla ya no gasta más; al cerrarla, la memoria se
  devuelve. También gastan menos el editor después de copiar, guardar o exportar, y la ventana de un historial largo.
- **Más fluidez** al mover el ratón mientras eliges la región y al editar una imagen con varias censuras.
- Una imagen fijada que se amplía mucho ya no tapa la barra de tareas. Si llena la pantalla, un aviso recuerda que se
  cierra con Esc.

### Corregido

- SnapTools se abre aunque Windows no le deje guardar la configuración. Antes se cerraba con un error.
- En el editor, mover un objeto justo después de otro es un paso de deshacer distinto.
- Esc cancela el número que se está colocando con la herramienta de contador.
- Si al actualizar cancelas el cierre de un editor con cambios sin guardar, SnapTools lo sabe enseguida. Antes tardaba
  unos segundos.
- El registro ya no pierde líneas cuando dos partes de SnapTools escriben a la vez.

## [1.0.0-alpha.4] - 2026-12-26

### Corregido

- En los campos numéricos del editor, las flechas arriba y abajo cambian siempre el valor. Antes, a veces solo movían el
  cursor.
- En esos mismos campos, la «×» de borrar ya no tapa la última cifra.
- SnapTools ya no falla si Windows no le deja escribir su registro o borrar una copia de recuperación.
- Si una captura no puede empezar, ya no se queda la pantalla de selección abierta en algún monitor.

## [1.0.0-alpha.3] - 2026-12-25

### Añadido

- **Instalador**, además del ZIP portable: se instala solo para tu usuario, sin administrador, en español o en inglés, con
  acceso directo y desinstalador. Al desinstalar pregunta si quieres borrar también la configuración y el historial.
- **Botón «Actualizar»** en la versión instalada: descarga el instalador nuevo, comprueba que lleva la firma del
  proyecto, cierra SnapTools y lo vuelve a abrir ya actualizado. Conserva la configuración, el historial e *Iniciar con
  Windows*, y pregunta antes si hay algo sin guardar en el editor. Solo se conecta a GitHub cuando lo pulsas.

## [1.0.0-alpha.2] - 2026-12-25

### Añadido

- Al cerrar el editor con cambios sin guardar ni copiar, pregunta si quieres guardarlos.
- Al guardar un proyecto `.snapt` recortado se puede elegir entre conservar la imagen entera o guardar solo la zona
  recortada, como ya pasaba con las censuras.

### Seguridad

- Cambiar el color o el grosor de varios objetos a la vez ya no cambia el tipo ni la intensidad de las censuras.
- Una censura que se queda a medio dibujar ya no se ve en el lienzo como si estuviera puesta.
- Borrar el historial borra todas sus imágenes. Si otro programa está usando una, sigue en la lista para volver a
  intentarlo.

### Corregido

- Si falla el guardado o no se abre el editor, la captura está en el historial.
- Dos guardados seguidos ya no se pisan ni chocan por usar el mismo nombre.
- Avisa cuando no se puede copiar al portapapeles o guardar una imagen fijada.
- El editor usa la carpeta y el formato que se cambien con él abierto y, al cerrarse, no deshace lo que hayan guardado
  otras ventanas.
- Las imágenes demasiado largas para la tarjeta gráfica y los proyectos dañados muestran un mensaje, en el idioma
  elegido, en lugar de cerrar el editor.
- Los proyectos conservan su borde y su sombra al abrirlos, y abrir el panel de borde y sombra no cambia lo que se
  aplica a las capturas nuevas.
- Al editar un texto, la barra muestra y cambia su estilo, y el fondo se ajusta a la letra nueva.
- Un número escrito en la barra se aplica al objeto que se estaba editando, aunque se elija otro.
- El recorte con proporción fija la mantiene junto a los bordes de la imagen.
- El foco se ve en el editor igual que en la imagen exportada cuando hay censuras.
- Las imágenes fijadas con sombra o esquinas redondeadas tienen el fondo blanco, no negro.

## [1.0.0-alpha.1] - 2026-12-24

Primera versión de prueba, con todo lo previsto para la 1.0. Falta probarla en otros equipos y no está firmada.

### Añadido

- **Ventana principal** al abrir SnapTools: nueva captura, qué capturar, espera antes de capturar, extraer texto,
  historial y configuración. Se aparta para no salir en la imagen. Al cerrarla, SnapTools sigue en la bandeja y te
  avisa la primera vez; en la configuración puedes elegir que se cierre del todo.
- **Barra de modos** al empezar una captura: región, ventana, este monitor, todos los monitores, temporizador y
  cancelar, con el ratón o con las teclas `1` a `5`. Se puede quitar en la configuración.
- **Nueva captura** desde el editor, con un botón o con `Ctrl+N`. El editor se minimiza para no salir en la imagen y
  vuelve si cancelas.
- **Aviso de versiones nuevas**: SnapTools mira una vez por semana si hay una en GitHub y abre su página si quieres. No
  envía ningún dato y se puede desactivar.
- **Bienvenida** en el primer arranque, con los atajos que tienes configurados y el aviso de que el historial
  guarda las capturas en el equipo.
- **Iniciar con Windows**, también en la versión portable y sin permisos de administrador.
- **Modo portable** completo: configuración, historial y capturas dentro de la carpeta del programa, que se puede
  llevar en una memoria USB.
- **Instalador MSIX**, ZIP portable y manifiestos de winget.
- **Capturar solo con el teclado**: `Tab` recorre las ventanas y los monitores, las flechas mueven la selección y
  `Ctrl`+flechas la cambia de tamaño.
- **Editar solo con el teclado**: `Tab` recorre los objetos y las flechas los mueven y los cambian de tamaño.
- Nombres y avisos para lectores de pantalla en todas las ventanas, y temas de contraste alto.
- Al guardar un proyecto `.snapt` con zonas censuradas se puede elegir entre conservarlo editable o guardarlo con
  la censura aplicada, para compartirlo.
- La lupa muestra la tecla que copia el color y separa coordenadas, HEX y RGB en tres líneas.
- Icono propio, guía de atajos y aviso de privacidad. La documentación está en español y en inglés.

### Cambiado

- Abrir SnapTools muestra la ventana principal, también si ya está en marcha. Antes solo quedaba en la bandeja.
- El ZIP portable lleva todo dentro de una carpeta e incluye las licencias completas de sus componentes.
- El rótulo de ayuda de la captura mide lo que ocupa su texto.
- La app publicada usa los estilos actuales de Windows 11.
- La sombra de las ventanas capturadas se calcula sin bloquear la bandeja ni los atajos.

### Corregido

- Los avisos de terceros decían que Windows App SDK tiene licencia MIT; se reparte con las condiciones de Microsoft.
- El editor no llegaba a abrirse en pantallas pequeñas o muy ampliadas, como una de 1920 × 1080 al 150 %.
- La lupa dejaba un rastro de rayas azules al mover el ratón con una ventana o una región seleccionada.
- El borde azul de la ventana resaltada dejaba restos entre dos monitores con distinta escala, y al 100 % con un tema
  de contraste.
- Un clic en el escritorio en modo ventana captura el monitor, pero se guardaba en el historial como región y pasaba
  a ser la que repite `Mayús+Impr Pant`.
- Fijar una imagen con SnapTools cerrado dejaba el editor parado tres segundos.
- Volver a abrir la configuración o el historial les quitaba el tamaño maximizado.
- El tamaño de la selección y los datos de la lupa salían con el texto cortado.
- La etiqueta de zoom y opacidad de las imágenes fijadas se cortaba con la pantalla al 200 %.
- Al eliminar un objeto, la barra del editor seguía mostrando sus opciones; al deshacer un cambio de estilo,
  mostraba el valor anterior.
- Si se cancelaba una captura muy deprisa, quedaba un proceso del editor abierto durante media hora.
- Una copia de recuperación con más de una semana se borraba en el momento de abrirla.
- Las copias ya recuperadas no se borraban a los 7 días si no se recuperaba otra.

## [0.9.0] - 2026-12-17

### Añadido

- Historial de capturas con búsqueda.
- Avisos con acciones después de copiar o guardar.
- Fijar imágenes en pantalla, con zoom y opacidad.
- Copiar el texto de una captura (OCR), sin conexión.
- Barra rápida, imán a los bordes de las ventanas y cuentagotas al seleccionar.
- Repetir la última región, incluir el cursor y capturar ventanas tapadas o minimizadas.
- Contador numerado, foco, rotar, voltear y cambiar el tamaño.
- Proyectos `.snapt` editables, abrir imágenes y editar desde el portapapeles.
- Recuperación del trabajo tras un cierre inesperado.

## [0.5.0] - 2026-12-14

### Añadido

- Censura con pixelado, desenfoque o caja sólida, que no se puede deshacer en los archivos exportados.
- Borde, esquinas redondeadas y sombra.
- Exportación a PNG, JPEG, WebP y BMP, *Guardar como* y arrastrar a otra aplicación.
- Guardado automático, plantilla de nombres y ventana de configuración.

## [0.2.0] - 2026-12-14

### Añadido

- Editor con flechas, líneas, rectángulos, elipses, lápiz, resaltador, texto, borrador y recorte.
- Deshacer y rehacer.

## [0.1.0] - 2026-12-14

### Añadido

- Captura de región, ventana, monitor y todos los monitores, con temporizador.
- Icono en la bandeja, atajos globales, copia al portapapeles y guardado rápido en PNG.
