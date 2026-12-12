# Shared by the packaging entry point. This file defines helpers; it does not
# execute downloaded code or silently build a missing Release from source.

function Get-CoreProperty($Value, [string] $Name, $Default = $null) {
    $property = $Value.PSObject.Properties[$Name]
    if ($null -eq $property) { return $Default }
    return $property.Value
}

function Receive-CoreDownload([Net.Http.HttpClient] $Client, [uri] $Uri,
    [string] $Destination, [long] $Limit, [bool] $Api = $false) {
    $current = $Uri
    $timeout = New-Object Threading.CancellationTokenSource
    $timeout.CancelAfter([TimeSpan]::FromMinutes(5))
    try {
        for ($redirect = 0; $redirect -le 8; $redirect++) {
            if ($current.Scheme -ne 'https' -or $current.UserInfo -or
                ($current.Host -ne 'github.com' -and $current.Host -ne 'api.github.com' -and
                 -not $current.Host.EndsWith('.githubusercontent.com', [StringComparison]::OrdinalIgnoreCase))) {
                throw 'A Core download redirected outside the supported HTTPS GitHub asset hosts.'
            }
            $request = New-Object Net.Http.HttpRequestMessage([Net.Http.HttpMethod]::Get, $current)
            $response = $null
            try {
                $request.Headers.UserAgent.ParseAdd('ShitBotUltra-Desktop-Packaging/1.0')
                if ($Api -and $current.Host -eq 'api.github.com') {
                    $request.Headers.Accept.ParseAdd('application/vnd.github+json')
                    $request.Headers.Add('X-GitHub-Api-Version', '2022-11-28')
                    $credential = if ($env:GITHUB_TOKEN) { $env:GITHUB_TOKEN } else { $env:GH_TOKEN }
                    if ($credential) { $request.Headers.Authorization = New-Object Net.Http.Headers.AuthenticationHeaderValue('Bearer', $credential) }
                }
                $response = $Client.SendAsync($request, [Net.Http.HttpCompletionOption]::ResponseHeadersRead, $timeout.Token).GetAwaiter().GetResult()
                $status = [int] $response.StatusCode
                if ($status -in @(301, 302, 303, 307, 308)) {
                    if ($null -eq $response.Headers.Location -or $redirect -eq 8) { throw 'Core download redirect limit exceeded.' }
                    $current = New-Object uri($current, $response.Headers.Location)
                    continue
                }
                if ($status -eq 404 -and $Api) {
                    throw 'No published Core release is available at the requested GitHub release endpoint. Publish a Core release, select -CoreReleaseTag, or explicitly use -Configuration Debug for a source build.'
                }
                if (-not $response.IsSuccessStatusCode) { throw "Core download failed with HTTP $status. Check the release and GitHub API rate limit; GITHUB_TOKEN is optional for authenticated API access." }
                $length = $response.Content.Headers.ContentLength
                if ($null -ne $length -and $length -gt $Limit) { throw 'Core download exceeds its size limit.' }
                $source = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                $target = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
                try {
                    $buffer = New-Object byte[] 65536
                    [long] $total = 0
                    while (($count = $source.ReadAsync($buffer, 0, $buffer.Length, $timeout.Token).GetAwaiter().GetResult()) -gt 0) {
                        $total += $count
                        if ($total -gt $Limit) { throw 'Core download exceeds its size limit.' }
                        $target.Write($buffer, 0, $count)
                    }
                    $target.Flush($true)
                } finally { $target.Dispose(); $source.Dispose() }
                return
            } finally {
                if ($null -ne $response) { $response.Dispose() }
                $request.Dispose()
            }
        }
    } finally { $timeout.Dispose() }
}

