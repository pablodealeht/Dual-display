# Compila el instalador de TabletDisplay
# Requiere Inno Setup 6: https://jrsoftware.org/isdl.php

$iscc   = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
$script = "$PSScriptRoot\installer.iss"

if (-not (Test-Path $iscc)) {
    Write-Host "ERROR: Inno Setup no encontrado. Instalalo desde https://jrsoftware.org/isdl.php" -ForegroundColor Red
    exit 1
}

Write-Host "Compilando instalador..." -ForegroundColor Cyan
& $iscc $script

if ($LASTEXITCODE -eq 0) {
    Write-Host "Instalador generado en: $PSScriptRoot\installer_output\TabletDisplay_Setup.exe" -ForegroundColor Green
} else {
    Write-Host "Error al compilar el instalador." -ForegroundColor Red
}
