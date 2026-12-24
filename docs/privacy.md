# Privacidad

**SnapTools no recoge ningún dato.** No hay cuentas, telemetría ni anuncios. Todo lo que captura se queda en tu equipo.

## Cuándo se conecta a internet

Solo para una cosa: **buscar versiones nuevas**. Una vez por semana, y cuando pulsas *Buscar ahora*, pide a GitHub la
lista pública de versiones de SnapTools.

- **No envía nada tuyo ni de tus capturas.** GitHub recibe lo mismo que al visitar una página: tu dirección IP y el
  nombre del programa, «SnapTools». Lo que hace con ello está en la
  [política de privacidad de GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
- **No descarga ni instala nada por su cuenta.** Si hay una versión nueva, avisa y abre su página si se lo pides.
- **Se puede desactivar** en la bienvenida o en *Configuración → Acerca de*. La primera consulta espera cinco minutos.
- Si lo compilas tú, no busca versiones salvo que indiques un repositorio.

Lo comprueban pruebas automáticas en cada compilación: la app publicada no abre conexiones, y con la búsqueda
desactivada no se hace ninguna consulta.

## Qué guarda en tu equipo

| Qué | Cuánto dura | Cómo evitarlo o borrarlo |
|---|---|---|
| **Tus capturas guardadas** | Hasta que las borres | Tú eliges la carpeta en *Configuración → Guardado* |
| **Historial**: la imagen tal como se capturó, una miniatura, el nombre de la app y el título de la ventana | Las últimas 200 capturas o 500 MB (se puede cambiar) | *Configuración → Historial*, o *Eliminar todo* en la ventana del historial |
| **Copia de recuperación** de lo que estás editando | Se borra al cerrar el editor. Si se cierra de forma inesperada, hasta que decidas qué hacer con ella; si la recuperas, 7 días más | Al arrancar, SnapTools pregunta si la abres o la borras |
| **Archivos temporales** de las imágenes que fijas en pantalla o arrastras a otra app | 10 minutos y 1 día. Se borran al arrancar y al cerrar SnapTools | — |
| **Configuración** | Hasta que la borres | *Configuración → Abrir carpeta de datos* |
| **Registro de errores**, para diagnosticar problemas | 2 MB como mucho, más el archivo anterior | Se puede borrar en cualquier momento |

El registro no contiene el texto reconocido, lo que hay en el portapapeles ni los títulos de las ventanas. Cuando
un archivo no se puede abrir o guardar sí anota su ruta, que lleva tu nombre de usuario y, si lo pusiste en la
plantilla de nombres, el título de la ventana. Repásalo antes de adjuntarlo a una incidencia.

Las capturas que solo sirven para copiar su texto (OCR) no se guardan en el historial.

## Dónde lo guarda

| Versión | Configuración | Historial, recuperación, temporales y registro |
|---|---|---|
| Instalador (MSIX) | `%LOCALAPPDATA%\Packages\SnapTools_…\LocalState` | La misma carpeta |
| Portable | `Data`, dentro de la carpeta del programa | La misma carpeta |
| Portable sin permiso para escribir en su carpeta | `%APPDATA%\SnapTools` | `%LOCALAPPDATA%\SnapTools` |

Al desinstalar el MSIX, Windows borra esos datos. En la versión portable basta con borrar la carpeta del programa.
Las capturas que has guardado se conservan en los dos casos: están en `Imágenes\SnapTools` o en la carpeta que
elegiste (en la versión portable, `Captures` dentro de la carpeta del programa).

En el Registro de Windows solo escribe la entrada de *Iniciar con Windows*, y solo si activas esa opción.

## Lo que conviene saber antes de compartir

- **La censura no se puede deshacer** en las imágenes que copias, guardas o arrastras: los píxeles originales no
  están en el archivo.
- **El historial y los proyectos `.snapt` conservan la imagen original, sin censurar**, para que puedas seguir
  editándola. Al guardar un proyecto con zonas censuradas, SnapTools avisa y ofrece guardarlo con la censura ya
  aplicada. No compartas un `.snapt` si no elegiste esa opción.
- **El portapapeles es de Windows.** Si tienes activado el historial del portapapeles o su sincronización entre
  dispositivos, las imágenes y los textos que copies pasan también por ahí. Se desactiva en
  *Configuración de Windows → Sistema → Portapapeles*.
- Las imágenes guardadas no llevan metadatos: ni autor, ni equipo, ni programa.

## Permisos

SnapTools funciona sin permisos de administrador y nunca los pide. El reconocimiento de texto usa el motor
incluido en Windows, que trabaja sin conexión.