function Get-CoreAssetHash($Release, $Asset, [Net.Http.HttpClient] $Client, [string] $Temp) {
    $digest = [string] (Get-CoreProperty $Asset 'digest' '')
    if ($digest -match '^sha256:([a-fA-F0-9]{64})$') { return $Matches[1].ToLowerInvariant() }
    if ($digest -and $digest -notmatch '^sha256:') { throw 'The Core asset digest uses an unsupported algorithm; publish a SHA-256 digest.' }
    $assets = @(Get-CoreProperty $Release 'assets' @())
    $sidecar = @($assets | Where-Object { $_.name -ceq ($Asset.name + '.sha256') -or $_.name -ceq ($Asset.name + '.sha256sum') })
    $checksums = if ($sidecar.Count -gt 0) { $sidecar } else {
        @($assets | Where-Object { $_.name -match '^(?i:SHA256SUMS(?:\.txt)?|checksums(?:[-_.]sha256)?\.txt|sha256sums\.txt)$' })
    }
    if ($checksums.Count -ne 1) { throw "Core asset '$($Asset.name)' needs its GitHub sha256 digest or one unambiguous SHA256SUMS/checksums asset." }
    $checksum = $checksums[0]
    if ([long] $checksum.size -le 0 -or [long] $checksum.size -gt 1048576) { throw 'The Core checksum asset has an invalid size.' }
    $path = Join-Path $Temp ('checksum-' + [guid]::NewGuid().ToString('N') + '.txt')
    Receive-CoreDownload $Client ([uri] $checksum.browser_download_url) $path 1048576
    $hashes = New-Object 'Collections.Generic.List[string]'
    foreach ($line in [IO.File]::ReadAllLines($path)) {
        if ($sidecar.Count -eq 1 -and $line -match '^\s*([a-fA-F0-9]{64})\s*$') { $hashes.Add($Matches[1].ToLowerInvariant()); continue }
        if ($line -match '^([a-fA-F0-9]{64})[ \t]+\*?(.+?)\s*$') {
            $hash = $Matches[1]; $name = $Matches[2]
            if ($name.StartsWith('./', [StringComparison]::Ordinal)) { $name = $name.Substring(2) }
            if ($name -ceq $Asset.name) { $hashes.Add($hash.ToLowerInvariant()) }
        } elseif ($line -match '^SHA256 \((.+)\) = ([a-fA-F0-9]{64})\s*$') {
            if ($Matches[1] -ceq $Asset.name) { $hashes.Add($Matches[2].ToLowerInvariant()) }
        }
    }
    if ($hashes.Count -ne 1) { throw "The checksum asset must contain exactly one SHA-256 for '$($Asset.name)'." }
    return $hashes[0]
}

