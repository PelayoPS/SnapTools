# Origen de libwebp

- **Versión:** 1.6.0 (`libwebp-1.6.0-windows-x64.zip`, paquete oficial de Google).
- **Descarga:** https://storage.googleapis.com/downloads.webmproject.org/releases/webp/index.html
- **Verificación:** firma PGP correcta de la clave de publicación de WebP
  (`6B0E 6B70 976D E303 EDF2  F601 F9C3 D6BD B823 2B5D`).
- **Qué se guarda aquí:** solo `lib/libwebp.lib`, las cabeceras de `include/webp` y el README.
  El paquete no trae `COPYING`: la licencia BSD de 3 cláusulas del proyecto WebM se reproduce en
  [COPYING](COPYING). La concesión adicional de patentes está en
  https://www.webmproject.org/license/additional/.
- **DLL:** `build-dll.ps1` enlaza la biblioteca estática oficial en `bin/libwebp.dll`, exportando
  solo las funciones de [libwebp.def](libwebp.def). No se compila código fuente propio ni se modifica
  la biblioteca. El aviso LNK4001 (no hay `.obj`, solo la `.lib`) es esperado y se ignora. El build de `SnapTools.Services` ejecuta este script si falta la DLL.
