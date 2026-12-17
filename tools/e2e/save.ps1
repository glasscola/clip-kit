# 복붙링 저장 시험: 편집 창·설정 창에서 바꾼 값이 settings.json에 저장되고, 다시 켜도 유지되는지 확인한다.
# 키보드 후크를 끈 상태(BOKBUTRING_NO_HOOK=1)와 시험용 데이터 폴더만 쓴다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\save.ps1 -Exe <복붙링.exe> -Work <작업 폴더> [-Shots <캡처 폴더>]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work,
    [string]$Shots = ""
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Mouse {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(60); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
"@
$A = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]

function Win($title) {
    for ($i = 0; $i -lt 50; $i++) {
        $c = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $title)),
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)))
        $w = $A::RootElement.FindFirst($Tree::Children, $c)
        if ($w) { return $w }
        # 편집 창에 딸린 창(설정 창)은 UI 자동화 트리에서 편집 창 아래에 있다.
        $w = $A::RootElement.FindFirst($Tree::Descendants, $c)
        if ($w) { return $w }
        Start-Sleep -Milliseconds 200
    }
    throw "창을 찾지 못함: $title"
}
function El($win, $id) {
    # 그리기용 컨테이너(RingHost 등)는 기본 보기에 없어서 전체(raw) 보기로 찾는다.
    $cr = New-Object System.Windows.Automation.CacheRequest
    $cr.TreeFilter = [System.Windows.Automation.Automation]::RawViewCondition
    $cr.Add($A::BoundingRectangleProperty)
    $cr.AutomationElementMode = [System.Windows.Automation.AutomationElementMode]::Full
    $cr.Push()
    try { $e = $win.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id))) }
    finally { $cr.Pop() }
    if (-not $e) { throw "요소 없음: $id" }
    return $e
}
function ByName($win, $name) { return $win.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name))) }
function SetText($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function GetText($e) { return $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 300 }
function Pick($e) { $e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 150 }
function IsPicked($e) { return $e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected }
function SetRange($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($v); Start-Sleep -Milliseconds 150 }
function GetRange($e) { return $e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value }
function Rect($e) { return $e.Current.BoundingRectangle }
function ClickAt($e, $fx, $fy) { $r = Rect $e; [Mouse]::Click([int]($r.X + $r.Width * $fx), [int]($r.Y + $r.Height * $fy)); Start-Sleep -Milliseconds 250 }
function Json { return [System.IO.File]::ReadAllText((Join-Path $data "settings.json"), [System.Text.Encoding]::UTF8) | ConvertFrom-Json }
function Slot($j, $set, $slot) { return [string]$j.sets[$set].slots[$slot].text }
function Snap($win, $file) {
    if (-not $Shots) { return }
    New-Item -ItemType Directory -Force -Path $Shots | Out-Null
    $h = [IntPtr]$win.Current.NativeWindowHandle
    $r = New-Object E2E+RECT; [E2E]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size); $g.Dispose()
    $bmp.Save((Join-Path $Shots $file), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
function Start-App($argList) {
    $env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_NO_HOOK = "1"
    if ($argList) { $script:app = Start-Process $Exe -ArgumentList $argList -PassThru } else { $script:app = Start-Process $Exe -PassThru }
    Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_NO_HOOK
    Start-Sleep -Milliseconds 1500
}

# ── 시험 데이터(가상) ──
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "save-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$empty = '{ "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] }'
$seed = '{ "schemaVersion": 1, "activeSet": 0, "sets": [ ' + (@($empty, $empty, $empty, $empty) -join ", ") + ' ], "options": { "startWithWindows": false } }'
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $seed, (New-Object System.Text.UTF8Encoding $false))

