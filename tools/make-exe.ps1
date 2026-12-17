# 배포용 exe 하나를 만든다: dist\복붙링-<버전>\복붙링.exe (설치 프로그램 없음, 추가 파일 없음)
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "src\BokbutRing\BokbutRing.csproj"
dotnet build $proj -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "빌드 실패" }
$ver = ([xml](Get-Content $proj -Encoding UTF8)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$out = Join-Path $root "dist\복붙링-$ver"
New-Item -ItemType Directory -Force -Path $out | Out-Null
Copy-Item (Join-Path $root "src\BokbutRing\bin\Release\net48\BokbutRing.exe") (Join-Path $out "복붙링.exe") -Force
Write-Output "완료: $out\복붙링.exe"
