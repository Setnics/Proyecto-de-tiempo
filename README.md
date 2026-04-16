# WorkTracker

Aplicacion Windows para registrar tiempo productivo por proyecto. El cliente cuenta tiempo solo cuando hay un proyecto activo y la ventana en primer plano pertenece a una aplicacion marcada como productiva.

## Estructura

- `src/WorkTracker.Domain`: entidades y reglas de productividad.
- `src/WorkTracker.Contracts`: contratos compartidos entre API y cliente.
- `src/WorkTracker.Api`: API centralizada con autenticacion, proyectos, apps productivas, sesiones y reportes.
- `src/WorkTracker.Client`: cliente WPF con login, selector de proyecto, tracking de ventana activa y bandeja.
- `tests/WorkTracker.Tests`: pruebas unitarias de reglas de negocio.

## Ejecucion local

La API escucha por defecto en `http://localhost:5000`.

```powershell
$env:DOTNET_CLI_HOME=(Resolve-Path .).Path
$env:NUGET_PACKAGES=(Join-Path (Resolve-Path .).Path '.nuget\packages')
.\.dotnet\dotnet.exe run --project .\src\WorkTracker.Api\WorkTracker.Api.csproj
```

En otra terminal:

```powershell
$env:DOTNET_CLI_HOME=(Resolve-Path .).Path
$env:NUGET_PACKAGES=(Join-Path (Resolve-Path .).Path '.nuget\packages')
.\.dotnet\dotnet.exe run --project .\src\WorkTracker.Client\WorkTracker.Client.csproj
```

Usuario inicial:

- Correo: `admin@example.com`
- Clave: `Password123!`

## Verificacion

```powershell
$env:DOTNET_CLI_HOME=(Resolve-Path .).Path
$env:NUGET_PACKAGES=(Join-Path (Resolve-Path .).Path '.nuget\packages')
.\.dotnet\dotnet.exe restore .\WorkTracker.slnx --configfile .\NuGet.config
.\.dotnet\dotnet.exe build .\WorkTracker.slnx --no-restore
.\.dotnet\dotnet.exe test .\tests\WorkTracker.Tests\WorkTracker.Tests.csproj --no-build --no-restore
```

Por defecto, la API usa almacenamiento local persistido en `src/WorkTracker.Api/App_Data/worktracker-dev.json`.
Si quieres usar Supabase/PostgreSQL, cambia `DataStore` a `Supabase` y configura `ConnectionStrings:Supabase`.

## Lanzamiento rápido (dist/)

Ejecuta el siguiente comando para regenerar los ejecutables self-contained en la carpeta `dist/`:

```powershell
$env:DOTNET_CLI_HOME=(Resolve-Path .).Path
$env:NUGET_PACKAGES=(Join-Path (Resolve-Path .).Path '.nuget\packages')
$dotnet = ".\.dotnet\dotnet.exe"

& $dotnet restore .\WorkTracker.slnx -r win-x64 --configfile .\NuGet.config

& $dotnet publish .\src\WorkTracker.Api\WorkTracker.Api.csproj    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true --output .\dist --no-restore
& $dotnet publish .\src\WorkTracker.Client\WorkTracker.Client.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true --output .\dist --no-restore
& $dotnet publish .\src\WorkTracker.Launcher\WorkTracker.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true --output .\dist --no-restore
```

Una vez generados, haz doble clic en `dist\WorkTracker.exe` para iniciar la aplicación.
El launcher arranca la API en segundo plano y abre la ventana del cliente automáticamente.
Al cerrar la ventana principal, la API se detiene sola.
