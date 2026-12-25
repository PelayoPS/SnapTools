{{Changes}}

*[English below](#english)*

### Descargar y abrir

1. Descarga **`{{Zip}}`**, aquí abajo, en *Assets*.
2. Extrae el ZIP entero donde quieras. No abras el programa desde dentro del ZIP.
3. Abre `SnapTools.exe`, dentro de la carpeta `SnapTools`.

Necesita Windows 11, o Windows 10 desde la versión 2004, de 64 bits (x64). No hay que instalar nada ni ser administrador.

**¿Ya lo usas?** Sal de SnapTools, extrae esta versión en otra carpeta y copia en ella las carpetas `Data` y `Captures` de la anterior.

**El programa no está firmado**, así que Windows puede avisar de que «protegió su PC». Antes de seguir, comprueba que el SHA-256 del ZIP es el de `SHA256SUMS.txt`:

```powershell
Get-FileHash .\{{Zip}}
```

Si coincide, elige *Más información → Ejecutar de todas formas*.

[Guía completa]({{Files}}/README.md) · [Cambios]({{Files}}/CHANGELOG.md) · [Privacidad]({{Files}}/docs/privacy.md) · [Informar de un error]({{Repository}}/issues/new/choose)

---

### English

1. Download **`{{Zip}}`** from *Assets* below.
2. Extract the whole ZIP wherever you like. Do not open the program from inside the ZIP.
3. Open `SnapTools.exe`, in the `SnapTools` folder.

It needs 64-bit (x64) Windows 11, or Windows 10 version 2004 or later. There is nothing to install and no administrator rights are needed.

**Already using it?** Exit SnapTools, extract this version to another folder and copy the `Data` and `Captures` folders from the old one into it.

**The program is not signed**, so Windows may say that it "protected your PC". Before going on, check that the SHA-256 of the ZIP is the one in `SHA256SUMS.txt`, with the command above. If it matches, choose *More info → Run anyway*.

[Full guide]({{Files}}/README.en.md) · [Changes, in Spanish]({{Files}}/CHANGELOG.md) · [Privacy]({{Files}}/docs/privacy.en.md) · [Report a problem]({{Repository}}/issues/new/choose)
