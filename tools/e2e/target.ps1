# 시험용 입력 창: 빈 여러 줄 입력칸 하나. 개인 정보가 화면에 나오지 않도록 실제 앱 대신 쓴다.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
public static class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
"@
[Dpi]::SetProcessDPIAware() | Out-Null
[System.Windows.Forms.Application]::EnableVisualStyles()
$f = New-Object System.Windows.Forms.Form
$f.Text = "BBR Test Target"
$f.StartPosition = "Manual"
$f.Location = New-Object System.Drawing.Point(120, 80)
$f.Size = New-Object System.Drawing.Size(980, 720)
$f.BackColor = [System.Drawing.Color]::White
$t = New-Object System.Windows.Forms.TextBox
$t.Multiline = $true
$t.Dock = "Fill"
$t.Font = New-Object System.Drawing.Font("Malgun Gothic", 16)
$t.BorderStyle = "None"
$t.ScrollBars = "Vertical"
$f.Controls.Add($t)
$f.Add_Shown({ $f.Activate(); $t.Focus() })
[System.Windows.Forms.Application]::Run($f)
