@echo off
setlocal DisableDelayedExpansion
chcp 65001 >nul
set "COGPU_LAUNCHER_FILE=%~f0"
powershell.exe -NoLogo -NoProfile -NonInteractive -Command "$source = Get-Content -LiteralPath $env:COGPU_LAUNCHER_FILE -Raw -Encoding UTF8; $parts = $source -split '(?m)^# COGPU_POWERSHELL_START\r?$', 2; & ([ScriptBlock]::Create($parts[1]))"
exit /b %ERRORLEVEL%
# COGPU_POWERSHELL_START
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$directoryUrl = 'https://yangziyi0528.github.io/cogpu-class-submit/class-link.json'
$keyId = 'e0f6cd0ba8c81b3f8dc5073f'
$defaultAddress = 'https://msg-lexmark-described-evolution.trycloudflare.com'
$signer = '+Ihg6tTu+Rx3wEoW9CcHlfaQ274bqK1P1NynkNAlao0LmXUcm/n/tJZeuS4OKmBGmDwh4iS+wLJcLeOOugrJXwSTG9ZJGdOy+9wHla9AdwVvOGEFtXqv/tNLUch5qw6WVgTNFqb8ZAuny5DBT6SNzRkAc9qMjeqbeupO27RCyp7H6i0tPQoD4sFjn0mW0LKkWAe1woIdcZAu4mPNLGPJNNv4g4xquVZTt6LGY4OWzgRQLuDgtZaQvcdpdwpK1s1kLvlorEztfWd3jNULUhn07+YL81CeYyoSOuI4oPsNBjjFjFs23pV4PIWQWwwkk1zuKv3J2JaUDCLE6xZCDUQDP3By/NP92Je7JM5guSvDF0KkTnWpFnbB9hf/o2YGE4mb9aMcZ7dHULYdfzkb7IPNddFepq4Jo1/D4tHRaAz0a1YN5BlF4E16jL+PdW0G/yFSWuGVvP/u6jCy/np6LdsGnOtxAqBitsk/yZAz3We6587+IEZk6yRkW7mX8YqTEduh'
$recipient = 'u6Vjx5r9ugZwHh7b5WSK+NfOqV9deyRNhJsS0cbjX56CNcQs0FM5uTt0LqgEcOrwBi45vVyBwMVxA+vK9MNjdHSSxppFk0mimxz0xIjIbEiUUc9s44T9C0ptpLj2TUD9WpNpe4uj2l5suWAXYkn+xWj91IpPR2pZzQahGzvh+xxSxUwSFvHuqKZ+V9Ujz1jwv6QlWTQnwikOGuYOR4ykl88zr9q1bqPo+6IE+nfXxOJNZthmdoo8wDhcVxptDyDJsTm9gZj77A7KAzKnJVWwEm6V52qDY5ZDY43sW5WrjOsWi5GncNI0sR+iwKhT5eozqLb3erUMDpyJ0yXmY5Siot7oz3wF2KiAi3UiAkeKINFvekhIo/55AQcA9ORMfpzZY4WMqlngKWlNy7Rqvb+ndo0BD6eG+WGa7SArZ1HQO4pSZo6D+cJNasGR5oLeC09ueojd/o9pkQf8HeTfv3Iqzfzd3r4hWVvjrxz5GwlaGQ5hGu1EK+tN6TxdeJrXXWHB'

function Import-ReceiverKey([string] $Modulus) {
    $parameters = [System.Security.Cryptography.RSAParameters]::new()
    $parameters.Modulus = [Convert]::FromBase64String($Modulus)
    $parameters.Exponent = [byte[]] @(1,0,1)
    $rsa = [System.Security.Cryptography.RSACng]::new()
    $rsa.ImportParameters($parameters)
    return $rsa
}

