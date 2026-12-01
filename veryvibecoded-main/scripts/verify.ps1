$ErrorActionPreference='Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
  dotnet restore Energo.slnx --locked-mode
  if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }
  dotnet build Energo.slnx -c Release --no-restore
  if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
  dotnet test Energo.slnx -c Release --no-build --no-restore
  if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
  dotnet tool restore
  if ($LASTEXITCODE -ne 0) { throw 'Tool restore failed' }
  dotnet ef migrations has-pending-model-changes --project src/Energo.Persistence --startup-project src/Energo.Persistence
  if ($LASTEXITCODE -ne 0) { throw 'Migration snapshot differs from model' }
  dotnet run --project src/Energo.ScriptRunner --no-build -c Release -- --self-test
  if ($LASTEXITCODE -ne 0) { throw 'Runner check failed' }
  Push-Location web
  try { npm ci; if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }; npm run build; if ($LASTEXITCODE -ne 0) { throw 'Frontend failed' } } finally { Pop-Location }
} finally { Pop-Location }
