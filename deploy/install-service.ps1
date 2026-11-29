<#
.SYNOPSIS
  Instala DocumentStudio como servicio de Windows. Requiere PowerShell como administrador.

.DESCRIPTION
  - Servicio "ACCloud.DocumentStudio", inicio automático, cuenta NT AUTHORITY\LocalService
    (sin privilegios de administrador).
  - ASPNETCORE_ENVIRONMENT=Production solo para el servicio.
  - Se reinicia solo si falla (a los 5 s, 30 s y 60 s).
  - Permisos: LocalService solo puede leer la carpeta de la aplicación; la
    configuración con secretos queda accesible solo para administradores, SYSTEM y el servicio.

  Antes: ejecuta deploy\publish.ps1.
#>
[CmdletBinding()]
param(
    [string] $Target = 'C:\ACCloud\DocumentStudio'
)

$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Ejecuta este script en PowerShell como administrador.'
}

$name = 'ACCloud.DocumentStudio'
$app = Join-Path $Target 'app'
$exe = Join-Path $app 'ACCloud.DocumentStudio.Api.exe'
$config = Join-Path $app 'appsettings.Production.json'

if (-not (Test-Path $exe)) { throw "No existe $exe. Ejecuta antes deploy\publish.ps1." }
if (-not (Test-Path $config)) { throw "No existe $config. Ejecuta antes deploy\publish.ps1." }

if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
    Write-Host 'El servicio ya existe; se reemplaza.'
    Stop-Service $name -ErrorAction SilentlyContinue
    sc.exe delete $name | Out-Null
    Start-Sleep -Seconds 2
}

# Permisos: el servicio solo lee la aplicación. La configuración (cadena de conexión y
# claves) deja de heredar permisos: solo administradores, SYSTEM y el servicio.
# El usuario que instala conserva acceso para actualizar con publish.ps1 sin elevar.
$installer = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
icacls $app /grant '*S-1-5-19:(OI)(CI)RX' /T /Q | Out-Null                  # LocalService
icacls $config /inheritance:r /grant:r '*S-1-5-32-544:F' '*S-1-5-18:F' '*S-1-5-19:R' "*${installer}:M" /Q | Out-Null
$secrets = Join-Path $Target 'secrets'
if (Test-Path $secrets) {
    icacls $secrets /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' "*${installer}:(OI)(CI)F" /T /Q | Out-Null
}

New-Service -Name $name `
    -BinaryPathName "`"$exe`"" `
    -DisplayName 'ACCloud DocumentStudio' `
    -Description 'API y editor de plantillas de documentos (PDF y CFDI) de ACCloud.' `
    -StartupType Automatic | Out-Null

sc.exe config $name obj= 'NT AUTHORITY\LocalService' password= '' | Out-Null
sc.exe failure $name reset= 86400 actions= restart/5000/restart/30000/restart/60000 | Out-Null

# Variables de entorno solo para este servicio.
New-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$name" -Name 'Environment' `
    -PropertyType MultiString -Value @('ASPNETCORE_ENVIRONMENT=Production') -Force | Out-Null

Start-Service $name
Start-Sleep -Seconds 4

$production = Get-Content $config -Raw | ConvertFrom-Json
$url = $production.Urls
try {
    $status = (Invoke-WebRequest "$url/editor/" -UseBasicParsing -TimeoutSec 15).StatusCode
    Write-Host "Servicio en marcha: $url/editor/ (HTTP $status)"
}
catch {
    Write-Warning "El servicio se instaló pero no respondió en $url. Revisa el Visor de eventos (Registros de Windows > Aplicación)."
}