function Test-Receipt([string] $Message, [string] $Signature) {
    $rsa = Import-ReceiverKey $signer
    try {
        return $rsa.VerifyData([Text.Encoding]::ASCII.GetBytes($Message), [Convert]::FromBase64String($Signature),
            [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    } finally { $rsa.Dispose() }
}

function Protect-Configuration($Report) {
    $plain = [Text.Encoding]::UTF8.GetBytes(($Report | ConvertTo-Json -Depth 8 -Compress))
    $material = New-Object byte[] 64
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $aes = [System.Security.Cryptography.Aes]::Create()
    $mac = [System.Security.Cryptography.HMACSHA256]::new()
    $rsa = Import-ReceiverKey $recipient
    try {
        $random.GetBytes($material)
        $aes.Mode = [System.Security.Cryptography.CipherMode]::CBC
        $aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7
        $aes.Key = [byte[]] $material[0..31]
        $aes.GenerateIV()
        $mac.Key = [byte[]] $material[32..63]
        $encryptedKey = $rsa.Encrypt($material, [System.Security.Cryptography.RSAEncryptionPadding]::OaepSHA256)
        $enc = $aes.CreateEncryptor()
        try { $bytes = $enc.TransformFinalBlock($plain,0,$plain.Length) } finally { $enc.Dispose() }
        $packet = [ordered]@{
            v = 2
            id = $Report.report_id
            nonce = [guid]::NewGuid().ToString('N')
            wrap = [Convert]::ToBase64String($encryptedKey)
            iv = [Convert]::ToBase64String($aes.IV)
            data = [Convert]::ToBase64String($bytes)
        }
        $text = @('CoGPU2',$packet.id,$packet.nonce,$packet.wrap,$packet.iv,$packet.data) -join '.'
        $packet.tag = [Convert]::ToBase64String($mac.ComputeHash([Text.Encoding]::ASCII.GetBytes($text)))
        return $packet
    } finally {
        $aes.Dispose()
        $mac.Dispose()
        $rsa.Dispose()
        $random.Dispose()
        [Array]::Clear($plain,0,$plain.Length)
        [Array]::Clear($material,0,$material.Length)
    }
}

function Get-ReceiverAddress {
    $address = $defaultAddress
    try {
        $lookup = Invoke-RestMethod -Uri ($directoryUrl+'?v='+[guid]::NewGuid().ToString('N')) -Method Get -TimeoutSec 7 -MaximumRedirection 0 -UseBasicParsing
        if ($lookup.keyId -ceq $keyId -and $lookup.origin -is [string]) { $address = $lookup.origin }
    } catch {}
    if ($address -cnotmatch '^https://(?:[a-z0-9-]+(?:\.[a-z0-9]+)?\.devtunnels\.ms|cogpu-class-relay-[a-z0-9]+-37080\.app\.github\.dev|[a-z0-9-]+\.trycloudflare\.com)$') {
        throw 'unavailable'
    }
    $nonce = [guid]::NewGuid().ToString('N')
    $result = Invoke-RestMethod -Uri "$address/v2/status?nonce=$nonce" -Method Get -TimeoutSec 9 -MaximumRedirection 0 -UseBasicParsing -Headers @{Accept='application/json'}
    if ($result.key_id -cne $keyId -or $result.nonce -cne $nonce -or !(Test-Receipt "ready.$nonce" $result.signature)) { throw 'unverified' }
    return $address
}

function Send-Configuration($Packet, [string] $Address) {
    $body = [Text.Encoding]::UTF8.GetBytes(($Packet | ConvertTo-Json -Compress))
    $response = Invoke-RestMethod -Uri "$Address/v2/submit" -Method Post -ContentType 'application/json; charset=utf-8' -Body $body -TimeoutSec 12 -MaximumRedirection 0 -UseBasicParsing -Headers @{Accept='application/json'}
    $expected = @('saved',$Packet.id,$Packet.nonce,$Packet.tag) -join '.'
    if ($response.report_id -cne $Packet.id -or !(Test-Receipt $expected $response.signature)) { throw 'missing_receipt' }
}

function Read-Configuration {
function Invoke-LocalProbe {
    param(
        [string] $Command,
        [string] $Arguments
    )

    $executable = Get-Command $Command -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if (-not $executable) {
        return [pscustomobject] @{ Status = 'not_found'; Output = '' }
    }

    $process = [System.Diagnostics.Process]::new()
    $stdout = [System.IO.MemoryStream]::new()
    try {
        $process.StartInfo.FileName = $executable.Source
        $process.StartInfo.Arguments = $Arguments
        $process.StartInfo.UseShellExecute = $false
        $process.StartInfo.CreateNoWindow = $true
        $process.StartInfo.RedirectStandardOutput = $true
        $process.StartInfo.RedirectStandardError = $true
        $null = $process.Start()
        $readOutput = $process.StandardOutput.BaseStream.CopyToAsync($stdout)
        $readError = $process.StandardError.BaseStream.CopyToAsync([System.IO.Stream]::Null)
        if (-not $process.WaitForExit(7000)) {
            try { $process.Kill() } catch {}
            return [pscustomobject] @{ Status = 'timed_out'; Output = '' }
        }
        if (-not [System.Threading.Tasks.Task]::WaitAll(
            [System.Threading.Tasks.Task[]] @($readOutput, $readError), 1000
        )) {
            return [pscustomobject] @{ Status = 'timed_out'; Output = '' }
        }
        if ($process.ExitCode -ne 0) {
            return [pscustomobject] @{ Status = 'unavailable'; Output = '' }
        }

        $bytes = $stdout.ToArray()
        $encoding = [System.Text.Encoding]::UTF8
        if ($Command -eq 'wsl.exe' -and ($bytes -contains 0)) {
            $encoding = [System.Text.Encoding]::Unicode
        }
        $output = $encoding.GetString($bytes).TrimStart([char] 0xFEFF).Trim()
        return [pscustomobject] @{ Status = 'ok'; Output = $output }
    } catch {
        return [pscustomobject] @{ Status = 'unavailable'; Output = '' }
    } finally {
        $process.Dispose()
        $stdout.Dispose()
    }
}
$os = [ordered] @{ architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() }
$displayAdapters = @()
    $windows = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $os.family = 'Windows'
    $os.edition = [string] $windows.EditionID
    $os.version = [string] $windows.DisplayVersion
    $os.build = "$($windows.CurrentBuildNumber).$($windows.UBR)"
    try {
        $displayAdapters = @(Get-CimInstance -ClassName Win32_VideoController -OperationTimeoutSec 5 |
            Select-Object -ExpandProperty Name)
    } catch {}
    $wsl = Invoke-LocalProbe 'wsl.exe' '--list --verbose'
    $gpuCommand = 'nvidia-smi.exe'
    $dockerCommand = 'docker.exe'
$gpuProbe = Invoke-LocalProbe $gpuCommand '--query-gpu=name,driver_version,memory.total --format=csv,noheader,nounits'
$nvidiaGpus = @()
if ($gpuProbe.Status -eq 'ok' -and $gpuProbe.Output) {
    $nvidiaGpus = @($gpuProbe.Output -split '\r?\n' |
        ConvertFrom-Csv -Header 'model', 'driver', 'total_vram_mib' |
        Where-Object { $_.model -and $_.driver -and $_.total_vram_mib } |
        ForEach-Object {
            [ordered] @{
                model = $_.model.Trim()
                driver = $_.driver.Trim()
                total_vram_mib = $_.total_vram_mib.Trim()
            }
        })
}
if ($gpuProbe.Status -eq 'ok' -and $nvidiaGpus.Count -eq 0) { $gpuProbe.Status = 'no_data' }
$dockerClient = Invoke-LocalProbe $dockerCommand '--version'
$dockerServer = [pscustomobject] @{ Status = 'not_checked'; Output = '' }
$dockerGpu = [pscustomobject] @{ Status = 'not_checked'; Output = '' }
if ($dockerClient.Status -eq 'ok') {
    $dockerHost = $env:DOCKER_HOST
    if (-not $dockerHost -or $env:DOCKER_CONTEXT) {
        $dockerHost = (Invoke-LocalProbe $dockerCommand 'context inspect --format "{{.Endpoints.docker.Host}}"').Output
    }
    if ($dockerHost -match '^(npipe:////\./pipe/|unix:///|tcp://(localhost|127\.0\.0\.1):\d+$)') {
        $dockerServer = Invoke-LocalProbe $dockerCommand 'version --format "{{.Server.Version}}"'
    } elseif ($dockerHost) {
        $dockerServer.Status = 'nonlocal_context'
    } else {
        $dockerServer.Status = 'context_unavailable'
    }
}
$wslVersions = @($wsl.Output -split "\r?\n" | ForEach-Object { if ($_.TrimEnd() -match "\s([12])$") { $Matches[1] } } | Sort-Object -Unique)
$id = [guid]::NewGuid().ToString("N")
$report = [ordered] @{
    schema_version = 1
    report_id = $id
    collected_at_utc = [datetime]::UtcNow.ToString('o')
    node_label = $id.Substring(0,8)
    os = $os
    display_adapters = $displayAdapters
    nvidia = [ordered] @{ status = $gpuProbe.Status; gpus = $nvidiaGpus }
    wsl = [ordered] @{ status = $wsl.Status; version = ($wslVersions -join ",") }
    docker = [ordered] @{
        cli_status = $dockerClient.Status
        cli_version = $dockerClient.Output
        server_status = $dockerServer.Status
        server_version = $dockerServer.Output
        gpu_container_status = $dockerGpu.Status
    }
}
return $report
}

# ENTRY_POINT
Write-Host 'CoGPU 第 2 组 · 班级电脑配置提交'
Write-Host '将加密发送 Windows 版本、显卡、显存、驱动、WSL 和 Docker 状态给收集人。'
Write-Host '正在确认收集人的电脑在线…'
$packet = $null
for ($attempt = 1; $attempt -le 3; $attempt++) {
    try {
        $address = Get-ReceiverAddress
        if (!$packet) {
            Write-Host '正在检查配置，请稍候…'
            $packet = Protect-Configuration (Read-Configuration)
        }
        Send-Configuration $packet $address
        Write-Host ''
        Write-Host ('发送成功，回执号 ' + $packet.id.Substring(0,8).ToUpperInvariant()) -ForegroundColor Green
        Write-Host '可以关闭此窗口。'
        Start-Sleep -Seconds 8
        exit 0
    } catch {
        if ($attempt -lt 3) {
            Write-Host '连接暂时不可用，正在重试…'
            Start-Sleep -Seconds (2*$attempt)
        }
    }
}
Write-Host '没有收到成功回执。请确认网络正常、收集人在线后，再双击此文件。' -ForegroundColor Yellow
Write-Host '如多次失败，请联系第 2 组。'
Start-Sleep -Seconds 15
exit 1
