<#
.SYNOPSIS
  Switch Wi-Fi Auto-Updater for modded Switch consoles (ftpsrv sysmodule on port 5000).

.DESCRIPTION
  Modes:
    -Mode Status       Find the Switch on the LAN (cached IP in state.json first, then a fast
                       parallel scan of the local /24), verify the authenticated FTP login from
                       ftpsrv_config.ini, cache the IP in state.json, and report the active
                       Smash plugin count.
    -Mode Check        List the live plugins over FTP (falls back to installed_versions.json when
                       the Switch is offline), query the GitHub Releases API for every tracked
                       component, and print a status table. Always writes the HUD status file
                       update_status.txt next to this script (read by libswitch_updater_hud.nro).
    -PublishStatus     (with -Mode Check) Also upload update_status.txt to
                       /ultimate/autoupdater/update_status.txt on the Switch, creating
                       /ultimate/autoupdater first if needed, then verify the remote size.
                       Combine with -DryRun to preview the upload without writing to the Switch.
    -Mode Status -PublishStatus
                       Quick Wi-Fi link ping (no GitHub check): finds the Switch, updates only the
                       link= / last_pinged= lines of the local update_status.txt (keeping the last
                       update-check results), and uploads it to /ultimate/autoupdater/update_status.txt.
    -DryRun            Preview only: never writes to the Switch.
    -Mode PushPlugin   Back up the existing remote plugin into pre_update_backups\<timestamp>\ on
                       this laptop, upload -LocalFile to the Smash skyline plugins folder, and
                       verify the remote size. Add -DryRun to print the plan only. -DryRun never
                       writes to the Switch and never creates a backup.

  The FTP password is read from ftpsrv_config.ini at runtime and is never printed or logged.
  Compatible with Windows PowerShell 5.1.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Status', 'Check', 'PushPlugin')]
    [string]$Mode,

    [string]$LocalFile,

    [switch]$DryRun,

    [switch]$PublishStatus,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$ScriptDir      = Split-Path -Parent $MyInvocation.MyCommand.Path
$ConfigPath     = Join-Path $ScriptDir 'ftpsrv_config.ini'
$StatePath      = Join-Path $ScriptDir 'state.json'
$InstalledPath  = Join-Path $ScriptDir 'installed_versions.json'
$BackupRoot     = Join-Path $ScriptDir 'pre_update_backups'
$FtpPort        = 5000
$PluginDir      = '/atmosphere/contents/01006A800016E000/romfs/skyline/plugins'
$StatusFilePath = Join-Path $ScriptDir 'update_status.txt'
$RemoteStatusDir  = '/ultimate/autoupdater'
$RemoteStatusPath = '/ultimate/autoupdater/update_status.txt'
$LastPingPath   = Join-Path $ScriptDir 'last_ping.txt'

# ---------------------------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------------------------

function Get-FtpCredential {
    if (-not (Test-Path -LiteralPath $ConfigPath)) { throw "ftpsrv config not found: $ConfigPath" }
    $user = $null; $pass = $null
    foreach ($line in Get-Content -LiteralPath $ConfigPath) {
        if ($line -match '^\s*user\s*=\s*(.*)$' -and -not $user) { $user = $Matches[1].Trim().Trim('"') }
        if ($line -match '^\s*pass\s*=\s*(.*)$' -and $null -eq $pass) { $pass = $Matches[1].Trim().Trim('"') }
    }
    if (-not $user -or $null -eq $pass) { throw 'Could not read FTP user/pass from ftpsrv_config.ini.' }
    return New-Object System.Net.NetworkCredential($user, $pass)
}

function New-FtpRequest {
    param([string]$Ip, [string]$Path, [string]$Method, [System.Net.NetworkCredential]$Credential)
    $uri = 'ftp://' + $Ip + ':' + $FtpPort + $Path
    $req = [System.Net.FtpWebRequest]::Create($uri)
    $req.Credentials = $Credential
    $req.Method      = $Method
    $req.UseBinary   = $true
    $req.UsePassive  = $true
    $req.KeepAlive   = $false
    $req.Timeout     = 15000
    $req.ReadWriteTimeout = 60000
    return $req
}

