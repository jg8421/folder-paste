# Folder Paste

Copy text. Snip a screenshot. Press Ctrl+V in a folder and get a file.

Folder Paste adds two everyday shortcuts to Windows File Explorer. Keep a research quote beside your project files or drop a freshly clipped screenshot into a ticket folder without opening an editor or a Save As dialog.

| What you copy | What appears in the current folder |
| --- | --- |
| Text from a browser, chat, or editor | A UTF-8 file such as Clipboard_20261127_181500.txt |
| A screenshot from Win+Shift+S, or another clipboard image | A PNG such as Screenshot_20261127_181500.png |
| A file or folder | The normal Windows paste action |

## Get started

1. Download the Windows ZIP from [Releases](../../releases/latest) and extract it.
2. Double-click Folder Paste Setup - Jerry Gong.exe. It starts for your account and starts again at your next sign-in. Administrator rights are unnecessary.
3. Open a folder in File Explorer. Focus the file list by clicking inside it and press Ctrl+V.

For a quick screenshot workflow, press Win+Shift+S, select a region, return to the target folder, then press Ctrl+V. The screenshot goes straight into that folder as a PNG.

If two saves land in the same second, Folder Paste adds _1, _2, and so on. Existing files stay intact. Text keeps its original newlines, empty lines and spacing. You can also right-click a folder or its background and select Save Clipboard as TXT. On Windows 11’s modern menu, look under Show more options.

## Where it works

Folder Paste responds only in the file list of a real file-system folder in File Explorer. Paste in the address bar, search, a rename field, or another application works as usual. The utility writes locally to the folder you chose. It has no telemetry, clipboard history, network calls, or drivers.

Built for 64-bit Windows 11 with .NET Framework 4.8. To remove the startup entry, the background helper, and both context-menu commands, run Uninstall Folder Paste - Jerry Gong.exe from the ZIP. Files you saved stay in their original folders.

## Build from source

Open PowerShell in the repository directory and run the build script. It uses the .NET Framework compiler included with 64-bit Windows 11 and writes the setup and uninstall executables into the dist directory. [Build script](build.ps1)

## 中文说明

复制文字，打开目标文件夹，在文件列表里按 Ctrl+V，就会生成 UTF-8 TXT。用 Win+Shift+S 截完图再按 Ctrl+V，就会生成 PNG。文件名自动加时间戳，重名会编号。平时复制粘贴文件、在地址栏或搜索框里粘贴，继续按 Windows 原来的方式操作。

[下载安装包](../../releases/latest)
