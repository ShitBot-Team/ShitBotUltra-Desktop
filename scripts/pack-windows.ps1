[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string] $Architecture = 'x64',
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',
    [ValidateSet('Compact', 'Standalone')]
    [string] $Distribution = 'Compact',
    [string] $Version = '1.0.0',
    [string] $CoreReleaseTag = '',
    [string] $CoreAssetName = '',
    [string] $CoreNoticesAssetName = '',
    # These source selectors are intentionally available only in Debug mode.
    [string] $CoreSource = '',
    [string] $CoreRef = '',
    [string] $DownloadCacheDirectory = '',
    [string] $OutputDirectory = '',
    # Used by the project build target. It prepares Core without running dotnet.
    [switch] $PrepareCoreOnly,
    [string] $PreparedAssetsDirectory = '',
    [switch] $KeepCoreSymbols
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# -Debug is a PowerShell common parameter, not a second custom switch. Treat it
# as the explicit request for a Debug source build without enabling debug prompts.
if ($PSBoundParameters.ContainsKey('Debug') -and [bool] $PSBoundParameters['Debug']) { $Configuration = 'Debug' }
$DebugPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'

function Invoke-Native([string] $Program, [string[]] $Arguments) {
    $previousPreference = $ErrorActionPreference
    try {
        # Git and Go normally use stderr for progress.
        $ErrorActionPreference = 'Continue'
        & $Program @Arguments
        $exitCode = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousPreference }
    if ($exitCode -ne 0) { throw "$Program failed with exit code $exitCode." }
}

function Require-Tool([string] $Name) {
    if (-not (Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue)) {
        throw "Required tool not found: $Name."
    }
}

function Write-Utf8Json([string] $Path, $Value) {
    $json = $Value | ConvertTo-Json -Depth 12
    [IO.File]::WriteAllText($Path, $json + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false)))
}

