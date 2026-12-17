# SnapTools

App nativa de Windows para capturar, anotar, censurar y guardar capturas de pantalla.
Ligera, rápida, 100 % offline y residente en la bandeja del sistema.

> Estado: en desarrollo (Fases 0-4 completadas). Ver [plan-desarrollo.md](plan-desarrollo.md) y [docs/progress.md](docs/progress.md).

## Requisitos de desarrollo

- Windows 10 2004+ / Windows 11
- .NET SDK 10.0.405 (fijado en `global.json`)
- Visual Studio 2026 Build Tools con la carga de trabajo **C++** (necesaria para Native AOT)

## Compilar y probar

```powershell
dotnet build src/SnapTools.App/SnapTools.App.csproj
dotnet test --project tests/SnapTools.Core.Tests
dotnet test --project tests/SnapTools.Effects.Tests
```

## Publicar (Native AOT)

```powershell
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src/SnapTools.App/SnapTools.App.csproj -c Release -r win-x64 -o artifacts/publish/win-x64
```

## Estructura

| Proyecto | Responsabilidad |
|---|---|
| `SnapTools.Core` | Documento, objetos, comandos, geometría, imagen en memoria (sin dependencias de Windows) |
| `SnapTools.Interop` | Declaraciones Win32 y ventana nativa base |
| `SnapTools.Capture` | Monitores, captura de pantalla y de ventanas |
| `SnapTools.Overlay` | Overlay de selección (Win32 + GDI) |
| `SnapTools.Effects` | Efectos y renderizador final (Win2D) |
| `SnapTools.Editor` | Editor (WinUI 3 + Win2D) |
| `SnapTools.Services` | Atajos, bandeja, exportación, portapapeles, ajustes, historial, OCR |
| `SnapTools.App` | Ejecutable: proceso residente y proceso de UI |

Decisiones de arquitectura: [docs/adr](docs/adr/README.md).

## Licencia

MIT
