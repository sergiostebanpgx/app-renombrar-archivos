# Compila, prueba y publica Renombrador Masivo como un único .EXE autocontenido (no requiere instalar .NET).
# Uso:  powershell -ExecutionPolicy Bypass -File build.ps1            (pruebas + publicación)
#       powershell -ExecutionPolicy Bypass -File build.ps1 -SinPruebas
param([switch]$SinPruebas)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not $SinPruebas) {
    Write-Host "== Ejecutando pruebas automáticas ==" -ForegroundColor Cyan
    dotnet test tests\RenombradorMasivo.Tests -c Release
    if ($LASTEXITCODE -ne 0) { throw "Las pruebas fallaron: no se publica." }
}

Write-Host "== Publicando ejecutable único (win-x64) ==" -ForegroundColor Cyan
$salida = Join-Path $PSScriptRoot 'dist'
if (Get-Process RenombradorMasivo -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$salida*" }) {
    throw "Renombrador Masivo está abierto desde la carpeta dist. Ciérrelo y vuelva a ejecutar build.ps1."
}
if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }
dotnet publish src\RenombradorMasivo.App\RenombradorMasivo.App.csproj -c Release -r win-x64 `
    -p:PublishSingleFile=true -p:DebugType=none -o $salida
if ($LASTEXITCODE -ne 0) { throw "La publicación falló." }

Copy-Item docs\GUIA_RAPIDA.md $salida -ErrorAction SilentlyContinue
Copy-Item src\RenombradorMasivo.App\Resources\Fonts\LICENCIA-FUENTES.txt $salida -ErrorAction SilentlyContinue
$exe = Get-Item (Join-Path $salida 'RenombradorMasivo.exe')
Write-Host ("Listo: {0}  ({1:N1} MB)" -f $exe.FullName, ($exe.Length / 1MB)) -ForegroundColor Green
