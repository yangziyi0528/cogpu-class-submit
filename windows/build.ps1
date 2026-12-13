$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$website=Split-Path -Parent $PSScriptRoot
$output=Join-Path $website 'CoGPU-Collect.exe'
$sources=@('Collector.cs','Hardware.cs','Delivery.cs','ReceiverKeys.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$manifest=Join-Path $PSScriptRoot 'Collector.manifest'
if (!(Test-Path -LiteralPath $compiler)){throw 'Requires Windows with .NET Framework 4.8 and the C# compiler.'}
Add-Type -AssemblyName System.Drawing
$iconPath=Join-Path ([IO.Path]::GetTempPath()) ('CoGPU-'+[guid]::NewGuid().ToString('N')+'.ico')
$bitmap=[Drawing.Bitmap]::new(64,64)
$canvas=[Drawing.Graphics]::FromImage($bitmap)
$mint=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(131,221,207))
try {
    $canvas.Clear([Drawing.Color]::FromArgb(35,91,215))
    $canvas.FillRectangle([Drawing.Brushes]::White,13,13,16,16)
    $canvas.FillRectangle([Drawing.Brushes]::White,35,13,16,16)
    $canvas.FillRectangle([Drawing.Brushes]::White,13,35,16,16)
    $canvas.FillRectangle($mint,35,35,16,16)
    $icon=[Drawing.Icon]::FromHandle($bitmap.GetHicon())
    $file=[IO.File]::Open($iconPath,'CreateNew','Write')
    try { $icon.Save($file) } finally { $file.Dispose(); $icon.Dispose() }
    & $compiler /nologo /codepage:65001 /t:winexe /optimize+ /platform:anycpu /warnaserror+ /r:System.Management.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/win32manifest:$manifest" "/win32icon:$iconPath" "/out:$output" @sources
    if ($LASTEXITCODE -ne 0){throw 'Compilation failed'}
} finally {
    $mint.Dispose()
    $canvas.Dispose()
    $bitmap.Dispose()
    if(Test-Path -LiteralPath $iconPath){Remove-Item -LiteralPath $iconPath}
}
$sum=(Get-FileHash -Algorithm SHA256 -LiteralPath $output).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$output.sha256","$sum  CoGPU-Collect.exe"+[Environment]::NewLine,[Text.Encoding]::ASCII)
Write-Host "Built CoGPU-Collect.exe  SHA256 $sum"