Start-App $null
try {
    $ed = Win "복붙링"
    $ring = El $ed "Ring"; $tabs = El $ed "SetTabs"; $box = El $ed "SlotText"

    # S01 저장 버튼
    SetText $box "저장시험 1묶음 1번"
    Invoke (El $ed "SaveButton")
    Check "S01" "저장 버튼 → 1묶음 1번" "저장시험 1묶음 1번" (Slot (Json) 0 0)

    # S02 다른 칸(2번) 선택 후 Ctrl+S
    ClickAt $ring 0.88 0.5
    SetText $box "저장시험 1묶음 2번"
    $box.SetFocus(); Start-Sleep -Milliseconds 150
    [E2E]::Key($VK_CTRL, $false); Press 0x53; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 400
    $j = Json
    Check "S02" "Ctrl+S → 1묶음 2번" "저장시험 1묶음 2번" (Slot $j 0 1)
    Check "S03" "다른 칸은 그대로" "저장시험 1묶음 1번" (Slot $j 0 0)

    # S04 묶음 3으로 바꾸고 1번 칸 저장
    ClickAt $tabs (2.5 / 4) 0.5
    ClickAt $ring 0.5 0.12
    SetText $box "저장시험 3묶음 1번"
    Invoke (El $ed "SaveButton")
    $j = Json
    Check "S04" "묶음 3의 1번 저장" "저장시험 3묶음 1번" (Slot $j 2 0)
    Check "S05" "묶음 1 내용 유지" "저장시험 1묶음 2번" (Slot $j 0 1)

    # S06 비우기 → 저장됨, 되돌리기 → 복구
    Invoke (El $ed "ClearButton")
    Check "S06" "비우기 → 빈칸 저장" "" (Slot (Json) 2 0)
    Invoke (El $ed "UndoButton")
    Check "S07" "되돌리기 → 다시 저장" "저장시험 3묶음 1번" (Slot (Json) 2 0)
    Check "S08" "편집 창 표시 = 저장 내용" "저장시험 3묶음 1번" (GetText $box)

    # 설정 창
    Invoke (El $ed "SettingsButton")
    $st = Win "복붙링 설정"
    Pick (El $st "ThemeDark"); Pick (El $st "MotionSlow"); Pick (El $st "EffectFade")
    Pick (El $st "AnchorMouse"); Pick (El $st "PlaceBelow")
    SetRange (El $st "HoldSlider") 450; SetRange (El $st "SizeSlider") 240; SetRange (El $st "RestoreSlider") 700
    SetText (El $st "ExcludedInput") "bbr-test.exe"
    Invoke (ByName $st "추가")
    Start-Sleep -Milliseconds 900   # 설정은 0.4초 뒤 모아서 저장
    $o = (Json).options
    Check "S10" "화면 모드 다크" "dark" $o.themeMode
    Check "S11" "모션 느리게" "slow" $o.motionSpeed
    Check "S12" "열림 효과 페이드만" "fade" $o.openEffect
    Check "S13" "기준점 마우스" "mouse" $o.menuAnchor
    Check "S14" "배치 아래" "below" $o.menuPlacement
    Check "S15" "길게 누르기 450ms" "450" ([string]$o.trigger.holdMs)
    Check "S16" "메뉴 크기 240" "240" ([string]$o.menuDiameter)
    Check "S17" "복원 대기 700ms" "700" ([string]$o.restoreDelayMs)
    Check "S18" "제외 프로그램 추가" $true (@($o.excludedProcesses) -contains "bbr-test.exe")

    # 강제 종료 후 다시 켜기
    Start-Sleep -Milliseconds 600
    Stop-Process -Id $app.Id -Force; Start-Sleep -Milliseconds 600
    Check "S20" "백업 파일(.bak) 생성" $true (Test-Path (Join-Path $data "settings.json.bak"))
    Start-App "--settings"
    $ed = Win "복붙링"; $st = Win "복붙링 설정"
    Check "S21" "다시 켠 뒤 편집 창(1묶음 1번부터 열림) 내용" "저장시험 1묶음 1번" (GetText (El $ed "SlotText"))
    Check "S22" "다시 켠 뒤 다크 선택" $true (IsPicked (El $st "ThemeDark"))
    Check "S23" "다시 켠 뒤 모션 느리게" $true (IsPicked (El $st "MotionSlow"))
    Check "S24" "다시 켠 뒤 페이드만" $true (IsPicked (El $st "EffectFade"))
    Check "S25" "다시 켠 뒤 마우스 기준" $true (IsPicked (El $st "AnchorMouse"))
    Check "S26" "다시 켠 뒤 아래 배치" $true (IsPicked (El $st "PlaceBelow"))
    Check "S27" "다시 켠 뒤 길게 누르기" "450" ([string](GetRange (El $st "HoldSlider")))
    Check "S28" "다시 켠 뒤 크기" "240" ([string](GetRange (El $st "SizeSlider")))
    Check "S29" "다시 켠 뒤 복원 대기" "700" ([string](GetRange (El $st "RestoreSlider")))
    $items = (El $st "ExcludedList").FindAll($Tree::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
    Check "S30" "다시 켠 뒤 제외 목록" $true (@($items) -contains "bbr-test.exe")
    $j = Json
    Check "S31" "다시 켠 뒤 파일 내용 유지(1묶음 1번)" "저장시험 1묶음 1번" (Slot $j 0 0)
    Check "S32" "다시 켠 뒤 파일 내용 유지(3묶음 1번)" "저장시험 3묶음 1번" (Slot $j 2 0)
    Check "S33" "다시 켠 뒤 파일 내용 유지(1묶음 2번)" "저장시험 1묶음 2번" (Slot $j 0 1)
    Snap $ed "10-저장시험-편집창-다시켬.png"
    Snap $st "11-저장시험-설정창-다시켬.png"
}
catch { "중단: " + $_.Exception.Message }
finally {
    if ($script:app -and -not $script:app.HasExited) { Stop-Process -Id $script:app.Id -Force }
}
$results | Format-Table -AutoSize | Out-String -Width 200
$results | Where-Object { $_.판정 -ne "통과" } | ForEach-Object { "[실패 상세] " + $_.ID + " 기대: " + $_.기대 + " / 실제: " + $_.실제 }
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
