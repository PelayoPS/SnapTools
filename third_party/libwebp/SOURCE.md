# Origen de libwebp

- **Versión:** 1.6.0 (`libwebp-1.6.0-windows-x64.zip`, paquete oficial de Google).
- **Descarga:** https://storage.googleapis.com/downloads.webmproject.org/releases/webp/index.html
- **Verificación:** firma PGP correcta de la clave de publicación de WebP
  (`6B0E 6B70 976D E303 EDF2  F601 F9C3 D6BD B823 2B5D`).
- **SHA-256:** `lib/libwebp.lib` es idéntica a la del paquete:
  `f7ccc6f78850640593ad071bb24415b4addde3f70cf611cda1fe17510b7a65fd`. El del ZIP es
  `48886f506b21f62e4661f0f4cbfca19800897c385128e8902542d29a950c93f1`.
- **Qué se guarda aquí:** solo `lib/libwebp.lib`, las cabeceras de `include/webp` y el README.
  El paquete no trae `COPYING`: la licencia BSD de 3 cláusulas del proyecto WebM se reproduce en
  [COPYING](COPYING). La concesión adicional de patentes está en
  https://www.webmproject.org/license/additional/.
- **DLL:** `build-dll.ps1` enlaza la biblioteca estática oficial en `bin/libwebp.dll`, exportando
  solo las funciones de [libwebp.def](libwebp.def). No se compila código fuente propio ni se modifica
  la biblioteca. El aviso LNK4001 (no hay `.obj`, solo la `.lib`) es esperado y se ignora. El build de `SnapTools.Services` ejecuta este script si falta la DLL.