function Get-SourceCorePayload([string] $Destination, [string] $Temp) {
    Require-Tool 'go'
    $source = $CoreSource
    if (-not $source) {
        Require-Tool 'git'
        $source = Join-Path $Temp 'core-source'
        if ($CoreRef) {
            Invoke-Native git @('init', '-q', $source)
            Invoke-Native git @('-C', $source, 'remote', 'add', 'origin', 'https://github.com/ShitBot-Team/ShitBotUltra.git')
            Invoke-Native git @('-C', $source, 'fetch', '--depth', '1', 'origin', $CoreRef)
            Invoke-Native git @('-C', $source, 'checkout', '--detach', 'FETCH_HEAD')
        } else {
            Invoke-Native git @('clone', '--depth', '1', 'https://github.com/ShitBot-Team/ShitBotUltra.git', $source)
        }
    }
    $source = (Resolve-Path -LiteralPath $source).Path
    if (-not (Test-Path -LiteralPath (Join-Path $source 'runtime/runtime.go')) -or
        -not (Test-Path -LiteralPath (Join-Path $source 'go.mod'))) {
        throw 'CoreSource must contain the Core go.mod and runtime/runtime.go.'
    }
    $revision = 'local-source'
    $dirty = 'unknown'
    if ((Test-Path -LiteralPath (Join-Path $source '.git')) -and
        (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
        $gitRoot = & git -C $source rev-parse --show-toplevel 2>$null
        if ($LASTEXITCODE -eq 0 -and [IO.Path]::GetFullPath([string] $gitRoot) -eq [IO.Path]::GetFullPath($source)) {
            $revision = ([string] (& git -C $source rev-parse HEAD)).Trim()
            if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40}$') { throw 'Could not identify the Core revision.' }
            $status = & git -C $source status '--porcelain' '--untracked-files=normal'
            if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the Core checkout.' }
            $dirty = if ($status) { 'yes' } else { 'no' }
        }
    }

    $workspace = Join-Path $Temp 'go.work'
    $previousWork = $env:GOWORK
    $previousGoOs = $env:GOOS
    $previousGoArch = $env:GOARCH
    $previousCgo = $env:CGO_ENABLED
    try {
        # A private workspace never edits a supplied Core checkout or its go.mod.
        $env:GOWORK = 'off'
        Push-Location $Temp
        try { Invoke-Native go @('work', 'init', $hostSource, $source) }
        finally { Pop-Location }
        $env:GOWORK = $workspace
        Invoke-Native go @('work', 'edit', '-replace', ('github.com/ShitBot-Team/ShitBotUltra@v0.0.0=' + $source), $workspace)
        $env:GOOS = 'windows'
        $env:GOARCH = if ($Architecture -eq 'x64') { 'amd64' } else { 'arm64' }
        $env:CGO_ENABLED = '0'
        Push-Location $hostSource
        try {
            $ldflags = if ($KeepCoreSymbols) { "-X main.version=$revision" } else { "-s -w -X main.version=$revision" }
            Invoke-Native go @('build', '-trimpath', '-buildvcs=false', '-ldflags', $ldflags, '-o', (Join-Path $Destination 'sbu.exe'), '.')
        } finally { Pop-Location }
    } finally {
        $env:GOWORK = $previousWork
        $env:GOOS = $previousGoOs
        $env:GOARCH = $previousGoArch
        $env:CGO_ENABLED = $previousCgo
    }
    Assert-CoreMachine (Join-Path $Destination 'sbu.exe') $Architecture
    Copy-CoreNotices $source (Join-Path $Destination 'core-source-notices')
    return [ordered] @{
        source_mode = 'debug-source'; repository = 'ShitBot-Team/ShitBotUltra'
        version = $revision; source_revision = $revision; working_tree_dirty = $dirty
        asset_name = ''; asset_sha256 = ''
        executable_sha256 = (Get-FileHash -LiteralPath (Join-Path $Destination 'sbu.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

function Get-PublishFiles([string] $Directory) {
    $prefix = [IO.Path]::GetFullPath($Directory).TrimEnd('\') + '\'
    $files = New-Object 'Collections.Generic.List[object]'
    foreach ($file in @(Get-ChildItem -LiteralPath $Directory -File -Recurse -Force | Sort-Object FullName)) {
        $relative = $file.FullName.Substring($prefix.Length).Replace('\', '/')
        if ($relative -ceq 'bundle-manifest.json') { continue }
        # The update contract contains only publish output, never live user data.
        if ($relative -match '^(?i:data|secrets|logs|run|backups|updates|plugins|plugin-data|templates|imports|renders|config)(/|$)' -or
            $relative -match '^(?i:config\.ya?ml|desktop\.settings\.json)$') {
            throw "Publish output unexpectedly contains a user-data path: $relative"
        }
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Publish output may not contain links.' }
        $files.Add([ordered] @{
            path = $relative; size = [long] $file.Length
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        })
    }
    return @($files.ToArray())
}

function Install-PreparedAssets([string] $Source, [string] $Target) {
    $targetFull = [IO.Path]::GetFullPath($Target).TrimEnd('\')
    if (-not $targetFull -or -not [IO.Path]::GetFileName($targetFull)) { throw 'Prepared assets must use a dedicated directory.' }
    if ($targetFull -eq $repo -or $targetFull -eq $hostSource -or
        $repo.StartsWith($targetFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Prepared assets cannot replace the repository or a parent directory.'
    }
    $marker = '.desktop-prepared-assets'
    if (Test-Path -LiteralPath $targetFull) {
        if (((Get-Item -LiteralPath $targetFull -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'Prepared assets directory may not be a link.'
        }
        if (-not (Test-Path -LiteralPath (Join-Path $targetFull $marker))) {
            throw 'Prepared assets directory already exists and was not created by this script. Choose an empty dedicated directory.'
        }
        Remove-Item -LiteralPath $targetFull -Recurse -Force
    }
    New-Item -ItemType Directory -Path $targetFull -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $targetFull $marker), 'ShitBotUltra Desktop prepared build assets')
    Copy-Item -Path (Join-Path $Source '*') -Destination $targetFull -Recurse -Force
}

if ($env:OS -ne 'Windows_NT') { throw 'Run this script on Windows.' }
if ($Configuration -eq 'Release' -and ($CoreSource -or $CoreRef)) {
    throw '-CoreSource and -CoreRef are Debug-only. Release downloads a verified published Core release.'
}
if ($Configuration -eq 'Debug' -and ($CoreReleaseTag -or $CoreAssetName -or $CoreNoticesAssetName)) {
    throw 'Release asset selectors do not apply to a Debug source build.'
}
if ($CoreSource -and $CoreRef) { throw 'Choose either -CoreSource or -CoreRef; a supplied checkout is not modified to switch refs.' }
if ($Version -notmatch '^(?:v)?([0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)$') {
    throw '-Version must be a numeric SemVer such as 1.2.3 or 1.2.3-preview.1.'
}
$Version = $Matches[1]
if ($PrepareCoreOnly -and -not $PreparedAssetsDirectory) { throw '-PrepareCoreOnly requires -PreparedAssetsDirectory.' }
if (-not $PrepareCoreOnly) { Require-Tool 'dotnet' }

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$hostSource = Join-Path $repo 'tools/core-host'
$project = Join-Path $repo 'src/ShitBotUltra.Desktop/ShitBotUltra.Desktop.csproj'
if (-not $DownloadCacheDirectory) {
    $DownloadCacheDirectory = Join-Path $repo 'src/ShitBotUltra.Desktop/obj/core-downloads'
}
$DownloadCacheDirectory = [IO.Path]::GetFullPath($DownloadCacheDirectory)
. (Join-Path $PSScriptRoot 'core-release.ps1')
$rid = "win-$Architecture"
$mode = $Distribution.ToLowerInvariant()
$platform = if ($Architecture -eq 'x64') { 'x64' } else { 'ARM64' }
$standalone = $Distribution -eq 'Standalone'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$temp = Join-Path ([IO.Path]::GetTempPath()) ('shitbotultra-package-' + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $temp 'publish'
$releaseAssets = Join-Path $temp 'release-assets'
$prerequisites = if ($standalone) {
    'Self-contained .NET 10 and Windows App SDK. Windows 10 build 19041 or newer; no separate .NET/Windows App Runtime installation is required.'
} else {
    'Framework-dependent. Install the matching-architecture .NET 10 runtime and Windows App Runtime required by Microsoft.WindowsAppSDK 2.7.0 before launching. Windows 10 build 19041 or newer.'
}

try {
    New-Item -ItemType Directory -Path $temp, $publish, $releaseAssets -Force | Out-Null
    $core = if ($Configuration -eq 'Debug') {
        Get-SourceCorePayload $releaseAssets $temp
    } else {
        Get-CoreReleasePayload $Architecture $CoreReleaseTag $CoreAssetName $CoreNoticesAssetName $temp $releaseAssets $DownloadCacheDirectory
    }
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $releaseAssets 'LICENSE-Desktop.txt')
    $manifest = [ordered] @{
        schema_version = 1; component = 'shitbotteam.ultra.desktop'; version = $Version
        runtime_identifier = $rid; distribution = $mode; configuration = $Configuration
        entrypoint = 'ShitBotUltra.Desktop.exe'; prerequisites = $prerequisites
        core = $core; files = @()
    }
    # This identity stub is embedded in Standalone so a lone EXE can still
    # identify its distribution. The final release ZIP gets the full file list.
    Write-Utf8Json (Join-Path $releaseAssets 'bundle-manifest.json') $manifest
    @(
        'ShitBotUltra Desktop and Core',
        "Desktop version: $Version", "Configuration: $Configuration", "Distribution: $mode", "Target: $rid",
        "Core source mode: $($core.source_mode)", "Core version/revision: $($core.version)",
        "Core executable SHA-256: $($core.executable_sha256)", $prerequisites,
        'Core data, Desktop settings and logs remain beside the launched EXE.',
        'A bundled Core is launched and authenticated automatically; external Core attachment is an advanced option.'
    ) | Set-Content -Encoding UTF8 (Join-Path $releaseAssets 'SOURCE-INFO.txt')

    if ($PrepareCoreOnly) {
        Install-PreparedAssets $releaseAssets $PreparedAssetsDirectory
        Write-Host "Prepared $Configuration Core assets for $rid."
        return
    }

    $publishArguments = @(
        'publish', $project, '-c', $Configuration, '-r', $rid,
        '--self-contained', $standalone.ToString().ToLowerInvariant(),
        ('-p:Platform=' + $platform), ('-p:Version=' + $Version),
        ('-p:DesktopDistribution=' + $Distribution),
        ('-p:WindowsAppSDKSelfContained=' + $standalone.ToString().ToLowerInvariant()),
        ('-p:EnableMsixTooling=' + $standalone.ToString().ToLowerInvariant()),
        ('-p:PublishSingleFile=' + $standalone.ToString().ToLowerInvariant()),
        ('-p:IncludeAllContentForSelfExtract=' + $standalone.ToString().ToLowerInvariant()),
        ('-p:IncludeNativeLibrariesForSelfExtract=' + $standalone.ToString().ToLowerInvariant()),
        ('-p:EnableCompressionInSingleFile=' + $standalone.ToString().ToLowerInvariant()),
        '-p:PublishReadyToRun=false', '-p:PublishTrimmed=false', '-p:PublishAot=false',
        ('-p:BundledReleaseAssetsPath=' + $releaseAssets), '-o', $publish
    )
    if ($Configuration -eq 'Release') { $publishArguments += @('-p:DebugType=None', '-p:DebugSymbols=false') }
    Invoke-Native dotnet $publishArguments

    $desktopExecutable = Join-Path $publish 'ShitBotUltra.Desktop.exe'
    if (-not (Test-Path -LiteralPath $desktopExecutable)) { throw 'Publish did not produce ShitBotUltra.Desktop.exe.' }
    if ($standalone) {
        $runtimeFiles = @(Get-ChildItem -LiteralPath $publish -File -Recurse | Where-Object {
            $_.Extension -ne '.pdb' -and $_.Name -ne 'ShitBotUltra.Desktop.exe'
        })
        if ($runtimeFiles.Count -ne 0) { throw 'Standalone publish left runtime files outside the EXE. The package was not emitted as a misleading single-file release.' }
    }
    $manifest.files = @(Get-PublishFiles $publish)
    if (-not @($manifest.files | Where-Object { $_.path -ceq $manifest.entrypoint }).Count) { throw 'Desktop entrypoint is absent from its publish manifest.' }
    Write-Utf8Json (Join-Path $publish 'bundle-manifest.json') $manifest

    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $output = Join-Path $OutputDirectory ("$rid-$mode-$($Configuration.ToLowerInvariant())")
    $archivePath = Join-Path $OutputDirectory ("ShitBotUltra.Desktop-$rid-$mode.zip")
    if ((Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath $archivePath) -or (Test-Path -LiteralPath ($archivePath + '.sha256'))) {
        throw 'Output already exists. Choose a new -OutputDirectory; existing packages are never overwritten.'
    }
    # The system temporary directory and requested output can be on different
    # volumes, where Directory.Move would fail.
    New-Item -ItemType Directory -Path $output | Out-Null
    foreach ($entry in @(Get-ChildItem -LiteralPath $publish -Force)) {
        Copy-Item -LiteralPath $entry.FullName -Destination $output -Recurse -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $compressionLevel = if ([Enum]::IsDefined([IO.Compression.CompressionLevel], 'SmallestSize')) {
        [IO.Compression.CompressionLevel]::SmallestSize
    } else {
        [IO.Compression.CompressionLevel]::Optimal
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($output, $archivePath, $compressionLevel, $false)
    $archiveHash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($archivePath + '.sha256', "$archiveHash  $([IO.Path]::GetFileName($archivePath))`n", (New-Object Text.UTF8Encoding($false)))
    Write-Host "Created $archivePath"
    Write-Host "Runnable package: $output"
    Write-Host $prerequisites
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
