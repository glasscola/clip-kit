# 복붙링 실제 실행 시험(E2E). 시험용 입력 창과 시험용 데이터 폴더만 쓴다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\run.ps1 -Exe <BokbutRing.exe> -Shots <캡처 폴더>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Shots = ""
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")

# ── 시험용 데이터 폴더와 등록 문구(가상) ──
$data = Join-Path $env:TEMP "bbr-e2e"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$settings = @'
{
  "schemaVersion": 1, "activeSet": 0,
  "sets": [
    { "slots": [ { "text": "안녕하세요 고객님" }, { "text": "배송은 2~3일 걸립니다." }, { "text": "" }, { "text": "감사합니다." } ] },
    { "slots": [ { "text": "" }, { "text": "묶음2-2번 문구" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] }
  ],
  "options": { "startWithWindows": false, "restoreDelayMs": 500, "trigger": { "mode": "holdCtrlV", "holdMs": 300 },
               "menuDiameter": 200, "motionSpeed": "normal", "openEffect": "fadeScale", "menuAnchor": "caret",
               "menuPlacement": "center", "excludedProcesses": ["mstsc.exe"] }
}
'@
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $settings, (New-Object System.Text.UTF8Encoding $false))

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$target = Start-Process powershell -ArgumentList "-NoProfile -ExecutionPolicy Bypass -Command `"& '$here\target.ps1'`"" -PassThru
$form = [IntPtr]::Zero
for ($i = 0; $i -lt 50 -and $form -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $form = [E2E]::FindWindow([NullString]::Value, "BBR Test Target") }
if ($form -eq [IntPtr]::Zero) { throw "시험 창을 찾지 못했습니다." }
$edit = [E2E]::FirstChild($form)

$env:BOKBUTRING_DATA = $data
$env:BOKBUTRING_ACCEPT_INJECTED = "1"
$env:BOKBUTRING_TRACE = "1"
$app = Start-Process $Exe -ArgumentList "--tray" -PassThru
Start-Sleep -Milliseconds 2500
Remove-Item Env:BOKBUTRING_ACCEPT_INJECTED; Remove-Item Env:BOKBUTRING_TRACE; Remove-Item Env:BOKBUTRING_DATA

try {
    Focus $form
    Set-Clipboard -Value "주문번호 1001"

    # T15 짧게 누르기 5회: 메뉴 없이 원문이 매번 한 번씩
    [E2E]::SetText($edit, "");
    $menuSeen = $false
    for ($k = 0; $k -lt 5; $k++) { ShortCtrlV; if (MenuVisible) { $menuSeen = $true } }
    Check "T15" "Ctrl+V 짧게 5회" ("주문번호 1001" * 5) ([E2E]::GetText($edit))
    Check "T15b" "짧게 누를 때 메뉴 안 뜸" $false $menuSeen

    # T01 길게 → 메뉴 → 1
    [E2E]::SetText($edit, "")
    HoldCtrlV 500
    Check "T01a" "길게 누르면 메뉴 열림(손 뗀 뒤 유지)" $true (MenuVisible)
    Start-Sleep -Milliseconds 200
    Shot "02-메뉴-열림.png" $form
    Press 0x31
    Start-Sleep -Milliseconds 350
    Check "T01b" "1번 문구 붙여넣기" "안녕하세요 고객님" ([E2E]::GetText($edit))
    Check "T01c" "선택 후 메뉴 닫힘" $false (MenuVisible)

    # T05 저장 문구 뒤 짧게 → 원문
    ShortCtrlV
    Check "T05" "문구 뒤 Ctrl+V 짧게 = 원문" "안녕하세요 고객님주문번호 1001" ([E2E]::GetText($edit))
    Check "T06" "시스템 클립보드 원문 복원" "주문번호 1001" (GetClip)

    # T03 빈칸 3 → 입력 없음, 메뉴 유지
    $before = [E2E]::GetText($edit)
    HoldCtrlV 450; Press 0x33; Start-Sleep -Milliseconds 200
    Check "T03a" "빈칸 3: 입력 없음" $before ([E2E]::GetText($edit))
    Check "T03b" "빈칸 3: 메뉴 유지" $true (MenuVisible)
    Press $VK_ESC; Start-Sleep -Milliseconds 250
    Check "T03c" "Esc로 닫힘" $false (MenuVisible)

    # T04 → 로 묶음 2 → 2
    [E2E]::SetText($edit, "")
    HoldCtrlV 450; Press $VK_RIGHT; Start-Sleep -Milliseconds 250
    Shot "03-묶음-전환.png" $form
    Press 0x32; Start-Sleep -Milliseconds 350
    Check "T04" "묶음 2의 2번" "묶음2-2번 문구" ([E2E]::GetText($edit))
    HoldCtrlV 450; Press $VK_LEFT; Press $VK_ESC; Start-Sleep -Milliseconds 200

    # T09 2초 길게: 반복 붙여넣기 없음
    [E2E]::SetText($edit, "")
    HoldCtrlV 2000
    Check "T09a" "2초 길게: 아무것도 입력 안 됨" "" ([E2E]::GetText($edit))
    Check "T09b" "2초 길게: 메뉴 열림" $true (MenuVisible)
    Press $VK_ESC; Start-Sleep -Milliseconds 200

    # 가운데(Enter) = 원문
    HoldCtrlV 450; Press $VK_ENTER; Start-Sleep -Milliseconds 300
    Check "T06b" "메뉴에서 Enter = 원문" "주문번호 1001" ([E2E]::GetText($edit))

    # T10 메뉴 중 다른 글자: 닫고 통과
    [E2E]::SetText($edit, "")
    HoldCtrlV 450; Press 0x41; Start-Sleep -Milliseconds 250
    Check "T10a" "다른 글자: 메뉴 닫힘" $false (MenuVisible)
    Check "T10b" "다른 글자: 그대로 입력" "a" ([E2E]::GetText($edit))

    # 결과 장면
    [E2E]::SetText($edit, "")
    ShortCtrlV
    HoldCtrlV 450; Press 0x31; Start-Sleep -Milliseconds 300
    Press 0x0D
    HoldCtrlV 450; Press 0x32; Start-Sleep -Milliseconds 300
    Press 0x0D
    ShortCtrlV
    Start-Sleep -Milliseconds 300
    Shot "04-붙여넣기-결과.png" $form
    $final = [E2E]::GetText($edit)
    Check "T05b" "섞어 쓰기 결과" "주문번호 1001안녕하세요 고객님`r`n배송은 2~3일 걸립니다.`r`n주문번호 1001" $final

    # T12 앱 종료 후 기본 붙여넣기
    Stop-Process -Id $app.Id -Force; Start-Sleep -Milliseconds 500
    [E2E]::SetText($edit, "")
    Focus $form
    ShortCtrlV
    Check "T12" "앱 강제 종료 후 Ctrl+V 기본 동작" "주문번호 1001" ([E2E]::GetText($edit))
}
finally {
    if (-not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    if (-not $target.HasExited) { Stop-Process -Id $target.Id -Force }
}
$results | Format-Table -AutoSize | Out-String -Width 220
$fail = ($results | Where-Object { $_.판정 -ne "통과" }).Count
"실패 $fail / 전체 $($results.Count)"
