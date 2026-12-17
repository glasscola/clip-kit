# 편집 창·설정 창 캡처(키보드 후크 끔, 시험용 데이터 폴더, 가상 문구).
# 사용: powershell -ExecutionPolicy Bypass -File tools\capture-windows.ps1 -Exe <exe> -Out <폴더> -Theme light|dark -Prefix 01
param([Parameter(Mandatory = $true)][string]$Exe, [Parameter(Mandatory = $true)][string]$Out, [string]$Theme = "light", [string]$Prefix = "01")
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Cap {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
"@
[Cap]::SetProcessDPIAware() | Out-Null
function Snap($title, $file) {
    $h = [IntPtr]::Zero
    for ($i = 0; $i -lt 40 -and $h -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $h = [Cap]::FindWindow([NullString]::Value, $title) }
    if ($h -eq [IntPtr]::Zero) { Write-Output "창 없음: $title"; return }
    Start-Sleep -Milliseconds 600
    $r = New-Object Cap+RECT; [Cap]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc()
    [Cap]::PrintWindow($h, $hdc, 2) | Out-Null
    $g.ReleaseHdc($hdc); $g.Dispose()
    New-Item -ItemType Directory -Force -Path $Out | Out-Null
    $bmp.Save((Join-Path $Out $file), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    Write-Output "저장: $file"
}
$data = Join-Path $env:TEMP "bbr-capture"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force -Path $data | Out-Null
$json = @"
{ "schemaVersion": 1, "activeSet": 0,
  "sets": [
    { "slots": [ { "text": "안녕하세요 고객님, 주문 확인되었습니다." }, { "text": "배송은 2~3일 걸립니다." }, { "text": "" }, { "text": "감사합니다." } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] },
    { "slots": [ { "text": "" }, { "text": "" }, { "text": "" }, { "text": "" } ] } ],
  "options": { "themeMode": "$Theme", "excludedProcesses": ["mstsc.exe", "vmconnect.exe"] } }
"@
[System.IO.File]::WriteAllText((Join-Path $data "settings.json"), $json, (New-Object System.Text.UTF8Encoding $false))
$env:BOKBUTRING_DATA = $data; $env:BOKBUTRING_NO_HOOK = "1"
$p = Start-Process $Exe -ArgumentList "--settings" -PassThru
Remove-Item Env:BOKBUTRING_DATA; Remove-Item Env:BOKBUTRING_NO_HOOK
try {
    Snap "복붙링" "$Prefix-편집창-$Theme.png"
    Snap "복붙링 설정" "$Prefix-설정창-$Theme.png"
    # 설정 창 아래쪽: UIA 스크롤(키·마우스 입력 없음)
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $AE = [System.Windows.Automation.AutomationElement]
    $win = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "복붙링 설정")))
    if ($win) {
        $sv = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true)))
        if ($sv) {
            $sp = $sv.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
            $sp.SetScrollPercent(-1, 100); Start-Sleep -Milliseconds 300
            Snap "복붙링 설정" "$Prefix-설정창-아래-$Theme.png"
            $sp.SetScrollPercent(-1, 0)
        }
        $hk = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "다른 단축키")))
        if ($hk) {
            $hk.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300
            Snap "복붙링 설정" "$Prefix-설정창-단축키-$Theme.png"
        }
    }
} finally { Stop-Process -Id $p.Id -Force }
