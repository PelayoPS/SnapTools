# Privacy

[Español](privacy.md) · **English**

Last updated: December 27, 2026.

**SnapTools does not collect any data.** There are no accounts, telemetry or ads. What it captures stays on your computer
unless you share it.

## When it goes online

Only for new versions:

- **Looking for them.** When it opens and while it stays open, at most once a day, it asks GitHub for the public list of
  SnapTools versions. If it cannot, it tries again after an hour. It also asks when you press *Look for updates now*.
- **Downloading one**, only when you press *Update* in the installed version. It gets the installer and its signature from
  GitHub, and does not open it if the signature is not the project's.

In both cases:

- **It sends nothing about you or your captures.** GitHub receives the same as when you visit a page: your IP address and
  the name of the program, "SnapTools". GitHub is a company based in the United States. What it does with that data is
  in the [GitHub privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
- **It does not download or install anything on its own.** If there is a new version, it tells you and you decide.
- **You can turn the check off** in the welcome window or in *Settings → About*. The first time you
  open SnapTools, it waits five minutes before checking, so you can turn it off first.
- **The maintainer of SnapTools receives nothing** from those connections. GitHub only shows how many times each file has been
  downloaded, not by whom.
- If you build it yourself, it does not look for versions unless you set a repository.

Automated tests check this on every build: the published app opens no connections, and with the check turned off no
request is made.

## What it stores on your computer

| What | How long | How to avoid or delete it |
|---|---|---|
| **The captures you save** | Until you delete them | You choose the folder in *Settings → Saving* |
| **History**: the image exactly as captured, a thumbnail, the app name and the window title | The latest 200 captures or 500 MB (you can change it) | *Settings → History*, or *Delete all* in the history window |
| **Recovery copy** of what you are editing | Deleted when the editor closes. After an unexpected exit, until you decide what to do with it; if you recover it, 7 more days | On startup, SnapTools asks whether to open or delete it |
| **Temporary files** for images you pin to the screen or drag to another app | 10 minutes and 1 day. Deleted when SnapTools starts and exits | — |
| **Installer downloaded** with *Update* | Deleted when the updated SnapTools starts | — |
| **Settings** | Until you delete them | *Settings → Open data folder* |
| **Error log**, to diagnose problems | 2 MB at most, plus the previous file | You can delete it at any time |

The log does not contain recognized text, clipboard contents or window titles. When a file cannot be opened or saved, it
does record its path, which includes your user name and, if you added it to the file name template, the window title.
Look it over before attaching it to an issue.

Captures made only to copy their text (OCR) are not kept in the history.

## Where it stores it

| Version | Settings | History, recovery, temporary files and log |
|---|---|---|
| Installed | `%APPDATA%\SnapTools` | `%LOCALAPPDATA%\SnapTools` |
| MSIX package | `%LOCALAPPDATA%\Packages\SnapTools_…\LocalState` | The same folder |
| Portable | `Data`, inside the program folder | The same folder |
| Portable without permission to write in its folder | `%APPDATA%\SnapTools` | `%LOCALAPPDATA%\SnapTools` |

When you uninstall the installed version, the uninstaller asks whether to delete that data; if you say no, it stays in
those folders. With the MSIX, Windows deletes it. With the portable version, just delete the program folder. The
captures you saved are kept when you uninstall: they are in `Pictures\SnapTools` or in the folder you chose. In
the portable version they are in `Captures`, inside the program folder, unless you chose another one: move them out
before deleting it.

In the Windows Registry, SnapTools only writes the *Start with Windows* entry, and only if you turn that option on. The
installer adds the one needed to appear in *Installed apps*. Uninstalling removes both.

## Worth knowing before you share

- **To hide sensitive data, use the solid box**, which is the default: it leaves no trace of what is underneath. With
  pixelation and blur, the original pixels are not in the images you copy, save or drag either, but their rough shape
  remains, and sometimes that is enough to guess a number or a word.
- **The history and `.snapt` projects keep the original image, neither redacted nor cropped**, so that you can go on
  editing it. When you save a project that is cropped or has redacted areas, SnapTools warns you and offers to save it
  without what you removed. Do not share a `.snapt` file if you did not choose that option.
- A `.snapt` file also stores the date of the capture and the name of the application, but not the window title.
- **The clipboard belongs to Windows.** If you have turned on clipboard history or its sync across devices, the images
  and texts you copy go through there too. You can turn that off in *Windows Settings → System → Clipboard*.
- Saved images carry no metadata: no author, computer or program.

## Permissions

SnapTools works without administrator rights and never asks for them. Text recognition uses the engine included in
Windows, which works offline.

## Your rights and contact

The person responsible for this notice is the maintainer of the SnapTools repository on GitHub. As they receive no data
about you through the program, they have nothing to look up, correct or delete: everything is on your computer and
under your control.

- **If you open an issue or propose a change on GitHub**, what you write and your user name are public. You can edit it
  yourself or ask for it to be deleted.
- **For the data GitHub processes** (your IP address or your account), the rights of access, rectification, erasure and
  the others granted by the GDPR are exercised with GitHub.
- **For questions about privacy**, open an [issue](../../../issues) without including personal data.
- If you think your rights are not being respected, you can complain to the data protection authority in your country. In
  Spain it is the [Agencia Española de Protección de Datos](https://www.aepd.es).

## Changes to this notice

If a version starts handling data differently, this notice will be updated and the [changelog](../CHANGELOG.md) for that
version will say so. Earlier versions of this text are in the repository history.
