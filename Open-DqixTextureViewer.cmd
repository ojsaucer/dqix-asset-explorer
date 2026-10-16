@echo off
echo Opening the private viewer. A loading window will verify the catalog; Cancel is available.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start-DqixTextureViewer.ps1" -SymbolPackageRelative "SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H" -SymbolManifestSHA256 "1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573"
if errorlevel 1 pause
