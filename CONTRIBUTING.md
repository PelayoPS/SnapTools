# Contribuir / Contributing

*[English below](#english)*

Gracias por querer mejorar SnapTools. Es un proyecto personal, sin plazos de respuesta. Al participar aceptas el
[código de conducta](CODE_OF_CONDUCT.md).

## Avisar de un error o proponer algo

- **Errores e ideas:** abre una [incidencia](https://github.com/PelayoPS/SnapTools/issues/new/choose), en español o en
  inglés. Mira antes si ya existe y tapa en las capturas lo que no quieras publicar.
- **Fallos de seguridad:** no abras una incidencia. Sigue la [política de seguridad](SECURITY.md).

## Enviar un cambio

1. **Si es grande, abre antes una incidencia** y lo hablamos. Para una errata o un arreglo pequeño no hace falta.
2. Haz un *fork* y crea una rama desde `main`.
3. Prepara el equipo como dice [Desarrollo](README.md#desarrollo) y haz el cambio, con pruebas si cambia lo que hace la app.
4. Pasa las pruebas:

   ```powershell
   dotnet test --project tests/SnapTools.Core.Tests -c Release
   dotnet test --project tests/SnapTools.Effects.Tests -c Release
   ```

5. Abre un pull request hacia `main` y rellena la plantilla. La CI compila, repite las pruebas, empaqueta y prueba el
   instalador.

Mejor un pull request por tema: es más fácil de revisar.

## Normas del código

- **Idioma:** comentarios y mensajes de los commits, en español; nombres del código, en inglés.
- **Textos de la app:** siempre en los dos idiomas, en `src/SnapTools.Core/Localization`.
- **Documentación:** si cambias un README o una guía, cambia también su versión en el otro idioma.
- **Commits:** `tipo: descripción`, con `feat`, `fix`, `perf`, `refactor`, `docs`, `build` o `ci`. Por ejemplo,
  `fix: no fallar al guardar varias capturas a la vez`.
- **Cambios visibles:** añádelos a «Sin publicar» en [CHANGELOG.md](CHANGELOG.md), explicados para quien usa la app.
- **Avisos del compilador:** cuentan como errores. El código de `src` tiene que ser compatible con Native AOT.
- **Privacidad:** nada de telemetría ni conexiones nuevas a internet, y nada de datos reales en pruebas o imágenes.
- **Dependencias:** habla antes de añadir una; tiene que ser necesaria y tener una licencia compatible.

## Licencia

Al enviar un cambio aceptas publicarlo con la [licencia MIT](LICENSE) y confirmas que tienes derecho a hacerlo.

---

## English

Thank you for wanting to improve SnapTools. It is a personal project, with no guaranteed response times. By taking part you
accept the [code of conduct](CODE_OF_CONDUCT.md#english).

### Report a problem or suggest something

- **Problems and ideas:** open an [issue](https://github.com/PelayoPS/SnapTools/issues/new/choose), in Spanish or in
  English. Check first whether it already exists, and cover anything in your screenshots that you do not want to publish.
- **Security problems:** do not open an issue. Follow the [security policy](SECURITY.md).

### Send a change

1. **If it is large, open an issue first** so we can talk about it. A typo or a small fix does not need one.
2. Fork the repository and create a branch from `main`.
3. Set up your computer as described in [Development](README.en.md#development) and make the change, with tests if it alters
   what the app does.
4. Run the tests:

   ```powershell
   dotnet test --project tests/SnapTools.Core.Tests -c Release
   dotnet test --project tests/SnapTools.Effects.Tests -c Release
   ```

5. Open a pull request to `main` and fill in the template, in Spanish or in English. CI builds, runs the tests again,
   packages the app and tests the installer.

One pull request per topic is best: it is easier to review.

### Code rules

- **Language:** comments and commit messages in Spanish; names in the code in English. If you do not speak Spanish, say so in
  the pull request and we will sort it out.
- **App texts:** always in both languages, in `src/SnapTools.Core/Localization`.
- **Documentation:** if you change a README or a guide, change its version in the other language too.
- **Commits:** `type: description`, with `feat`, `fix`, `perf`, `refactor`, `docs`, `build` or `ci`.
- **Visible changes:** add them under "Sin publicar" in [CHANGELOG.md](CHANGELOG.md), explained for people who use the app.
- **Compiler warnings:** they count as errors. The code in `src` must be compatible with Native AOT.
- **Privacy:** no telemetry or new internet connections, and no real data in tests or images.
- **Dependencies:** ask before adding one; it must be necessary and have a compatible licence.

### Licence

By submitting a change you agree to publish it under the [MIT license](LICENSE) and confirm that you have the right to do so.
