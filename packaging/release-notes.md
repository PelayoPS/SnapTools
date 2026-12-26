{{Changes}}

*[English below](#english)*

### Descargar y abrir

Descarga uno de estos dos archivos, aquí abajo, en *Assets*:

- **`{{Setup}}`**, el instalador. Ábrelo y sigue los pasos: SnapTools queda en el menú Inicio.
- **`{{Zip}}`**, la versión portable, que no se instala y guarda todo en su carpeta. Extrae el ZIP entero donde quieras y abre `SnapTools.exe`, dentro de la carpeta `SnapTools`. No abras el programa desde dentro del ZIP.

Necesita Windows 11, o Windows 10 desde la versión 2004, de 64 bits (x64). No hace falta ser administrador.

**¿Ya lo usas?** Si lo instalaste, abre el instalador nuevo: conserva tu configuración y tu historial. Si usas la portable, sal de SnapTools, extrae esta versión en otra carpeta y copia en ella las carpetas `Data` y `Captures` de la anterior.

<!-- sin firmar -->
**El programa no está firmado**, así que Windows puede avisar de que «protegió su PC». Antes de seguir, comprueba que el SHA-256 del archivo es el de `SHA256SUMS.txt`:

```powershell
Get-FileHash .\{{Setup}}, .\{{Zip}} -ErrorAction Ignore
```

Si coincide, elige *Más información → Ejecutar de todas formas*.
<!-- fin -->

[Guía completa]({{Files}}/README.md) · [Cambios]({{Files}}/CHANGELOG.md) · [Privacidad]({{Files}}/docs/privacy.md) · [Informar de un error]({{Repository}}/issues/new/choose)

---

### English

Download one of these two files from *Assets* below:

- **`{{Setup}}`**, the installer. Open it and follow the steps: SnapTools goes in the Start menu.
- **`{{Zip}}`**, the portable version, which is not installed and keeps everything in its folder. Extract the whole ZIP wherever you like and open `SnapTools.exe`, in the `SnapTools` folder. Do not open the program from inside the ZIP.

It needs 64-bit (x64) Windows 11, or Windows 10 version 2004 or later. No administrator rights are needed.

**Already using it?** If you installed it, open the new installer: it keeps your settings and history. If you use the portable version, exit SnapTools, extract this version to another folder and copy the `Data` and `Captures` folders from the old one into it.

<!-- sin firmar -->
**The program is not signed**, so Windows may say that it "protected your PC". Before going on, check that the SHA-256 of the file is the one in `SHA256SUMS.txt`, with the command above. If it matches, choose *More info → Run anyway*.
<!-- fin -->

[Full guide]({{Files}}/README.en.md) · [Changes, in Spanish]({{Files}}/CHANGELOG.md) · [Privacy]({{Files}}/docs/privacy.en.md) · [Report a problem]({{Repository}}/issues/new/choose)
