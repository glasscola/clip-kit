# 복붙링 트레이 메뉴 시험: 알림 영역 아이콘을 오른쪽 클릭해 편집 열기·설정·일시 중지·종료를 차례로 확인한다.
# 마우스를 움직이므로 PC를 쓰지 않을 때 실행한다(끝나면 커서를 원래 자리로 돌린다). 키보드 후크는 끈다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\tray.ps1 -Exe <복붙링.exe> -Work <작업 폴더>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class M {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
  public static void Left(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(80); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
  public static void Right(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(80); mouse_event(8, 0, 0, 0, UIntPtr.Zero); mouse_event(16, 0, 0, 0, UIntPtr.Zero); }
}
"@
$A = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]
function Cond($prop, $v) { New-Object System.Windows.Automation.PropertyCondition($prop, $v) }
function Center($e) { $r = $e.Current.BoundingRectangle; return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }

# 알림 영역에서 복붙링 아이콘 찾기(작업 표시줄 → 숨겨진 아이콘 창)
function OverflowButton {
    $ov = $A::RootElement.FindFirst($Tree::Children, (Cond $A::ClassNameProperty "TopLevelWindowForOverflowXamlIsland"))
    if (-not $ov -or $ov.Current.IsOffscreen) { return $null }
    # 강제 종료된 이전 시험의 유령 아이콘이 남아 있을 수 있어 마지막(가장 새) 아이콘을 쓴다.
    $found = $null
    foreach ($b in $ov.FindAll($Tree::Descendants, (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Button)))) {
        if ($b.Current.Name -like "복붙링*" -and -not $b.Current.IsOffscreen) { $found = $b }
    }
    return $found
}
# 유령 아이콘은 마우스가 지나가면 Windows가 지운다.
function SweepGhosts {
    $null = TrayButton
    $ov = $A::RootElement.FindFirst($Tree::Children, (Cond $A::ClassNameProperty "TopLevelWindowForOverflowXamlIsland"))
    if ($ov) {
        foreach ($b in $ov.FindAll($Tree::Descendants, (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Button)))) {
            $xy = Center $b; [M]::SetCursorPos($xy[0], $xy[1]) | Out-Null; Start-Sleep -Milliseconds 150
        }
    }
    Start-Sleep -Milliseconds 500
}
function TrayButton {
    $bar = $A::RootElement.FindFirst($Tree::Children, (Cond $A::ClassNameProperty "Shell_TrayWnd"))
    $all = $bar.FindAll($Tree::Descendants, (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Button)))
    foreach ($b in $all) { if ($b.Current.Name -like "복붙링*") { return $b } }
    $b = OverflowButton; if ($b) { return $b }
    # 숨겨진 아이콘 창을 열고 기다린다.
    foreach ($c in $all) {
        if ($c.Current.Name -like "*숨겨진 아이콘*" -or $c.Current.AutomationId -eq "SystemTrayIcon") {
            $xy = Center $c; [M]::Left($xy[0], $xy[1]); break
        }
    }
    for ($i = 0; $i -lt 10; $i++) { Start-Sleep -Milliseconds 250; $b = OverflowButton; if ($b) { return $b } }
    return $null
}
function OpenTrayMenu {
    $b = TrayButton
    if (-not $b) { throw "트레이 아이콘을 찾지 못했습니다." }
    $b = @($b)[-1]
    $script:iconName = $b.Current.Name
    $c = Center $b; [M]::Right($c[0], $c[1]); Start-Sleep -Milliseconds 600
}
function MenuItem($name) {
    for ($i = 0; $i -lt 15; $i++) {
        $e = $A::RootElement.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
            (Cond $A::ProcessIdProperty $script:app.Id), (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::MenuItem)), (Cond $A::NameProperty $name))))
        if ($e) { return $e }
        Start-Sleep -Milliseconds 200
    }
    return $null
}
function ClickItem($name) { $e = MenuItem $name; if (-not $e) { throw "메뉴 항목 없음: $name" }; $c = Center $e; [M]::Left($c[0], $c[1]); Start-Sleep -Milliseconds 800 }
function HasWindow($title) {
    $w = $A::RootElement.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (Cond $A::ProcessIdProperty $script:app.Id), (Cond $A::NameProperty $title), (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Window)))))
    return ($null -ne $w)
}
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "tray-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$seed = '{ "schemaVersion": 1, "activeSet": 0, "sets": [], "options": { "startWithWindows": false } }'
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $seed, (New-Object System.Text.UTF8Encoding $false))

$p0 = New-Object M+P; [M]::GetCursorPos([ref]$p0) | Out-Null
$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_NO_HOOK = "1"
$script:app = Start-Process $Exe -ArgumentList "--tray" -PassThru
Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_NO_HOOK
Start-Sleep -Milliseconds 2500
try {
    Check "T01" "--tray로 켜면 창 없이 시작" $false (HasWindow "복붙링")
    SweepGhosts
    OpenTrayMenu
    Check "T02" "아이콘 도움말" "복붙링 - Ctrl+V 길게: 붙여넣기 · Ctrl+C 길게: 저장" $script:iconName
    $names = @("편집 열기", "설정", "일시 중지", "종료") | Where-Object { MenuItem $_ }
    Check "T03" "메뉴 항목 4개" "편집 열기,설정,일시 중지,종료" ($names -join ",")
    ClickItem "편집 열기"
    Check "T04" "편집 열기 → 편집 창" $true (HasWindow "복붙링")

    OpenTrayMenu; ClickItem "설정"
    Check "T05" "설정 → 설정 창" $true (HasWindow "복붙링 설정")

    OpenTrayMenu; ClickItem "일시 중지"
    OpenTrayMenu
    # Windows 11은 아이콘 이름에 처음 도움말과 지금 도움말을 함께 붙이므로 끝부분으로 판정한다.
    Check "T06" "일시 중지 → 아이콘 도움말 바뀜" $true ($script:iconName -like "*일시 중지됨")
    ClickItem "일시 중지"
    OpenTrayMenu
    Check "T07" "다시 누르면 재개" $true ($script:iconName -like "*Ctrl+C 길게: 저장")
    ClickItem "종료"
    $exited = $script:app.WaitForExit(4000)
    Check "T08" "종료 → 프로그램 끝남" $true $exited
}
catch { "중단: " + $_.Exception.Message }
finally {
    if (-not $script:app.HasExited) { Stop-Process -Id $script:app.Id -Force }
    [M]::SetCursorPos($p0.X, $p0.Y) | Out-Null
}
$results | Format-Table -AutoSize | Out-String -Width 200
$results | Where-Object { $_.판정 -ne "통과" } | ForEach-Object { "[실패 상세] " + $_.ID + " 기대: " + $_.기대 + " / 실제: " + $_.실제 }
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