function Get-FtpListing {
    # Returns parsed entries: Name, IsDir, Size
    param([string]$Ip, [string]$Path, [System.Net.NetworkCredential]$Credential)
    if (-not $Path.EndsWith('/')) { $Path += '/' }
    $req = New-FtpRequest -Ip $Ip -Path $Path -Method ([System.Net.WebRequestMethods+Ftp]::ListDirectoryDetails) -Credential $Credential
    $resp = $req.GetResponse()
    try {
        $sr = New-Object System.IO.StreamReader($resp.GetResponseStream())
        $text = $sr.ReadToEnd()
        $sr.Close()
    } finally { $resp.Close() }
    $entries = @()
    foreach ($line in ($text -split "\r?\n")) {
        if (-not $line.Trim()) { continue }
        # UNIX style: "-rw-rw-rw- 1 unknown unknown 2068480 Dec 18 10:45 libarcropolis.nro"
        if ($line -match '^([\-dl])\S*\s+\d+\s+\S+\s+\S+\s+(\d+)\s+\S+\s+\d+\s+[\d:]+\s+(.+)$') {
            $entries += [pscustomobject]@{ Name = $Matches[3].Trim(); IsDir = ($Matches[1] -eq 'd'); Size = [int64]$Matches[2] }
        }
    }
    return $entries
}

function Test-FtpLogin {
    param([string]$Ip, [System.Net.NetworkCredential]$Credential)
    try {
        $null = Get-FtpListing -Ip $Ip -Path '/' -Credential $Credential
        return $true
    } catch { return $false }
}

function Get-FtpFileSize {
    param([string]$Ip, [string]$Path, [System.Net.NetworkCredential]$Credential)
    $dir  = $Path.Substring(0, $Path.LastIndexOf('/'))
    $name = $Path.Substring($Path.LastIndexOf('/') + 1)
    $hit = Get-FtpListing -Ip $Ip -Path $dir -Credential $Credential | Where-Object { -not $_.IsDir -and $_.Name -eq $name } | Select-Object -First 1
    if ($hit) { return [int64]$hit.Size }
    return $null
}

function Receive-FtpFile {
    param([string]$Ip, [string]$RemotePath, [string]$LocalPath, [System.Net.NetworkCredential]$Credential)
    $req = New-FtpRequest -Ip $Ip -Path $RemotePath -Method ([System.Net.WebRequestMethods+Ftp]::DownloadFile) -Credential $Credential
    $resp = $req.GetResponse()
    try {
        $in = $resp.GetResponseStream()
        $out = [System.IO.File]::Create($LocalPath)
        try { $in.CopyTo($out) } finally { $out.Close() }
    } finally { $resp.Close() }
}

function Send-FtpFile {
    param([string]$Ip, [string]$LocalPath, [string]$RemotePath, [System.Net.NetworkCredential]$Credential)
    $req = New-FtpRequest -Ip $Ip -Path $RemotePath -Method ([System.Net.WebRequestMethods+Ftp]::UploadFile) -Credential $Credential
    $bytes = [System.IO.File]::ReadAllBytes($LocalPath)
    $req.ContentLength = $bytes.Length
    $s = $req.GetRequestStream()
    try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Close() }
    $resp = $req.GetResponse()
    $status = $resp.StatusDescription
    $resp.Close()
    return $status
}

function Test-TcpPort {
    param([string]$Ip, [int]$Port, [int]$TimeoutMs = 700)
    $c = New-Object System.Net.Sockets.TcpClient
    try {
        $ar = $c.BeginConnect($Ip, $Port, $null, $null)
        if ($ar.AsyncWaitHandle.WaitOne($TimeoutMs) -and $c.Connected) { $c.EndConnect($ar); return $true }
        return $false
    } catch { return $false } finally { $c.Close() }
}

function Find-OpenPort {
    # Parallel TCP connect scan of a list of IPs.
    param([string[]]$Ips, [int]$Port, [int]$TimeoutMs = 900)
    $pending = @()
    foreach ($ip in $Ips) {
        $c = New-Object System.Net.Sockets.TcpClient
        try { $pending += [pscustomobject]@{ Ip = $ip; Client = $c; Async = $c.BeginConnect($ip, $Port, $null, $null) } } catch { $c.Close() }
    }
    $deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while ([DateTime]::UtcNow -lt $deadline -and ($pending | Where-Object { -not $_.Async.IsCompleted })) {
        Start-Sleep -Milliseconds 50
    }
    $open = @()
    foreach ($p in $pending) {
        try { if ($p.Async.IsCompleted -and $p.Client.Connected) { $open += $p.Ip } } catch {}
        $p.Client.Close()
    }
    return $open
}

function Get-LocalSubnets {
    $prefixes = @()
    try {
        Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop | Where-Object {
            $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*'
        } | ForEach-Object { $prefixes += ($_.IPAddress -replace '\.\d+$', '') }
    } catch {
        [System.Net.Dns]::GetHostAddresses([System.Net.Dns]::GetHostName()) | Where-Object {
            $_.AddressFamily -eq 'InterNetwork' -and $_.IPAddressToString -notlike '127.*' -and $_.IPAddressToString -notlike '169.254.*'
        } | ForEach-Object { $prefixes += ($_.IPAddressToString -replace '\.\d+$', '') }
    }
    return @($prefixes | Select-Object -Unique)
}

