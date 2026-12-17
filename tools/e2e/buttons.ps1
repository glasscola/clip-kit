# 복붙링 버튼 시험: 설정 창의 모든 선택·버튼이 값을 바꾸고 저장하는지 UI 자동화로만 확인한다.
# 마우스·키보드 입력을 보내지 않으므로 PC를 쓰는 중에도 돌릴 수 있다(창이 잠깐 뜬다).
# 키보드 후크를 끈 상태(BOKBUTRING_NO_HOOK=1)와 시험용 데이터 폴더만 쓴다.
# 시작 프로그램 등록은 원래 등록돼 있지 않을 때만 켰다 끄고, 끝나면 원래 상태인지 확인한다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\buttons.ps1 -Exe <복붙링.exe> -Work <작업 폴더>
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
public static class Msg { [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); }
"@
$A = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]

function Win($title) {
    for ($i = 0; $i -lt 50; $i++) {
        $c = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $title)),
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)))
        $w = $A::RootElement.FindFirst($Tree::Descendants, $c)
        if ($w) { return $w }
        Start-Sleep -Milliseconds 200
    }
    throw "창을 찾지 못함: $title"
}
function Find($win, $id) {
    return $win.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))
}
function Shown($win, $id) { $e = Find $win $id; return ($null -ne $e -and -not $e.Current.IsOffscreen) }
function El($win, $id) { $e = Find $win $id; if (-not $e) { throw "요소 없음: $id" }; return $e }
function ByName($win, $name) { return $win.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name))) }
function SetText($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 350 }
function Pick($e) { $e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 200 }
function Toggle($e) { $e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 250 }
function SetRange($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($v); Start-Sleep -Milliseconds 200 }
# 설정은 바꾼 뒤 잠시 모았다가(약 0.4초) 파일에 쓰므로 기다렸다 읽는다.
function Opt { Start-Sleep -Milliseconds 700; return ([System.IO.File]::ReadAllText((Join-Path $data "settings.json"), [System.Text.Encoding]::UTF8) | ConvertFrom-Json).options }
function RunValue {
    $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Run")
    if (-not $k) { return $null }
    try { return $k.GetValue("BokbutRing") } finally { $k.Close() }
}
function Items($st) { return @((El $st "ExcludedList").FindAll($Tree::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) }

# ── 시험 데이터(가상) ──
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "buttons-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$empty = '{ "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] }'
$seed = '{ "schemaVersion": 1, "activeSet": 0, "sets": [ ' + (@($empty, $empty, $empty, $empty) -join ", ") + ' ], "options": { "startWithWindows": false } }'
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $seed, (New-Object System.Text.UTF8Encoding $false))

