# 복붙링 + 다른 앱 실제 실행 시험(크롬·엑셀·워드·한글). 새 빈 문서·시험용 크롬 프로필·시험용 데이터 폴더(가상 문구)만 쓴다.
# 실제 키를 보내므로 PC를 쓰지 않을 때 실행한다. 앞 창이 시험 창이 아니면 즉시 멈춘다.
# 사용: powershell -ExecutionPolicy Bypass -File tools\e2e\apps.ps1 -Exe <복붙링.exe> -Work <작업 폴더> -App chrome|excel|word|hwp
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Work,
    [Parameter(Mandatory = $true)][ValidateSet("chrome", "excel", "word", "hwp")][string]$App
)
$ErrorActionPreference = "Stop"
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "lib.ps1")
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class W {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  public static void KeyEx(int vk, bool up) { keybd_event((byte)vk, 0, 1u | (up ? 2u : 0u), UIntPtr.Zero); }
  public static string Title(IntPtr h) { var s = new StringBuilder(1024); GetWindowText(h, s, 1024); return s.ToString(); }
  public static IntPtr TopByTitle(string part) { IntPtr r = IntPtr.Zero; EnumWindows((h, l) => { if (IsWindowVisible(h) && Title(h).Contains(part)) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
  public static IntPtr TopByPid(uint pid) { IntPtr r = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && Title(h).Length > 0) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
}
"@
function Norm($s) { return (([string]$s) -replace "`r`n", "`n") -replace "`r", "`n" }

# ── 시험 데이터(가상) ──
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$data = Join-Path $Work "apps-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$settings = @'
{ "schemaVersion": 1, "activeSet": 0,
  "sets": [
    { "slots": [ { "text": "안녕하세요 고객님" }, { "text": "배송은 2~3일 걸립니다." }, { "text": "" }, { "text": "감사합니다." } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] } ],
  "options": { "startWithWindows": false, "restoreDelayMs": 500, "trigger": { "mode": "holdCtrlV", "holdMs": 300 },
               "menuDiameter": 200, "motionSpeed": "normal", "openEffect": "fadeScale", "menuAnchor": "caret",
               "menuPlacement": "center", "themeMode": "light", "excludedProcesses": ["mstsc.exe"] } }
'@
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $settings, (New-Object System.Text.UTF8Encoding $false))
function Json { return [System.IO.File]::ReadAllText((Join-Path $data "settings.json"), [System.Text.Encoding]::UTF8) | ConvertFrom-Json }
function SlotText($set, $slot) { Start-Sleep -Milliseconds 300; return (Norm ([string](Json).sets[$set].slots[$slot].text)) }

# ── 앱별 준비: $script:hwnd(시험 창), Read(문서 전체 글), Next(다음 입력 자리로), Cleanup ──
$script:hwnd = [IntPtr]::Zero
$script:next = { }
switch ($App) {
    "chrome" {
        $html = Join-Path $Work "bbr-app-test.html"
        # 글이 바뀔 때마다 창 제목에 글 전체를 적어 밖에서 읽는다(줄바꿈은 ⏎).
        $page = '<!doctype html><meta charset="utf-8"><title>bbr-app-test|</title><textarea id="t" autofocus style="width:90%;height:300px" oninput="document.title=''bbr-app-test|''+this.value.replace(/\n/g,''⏎'')"></textarea>'
        [System.IO.File]::WriteAllText($html, $page, (New-Object System.Text.UTF8Encoding $false))
        $profile = Join-Path $Work "chrome-profile"
        $chrome = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe").'(default)'
        Start-Process $chrome -ArgumentList "--user-data-dir=`"$profile`"", "--no-first-run", "--no-default-browser-check", "--new-window", "`"$html`""
        for ($i = 0; $i -lt 75 -and $script:hwnd -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $script:hwnd = [W]::TopByTitle("bbr-app-test|") }
        $script:read = {
            Start-Sleep -Milliseconds 150
            $t = [W]::Title($script:hwnd); $i = $t.IndexOf("|"); $e = $t.LastIndexOf(" - ")
            if ($i -lt 0) { return "<제목 없음>" }
            if ($e -lt $i) { $e = $t.Length }
            return ($t.Substring($i + 1, $e - $i - 1) -replace "⏎", "`n")
        }
        $script:cleanup = {
            Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object { $_.CommandLine -like "*$profile*" } |
                ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        }
    }
    "excel" {
        $script:xl = New-Object -ComObject Excel.Application
        $script:xl.Visible = $true
        $script:wb = $script:xl.Workbooks.Add()
        $script:ws = $script:wb.Worksheets.Item(1)
        $script:ws.Range("A1").Select() | Out-Null
        $script:hwnd = [IntPtr]$script:xl.Hwnd
        # 셀마다 하나씩 붙이므로 A열을 차례로 읽어 이어 붙인다.
        $script:read = {
            Start-Sleep -Milliseconds 250
            $s = ""
            for ($r = 1; $r -le 30; $r++) { $s += [string]$script:ws.Cells.Item($r, 1).Text }
            return $s
        }
        $script:next = { Guard; [W]::KeyEx(0x28, $false); [W]::KeyEx(0x28, $true); Start-Sleep -Milliseconds 200 }   # ↓
        $script:cleanup = { try { $script:wb.Close($false); $script:xl.Quit() } catch { }; [System.Runtime.InteropServices.Marshal]::ReleaseComObject($script:xl) | Out-Null }
    }
    "word" {
        $script:wd = New-Object -ComObject Word.Application
        $script:wd.Visible = $true
        $script:doc = $script:wd.Documents.Add()
        $script:doc.Activate()
        Start-Sleep -Milliseconds 800
        $script:hwnd = [W]::TopByTitle($script:doc.Name)
        $script:read = { Start-Sleep -Milliseconds 200; return (Norm $script:doc.Content.Text).TrimEnd("`n") }
        $script:cleanup = { try { $script:doc.Close(0); $script:wd.Quit() } catch { }; [System.Runtime.InteropServices.Marshal]::ReleaseComObject($script:wd) | Out-Null }
    }
    "hwp" {
        $script:hwp = New-Object -ComObject HWPFrame.HwpObject
        $script:hwp.XHwpWindows.Item(0).Visible = $true
        Start-Sleep -Milliseconds 1500
        $hp = Get-Process Hwp -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
        if ($hp) { $script:hwnd = [W]::TopByPid([uint32]$hp.Id) }
        $script:read = { Start-Sleep -Milliseconds 200; return (Norm ([string]$script:hwp.GetTextFile("TEXT", ""))).TrimEnd("`n") }
        $script:cleanup = { try { $script:hwp.Clear(1); $script:hwp.Quit() } catch { }; [System.Runtime.InteropServices.Marshal]::ReleaseComObject($script:hwp) | Out-Null }
    }
}
if ($script:hwnd -eq [IntPtr]::Zero) { & $script:cleanup; throw "$App 시험 창을 찾지 못했습니다." }
"$App 시험 창: " + [W]::Title($script:hwnd)

# 안전장치: 앞 창(최상위)이 시험 창일 때만 키를 보낸다.
function Guard {
    $fg = [W]::GetAncestor([E2E]::GetForegroundWindow(), 2)
    if ($fg -ne $script:hwnd) { throw ("앞 창이 시험 창이 아니어서 중단합니다: " + [W]::Title($fg)) }
}
function FocusApp { Focus $script:hwnd; Press $VK_ESC; Start-Sleep -Milliseconds 250 }
function Mark-Base { Guard; $script:base = & $script:read }
function T {
    $now = & $script:read
    if ($now.StartsWith($script:base)) { return $now.Substring($script:base.Length).Trim("`n") }
    return "<앞 내용이 바뀜>" + $now
}
function Send-ShortV { Guard; ShortCtrlV; Start-Sleep -Milliseconds 150 }
function Send-HoldV($ms) { Guard; HoldCtrlV $ms }
function SetClip($v) { for ($k = 0; $k -lt 15; $k++) { try { Set-Clipboard -Value $v; return } catch { Start-Sleep -Milliseconds 200 } }; throw "클립보드를 쓰지 못함" }
function Nx { & $script:next }
function SelectAll { Guard; [E2E]::Key($VK_CTRL, $false); Press 0x41; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 200 }
function HoldCtrlC($ms) {
    Guard
    [E2E]::Key($VK_CTRL, $false); Start-Sleep -Milliseconds 20; [E2E]::Key(0x43, $false)
    $t = 0; while ($t -lt $ms) { Start-Sleep -Milliseconds 50; $t += 50; if ($t -gt 250) { [E2E]::Key(0x43, $false) } }
    [E2E]::Key(0x43, $true); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 400
}

$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_ACCEPT_INJECTED = "1"; $env:BOKBUTRING_TRACE = "1"
$bbr = Start-Process $Exe -ArgumentList "--tray" -PassThru
Start-Sleep -Milliseconds 2500
Remove-Item Env:BOKBUTRING_ACCEPT_INJECTED; Remove-Item Env:BOKBUTRING_TRACE; Remove-Item Env:BOKBUTRING_DATA

$P = $App.Substring(0, 1).ToUpper()
try {
    FocusApp; Guard
    SetClip "주문번호 1001"

    Mark-Base; $menuSeen = $false
    Send-ShortV; if (MenuVisible) { $menuSeen = $true }
    Check "${P}01" "Ctrl+V 짧게 = 원문" "주문번호 1001" (T)
    Check "${P}02" "짧게 누를 때 메뉴 안 뜸" $false $menuSeen
    Nx

    Mark-Base
    Send-HoldV 500
    Check "${P}03" "길게 누르면 메뉴 열림" $true (MenuVisible)
    Press 0x31; Start-Sleep -Milliseconds 700
    Check "${P}04" "1번 문구 붙여넣기" "안녕하세요 고객님" (T)
    Check "${P}05" "선택 후 메뉴 닫힘" $false (MenuVisible)
    Check "${P}06" "클립보드 원문 복원" "주문번호 1001" (GetClip)
    Nx

    Mark-Base
    Send-ShortV
    Check "${P}07" "문구 뒤 짧게 = 원문" "주문번호 1001" (T)
    Nx

    Mark-Base
    Send-HoldV 450; Press $VK_ENTER; Start-Sleep -Milliseconds 500
    Check "${P}08" "메뉴에서 Enter = 원문" "주문번호 1001" (T)
    Nx

    Mark-Base
    Send-HoldV 450; Press $VK_ESC; Start-Sleep -Milliseconds 300
    Check "${P}09" "Esc로 닫힘" $false (MenuVisible)
    Check "${P}10" "Esc 뒤 입력 없음" "" (T)

    # Ctrl+C 길게 → 저장
    if ($App -eq "excel") { Guard; [E2E]::Key($VK_CTRL, $false); [W]::KeyEx(0x24, $false); [W]::KeyEx(0x24, $true); [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 200 }   # Ctrl+Home = A1
    else { SelectAll }
    SetClip "다른 내용"
    HoldCtrlC 500
    Check "${P}11" "Ctrl+C 길게 = 저장 메뉴" $true (MenuVisible)
    $copied = Norm (GetClip)
    Check "${P}12" "길게 눌러도 복사는 됨" $true ($copied.Contains("주문번호 1001"))
    Press 0x33; Start-Sleep -Milliseconds 300
    $saved = SlotText 0 2
    Check "${P}13" "빈칸 3에 저장(앞뒤 줄바꿈 없음)" $true ($saved.Length -gt 0 -and $saved -eq $saved.Trim("`n"))
    "[$App 저장된 글] " + ($saved -replace "`n", "⏎")
    Start-Sleep -Milliseconds 800
    Check "${P}14" "저장 뒤 메뉴 닫힘" $false (MenuVisible)
    if ($App -eq "excel") { Press $VK_ESC }   # 복사 점선 끄기
}
catch { "중단: " + $_.Exception.Message }
finally {
    if (-not $bbr.HasExited) { Stop-Process -Id $bbr.Id -Force }
    for ($k = 0; $k -lt 10; $k++) { try { Set-Clipboard -Value "주문번호 1001"; break } catch { Start-Sleep -Milliseconds 200 } }
    try { & $script:cleanup } catch { "정리 오류: " + $_.Exception.Message }
}
$results | Format-Table -AutoSize | Out-String -Width 200
$results | Where-Object { $_.판정 -ne "통과" } | ForEach-Object { "[실패 상세] " + $_.ID + " 기대: " + ($_.기대 -replace "`n", "⏎") + " / 실제: " + ($_.실제 -replace "`n", "⏎") }
"실패 " + @($results | Where-Object { $_.판정 -ne "통과" }).Count + " / 전체 " + $results.Count
