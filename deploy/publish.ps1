<#
.SYNOPSIS
  Publica DocumentStudio en modo Production en una carpeta de despliegue y aplica
  las migraciones. No requiere permisos de administrador.

.DESCRIPTION
  - dotnet publish (Release) en <Target>\app; compila también el editor (npm).
  - Genera <Target>\app\appsettings.Production.json la primera vez, con claves
    aleatorias. Si ya existe, no lo toca (las URLs y sesiones emitidas siguen valiendo).
  - Genera <Target>\efbundle.exe y aplica las migraciones a la base de producción.

  Para instalarlo como servicio de Windows, después ejecuta install-service.ps1
  como administrador.

.EXAMPLE
  .\deploy\publish.ps1 -ConnectionString "Host=localhost;Port=5432;Database=documentstudio_prod;Username=documentstudio_app;Password=..."
#>
[CmdletBinding()]
param(
    [string] $Target = 'C:\ACCloud\DocumentStudio',
    [int] $Port = 8080,
    [string] $PublicBaseUrl,
    # Solo se usa al crear la configuración por primera vez.
    [string] $ConnectionString
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$api = Join-Path $repo 'src\ACCloud.DocumentStudio.Api'
$persistence = Join-Path $repo 'src\ACCloud.DocumentStudio.Persistence'
$app = Join-Path $Target 'app'
$config = Join-Path $app 'appsettings.Production.json'

function New-Secret([int] $bytes = 48) {
    [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes($bytes))
}

New-Item -ItemType Directory -Force $app | Out-Null

# Si el servicio está corriendo, sus DLL están en uso: se detiene durante la copia.
$service = Get-Service -Name 'ACCloud.DocumentStudio' -ErrorAction SilentlyContinue
$wasRunning = $service -and $service.Status -eq 'Running'
if ($wasRunning) {
    Write-Host 'Deteniendo el servicio para actualizarlo...'
    Stop-Service 'ACCloud.DocumentStudio'
}

Write-Host "Publicando en $app ..."
dotnet publish $api -c Release -o $app --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish falló.' }

if (-not (Test-Path $config)) {
    if (-not $ConnectionString) { throw 'Falta -ConnectionString: es necesario la primera vez para crear appsettings.Production.json.' }
    if (-not $PublicBaseUrl) { $PublicBaseUrl = "http://localhost:$Port" }

    Write-Host 'Creando appsettings.Production.json con claves nuevas...'
    $settings = [ordered]@{
        Urls              = "http://localhost:$Port"
        ConnectionStrings = @{ DocumentStudio = $ConnectionString }
        Database          = @{ MigrateOnStartup = $false }
        Storage           = @{ Provider = 'postgres'; SigningKey = (New-Secret); PublicBaseUrl = $PublicBaseUrl }
        Webhooks          = @{ SigningKey = (New-Secret); AllowPrivateNetworks = $false }
        Images            = @{ AllowPrivateNetworks = $false }
        Editor            = @{ SigningKey = (New-Secret); AllowedFrameAncestors = @() }
        Admin             = @{ ApiKey = (New-Secret) }
        Logging           = @{ LogLevel = @{ Default = 'Information'; 'Microsoft.AspNetCore' = 'Warning'; 'Microsoft.EntityFrameworkCore' = 'Warning' } }
    }
    $settings | ConvertTo-Json -Depth 5 | Set-Content -Path $config -Encoding utf8
}

$production = Get-Content $config -Raw | ConvertFrom-Json
$connection = $production.ConnectionStrings.DocumentStudio

Write-Host 'Generando el paquete de migraciones (efbundle.exe)...'
dotnet ef migrations bundle --project $persistence --output (Join-Path $Target 'efbundle.exe') --force --configuration Release 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo generar efbundle.exe.' }

Write-Host 'Aplicando migraciones...'
& (Join-Path $Target 'efbundle.exe') --connection $connection
if ($LASTEXITCODE -ne 0) { throw 'Las migraciones fallaron.' }

if ($wasRunning) {
    Start-Service 'ACCloud.DocumentStudio'
    Write-Host 'Servicio reiniciado.'
}

Write-Host ''
Write-Host "Listo. Aplicación en $app (configuración: $config)."
if (-not $service) { Write-Host 'Para instalarla como servicio: ejecuta deploy\install-service.ps1 como administrador.' }