$runBefore = RunValue
$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_NO_HOOK = "1"
$script:app = Start-Process $Exe -ArgumentList "--settings" -PassThru
Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_NO_HOOK
Start-Sleep -Milliseconds 1500
try {
    $st = Win "복붙링 설정"

    # Ctrl+C 저장 체크
    Toggle (El $st "CopySaveCheck")
    Check "B01" "Ctrl+C 저장 끄기 → copyHoldSave=false" "False" ([string](Opt).copyHoldSave)
    Toggle (El $st "CopySaveCheck")
    Check "B02" "Ctrl+C 저장 켜기 → copyHoldSave=true" "True" ([string](Opt).copyHoldSave)

    # 다른 단축키: 단축키를 아직 안 정했으면 길게 누르기 유지
    Pick (El $st "TriggerHotkey")
    Check "B03" "단축키 미지정 상태 → 모드 유지" "holdCtrlV" (Opt).trigger.mode
    Check "B04" "단축키 칸 표시" $true (Shown $st "HotkeyBox")
    Check "B05" "단축키 모드 + Ctrl+C 저장 켜짐 → 길게 누르기 시간 보임" $true (Shown $st "HoldSlider")
    Toggle (El $st "CopySaveCheck")
    Check "B06" "단축키 모드 + Ctrl+C 저장 꺼짐 → 길게 누르기 시간 숨김" $false (Shown $st "HoldSlider")
    Toggle (El $st "CopySaveCheck")
    Pick (El $st "TriggerHold")
    Check "B07" "길게 누르기로 복귀 → 단축키 칸 숨김" $false (Shown $st "HotkeyBox")
    Check "B08" "길게 누르기 모드" "holdCtrlV" (Opt).trigger.mode

    # 화면 모드·모션·효과·기준점·배치 (모든 선택지)
    $cases = @(
        @("B09", "ThemeSystem", "themeMode", "system"), @("B10", "ThemeDark", "themeMode", "dark"), @("B11", "ThemeLight", "themeMode", "light"),
        @("B12", "MotionOff", "motionSpeed", "off"), @("B13", "MotionFast", "motionSpeed", "fast"), @("B14", "MotionSlow", "motionSpeed", "slow"), @("B15", "MotionNormal", "motionSpeed", "normal"),
        @("B16", "EffectFade", "openEffect", "fade"), @("B17", "EffectScale", "openEffect", "fadeScale"),
        @("B18", "AnchorMouse", "menuAnchor", "mouse"), @("B19", "AnchorCaret", "menuAnchor", "caret"),
        @("B20", "PlaceBelow", "menuPlacement", "below"), @("B21", "PlaceCenter", "menuPlacement", "center"))
    foreach ($c in $cases) {
        Pick (El $st $c[1])
        Check $c[0] ($c[1] + " → " + $c[2]) $c[3] ([string]((Opt).($c[2])))
    }

    # 슬라이더 끝값
    SetRange (El $st "SizeSlider") 160; Check "B22" "크기 최소 160" "160" ([string](Opt).menuDiameter)
    SetRange (El $st "SizeSlider") 280; Check "B23" "크기 최대 280" "280" ([string](Opt).menuDiameter)
    SetRange (El $st "HoldSlider") 800; Check "B24" "길게 누르기 최대 800" "800" ([string](Opt).trigger.holdMs)
    SetRange (El $st "RestoreSlider") 100; Check "B25" "복원 대기 최소 100" "100" ([string](Opt).restoreDelayMs)

    # 제외 프로그램 추가·삭제 (.exe 자동 붙임, 대문자 → 소문자)
    SetText (El $st "ExcludedInput") "BBR-Button"
    Invoke (ByName $st "추가")
    Check "B26" "추가 → bbr-button.exe" $true (@((Opt).excludedProcesses) -contains "bbr-button.exe")
    Check "B27" "추가 뒤 입력 칸 비움" "" ((El $st "ExcludedInput").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)
    $item = (El $st "ExcludedList").FindFirst($Tree::Children, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, "bbr-button.exe")))
    Pick $item
    Invoke (ByName $st "삭제")
    Check "B28" "삭제 → 목록에서 빠짐" $false (@((Opt).excludedProcesses) -contains "bbr-button.exe")
    Check "B29" "화면 목록도 갱신" $false ((Items $st) -contains "bbr-button.exe")

    # 시작 프로그램 등록 (원래 등록이 없을 때만)
    if ($null -eq $runBefore) {
        Toggle (El $st "StartupCheck")
        $v = RunValue
        Check "B30" "시작 프로그램 켜기 → 등록 값" $true ($null -ne $v -and $v -like "*--tray")
        Toggle (El $st "StartupCheck")
        Check "B31" "시작 프로그램 끄기 → 등록 삭제" $true ($null -eq (RunValue))
    } else {
        Check "B30" "시작 프로그램(사용자 등록이 있어 건너뜀)" "건너뜀" "건너뜀"
    }

    # 메뉴 열어 보기
    Invoke (ByName $st "메뉴 열어 보기")
    Start-Sleep -Milliseconds 400
    Check "B32" "메뉴 열어 보기 → 메뉴 창 표시" $true (MenuVisible)

    # 기본값으로 되돌리기 (확인 창 → 예)
    Invoke (ByName $st "기본값으로 되돌리기")
    $dlg = $null
    for ($i = 0; $i -lt 25 -and -not $dlg; $i++) {
        Start-Sleep -Milliseconds 200
        $dlg = $A::RootElement.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:app.Id)),
            (New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty, "#32770")))))
    }
    Check "B33" "되돌리기 확인 창 표시" $true ($null -ne $dlg)
    if ($dlg) {
        # 확인 창 버튼은 UI 자동화에서 Pane으로만 보이므로, 그 버튼 창에 직접 BM_CLICK을 보낸다(마우스 이동 없음).
        $yes = $dlg.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, "6")))   # IDYES
        [Msg]::PostMessage([IntPtr]$yes.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    }
    Start-Sleep -Milliseconds 400
    $o = Opt
    Check "B34" "되돌린 뒤 크기 기본" "200" ([string]$o.menuDiameter)
    Check "B35" "되돌린 뒤 길게 누르기 기본" "300" ([string]$o.trigger.holdMs)
    Check "B36" "되돌린 뒤 복원 대기 기본" "500" ([string]$o.restoreDelayMs)
    Check "B37" "되돌린 뒤 화면에도 반영(크기)" "200" ([string](El $st "SizeSlider").GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value)
}
catch { "중단: " + $_.Exception.Message }
finally {
    if ($script:app -and -not $script:app.HasExited) { Stop-Process -Id $script:app.Id -Force }
}
Check "B38" "시작 프로그램 등록이 시험 전과 같음" ([string]$runBefore) ([string](RunValue))
$results | Format-Table -AutoSize | Out-String -Width 200
$results | Where-Object { $_.판정 -ne "통과" } | ForEach-Object { "[실패 상세] " + $_.ID + " 기대: " + $_.기대 + " / 실제: " + $_.실제 }
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
