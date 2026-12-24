# Avisos de terceros

El código de SnapTools se publica con licencia [MIT](LICENSE). El programa incluye además estos componentes, cada
uno con su propia licencia. En la descarga, los textos completos están en la carpeta `licenses`.

| Componente | Licencia | Para qué |
|---|---|---|
| Windows App SDK y WinUI 3 (Microsoft) | Condiciones de licencia de Microsoft; **no es código abierto** | Ventanas del editor, la configuración y el historial |
| Win2D (Microsoft) | MIT | Dibujar y exportar las imágenes |
| WebView2 (Microsoft) | BSD de 3 cláusulas | Lo necesita WinUI; SnapTools no lo usa |
| .NET y C#/WinRT (.NET Foundation, Microsoft) | MIT | Van compilados dentro de `SnapTools.exe` |
| libwebp 1.6.0 (Google, proyecto WebM) | BSD de 3 cláusulas y [concesión de patentes](https://www.webmproject.org/license/additional/) | Leer y guardar WebP |

Las versiones exactas de los paquetes están en `Directory.Packages.props`.

## Componentes de Microsoft

Los archivos de Windows App SDK se reparten sin modificar, como permite el apartado 3 de sus condiciones
(`licenses/Microsoft.WindowsAppSDK.WinUI-license.txt`). La licencia MIT de SnapTools no se extiende a ellos: quien use
o redistribuya la app compilada debe respetar esas condiciones, que entre otras cosas no permiten separarlos para
ofrecerlos por su cuenta ni aplicarles ingeniería inversa.

El paquete de NuGet de Win2D enlaza a unas condiciones antiguas que Microsoft ya no publica. Se aplica la licencia MIT
de su [repositorio](https://github.com/microsoft/Win2D).

Windows, WinUI y .NET son marcas de Microsoft. SnapTools no está hecho ni avalado por Microsoft.
