$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
& dotnet run --project tests/Scm.Tests/Scm.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
