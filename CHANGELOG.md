# Cambios

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y [versionado semántico](https://semver.org/lang/es/).

## [Sin publicar]

## [1.0.0-rc.1] - 2026-12-24

Primera versión candidata: todo lo previsto para la 1.0, a falta de las pruebas en otros equipos.

### Añadido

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
- Icono propio, guía de atajos y aviso de privacidad.

### Cambiado

- La app publicada usa los estilos actuales de Windows 11.
- La sombra de las ventanas capturadas se calcula sin bloquear la bandeja ni los atajos.

### Corregido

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
