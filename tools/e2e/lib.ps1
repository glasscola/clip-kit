# E2E 공용 함수(run.ps1·진단 스크립트가 함께 씀)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class E2E {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, StringBuilder l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk; public ushort scan; public uint flags; public uint time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
  public static void Key(int vk, bool up) {
    var i = new INPUT { type = 1 }; i.u.ki = new KEYBDINPUT { vk = (ushort)vk, flags = up ? 2u : 0u };
    SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
  }
  public static IntPtr FirstChild(IntPtr p) { IntPtr found = IntPtr.Zero; EnumChildWindows(p, (h, l) => { found = h; return false; }, IntPtr.Zero); return found; }
  public static string GetText(IntPtr h) { var sb = new StringBuilder(65536); SendMessage(h, 0x000D, new IntPtr(65536), sb); return sb.ToString(); }
  public static void SetText(IntPtr h, string s) { SendMessage(h, 0x000C, IntPtr.Zero, s); }
  public static void CaretEnd(IntPtr h) { SendMessage(h, 0x00B1, new IntPtr(-1), new IntPtr(-1)); }
}
"@
[E2E]::SetProcessDPIAware() | Out-Null

$VK_CTRL = 0x11; $VK_V = 0x56; $VK_ESC = 0x1B; $VK_RIGHT = 0x27; $VK_LEFT = 0x25; $VK_ENTER = 0x0D
$results = New-Object System.Collections.Generic.List[object]
function Check($id, $name, $expected, $actual) {
    $ok = ($expected -ceq $actual)
    $results.Add([pscustomobject]@{ ID = $id; 시험 = $name; 판정 = $(if ($ok) { "통과" } else { "실패" }); 기대 = $expected; 실제 = $actual })
}
function Press($vk) { [E2E]::Key($vk, $false); Start-Sleep -Milliseconds 30; [E2E]::Key($vk, $true); Start-Sleep -Milliseconds 120 }
function ShortCtrlV { [E2E]::Key($VK_CTRL, $false); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_V, $false); Start-Sleep -Milliseconds 70; [E2E]::Key($VK_V, $true); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 250 }
function HoldCtrlV($ms) {
    [E2E]::Key($VK_CTRL, $false); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_V, $false)
    # 실제 키보드처럼 자동 반복 키다운을 섞는다.
    $t = 0; while ($t -lt $ms) { Start-Sleep -Milliseconds 50; $t += 50; if ($t -gt 250) { [E2E]::Key($VK_V, $false) } }
    [E2E]::Key($VK_V, $true); Start-Sleep -Milliseconds 20; [E2E]::Key($VK_CTRL, $true); Start-Sleep -Milliseconds 200
}
function GetClip { for ($i = 0; $i -lt 20; $i++) { try { return (Get-Clipboard -Raw).TrimEnd("`r", "`n") } catch { Start-Sleep -Milliseconds 50 } }; return "<읽기 실패>" }
function MenuVisible { $h = [E2E]::FindWindow([NullString]::Value, "복붙링 메뉴"); return ($h -ne [IntPtr]::Zero -and [E2E]::IsWindowVisible($h)) }
function Shot($name, $hwnd) {
    if (-not $Shots) { return }
    New-Item -ItemType Directory -Force -Path $Shots | Out-Null
    $r = New-Object E2E+RECT; [E2E]::GetWindowRect($hwnd, [ref]$r) | Out-Null
    $w = $r.R - $r.L; $h = $r.B - $r.T
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
    $g.Dispose(); $bmp.Save((Join-Path $Shots $name), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
function Focus($hwnd) {
    [E2E]::Key(0x12, $false); [E2E]::Key(0x12, $true)   # Alt: 다른 프로세스 창을 앞으로 가져오기 허용
    [E2E]::SetForegroundWindow($hwnd) | Out-Null; Start-Sleep -Milliseconds 250
}