function Read-JsonFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json)
}

function Find-Switch {
    # Returns @{ Ip; Method } or $null. Verifies the authenticated FTP login on every candidate.
    param([System.Net.NetworkCredential]$Credential, [switch]$Quiet)
    $state = Read-JsonFile -Path $StatePath
    if ($state -and $state.switch_ip) {
        $cached = [string]$state.switch_ip
        if ((Test-TcpPort -Ip $cached -Port $FtpPort -TimeoutMs 1200) -and (Test-FtpLogin -Ip $cached -Credential $Credential)) {
            return @{ Ip = $cached; Method = 'cached IP from state.json' }
        }
        if (-not $Quiet) { Write-Host "Cached IP $cached did not answer on port $FtpPort; scanning local subnet(s)..." }
    }
    foreach ($prefix in (Get-LocalSubnets)) {
        $ips = @(1..254 | ForEach-Object { "$prefix.$_" })
        foreach ($ip in @(Find-OpenPort -Ips $ips -Port $FtpPort)) {
            if (Test-FtpLogin -Ip $ip -Credential $Credential) {
                return @{ Ip = $ip; Method = "subnet scan of $prefix.0/24" }
            }
        }
    }
    return $null
}

function Save-State {
    param([string]$Ip, [string]$Method)
    $obj = [ordered]@{
        switch_ip      = $Ip
        ftp_port       = $FtpPort
        found_via      = $Method
        last_connected = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    }
    ($obj | ConvertTo-Json) | Set-Content -LiteralPath $StatePath -Encoding UTF8
}

function Get-ActivePlugins {
    param([string]$Ip, [System.Net.NetworkCredential]$Credential)
    return @(Get-FtpListing -Ip $Ip -Path $PluginDir -Credential $Credential | Where-Object { -not $_.IsDir -and $_.Name -like '*.nro' })
}

function ConvertTo-VersionParts {
    param([string]$Text)
    if (-not $Text) { return $null }
    if ($Text -match '(\d+(?:\.\d+)*)') {
        return @($Matches[1].Split('.') | ForEach-Object { [int]$_ })
    }
    return $null
}

function Compare-Versions {
    # -1 if A<B, 0 equal, 1 if A>B, $null if unparsable
    param([string]$A, [string]$B)
    $pa = ConvertTo-VersionParts $A; $pb = ConvertTo-VersionParts $B
    if ($null -eq $pa -or $null -eq $pb) { return $null }
    $n = [Math]::Max($pa.Count, $pb.Count)
    for ($i = 0; $i -lt $n; $i++) {
        $x = if ($i -lt $pa.Count) { $pa[$i] } else { 0 }
        $y = if ($i -lt $pb.Count) { $pb[$i] } else { 0 }
        if ($x -lt $y) { return -1 }
        if ($x -gt $y) { return 1 }
    }
    return 0
}

