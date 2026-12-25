# Avisos de terceros

**Español** · [English](#third-party-notices)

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

---

# Third-party notices

[Español](#avisos-de-terceros) · **English**

The SnapTools code is published under the [MIT](LICENSE) license. The program also includes these components, each with
its own license. In the download, the full texts are in the `licenses` folder.

| Component | License | What for |
|---|---|---|
| Windows App SDK and WinUI 3 (Microsoft) | Microsoft license terms; **not open source** | Editor, settings and history windows |
| Win2D (Microsoft) | MIT | Drawing and exporting images |
| WebView2 (Microsoft) | BSD 3-clause | Required by WinUI; SnapTools does not use it |
| .NET and C#/WinRT (.NET Foundation, Microsoft) | MIT | Compiled into `SnapTools.exe` |
| libwebp 1.6.0 (Google, WebM project) | BSD 3-clause and [patent grant](https://www.webmproject.org/license/additional/) | Reading and saving WebP |

The exact package versions are in `Directory.Packages.props`.

## Microsoft components

The Windows App SDK files are distributed unmodified, as allowed by section 3 of their terms
(`licenses/Microsoft.WindowsAppSDK.WinUI-license.txt`). The SnapTools MIT license does not cover them: anyone who uses or
redistributes the compiled app must respect those terms which, among other things, do not allow offering them on their
own or reverse engineering them.

The Win2D NuGet package links to old terms that Microsoft no longer publishes. The MIT license in its
[repository](https://github.com/microsoft/Win2D) applies.

Windows, WinUI and .NET are trademarks of Microsoft. SnapTools is not made or endorsed by Microsoft.
