# Guía de atajos

**Español** · [English](shortcuts.en.md)

Los atajos globales se cambian en **Configuración → Atajos**. El resto son fijos.

## En cualquier momento

| Atajo | Qué hace |
|---|---|
| `Impr Pant` o `Ctrl+Mayús+S` | Capturar una región |
| `Alt+Impr Pant` | Capturar una ventana |
| `Ctrl+Impr Pant` | Capturar el monitor en el que está el ratón |
| `Mayús+Impr Pant` | Repetir la última región |
| `Ctrl+Mayús+T` | Capturar una región con temporizador |
| `Ctrl+Mayús+O` | Copiar el texto de una región (OCR) |
| `Ctrl+Mayús+H` | Abrir el historial |

Un clic en el icono de la bandeja también captura una región. Con el botón derecho se abre el menú completo.

Al abrir SnapTools sale su ventana principal, donde se elige qué capturar y cuánto esperar antes. `Ctrl+N` empieza la
captura. Si la cierras, SnapTools sigue en la bandeja para que funcionen los atajos. Para que se cierre del todo,
quita **Configuración → General → Al cerrar la ventana, seguir en la bandeja**.

Si `Impr Pant` abre la Herramienta Recortes, desactiva en Windows *Usar la tecla Imprimir pantalla para abrir la
captura de pantalla*. Está en *Configuración → Bluetooth y dispositivos → Teclado* o, en versiones anteriores, en
*Accesibilidad → Teclado*. SnapTools lo detecta y te lleva hasta allí.

## Al elegir qué capturar

La barra de arriba tiene un botón para cada modo. Desaparece en cuanto empiezas a marcar una región y se puede quitar
en **Configuración → Captura**; las teclas siguen funcionando.

| Tecla o ratón | Qué hace |
|---|---|
| `1` · `2` | Modo región · modo ventana |
| `3` · `4` | Capturar este monitor · todos los monitores |
| `5` | Esperar unos segundos (se cambian en la configuración) y volver a elegir |
| Arrastrar | Marcar una región |
| Clic | Elegir la ventana o el monitor que hay debajo |
| `Tab`, `Mayús+Tab` | Recorrer las ventanas visibles y los monitores |
| Flechas | Mover la selección 1 px (`Mayús`: 10 px). Sin selección, mueven el ratón |
| `Ctrl`+flechas | Cambiar el tamaño de la selección |
| `Alt` al arrastrar | No pegarse a los bordes de las ventanas |
| `Espacio` | Cambiar entre región y ventana |
| `Intro` o doble clic | Confirmar |
| `E` | Abrir en el editor |
| `Ctrl+C` · `Ctrl+S` | Copiar · Guardar |
| `T` | Copiar el texto (OCR) |
| `P` | Fijar en pantalla |
| `C` | Copiar el color que hay bajo el cursor |
| Clic derecho | Quitar la selección; sin selección, cancelar |
| `Esc` | Cancelar |

## Editor

### Herramientas

| Tecla | Herramienta | Tecla | Herramienta |
|---|---|---|---|
| `V` | Seleccionar | `T` | Texto |
| `A` | Flecha | `B` | Censurar |
| `L` | Línea | `N` | Contador numerado |
| `R` | Rectángulo | `F` | Foco |
| `E` | Elipse | `X` | Borrador |
| `P` | Lápiz | `C` | Recortar |
| `H` | Resaltador | `I` | Cuentagotas |

`Mayús` al dibujar hace líneas en ángulos de 45°, cuadrados y círculos perfectos, y resaltados rectos.

### Acciones

| Atajo | Qué hace |
|---|---|
| `Ctrl+N` | Nueva captura. El editor se minimiza para no salir en ella y vuelve si cancelas |
| `Ctrl+C` | Copiar la imagen final |
| `Ctrl+S` | Guardar en la carpeta de capturas |
| `F12` o `Ctrl+Mayús+S` | Guardar como… (si `Ctrl+Mayús+S` es tu atajo de captura, usa `F12`) |
| `Ctrl+O` | Abrir una imagen o un proyecto |
| `Ctrl+Z` · `Ctrl+Y` o `Ctrl+Mayús+Z` | Deshacer · Rehacer |
| `Ctrl+R` · `Ctrl+Mayús+R` | Girar a la derecha · a la izquierda |
| `Ctrl+A` | Seleccionar todos los objetos |
| `Supr` | Eliminar lo seleccionado |

### Objetos con el teclado

Con la herramienta Seleccionar:

| Tecla | Qué hace |
|---|---|
| `Tab`, `Mayús+Tab` | Pasar al objeto siguiente o al anterior. Después del último, el foco sigue por los botones |
| Flechas | Mover 1 px (`Mayús`: 10 px) |
| `Ctrl`+flechas | Cambiar el tamaño |
| `Esc` | Quitar la selección. Desde un botón, volver a la imagen |

Con el ratón, `Mayús`+clic añade o quita objetos de la selección, `Mayús` al mover los lleva en línea recta y
en un tirador mantiene la proporción. Doble clic en un texto lo edita.

Al escribir un texto, `Esc` o `Ctrl+Intro` lo terminan. Al recortar, `Intro` aplica y `Esc` cancela.

### Vista

| Atajo | Qué hace |
|---|---|
| `Ctrl`+rueda, `Ctrl++`, `Ctrl+-` | Acercar y alejar |
| `Ctrl+0` · `Ctrl+1` | Ajustar a la ventana · Tamaño real |
| Rueda, `Mayús`+rueda | Desplazarse en vertical, en horizontal |
| `Espacio`+arrastrar, botón central | Mover la vista |

## Imagen fijada en pantalla

| Tecla o ratón | Qué hace |
|---|---|
| Arrastrar, flechas (`Mayús`: 10 px) | Mover |
| Rueda, `+`, `-` | Cambiar el tamaño |
| `0` | Tamaño real |
| `Ctrl`+rueda | Cambiar la opacidad |
| `Ctrl+C` · `Ctrl+S` | Copiar · Guardar |
| Doble clic, `Esc` | Cerrar |

## Historial

| Tecla | Qué hace |
|---|---|
| Flechas | Moverse por las capturas |
| `Intro` | Abrir en el editor |
| `Ctrl+C` | Copiar |
| `Supr` | Eliminar |
| `Mayús+F10` | Menú de la captura |

## Línea de órdenes

```text
SnapTools.exe               Abrir la ventana principal
SnapTools.exe --capture region|window|screen|all|timer|last|ocr
SnapTools.exe --open "C:\ruta\imagen.png"
SnapTools.exe --paste       Editar la imagen del portapapeles
SnapTools.exe --history     Abrir el historial
SnapTools.exe --settings    Abrir la configuración
SnapTools.exe --exit        Cerrar SnapTools
```

Con el MSIX instalado, la orden es `snaptools`.