function Get-LatestRelease {
    param([string]$Repo)
    # v1.6.9: ETag / If-None-Match conditional request + persistent cache (github_etag_cache.json next to ui_prefs.json,
    # same format as the desktop app). A 304 Not Modified does not count against the unauthenticated rate limit; when GitHub
    # answers 403/429 for rate limiting, the last cached response is used. Optional token: GITHUB_TOKEN env var or "github_token" in ui_prefs.json (never logged).
    $url = "https://api.github.com/repos/$Repo/releases/latest"
    $cacheFile = Join-Path $PSScriptRoot 'github_etag_cache.json'
    $cache = $null
    try { if (Test-Path $cacheFile) { $cache = Get-Content -Raw -Path $cacheFile -Encoding UTF8 | ConvertFrom-Json } } catch { $cache = $null }
    if ($null -eq $cache -or $null -eq $cache.entries) { $cache = [pscustomobject]@{ entries = [pscustomobject]@{} } }
    $entry = $null
    try { $entry = $cache.entries.$url } catch {}
    $req = [System.Net.HttpWebRequest]::Create($url)
    $req.Method = 'GET'; $req.UserAgent = 'SwitchAutoUpdater'; $req.Accept = 'application/vnd.github+json'; $req.Timeout = 20000
    $req.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
    if ($null -ne $entry -and $entry.etag) { $req.Headers.Add('If-None-Match', [string]$entry.etag) }
    $tok = $env:GITHUB_TOKEN
    if (-not $tok) { try { $pf = Join-Path $PSScriptRoot 'ui_prefs.json'; if (Test-Path $pf) { $tok = ((Get-Content -Raw -Path $pf -Encoding UTF8 | ConvertFrom-Json).github_token) } } catch {} }
    if ($tok) { $req.Headers.Add('Authorization', 'Bearer ' + ([string]$tok).Trim()) }
    $resp = $null; $code = 0; $errMsg = ''
    try {
        try { $resp = [System.Net.HttpWebResponse]$req.GetResponse() } catch [System.Net.WebException] { $resp = $_.Exception.Response; $errMsg = $_.Exception.Message; if ($null -eq $resp) { throw } }
        $code = [int]$resp.StatusCode
        $body = ''
        $sr = New-Object System.IO.StreamReader($resp.GetResponseStream(), [System.Text.Encoding]::UTF8)
        try { $body = $sr.ReadToEnd() } finally { $sr.Dispose() }
        $etag = [string]$resp.Headers['ETag']; $remaining = [string]$resp.Headers['X-RateLimit-Remaining']
    } catch {
        $code = 0; $errMsg = $_.Exception.Message; $body = ''; $etag = ''; $remaining = ''
    } finally { if ($null -ne $resp) { $resp.Close() } }
    $json = $null
    if ($code -eq 200) {
        $json = $body
        if ($etag) {
            try {
                $newEntry = [pscustomobject]@{ etag = $etag; body = $body; saved = [DateTime]::UtcNow.Ticks }
                if ($cache.entries.PSObject.Properties[$url]) { $cache.entries.$url = $newEntry } else { $cache.entries | Add-Member -NotePropertyName $url -NotePropertyValue $newEntry }
                $tmp = "$cacheFile.tmp"
                [System.IO.File]::WriteAllText($tmp, ($cache | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
                Move-Item -Force -Path $tmp -Destination $cacheFile
            } catch {}
        }
    } elseif (($code -eq 304 -or $code -eq 429 -or ($code -eq 403 -and ($remaining -eq '0' -or $body -match 'rate limit'))) -and $null -ne $entry -and $entry.body) {
        $json = [string]$entry.body
    }
    if ($null -ne $json) {
        try { $r = $json | ConvertFrom-Json; return [pscustomobject]@{ Ok = $true; Tag = [string]$r.tag_name; Url = [string]$r.html_url; Error = '' } } catch {}
    }
    if ($code -eq 403 -or $code -eq 429) { $errMsg = 'GitHub API rate limit reached and no cached response is available yet. Try again later, or set GITHUB_TOKEN.' }
    return [pscustomobject]@{ Ok = $false; Tag = ''; Url = "https://github.com/$Repo/releases"; Error = ("HTTP $code " + $errMsg).Trim() }
}


function Get-EasternTimestamp {
    # Local Eastern time like "2026-12-19 03:05 AM EST" (EDT during daylight saving).
    $tz = $null
    foreach ($id in @('Eastern Standard Time', 'America/New_York')) {
        try { $tz = [TimeZoneInfo]::FindSystemTimeZoneById($id); break } catch {}
    }
    $now = Get-Date
    if ($tz) {
        $et = [TimeZoneInfo]::ConvertTime($now, $tz)
        $abbr = if ($tz.IsDaylightSavingTime($et)) { 'EDT' } else { 'EST' }
    } else {
        $et = $now
        $abbr = if ($now.IsDaylightSavingTime()) { 'EDT' } else { 'EST' }
    }
    return ($et.ToString('yyyy-MM-dd hh:mm tt', [Globalization.CultureInfo]::InvariantCulture) + ' ' + $abbr)
}

function Write-StatusFile {
    # Writes the HUD status file (UTF-8, no BOM) in the key=value format parsed by
    # libswitch_updater_hud.nro:
    #   last_checked=2026-12-19 03:05 AM EST
    #   status=UPDATE_NEEDED | UP_TO_DATE
    #   item=<component>: <installed> -> <latest> [Hekate Reboot | Wi-Fi Push]
    #   link=OK (<ip>:5000) | OFFLINE
    #   last_pinged=<Eastern timestamp of last successful Wi-Fi FTP ping> | never
    param([object[]]$Updates, [int]$GitHubErrors, [string]$Source, [string]$Link = 'OFFLINE', [string]$LastPinged = 'never')
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('# Switch Mods Auto-Updater status for libswitch_updater_hud.nro (written by switch_updater.ps1 -Mode Check)')
    $lines.Add('last_checked=' + (Get-EasternTimestamp))
    if ($Updates.Count -gt 0) { $lines.Add('status=UPDATE_NEEDED') } else { $lines.Add('status=UP_TO_DATE') }
    foreach ($u in $Updates) {
        $kind = if ([string]$u.Category -like '*Hekate*') { 'Hekate Reboot' }
                elseif ([string]$u.Category -like '*Wi-Fi*') { 'Wi-Fi Push' }
                else { [string]$u.Category }
        $lines.Add(('item={0}: {1} -> {2} [{3}]' -f $u.Component, $u.Installed, $u.Latest, $kind))
    }
    $lines.Add('link=' + $Link)
    $lines.Add('last_pinged=' + $LastPinged)
    $lines.Add('github_errors=' + $GitHubErrors)
    $lines.Add('source=' + $Source)
    $text = ($lines -join "`n") + "`n"
    [System.IO.File]::WriteAllText($StatusFilePath, $text, (New-Object System.Text.UTF8Encoding($false)))
}

function Save-LastPing {
    # Records the Eastern timestamp of a successful authenticated Wi-Fi FTP login to the Switch.
    param([string]$Ip)
    $stamp = Get-EasternTimestamp
    [System.IO.File]::WriteAllText($LastPingPath, ($stamp + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    return $stamp
}

function Get-LastPing {
    if (Test-Path -LiteralPath $LastPingPath) {
        $t = (Get-Content -LiteralPath $LastPingPath -Raw -Encoding UTF8).Trim()
        if ($t) { return $t }
    }
    return 'never'
}

function Get-LinkValue {
    # "OK (<ip>:5000)" when the Switch answered the authenticated FTP login, otherwise "OFFLINE".
    param($Switch)
    if ($Switch) { return ('OK ({0}:{1})' -f $Switch.Ip, $FtpPort) }
    return 'OFFLINE'
}

function Update-StatusFileLink {
    # Updates only link= / last_pinged= in the local status file, preserving the last update-check
    # results (last_checked, status, item lines). Creates a minimal file if none exists yet.
    param([string]$Link, [string]$LastPinged)
    $kept = New-Object System.Collections.Generic.List[string]
    if (Test-Path -LiteralPath $StatusFilePath) {
        foreach ($line in (Get-Content -LiteralPath $StatusFilePath -Encoding UTF8)) {
            if ($line -match '^\s*(link|last_pinged)\s*=') { continue }
            $kept.Add($line.TrimEnd())
        }
    } else {
        $kept.Add('# Switch Mods Auto-Updater status for libswitch_updater_hud.nro (written by switch_updater.ps1)')
        $kept.Add('last_checked=never (no update check yet)')
        $kept.Add('status=UP_TO_DATE')
    }
    while ($kept.Count -gt 0 -and -not $kept[$kept.Count - 1].Trim()) { $kept.RemoveAt($kept.Count - 1) }
    $kept.Add('link=' + $Link)
    $kept.Add('last_pinged=' + $LastPinged)
    $text = ($kept -join "`n") + "`n"
    [System.IO.File]::WriteAllText($StatusFilePath, $text, (New-Object System.Text.UTF8Encoding($false)))
}

function Test-FtpDirectory {
    param([string]$Ip, [string]$Path, [System.Net.NetworkCredential]$Credential)
    try { $null = Get-FtpListing -Ip $Ip -Path $Path -Credential $Credential; return $true } catch { return $false }
}

function New-FtpDirectory {
    param([string]$Ip, [string]$Path, [System.Net.NetworkCredential]$Credential)
    $req = New-FtpRequest -Ip $Ip -Path $Path -Method ([System.Net.WebRequestMethods+Ftp]::MakeDirectory) -Credential $Credential
    $resp = $req.GetResponse()
    $status = $resp.StatusDescription
    $resp.Close()
    return $status
}

function Publish-StatusFile {
    # Uploads update_status.txt to /ultimate/autoupdater/update_status.txt on the Switch.
    param([switch]$PreviewOnly)
    if (-not (Test-Path -LiteralPath $StatusFilePath)) { Write-Host "PublishStatus: local status file missing: $StatusFilePath"; return 1 }
    $localSize = (Get-Item -LiteralPath $StatusFilePath).Length
    $cred = Get-FtpCredential
    $sw = Find-Switch -Credential $cred -Quiet
    if (-not $sw) {
        Write-Host 'PublishStatus:  Switch NOT FOUND on port 5000; status file not uploaded.'
        return 2
    }
    $dirsToCreate = @()
    foreach ($d in @('/ultimate', $RemoteStatusDir)) {
        if (-not (Test-FtpDirectory -Ip $sw.Ip -Path $d -Credential $cred)) { $dirsToCreate += $d }
    }
    $tag = if ($PreviewOnly) { ' (DRY RUN)' } else { '' }
    Write-Host "=== PublishStatus$tag ==="
    Write-Host ("Switch:        {0}:{1}" -f $sw.Ip, $FtpPort)
    Write-Host ("Local file:    {0} ({1} bytes)" -f $StatusFilePath, $localSize)
    if ($dirsToCreate.Count) { Write-Host ("Create dirs:   {0}" -f ($dirsToCreate -join ', ')) } else { Write-Host ("Create dirs:   none ({0} already exists)" -f $RemoteStatusDir) }
    Write-Host ("Upload target: {0}" -f $RemoteStatusPath)
    if ($PreviewOnly) {
        Write-Host 'DRY RUN complete: no directory created, nothing uploaded, Switch unchanged.'
        return 0
    }
    foreach ($d in $dirsToCreate) {
        $null = New-FtpDirectory -Ip $sw.Ip -Path $d -Credential $cred
        Write-Host ("Created dir:   {0}" -f $d)
    }
    $st = Send-FtpFile -Ip $sw.Ip -LocalPath $StatusFilePath -RemotePath $RemoteStatusPath -Credential $cred
    Write-Host ("Upload reply:  {0}" -f ([string]$st).Trim())
    $remoteSize = Get-FtpFileSize -Ip $sw.Ip -Path $RemoteStatusPath -Credential $cred
    if ($remoteSize -eq $localSize) {
        Write-Host ("Verified:      remote size {0} == local size {1}" -f $remoteSize, $localSize)
        return 0
    }
    Write-Host ("VERIFY FAILED: remote size {0} != local size {1}" -f $remoteSize, $localSize)
    return 1
}

# ---------------------------------------------------------------------------------------------
# Modes
# ---------------------------------------------------------------------------------------------

function Invoke-Status {
    $cred = Get-FtpCredential
    $sw = Find-Switch -Credential $cred
    if ($PublishStatus) {
        $pingStamp = if ($sw) { Save-LastPing -Ip $sw.Ip } else { $null }
        $linkVal = Get-LinkValue -Switch $sw
        $lastPing = if ($pingStamp) { $pingStamp } else { Get-LastPing }
        Update-StatusFileLink -Link $linkVal -LastPinged $lastPing
        Write-Host '=== Switch Wi-Fi Link Ping ==='
        Write-Host ("Wi-Fi link:    {0}" -f $linkVal)
        Write-Host ("Last pinged:   {0}" -f $lastPing)
        Write-Host ("Status file:   {0} (link / last_pinged refreshed, update results kept)" -f $StatusFilePath)
    }
    if (-not $sw) {
        Write-Host 'Switch: NOT FOUND (no authenticated ftpsrv login on port 5000).'
        if ($PublishStatus) {
            if ($DryRun) { Write-Host 'DRY RUN: nothing would be uploaded anyway; Switch unreachable.' }
            else { Write-Host 'PublishStatus:  Switch unreachable; status file not uploaded.' }
        }
        return 2
    }
    Save-State -Ip $sw.Ip -Method $sw.Method
    $plugins = Get-ActivePlugins -Ip $sw.Ip -Credential $cred
    Write-Host '=== Switch Wi-Fi Status ==='
    Write-Host ("Switch:          ONLINE at {0}:{1} (found via {2})" -f $sw.Ip, $FtpPort, $sw.Method)
    Write-Host 'FTP login:       OK (authenticated with credentials from ftpsrv_config.ini)'
    Write-Host ("Active plugins:  {0} in {1}" -f $plugins.Count, $PluginDir)
    foreach ($p in ($plugins | Sort-Object Name)) { Write-Host ("  - {0} ({1} bytes)" -f $p.Name, $p.Size) }
    Write-Host ("State saved:     {0}" -f $StatePath)
    if ($PublishStatus) {
        $pub = Publish-StatusFile -PreviewOnly:$DryRun
        if ($pub) { return $pub }
    }
    return 0
}

function Invoke-Check {
    $installed = Read-JsonFile -Path $InstalledPath
    if (-not $installed) { throw "installed_versions.json not found: $InstalledPath" }
    $cred = Get-FtpCredential
    $sw = Find-Switch -Credential $cred -Quiet
    $live = $null
    $pingStamp = $null
    if ($sw) {
        $pingStamp = Save-LastPing -Ip $sw.Ip
        Save-State -Ip $sw.Ip -Method $sw.Method
        try { $live = Get-ActivePlugins -Ip $sw.Ip -Credential $cred } catch { $live = $null }
    }

    Write-Host '=== Switch Update Check ==='
    if ($live) {
        Write-Host ("Source: live Switch at {0}:{1} via FTP ({2} active plugin files)" -f $sw.Ip, $FtpPort, $live.Count)
        Write-Host ("Live plugins: " + (($live | Sort-Object Name | ForEach-Object { $_.Name }) -join ', '))
    } else {
        Write-Host 'Source: Switch offline/unreachable - using installed_versions.json'
    }
    Write-Host ''

    $rows = @()
    $errors = 0
    foreach ($c in $installed.components) {
        $present = ''
        if ($live -and $c.file -and $c.file -like '*.nro' -and $c.remote_dir -eq $PluginDir) {
            $hit = $live | Where-Object { $_.Name -eq $c.file } | Select-Object -First 1
            $present = if ($hit) { 'yes' } else { 'MISSING' }
        }

        if (-not $c.repo) {
            $rows += [pscustomobject]@{
                Component = $c.name; Category = $c.category; Installed = $c.installed
                Latest = 'n/a'; Status = 'No public release repo'; 'On Switch' = $present; 'Release URL' = ''
            }
            continue
        }

        $rel = Get-LatestRelease -Repo $c.repo
        if (-not $rel.Ok) {
            $errors++
            $rows += [pscustomobject]@{
                Component = $c.name; Category = $c.category; Installed = $c.installed
                Latest = 'ERROR'; Status = "GitHub error: $($rel.Error)"; 'On Switch' = $present; 'Release URL' = $rel.Url
            }
            continue
        }

        $cmp = Compare-Versions -A $c.installed -B $rel.Tag
        $status = if ($null -eq $cmp) { 'Unknown installed version' }
                  elseif ($cmp -lt 0) { 'Update available' }
                  elseif ($cmp -eq 0) { 'Up to date' }
                  else { 'Installed newer than latest release' }
        if ($c.note) { $status = "$status ($($c.note))" }
        $rows += [pscustomobject]@{
            Component = $c.name; Category = $c.category; Installed = $c.installed
            Latest = $rel.Tag; Status = $status; 'On Switch' = $present; 'Release URL' = $rel.Url
        }
    }

    $rows | Format-Table -AutoSize Component, Category, Installed, Latest, Status, 'On Switch', 'Release URL' | Out-String -Width 260 | Write-Host

    $updates = @($rows | Where-Object { $_.Status -like 'Update available*' })
    if ($updates.Count) {
        Write-Host ("Updates available ({0}):" -f $updates.Count)
        foreach ($u in $updates) { Write-Host ("  - {0}: {1} -> {2} [{3}] {4}" -f $u.Component, $u.Installed, $u.Latest, $u.Category, $u.'Release URL') }
    } else {
        Write-Host 'No updates available.'
    }
    Write-Host ("GitHub errors: {0}" -f $errors)

    $src = if ($live) { "live Switch at $($sw.Ip):$FtpPort via FTP" } else { 'installed_versions.json (Switch offline)' }
    $linkVal = Get-LinkValue -Switch $sw
    $lastPing = if ($pingStamp) { $pingStamp } else { Get-LastPing }
    Write-StatusFile -Updates $updates -GitHubErrors $errors -Source $src -Link $linkVal -LastPinged $lastPing
    Write-Host ("Wi-Fi link:    {0}   (last pinged: {1})" -f $linkVal, $lastPing)
    Write-Host ("Status file:   {0}" -f $StatusFilePath)

    $pub = 0
    if ($PublishStatus) {
        $pub = Publish-StatusFile -PreviewOnly:$DryRun
    } elseif ($DryRun) {
        Write-Host 'DryRun: status file written locally only (add -PublishStatus to preview the Switch upload).'
    }

    if ($errors) { return 1 }
    if ($pub) { return $pub }
    return 0
}


function Get-FtpTextOrNull {
    # Downloads a small remote text file. Returns $null when it does not exist or cannot be read.
    param([string]$Ip, [string]$RemotePath, [System.Net.NetworkCredential]$Credential)
    try {
        $req = New-FtpRequest -Ip $Ip -Path $RemotePath -Method ([System.Net.WebRequestMethods+Ftp]::DownloadFile) -Credential $Credential
        $resp = $req.GetResponse()
        try {
            $sr = New-Object System.IO.StreamReader($resp.GetResponseStream())
            try { return $sr.ReadToEnd() } finally { $sr.Close() }
        } finally { $resp.Close() }
    } catch {
        return $null
    }
}

function Test-SmashRunning {
    # Reads /ultimate/autoupdater/smash_heartbeat.txt twice, 3 seconds apart.
    # libswitch_updater_hud.nro rewrites that file every 2 seconds while Smash is running,
    # so a changed value means the game is open. A missing or unchanged file means it is closed.
    # Only the change is compared, so Switch-vs-laptop clock skew does not matter.
    param([string]$Ip, [System.Net.NetworkCredential]$Credential)
    $path = '/ultimate/autoupdater/smash_heartbeat.txt'
    $first = Get-FtpTextOrNull -Ip $Ip -RemotePath $path -Credential $Credential
    if ($null -eq $first) {
        return @{ Running = $false; Detail = 'heartbeat file missing or unreadable' }
    }
    Start-Sleep -Seconds 3
    $second = Get-FtpTextOrNull -Ip $Ip -RemotePath $path -Credential $Credential
    if ($null -eq $second) {
        return @{ Running = $false; Detail = 'heartbeat file missing or unreadable on second read' }
    }
    $a = ([string]$first).Trim()
    $b = ([string]$second).Trim()
    if ($a -ne $b) {
        return @{ Running = $true; Detail = ("heartbeat changed: '{0}' -> '{1}'" -f $a, $b) }
    }
    return @{ Running = $false; Detail = ("heartbeat unchanged: '{0}'" -f $a) }
}

function Invoke-PushPlugin {
    if (-not $LocalFile) { throw 'PushPlugin requires -LocalFile <path to .nro>.' }
    if (-not (Test-Path -LiteralPath $LocalFile -PathType Leaf)) { throw "Local file not found: $LocalFile" }
    $item = Get-Item -LiteralPath $LocalFile
    if ($item.Extension -ne '.nro') { throw "Local file must be a .nro: $LocalFile" }
    if ($item.Length -le 0) { throw "Local file is empty: $LocalFile" }
    $bytes = [System.IO.File]::ReadAllBytes($item.FullName)
    if ($bytes.Length -lt 0x14 -or [System.Text.Encoding]::ASCII.GetString($bytes, 0x10, 4) -ne 'NRO0') {
        throw "Local file does not look like a Switch NRO (missing NRO0 magic): $LocalFile"
    }
    $name = $item.Name
    $remotePath = "$PluginDir/$name"
    $localHash = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash

    $cred = Get-FtpCredential
    $sw = Find-Switch -Credential $cred
    if (-not $sw) { throw 'Switch not found on port 5000; cannot push.' }
    Save-State -Ip $sw.Ip -Method $sw.Method

    $hb = Test-SmashRunning -Ip $sw.Ip -Credential $cred
    Write-Host ("Smash heartbeat: {0}" -f $hb.Detail)
    if ($hb.Running -and -not $Force) {
        Write-Host 'REFUSED: Smash is currently running. Close Smash before pushing a plugin, or pass -Force to override.'
        return 2
    }
    if ($hb.Running -and $Force) {
        Write-Host 'WARNING: Smash is currently running, but -Force was passed; continuing.'
    }

    $existingSize = Get-FtpFileSize -Ip $sw.Ip -Path $remotePath -Credential $cred
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $backupDir = Join-Path $BackupRoot $stamp
    $backupPath = Join-Path $backupDir $name

    $tag = ''
    if ($DryRun) { $tag = ' (DRY RUN - nothing will be written to the Switch)' }
    Write-Host "=== PushPlugin$tag ==="
    Write-Host ("Switch:        {0}:{1}" -f $sw.Ip, $FtpPort)
    Write-Host ("Local file:    {0} ({1} bytes, NRO0 OK, SHA-256 {2})" -f $item.FullName, $item.Length, $localHash)
    Write-Host ("Remote target: {0}" -f $remotePath)
    if ($null -ne $existingSize) {
        Write-Host ("Backup plan:   remote file exists ({0} bytes) -> download to {1}" -f $existingSize, $backupPath)
    } else {
        Write-Host ("Backup plan:   no existing {0} on the Switch -> nothing to back up (new plugin)" -f $name)
    }
    Write-Host ("Upload plan:   upload {0} bytes to {1}, then verify remote size == {0}" -f $item.Length, $remotePath)

    if ($DryRun) {
        Write-Host 'DRY RUN complete: no backup downloaded, nothing uploaded, Switch unchanged.'
        return 0
    }

    if ($null -ne $existingSize) {
        New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
        Receive-FtpFile -Ip $sw.Ip -RemotePath $remotePath -LocalPath $backupPath -Credential $cred
        $bSize = (Get-Item -LiteralPath $backupPath).Length
        if ($bSize -ne $existingSize) { throw "Backup size mismatch ($bSize vs $existingSize); aborting before upload." }
        Write-Host ("Backup saved:  {0} ({1} bytes)" -f $backupPath, $bSize)
    }

    $st = Send-FtpFile -Ip $sw.Ip -LocalPath $item.FullName -RemotePath $remotePath -Credential $cred
    Write-Host ("Upload reply:  {0}" -f ([string]$st).Trim())
    $remoteSize = Get-FtpFileSize -Ip $sw.Ip -Path $remotePath -Credential $cred
    if ($remoteSize -eq $item.Length) {
        Write-Host ("Verified:      remote size {0} == local size {1}" -f $remoteSize, $item.Length)
        return 0
    }
    Write-Host ("VERIFY FAILED: remote size {0} != local size {1}" -f $remoteSize, $item.Length)
    return 1
}

if ($PublishStatus -and $Mode -notin @('Check', 'Status')) { Write-Host '-PublishStatus is only used with -Mode Check or -Mode Status; ignoring it.' }

switch ($Mode) {
    'Status'     { exit (Invoke-Status) }
    'Check'      { exit (Invoke-Check) }
    'PushPlugin' { exit (Invoke-PushPlugin) }
}
