# 복붙링 + Windows 메모장 실제 실행 시험. 시험용 빈 파일과 시험용 데이터 폴더(가상 문구)만 쓴다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\notepad.ps1 -Exe <복붙링.exe> -Work <작업 폴더> [-Shots <캡처 폴더>] [-Hotkey]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work,
    [string]$Shots = "",
    [switch]$Hotkey   # 사용자 지정 단축키(Ctrl+Shift+Space) 모드 시험
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Win {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  // Home·End·방향키 같은 확장 키(숫자패드로 오인되지 않게)
  public static void KeyEx(int vk, bool up) { keybd_event((byte)vk, 0, 1u | (up ? 2u : 0u), UIntPtr.Zero); }
  public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
  public static string Cls(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
  public static IntPtr TopByTitle(string part) { IntPtr r = IntPtr.Zero; EnumWindows((h, l) => { if (IsWindowVisible(h) && Title(h).Contains(part)) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
  public static IntPtr ChildByClass(IntPtr p, string cls) { IntPtr r = IntPtr.Zero; EnumChildWindows(p, (h, l) => { if (Cls(h) == cls && IsWindowVisible(h)) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
}
"@

function Norm($s) { return ($s -replace "`r`n", "`n") -replace "`r", "`n" }
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
# 새 메모장(RichEditD2DPT)은 WM_GETTEXT/WM_SETTEXT가 문서와 맞지 않아 UI 자동화로 읽고, 실제 키로 지운다.
# 새 메모장은 자동 입력으로 전체 선택·삭제가 잘 되지 않아, 단계 전 내용을 기억하고 그 뒤에 추가된 부분만 비교한다.
function DocText {
    Start-Sleep -Milliseconds 120
    $el = [System.Windows.Automation.AutomationElement]::FromHandle($script:edit)
    $tp = $el.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
    return (Norm $tp.DocumentRange.GetText(-1))
}
function Mark-Base { Guard; $script:base = DocText }
function T {
    $now = DocText
    if ($now.StartsWith($script:base)) { return $now.Substring($script:base.Length).TrimEnd("`n") }
    return "<앞 내용이 바뀜>" + $now
}
# 안전장치: 앞 창이 시험 파일 탭일 때만 키를 보낸다(사용자 메모 탭 보호).
function Guard {
    $t = [Win]::Title([E2E]::GetForegroundWindow())
    if ($t -notlike "*bbr-notepad-test*") { throw "앞 창이 시험 탭이 아니어서 중단합니다." }
}
# 새 메모장은 Alt를 받으면 단축키 표시 모드가 되므로 Esc로 끈다.
function FocusNp { Focus $script:np; Press $VK_ESC; Start-Sleep -Milliseconds 150 }
function Send-ShortV { Guard; ShortCtrlV }
function Send-HoldV($ms) { Guard; HoldCtrlV $ms }
function ShotMenu($name) {
    if (-not $Shots) { return }
    $h = [E2E]::FindWindow([NullString]::Value, "복붙링 메뉴"); if ($h -eq [IntPtr]::Zero) { return }
    New-Item -ItemType Directory -Force -Path $Shots | Out-Null
    $r = New-Object E2E+RECT; [E2E]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size); $g.Dispose()
    $bmp.Save((Join-Path $Shots $name), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

# ── 시험 데이터(가상) ──
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "data"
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
               "menuPlacement": "center", "themeMode": "light", "excludedProcesses": ["mstsc.exe"] }
}
'@
if ($Hotkey) { $settings = $settings.Replace('"trigger": { "mode": "holdCtrlV", "holdMs": 300 }', '"trigger": { "mode": "hotkey", "holdMs": 300, "hotkey": { "vk": 32, "ctrl": true, "shift": true, "alt": false, "win": false } }') }
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $settings, (New-Object System.Text.UTF8Encoding $false))
$file = Join-Path $Work "bbr-notepad-test.txt"
[System.IO.File]::WriteAllText($file, "", (New-Object System.Text.UTF8Encoding $false))

Start-Process notepad.exe -ArgumentList "`"$file`""
$script:np = [IntPtr]::Zero
for ($i = 0; $i -lt 50 -and $script:np -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $script:np = [Win]::TopByTitle("bbr-notepad-test") }
$np = $script:np
if ($np -eq [IntPtr]::Zero) { throw "메모장 창을 찾지 못했습니다." }
Start-Sleep -Milliseconds 800
$script:edit = [Win]::ChildByClass($np, "RichEditD2DPT")
if ($script:edit -eq [IntPtr]::Zero) { $script:edit = [Win]::ChildByClass($np, "Edit") }
if ($script:edit -eq [IntPtr]::Zero) { throw "메모장 입력칸을 찾지 못했습니다." }
"메모장 입력칸: " + [Win]::Cls($script:edit)

$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_ACCEPT_INJECTED = "1"; $env:BOKBUTRING_TRACE = "1"
$app = Start-Process $Exe -ArgumentList "--tray" -PassThru
Start-Sleep -Milliseconds 2500
Remove-Item Env:BOKBUTRING_ACCEPT_INJECTED; Remove-Item Env:BOKBUTRING_TRACE; Remove-Item Env:BOKBUTRING_DATA

$clean = $false
try {
    FocusNp; Guard
    Set-Clipboard -Value "주문번호 1001"

    if ($Hotkey) {
        function PressHotkey { Guard; [E2E]::Key($VK_CTRL, $false); [E2E]::Key(0x10, $false); Press 0x20; [E2E]::Key(0x10, $true); [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 300 }
        Mark-Base
        Send-ShortV; Start-Sleep -Milliseconds 200
        Check "H01" "단축키 모드: Ctrl+V 짧게 = 원문" "주문번호 1001" (T)
        Check "H02" "단축키 모드: Ctrl+V에 메뉴 안 뜸" $false (MenuVisible)
        Guard; [E2E]::Key($VK_CTRL, $false); [E2E]::Key($VK_V, $false); Start-Sleep -Milliseconds 500; [E2E]::Key($VK_V, $true); [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 300
        Check "H03" "단축키 모드: Ctrl+V 길게도 메뉴 안 뜸" $false (MenuVisible)
        Mark-Base
        PressHotkey
        Check "H04" "Ctrl+Shift+Space → 메뉴 열림" $true (MenuVisible)
        Press 0x31; Start-Sleep -Milliseconds 500
        Check "H05" "단축키 메뉴에서 1번 문구" "안녕하세요 고객님" (T)
        Check "H06" "클립보드 원문 복원" "주문번호 1001" (GetClip)
        Mark-Base
        PressHotkey; Press $VK_ENTER; Start-Sleep -Milliseconds 500
        Check "H07" "단축키 메뉴에서 Enter = 원문" "주문번호 1001" (T)
        PressHotkey; Press $VK_ESC; Start-Sleep -Milliseconds 300
        Check "H08" "Esc로 닫힘" $false (MenuVisible)
    } else {
    Mark-Base; $menuSeen = $false
    for ($k = 0; $k -lt 5; $k++) { Send-ShortV; if (MenuVisible) { $menuSeen = $true } }
    Start-Sleep -Milliseconds 200
    Check "N01" "Ctrl+V 짧게 5회 = 원문 5번" ("주문번호 1001" * 5) (T)
    Check "N02" "짧게 누를 때 메뉴 안 뜸" $false $menuSeen

    Mark-Base
    Send-HoldV 500
    Check "N03" "길게 누르면 메뉴 열림" $true (MenuVisible)
    Start-Sleep -Milliseconds 250
    ShotMenu "08-메모장-메뉴.png"
    Press 0x31; Start-Sleep -Milliseconds 400
    Check "N04" "1번 문구 붙여넣기" "안녕하세요 고객님" (T)
    Check "N05" "선택 후 메뉴 닫힘" $false (MenuVisible)

    Send-ShortV; Start-Sleep -Milliseconds 150
    Check "N06" "문구 뒤 짧게 = 원문" "안녕하세요 고객님주문번호 1001" (T)
    Check "N07" "클립보드 원문 복원" "주문번호 1001" (GetClip)

    $before = T
    Send-HoldV 450; Press 0x33; Start-Sleep -Milliseconds 250
    Check "N08" "빈칸 3: 입력 없음" $before (T)
    Check "N09" "빈칸 3: 메뉴 유지" $true (MenuVisible)
    Press $VK_ESC; Start-Sleep -Milliseconds 300
    Check "N10" "Esc로 닫힘" $false (MenuVisible)

    Mark-Base
    Send-HoldV 450; Press $VK_RIGHT; Start-Sleep -Milliseconds 250
    ShotMenu "09-메모장-묶음2.png"
    Press 0x32; Start-Sleep -Milliseconds 400
    Check "N11" "→ 로 묶음 2, 2번" "묶음2-2번 문구" (T)
    Send-HoldV 450; Press $VK_LEFT; Press $VK_ESC; Start-Sleep -Milliseconds 250

    Mark-Base
    Send-HoldV 2000
    Check "N12" "2초 길게: 입력 없음" "" (T)
    Check "N13" "2초 길게: 메뉴 열림" $true (MenuVisible)
    Press $VK_ESC; Start-Sleep -Milliseconds 250

    Send-HoldV 450; Press $VK_ENTER; Start-Sleep -Milliseconds 350
    Check "N14" "메뉴에서 Enter = 원문" "주문번호 1001" (T)

    Mark-Base
    Send-HoldV 450; Press 0x35; Start-Sleep -Milliseconds 300
    Check "N15" "다른 글자: 메뉴 닫힘" $false (MenuVisible)
    Check "N16" "다른 키(5): 그대로 입력" "5" (T)

    Mark-Base
    Send-ShortV
    Send-HoldV 450; Press 0x31; Start-Sleep -Milliseconds 350
    Press $VK_ENTER
    Send-HoldV 450; Press 0x34; Start-Sleep -Milliseconds 350
    Press $VK_ENTER
    Send-ShortV; Start-Sleep -Milliseconds 300
    Check "N17" "섞어 쓰기" "주문번호 1001안녕하세요 고객님`n감사합니다.`n주문번호 1001" (T)
    Check "N18" "섞어 쓴 뒤 클립보드 원문" "주문번호 1001" (GetClip)

    # ── Ctrl+C 저장 메뉴 ──
    function Json { return [System.IO.File]::ReadAllText((Join-Path $data "settings.json"), [System.Text.Encoding]::UTF8) | ConvertFrom-Json }
    function SlotText($set, $slot) { return (Norm ([string](Json).sets[$set].slots[$slot].text)) }
    function SelectAll { Guard; [E2E]::Key($VK_CTRL, $false); Press 0x41; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 150 }
    function Deselect { Guard; [E2E]::Key($VK_CTRL, $false); [Win]::KeyEx(0x23, $false); [Win]::KeyEx(0x23, $true); [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 150 }
    function ShortCtrlC { Guard; [E2E]::Key($VK_CTRL, $false); Start-Sleep -Milliseconds 20; [E2E]::Key(0x43, $false); Start-Sleep -Milliseconds 70; [E2E]::Key(0x43, $true); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 300 }
    function HoldCtrlC($ms) {
        Guard
        [E2E]::Key($VK_CTRL, $false); Start-Sleep -Milliseconds 20; [E2E]::Key(0x43, $false)
        $t = 0; while ($t -lt $ms) { Start-Sleep -Milliseconds 50; $t += 50; if ($t -gt 250) { [E2E]::Key(0x43, $false) } }
        [E2E]::Key(0x43, $true); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 300
    }

    Set-Clipboard -Value "다른 내용"
    $doc = (DocText).TrimEnd("`n")
    SelectAll; ShortCtrlC
    Check "C01" "Ctrl+C 짧게 = 평소 복사" $doc (Norm (GetClip))
    Check "C02" "짧게 누를 때 메뉴 안 뜸" $false (MenuVisible)

    Set-Clipboard -Value "다른 내용"
    SelectAll; HoldCtrlC 500
    Check "C03" "Ctrl+C 길게 = 저장 메뉴 열림" $true (MenuVisible)
    Check "C04" "길게 눌러도 복사는 됨" $doc (Norm (GetClip))
    Press 0x33; Start-Sleep -Milliseconds 250
    Check "C05" "빈칸 3에 바로 저장" $doc (SlotText 0 2)
    Start-Sleep -Milliseconds 700
    Check "C06" "저장 뒤 메뉴 닫힘" $false (MenuVisible)

    HoldCtrlC 500
    Press 0x31; Start-Sleep -Milliseconds 250
    Check "C07" "문구 있는 1번: 첫 번째는 저장 안 함" "안녕하세요 고객님" (SlotText 0 0)
    Check "C08" "첫 번째 뒤 메뉴 유지(덮어쓰기 확인)" $true (MenuVisible)
    Press 0x31; Start-Sleep -Milliseconds 250
    Check "C09" "한 번 더 누르면 덮어씀" $doc (SlotText 0 0)
    Start-Sleep -Milliseconds 700
    Deselect
    Mark-Base
    HoldCtrlC 500; Press $VK_ESC; Start-Sleep -Milliseconds 300
    Check "C10" "Esc로 저장 메뉴 닫힘" $false (MenuVisible)
    Check "C11" "저장 메뉴 중 문서는 그대로" "" (T)
    Set-Clipboard -Value "주문번호 1001"
    }

    Stop-Process -Id $app.Id -Force; Start-Sleep -Milliseconds 600
    FocusNp; Mark-Base
    Send-ShortV; Start-Sleep -Milliseconds 200
    Check "N19" "앱 종료 후 Ctrl+V 기본 동작" "주문번호 1001" (T)
    $clean = $true
}
catch { "중단: " + $_.Exception.Message }
finally {
    if (-not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    # 시험 파일 탭만 정리: 내용을 비우고 저장한 뒤 탭을 닫는다(Ctrl+S, Ctrl+W).
    try {
        FocusNp; Guard
        [E2E]::Key($VK_CTRL, $false); Press 0x53; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 500
        Guard
        [E2E]::Key($VK_CTRL, $false); Press 0x57; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 500
    } catch { "정리 생략: " + $_.Exception.Message }
}
$results | Format-Table -AutoSize | Out-String -Width 220
$results | Where-Object { $_.판정 -ne "통과" } | ForEach-Object { "[실패 상세] " + $_.ID + "`n  기대: " + ($_.기대 -replace "`n", "⏎") + "`n  실제: " + ($_.실제 -replace "`n", "⏎") }
$fail = ($results | Where-Object { $_.판정 -ne "통과" }).Count
"실패 $fail / 전체 $($results.Count)"
