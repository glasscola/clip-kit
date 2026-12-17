# 복붙링 관리자 권한 창 알림 시험: 작업 관리자(관리자 권한으로 자동 실행)를 앞으로 가져와 알림이 한 번만 뜨는지 확인한다.
# 키 입력은 창을 앞으로 가져오는 Alt 한 번뿐이다. 이미 열린 작업 관리자는 그대로 쓰고 닫지 않는다.
# 작업 관리자는 관리자 권한이라 일반 권한 시험이 닫지 못할 수 있다(그때는 손으로 닫는다).
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\elevated.ps1 -Exe <복붙링.exe> -Work <작업 폴더> [-Shots <캡처 폴더>]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work,
    [string]$Shots = ""
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
# 작업 관리자가 이미 열려 있으면 그 창을 쓰고 닫지 않는다.
$wasOpen = [bool](Get-Process Taskmgr -ErrorAction SilentlyContinue)

New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "elevated-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$seed = '{ "schemaVersion": 1, "activeSet": 0, "sets": [], "options": { "startWithWindows": false } }'
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $seed, (New-Object System.Text.UTF8Encoding $false))
$log = Join-Path $data "error.log"
function Notices { if (Test-Path $log) { return @(Select-String -Path $log -Pattern "elevated window: taskmgr.exe" -Encoding UTF8).Count } else { return 0 } }

$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_TRACE = "1"
$bbr = Start-Process $Exe -ArgumentList "--tray" -PassThru
Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_TRACE
Start-Sleep -Milliseconds 2500
try {
    if (-not $wasOpen) { Start-Process taskmgr.exe }
    $tm = [IntPtr]::Zero
    for ($i = 0; $i -lt 50 -and $tm -eq [IntPtr]::Zero; $i++) {
        Start-Sleep -Milliseconds 200
        $p = Get-Process Taskmgr -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($p -and $p.MainWindowHandle -ne 0) { $tm = [IntPtr]$p.MainWindowHandle }
    }
    if ($tm -eq [IntPtr]::Zero) { throw "작업 관리자 창을 찾지 못했습니다." }
    # 이미 앞 창이면 "앞 창 바뀜" 신호가 없으므로 작업 표시줄로 갔다가 온다.
    Focus ([E2E]::FindWindow("Shell_TrayWnd", [NullString]::Value)); Start-Sleep -Milliseconds 500
    Focus $tm; Start-Sleep -Milliseconds 1500
    Check "E01" "관리자 권한 창 → 알림 1번" 1 (Notices)
    if ($Shots) {
        # 알림 풍선 자리(화면 오른쪽 아래)만 찍는다.
        $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $w = 520; $h = 380
        $bmp = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Right - $w, $b.Bottom - $h, 0, 0, $bmp.Size); $g.Dispose()
        New-Item -ItemType Directory -Force -Path $Shots | Out-Null
        $bmp.Save((Join-Path $Shots "관리자창-알림.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    }
    # 다른 창으로 갔다가 다시 와도 또 알리지 않는다.
    $own = Get-Process -Id $PID
    Focus ([E2E]::FindWindow("Shell_TrayWnd", [NullString]::Value)); Start-Sleep -Milliseconds 500
    Focus $tm; Start-Sleep -Milliseconds 1000
    Check "E02" "다시 와도 알림은 1번만" 1 (Notices)
}
catch { "중단: " + $_.Exception.Message }
finally {
    if (-not $bbr.HasExited) { Stop-Process -Id $bbr.Id -Force }
    # 작업 관리자는 관리자 권한이라 일반 권한으로 강제 종료가 안 될 수 있어 창 닫기(WM_CLOSE)를 보낸다.
    $p = Get-Process Taskmgr -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p -and -not $wasOpen) { [E2E]::SendMessage([IntPtr]$p.MainWindowHandle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
}
$results | Format-Table -AutoSize | Out-String -Width 200
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
