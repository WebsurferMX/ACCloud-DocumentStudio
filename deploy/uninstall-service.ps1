<#
.SYNOPSIS
  Detiene y elimina el servicio de Windows de DocumentStudio. Requiere administrador.
  No borra la carpeta de despliegue ni la base de datos.
#>
$ErrorActionPreference = 'Stop'
$name = 'ACCloud.DocumentStudio'

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Ejecuta este script en PowerShell como administrador.'
}

if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
    Stop-Service $name -ErrorAction SilentlyContinue
    sc.exe delete $name | Out-Null
    Write-Host "Servicio $name eliminado."
}
else {
    Write-Host "El servicio $name no está instalado."
}
