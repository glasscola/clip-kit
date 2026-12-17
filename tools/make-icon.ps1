# 복붙링 아이콘(app.ico) 생성: 파란 고리 + 네 조각 틈. 16/24/32/48/64/256px PNG를 ICO로 묶는다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 -Out src\BokbutRing\app.ico
param([Parameter(Mandatory = $true)][string]$Out)

Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 256
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $blue = [System.Drawing.Color]::FromArgb(255, 10, 92, 255)
    $pad = [Math]::Max(1, $s * 0.06)
    $outer = $s - 2 * $pad
    $width = $outer * 0.26
    $pen = New-Object System.Drawing.Pen $blue, $width
    $r = $pad + $width / 2
    $d = $outer - $width
    $g.DrawEllipse($pen, [single]$r, [single]$r, [single]$d, [single]$d)
    if ($s -ge 24) {
        # 네 조각 사이 틈(대각선)
        $gap = New-Object System.Drawing.Pen ([System.Drawing.Color]::Transparent), ([Math]::Max(1, $s * 0.05))
        $g.CompositingMode = 'SourceCopy'
        $c = $s / 2
        foreach ($deg in 45, 135, 225, 315) {
            $rad = $deg * [Math]::PI / 180
            $x1 = $c + ($outer / 2 - $width - 1) * [Math]::Sin($rad); $y1 = $c - ($outer / 2 - $width - 1) * [Math]::Cos($rad)
            $x2 = $c + ($outer / 2 + 1) * [Math]::Sin($rad); $y2 = $c - ($outer / 2 + 1) * [Math]::Cos($rad)
            $g.DrawLine($gap, [single]$x1, [single]$y1, [single]$x2, [single]$y2)
        }
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngs += , $ms.ToArray()
}

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
Write-Output "생성: $Out"
