$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$dest = Join-Path $PSScriptRoot 'dist'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework compiler is required.'
}
[IO.Directory]::CreateDirectory($dest) | Out-Null
$manifest = Join-Path $PSScriptRoot 'src/setup/app.manifest'
$setupSource = Join-Path $PSScriptRoot 'src/setup/Setup.cs'
$runtime = Join-Path $dest 'FolderPaste.exe'
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File).FullName
$compilerArgs = @('/nologo', '/target:winexe', '/optimize+', '/codepage:65001', "/win32manifest:$manifest")
& $compiler @compilerArgs "/out:$runtime" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" $sources
if ($LASTEXITCODE -ne 0) { throw 'Folder Paste compilation failed.' }

& $compiler @compilerArgs "/out:$dest\Folder Paste Setup - Jerry Gong.exe" /r:System.Windows.Forms.dll "/resource:$runtime,FolderPaste.exe" $setupSource
if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed.' }

& $compiler @compilerArgs "/out:$dest\Uninstall Folder Paste - Jerry Gong.exe" /r:System.Windows.Forms.dll /define:UNINSTALLER $setupSource
if ($LASTEXITCODE -ne 0) { throw 'Uninstaller compilation failed.' }
