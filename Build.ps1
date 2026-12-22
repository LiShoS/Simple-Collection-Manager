param([switch]$SkipTests,[switch]$SkipUiSmoke)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK first: winget install Microsoft.DotNet.SDK.10'
}
$sdks = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not ($sdks -match '^10\.')) {
    throw 'The .NET 10 SDK is required: winget install Microsoft.DotNet.SDK.10'
}
function Invoke-Dotnet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
}
function Test-Interaction {
    param([string]$Published,[string]$Mode = '--web-self-test')
    $probe = Join-Path ([System.IO.Path]::GetTempPath()) ("SCM-interaction-" + [guid]::NewGuid().ToString("N"))
    $proc = $null
    try {
        New-Item -ItemType Directory -Path $probe | Out-Null
        Get-ChildItem -LiteralPath $Published -Force | Copy-Item -Destination $probe -Recurse -Force
        $proc = Start-Process -FilePath (Join-Path $probe 'SimpleCollectionManager.exe') -ArgumentList $Mode -WorkingDirectory $probe -PassThru
        if (-not $proc.WaitForExit(120000)) { throw 'Populated-library interaction smoke test timed out.' }
        $report = Join-Path $probe 'SelfTestResult.txt'
        if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report | Write-Host } else { throw 'Interaction smoke test did not produce a report.' }
        if ($proc.ExitCode -ne 0) { throw "Interaction smoke test failed: $($proc.ExitCode)" }
    } finally {
        if ($null -ne $proc) { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force; $proc.WaitForExit() }; $proc.Dispose() }
        if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe -Recurse -Force }
    }
}
$output = Join-Path $PSScriptRoot 'Release'
$stage = Join-Path ([System.IO.Path]::GetTempPath()) ("SCM-build-" + [guid]::NewGuid().ToString("N"))
try {
    # Use the current single-file loader; only native libraries are extracted.
    Invoke-Dotnet -Arguments @('publish','src/Scm.Desktop/Scm.Desktop.csproj','-c','Release','-r','win-x64','--self-contained','true','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:DebugType=None','-p:DebugSymbols=false','-o',$stage)
    if (-not (Test-Path -LiteralPath (Join-Path $stage 'SimpleCollectionManager.exe') -PathType Leaf)) { throw 'Build finished without SimpleCollectionManager.exe.' }
    $publishedItems = @(Get-ChildItem -LiteralPath $stage -Force)
    if ($publishedItems.Count -ne 1 -or $publishedItems[0].Name -ne 'SimpleCollectionManager.exe' -or $publishedItems[0].PSIsContainer) {
        throw ('Single-file packaging failed. Unexpected publish items: ' + (($publishedItems | ForEach-Object Name) -join ', '))
    }
    Write-Host 'PASS: publish contains exactly one executable.'
    & (Join-Path $PSScriptRoot 'tests/validation/VerifyPublishedIcon.ps1') -Executable (Join-Path $stage 'SimpleCollectionManager.exe') -Icon (Join-Path $PSScriptRoot 'src/Scm.Desktop/Web/library.ico')
    if (-not $SkipTests) {
        Invoke-Dotnet -Arguments @('run','--project','tests/Scm.Tests/Scm.Tests.csproj','-c','Release')
    }
    if (-not $SkipUiSmoke) {
        Test-Interaction -Published $stage -Mode '--web-self-test'
        Test-Interaction -Published $stage -Mode '--web-self-test-light'
    } else { Write-Warning 'Windows startup smoke checks were skipped.' }
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $stage 'SimpleCollectionManager.exe') -Destination (Join-Path $output 'SimpleCollectionManager.exe') -Force
    [ScmPublishedIconCheck]::RefreshShellIcon((Join-Path $output 'SimpleCollectionManager.exe'))
    Write-Host "Built: $(Join-Path $output 'SimpleCollectionManager.exe')"
    Write-Host 'User data were not touched by the build.'
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
