# 복붙링 "Windows 따라가기" 시험: Windows 앱 모드(밝게/어둡게)를 잠깐 바꿔 편집 창 색이 따라가는지 보고, 원래 값으로 되돌린다.
# 키보드·마우스 입력은 없다. Windows 설정 HKCU\...\Themes\Personalize\AppsUseLightTheme 한 값만 바꿨다 되돌린다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\theme-follow.ps1 -Exe <복붙링.exe> -Work <작업 폴더>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Bc {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  public static void Broadcast() { IntPtr r; SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 3000, out r); }
}
"@
$key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
$orig = (Get-ItemProperty $key -Name AppsUseLightTheme -ErrorAction SilentlyContinue).AppsUseLightTheme
if ($null -eq $orig) { "AppsUseLightTheme 값이 없어 시험하지 않습니다."; return }

function SetLight($v) { Set-ItemProperty $key -Name AppsUseLightTheme -Value $v -Type DWord; [Bc]::Broadcast(); Start-Sleep -Milliseconds 1500 }
# 편집 창 왼쪽 위 빈 곳의 밝기(0~255)
function Brightness($h) {
    $r = New-Object E2E+RECT; [E2E]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); [Bc]::PrintWindow($h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc); $g.Dispose()
    $c = $bmp.GetPixel(30, [int](($r.B - $r.T) * 0.9)); $bmp.Dispose()
    return [int](($c.R + $c.G + $c.B) / 3)
}

New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "theme-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$seed = '{ "schemaVersion": 1, "activeSet": 0, "sets": [], "options": { "startWithWindows": false, "themeMode": "system" } }'
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $seed, (New-Object System.Text.UTF8Encoding $false))
$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_NO_HOOK = "1"
$app = Start-Process $Exe -PassThru
Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_NO_HOOK
try {
    $h = [IntPtr]::Zero
    for ($i = 0; $i -lt 40 -and $h -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $h = [E2E]::FindWindow([NullString]::Value, "복붙링") }
    Start-Sleep -Milliseconds 800
    SetLight 1; $light = Brightness $h
    SetLight 0; $dark = Brightness $h
    SetLight 1; $light2 = Brightness $h
    "밝기: 밝게=$light 어둡게=$dark 다시 밝게=$light2"
    Check "W01" "Windows 밝게 → 편집 창 밝음" $true ($light -gt 180)
    Check "W02" "Windows 어둡게 → 편집 창 어두움(다시 켜지 않고 바로)" $true ($dark -lt 80)
    Check "W03" "다시 밝게 → 편집 창 밝음" $true ($light2 -gt 180)
}
catch { "중단: " + $_.Exception.Message }
finally {
    SetLight $orig
    if (-not $app.HasExited) { $app.CloseMainWindow() | Out-Null; if (-not $app.WaitForExit(3000)) { Stop-Process -Id $app.Id -Force } }
}
Check "W04" "Windows 설정을 원래 값으로 되돌림" ([string]$orig) ([string](Get-ItemProperty $key -Name AppsUseLightTheme).AppsUseLightTheme)
$results | Format-Table -AutoSize | Out-String -Width 200
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