function Save-CoreReleaseAsset($Release, $Asset, [Net.Http.HttpClient] $Client, [string] $Temp, [string] $CacheDirectory = '') {
    [long] $size = Get-CoreProperty $Asset 'size' 0
    if ($size -le 0 -or $size -gt 536870912) { throw 'Core release assets must be between 1 byte and 512 MiB.' }
    $url = [uri] $Asset.browser_download_url
    if ($url.Scheme -ne 'https' -or $url.Host -ne 'github.com' -or
        -not $url.AbsolutePath.StartsWith('/ShitBot-Team/ShitBotUltra/releases/download/', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Core assets must come from the selected Core repository release.'
    }
    $hash = Get-CoreAssetHash $Release $Asset $Client $Temp
    $extension = [IO.Path]::GetExtension([string] $Asset.name)
    $path = Join-Path $Temp ('asset-' + [guid]::NewGuid().ToString('N') + $extension)
    $cachePath = if ($CacheDirectory) { Join-Path $CacheDirectory ($hash + $extension.ToLowerInvariant()) } else { '' }
    if ($cachePath -and (Test-Path -LiteralPath $cachePath -PathType Leaf)) {
        try {
            $cached = Get-Item -LiteralPath $cachePath -Force
            if (($cached.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 -and
                $cached.Length -eq $size -and
                (Get-FileHash -LiteralPath $cachePath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $hash) {
                Copy-Item -LiteralPath $cachePath -Destination $path
                return [pscustomobject] @{ Path = $path; Sha256 = $hash }
            }
        } catch {
            Write-Verbose 'Cached Core asset was not readable; downloading a fresh verified copy.'
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
    }
    Receive-CoreDownload $Client $url $path $size
    if ((Get-Item -LiteralPath $path).Length -ne $size) { throw 'The downloaded Core asset size does not match GitHub metadata.' }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $hash) { throw "SHA-256 verification failed for Core asset '$($Asset.name)'." }
    if ($cachePath) {
        # Query latest metadata on every build; only immutable verified bytes are
        # cached. A failed cache write does not invalidate the verified download.
        $cacheTemporary = Join-Path $CacheDirectory ('.download-' + [guid]::NewGuid().ToString('N') + '.tmp')
        try {
            New-Item -ItemType Directory -Path $CacheDirectory -Force | Out-Null
            Copy-Item -LiteralPath $path -Destination $cacheTemporary
            Move-Item -LiteralPath $cacheTemporary -Destination $cachePath -Force
        } catch {
            Write-Verbose 'Verified Core download could not be cached; continuing with the temporary copy.'
        } finally {
            if (Test-Path -LiteralPath $cacheTemporary) { Remove-Item -LiteralPath $cacheTemporary -Force -ErrorAction SilentlyContinue }
        }
    }
    return [pscustomobject] @{ Path = $path; Sha256 = $hash }
}

function Expand-CoreArchive([string] $Archive, [string] $Destination) {
    Add-Type -AssemblyName System.IO.Compression
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    $root = [IO.Path]::GetFullPath($Destination).TrimEnd('\') + '\'
    $seen = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $stream = [IO.File]::OpenRead($Archive)
    $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Read)
    try {
        if ($zip.Entries.Count -gt 10000) { throw 'Core archive contains too many entries.' }
        [long] $total = 0
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName.Replace('\', '/')
            $parts = $name.TrimEnd('/').Split('/')
            if (-not $name -or $name.StartsWith('/') -or $name.Length -gt 240 -or
                (($entry.ExternalAttributes -shr 16) -band 61440) -eq 40960) { throw 'Core archive contains an unsafe path or link.' }
            foreach ($part in $parts) {
                if (-not $part -or $part -in @('.', '..') -or $part -match '[:<>"|?*\x00-\x1f]' -or
                    $part.Trim() -cne $part -or $part.EndsWith('.') -or
                    $part -match '^(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)') { throw 'Core archive contains an unsafe path.' }
            }
            if (-not $seen.Add($name.TrimEnd('/'))) { throw 'Core archive contains duplicate or case-colliding paths.' }
            $path = [IO.Path]::GetFullPath((Join-Path $Destination $name.Replace('/', '\')))
            if (-not $path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw 'Core archive path escapes its destination.' }
            if ($name.EndsWith('/')) { New-Item -ItemType Directory -Path $path -Force | Out-Null; continue }
            if ($entry.Length -gt 268435456 -or $entry.Length -gt 536870912 - $total) { throw 'Core archive exceeds its extracted size limit.' }
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($path)) -Force | Out-Null
            $source = $entry.Open()
            $target = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try {
                $buffer = New-Object byte[] 65536
                [long] $fileBytes = 0
                while (($count = $source.Read($buffer, 0, $buffer.Length)) -gt 0) {
                    $fileBytes += $count; $total += $count
                    if ($fileBytes -gt 268435456 -or $total -gt 536870912) { throw 'Core archive exceeds its extracted size limit.' }
                    $target.Write($buffer, 0, $count)
                }
                if ($fileBytes -ne $entry.Length) { throw 'Core archive entry length does not match its data.' }
            } finally { $target.Dispose(); $source.Dispose() }
        }
    } finally { $zip.Dispose(); $stream.Dispose() }
}

function Assert-CoreMachine([string] $Path, [string] $Architecture) {
    $reader = New-Object IO.BinaryReader([IO.File]::OpenRead($Path))
    try {
        if ($reader.BaseStream.Length -lt 256 -or $reader.ReadUInt16() -ne 23117) { throw 'The Core payload is not a Windows executable.' }
        $reader.BaseStream.Position = 60
        $offset = $reader.ReadInt32()
        if ($offset -lt 64 -or $offset -gt 1048576 -or $offset -gt $reader.BaseStream.Length - 24) { throw 'The Core executable has an invalid PE header.' }
        $reader.BaseStream.Position = $offset
        if ($reader.ReadUInt32() -ne 17744) { throw 'The Core executable has an invalid PE signature.' }
        $expected = if ($Architecture -eq 'x64') { 34404 } else { 43620 }
        if ($reader.ReadUInt16() -ne $expected) { throw "The downloaded Core executable does not target $Architecture." }
    } finally { $reader.Dispose() }
}

function Copy-CoreNotices([string] $Source, [string] $Destination) {
    $licenses = @(Get-ChildItem -LiteralPath $Source -File -Recurse | Where-Object {
        $_.FullName -notmatch '[\\/](node_modules|\.git)[\\/]' -and
        $_.Name -match '^(?i:LICENSE(?:[-_.].*)?|NOTICE(?:[-_.].*)?|COPYING(?:\..*)?|THIRD_PARTY.*|PROVENANCE\.json|ADDITIONAL_TERMS\.md|ASSET-LICENSES\.md|SOURCE-INFO\.txt|go\.mod|go\.sum)$'
    })
    if (-not @($licenses | Where-Object { $_.Name -match '^(?i:LICENSE(?:[-_.].*)?|COPYING(?:\..*)?)$' }).Count) {
        throw 'The Core release must include its license and notices, either in its ZIP or in a verified companion notices ZIP.'
    }
    $prefix = [IO.Path]::GetFullPath($Source).TrimEnd('\') + '\'
    foreach ($file in $licenses) {
        $relative = $file.FullName.Substring($prefix.Length)
        $target = Join-Path $Destination $relative
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
}

function Get-CoreReleasePayload([string] $Architecture, [string] $Tag, [string] $AssetName,
    [string] $NoticesAssetName, [string] $Temp, [string] $Destination, [string] $CacheDirectory = '') {
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $client = New-Object Net.Http.HttpClient($handler)
    $client.Timeout = [Threading.Timeout]::InfiniteTimeSpan
    try {
        $suffix = if ($Tag) { 'tags/' + [uri]::EscapeDataString($Tag) } else { 'latest' }
        $metadataPath = Join-Path $Temp 'core-release.json'
        Receive-CoreDownload $client ([uri] ('https://api.github.com/repos/ShitBot-Team/ShitBotUltra/releases/' + $suffix)) $metadataPath 4194304 $true
        $release = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json
        if ((Get-CoreProperty $release 'draft' $true) -or -not (Get-CoreProperty $release 'tag_name' '')) { throw 'The selected Core release is invalid or still a draft.' }
        $assets = @(Get-CoreProperty $release 'assets' @())
        $architecturePattern = if ($Architecture -eq 'x64') { '(?i)(^|[-_.])(x64|amd64)([-_.]|$)' } else { '(?i)(^|[-_.])(arm64|aarch64)([-_.]|$)' }
        $candidates = if ($AssetName) { @($assets | Where-Object { $_.name -ceq $AssetName }) } else {
            @($assets | Where-Object { $_.name -match '(?i)(^|[-_.])(windows|win)([-_.]|$)' -and
                $_.name -match $architecturePattern -and $_.name -match '(?i)\.(exe|zip)$' -and
                $_.name -notmatch '(?i)(source|notices|symbols|checksums|desktop|debug)' })
        }
        if ($candidates.Count -ne 1) { throw 'Core release needs exactly one matching Windows executable/ZIP asset. Use -CoreAssetName to select an unambiguous asset; source archives are not compiled in Release mode.' }
        $asset = $candidates[0]
        $download = Save-CoreReleaseAsset $release $asset $client $Temp $CacheDirectory
        $package = Join-Path $Temp 'core-release-package'
        New-Item -ItemType Directory -Path $package -Force | Out-Null
        if ($asset.name -match '(?i)\.zip$') {
            Expand-CoreArchive $download.Path $package
            $executables = @(Get-ChildItem -LiteralPath $package -Recurse -File | Where-Object { $_.Name -match '^(?i:sbu|core|shitbotultra(?:[.-]core)?)\.exe$' })
            if ($executables.Count -ne 1) { throw 'The Core archive must contain one recognizable Core host executable (sbu.exe, Core.exe or ShitBotUltra[.Core].exe).' }
            $executable = $executables[0].FullName
        } elseif ($asset.name -match '(?i)\.exe$') { $executable = $download.Path }
        else { throw 'Core release payload must be an EXE or ZIP containing a Windows executable.' }
        Assert-CoreMachine $executable $Architecture
        $noticeCandidates = if ($NoticesAssetName) { @($assets | Where-Object { $_.name -ceq $NoticesAssetName }) } else {
            $stem = [IO.Path]::GetFileNameWithoutExtension($asset.name)
            @($assets | Where-Object { $_.name -in @($asset.name + '.notices.zip', $stem + '.notices.zip', $stem + '-notices.zip', 'core-notices.zip', 'ShitBotUltra-Core-notices.zip') })
        }
        $notices = $package
        if ($noticeCandidates.Count -gt 1) { throw 'Multiple Core notices archives match; select -CoreNoticesAssetName explicitly.' }
        if ($noticeCandidates.Count -eq 1) {
            $noticeAsset = $noticeCandidates[0]
            if ($noticeAsset.name -notmatch '(?i)\.zip$') { throw 'The Core companion notices asset must be a ZIP.' }
            $noticeDownload = Save-CoreReleaseAsset $release $noticeAsset $client $Temp $CacheDirectory
            $notices = Join-Path $Temp 'core-release-notices'
            Expand-CoreArchive $noticeDownload.Path $notices
        } elseif ($NoticesAssetName) { throw 'The requested Core notices asset was not found in the selected release.' }
        Copy-CoreNotices $notices (Join-Path $Destination 'core-source-notices')
        Copy-Item -LiteralPath $executable -Destination (Join-Path $Destination 'sbu.exe')
        return [ordered] @{
            source_mode = 'release'; repository = 'ShitBot-Team/ShitBotUltra'
            version = [string] $release.tag_name; source_revision = [string] (Get-CoreProperty $release 'target_commitish' '')
            asset_name = [string] $asset.name; asset_sha256 = $download.Sha256
            executable_sha256 = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    } finally { $client.Dispose(); $handler.Dispose() }
}
