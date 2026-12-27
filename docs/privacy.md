# Privacidad

**Español** · [English](privacy.en.md)

Última actualización: 27 de diciembre de 2026.

**SnapTools no recoge ningún dato.** No hay cuentas, telemetría ni anuncios. Lo que captura se queda en
tu equipo si tú no lo compartes.

## Cuándo se conecta a internet

Solo para las versiones nuevas:

- **Buscarlas.** Al abrirse y mientras sigue abierto, como mucho una vez al día, pide a GitHub la lista pública de
  versiones de SnapTools. Si no lo consigue, lo reintenta pasada una hora. También la pide cuando pulsas *Buscar ahora*.
- **Descargar una**, solo cuando pulsas *Actualizar* en la versión instalada. Baja de GitHub el instalador y su firma, y no
  lo abre si la firma no es la del proyecto.

En los dos casos:

- **No envía nada tuyo ni de tus capturas.** GitHub recibe lo mismo que al visitar una página: tu dirección IP y el
  nombre del programa, «SnapTools». GitHub es una empresa de Estados Unidos. Lo que hace con esos datos está en la
  [política de privacidad de GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
- **No descarga ni instala nada por su cuenta.** Si hay una versión nueva, avisa y tú decides.
- **La búsqueda se puede desactivar** en la bienvenida o en *Configuración → Acerca de*. La primera vez que
  abres SnapTools espera cinco minutos antes de buscar, para que puedas desactivarla.
- **Quien mantiene SnapTools no recibe nada** de esas conexiones. GitHub solo muestra cuántas veces se ha descargado cada
  archivo, sin decir quién.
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
| **Instalador descargado** con *Actualizar* | Se borra al arrancar SnapTools ya actualizado | — |
| **Configuración** | Hasta que la borres | *Configuración → Abrir carpeta de datos* |
| **Registro de errores**, para diagnosticar problemas | 2 MB como mucho, más el archivo anterior | Se puede borrar en cualquier momento |

El registro no contiene el texto reconocido, lo que hay en el portapapeles ni los títulos de las ventanas. Cuando
un archivo no se puede abrir o guardar sí anota su ruta, que lleva tu nombre de usuario y, si lo pusiste en la
plantilla de nombres, el título de la ventana. Repásalo antes de adjuntarlo a una incidencia.

Las capturas que solo sirven para copiar su texto (OCR) no se guardan en el historial.

## Dónde lo guarda

| Versión | Configuración | Historial, recuperación, temporales y registro |
|---|---|---|
| Instalada | `%APPDATA%\SnapTools` | `%LOCALAPPDATA%\SnapTools` |
| Paquete MSIX | `%LOCALAPPDATA%\Packages\SnapTools_…\LocalState` | La misma carpeta |
| Portable | `Data`, dentro de la carpeta del programa | La misma carpeta |
| Portable sin permiso para escribir en su carpeta | `%APPDATA%\SnapTools` | `%LOCALAPPDATA%\SnapTools` |

Al desinstalar la versión instalada, el desinstalador pregunta si quieres borrar esos datos; si dices que no, se quedan en
esas carpetas. Con el MSIX los borra Windows. En la versión portable basta con borrar la carpeta del programa. Las
capturas que has guardado se conservan al desinstalar: están en `Imágenes\SnapTools` o en la carpeta que
elegiste. En la versión portable están en `Captures`, dentro de la carpeta del programa, si no elegiste otra: sácalas
antes de borrarla.

En el Registro de Windows, SnapTools solo escribe la entrada de *Iniciar con Windows*, y solo si activas esa opción. El
instalador añade la que hace falta para que salga en *Aplicaciones instaladas*. Al desinstalar se quitan las dos.

## Lo que conviene saber antes de compartir

- **Para tapar datos delicados, usa la caja sólida**, que es la opción de fábrica: no deja ningún rastro de lo que hay
  debajo. Con el pixelado y el desenfoque los píxeles originales tampoco están en las imágenes que copias, guardas o
  arrastras, pero queda su forma aproximada, y a veces basta para adivinar un número o una palabra.
- **El historial y los proyectos `.snapt` conservan la imagen original, sin censurar ni recortar**, para que puedas
  seguir editándola. Al guardar un proyecto recortado o con zonas censuradas, SnapTools avisa y ofrece guardarlo sin lo
  que has quitado. No compartas un `.snapt` si no elegiste esa opción.
- Un `.snapt` guarda también la fecha de la captura y el nombre de la aplicación, pero no el título de la ventana.
- **El portapapeles es de Windows.** Si tienes activado el historial del portapapeles o su sincronización entre
  dispositivos, las imágenes y los textos que copies pasan también por ahí. Se desactiva en
  *Configuración de Windows → Sistema → Portapapeles*.
- Las imágenes guardadas no llevan metadatos: ni autor, ni equipo, ni programa.

## Permisos

SnapTools funciona sin permisos de administrador y nunca los pide. El reconocimiento de texto usa el motor
incluido en Windows, que trabaja sin conexión.

## Tus derechos y contacto

El responsable de este aviso es quien mantiene el repositorio de SnapTools en GitHub. Como no recibe datos tuyos a través
del programa, no tiene nada que consultar, corregir o borrar: todo está en tu equipo y lo controlas tú.

- **Si abres una incidencia o propones un cambio en GitHub**, lo que escribas y tu nombre de usuario son públicos. Puedes
  editarlo tú o pedir que se borre.
- **Sobre los datos que trata GitHub** (tu dirección IP o tu cuenta), los derechos de acceso, rectificación, supresión y
  los demás que reconoce el RGPD se ejercen ante GitHub.
- **Para preguntas sobre privacidad**, abre una [incidencia](../../../issues) sin incluir datos personales.
- Si crees que no se respetan tus derechos, puedes reclamar ante la autoridad de protección de datos de tu país. En
  España es la [Agencia Española de Protección de Datos](https://www.aepd.es).

## Cambios en este aviso

Si una versión empieza a tratar los datos de otra forma, este aviso se actualizará y se dirá en los
[cambios](../CHANGELOG.md) de esa versión. Las versiones anteriores de este texto están en el historial del repositorio.
