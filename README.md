# 복붙링

자주 쓰는 문구를 **Ctrl+V 길게 누르기**로 바로 붙여넣는 Windows 프로그램입니다.
평소처럼 짧게 누르면 그냥 붙여넣기가 되고, 길게 누르면 입력하던 자리에 원형 메뉴가 열립니다.

![원형 메뉴](docs/screenshots/0.1.0/2026-12-17-02/08-저장메뉴-save-light.png)

## 사용법

| 동작 | 결과 |
| --- | --- |
| Ctrl+V 짧게 | 평소 붙여넣기 |
| Ctrl+V 길게(0.3초) | 원형 메뉴. 숫자 1~4 또는 클릭으로 문구를 붙임. 가운데/Enter는 방금 복사한 내용 |
| 메뉴에서 ←/→ | 묶음 전환(4묶음 × 4칸) |
| Ctrl+C 길게 | 복사한 뒤 저장할 칸을 고르는 메뉴. 문구가 있는 칸은 한 번 더 눌러야 덮어씀 |
| Esc / 메뉴 밖 클릭 | 닫기 |

- 문구를 붙인 뒤에도 원래 복사한 내용은 클립보드에 그대로 남습니다. 붙인 문구는 Windows 클립보드 기록(Win+V)에 남지 않습니다.
- 편집 창에서 칸을 골라 문구를 등록·수정합니다. 트레이 아이콘을 두 번 누르면 편집 창이 열립니다.
- 설정: 메뉴 여는 방법(Ctrl+V 길게 / 다른 단축키), 길게 누르기 시간, 메뉴 크기, 모션, 화면 모드(기본·다크·Windows 따라가기), 메뉴 위치, 제외 프로그램, Windows 시작 시 실행.

![편집 창](docs/screenshots/0.1.0/2026-12-17-02/07-편집창-light.png)

## 설치

설치 프로그램이 없습니다. [릴리스](../../releases)에서 exe를 받아 원하는 폴더에 두고 실행하면 됩니다.

- Windows 10·11(기본으로 들어 있는 .NET Framework 4.8 사용)
- 서명하지 않은 프로그램이라 처음 실행 때 SmartScreen 경고가 나올 수 있습니다("추가 정보 → 실행").
- 설정과 문구는 `%APPDATA%\BokbutRing\settings.json`에 저장됩니다.
- 지우기: 설정에서 "Windows 시작 시 실행"을 끄고, 트레이에서 종료한 뒤 exe와 `%APPDATA%\BokbutRing` 폴더를 삭제합니다.

## 알아 둘 점

- 관리자 권한으로 실행 중인 창에서는 Windows 보안 때문에 메뉴가 열리지 않습니다(평소 Ctrl+C·Ctrl+V는 그대로). 처음 한 번 알림으로 알려 줍니다.
- 원격 데스크톱(`mstsc.exe`), Hyper-V 연결(`vmconnect.exe`)은 기본으로 제외됩니다. 설정에서 더하거나 뺄 수 있습니다.
- 확인한 프로그램: 메모장, Chrome, Excel, Word, 한글.

## 빌드

```powershell
dotnet build src/BokbutRing -c Release        # 또는 tools/make-exe.ps1 (dist 폴더에 exe 하나)
dotnet test tests/BokbutRing.Tests
```

실제 키를 보내는 시험은 `tools/e2e/`에 있습니다(PC를 쓰지 않을 때 실행). 설계는 [PLAN.md](PLAN.md), 작업 기록은 [HANDOVER.md](HANDOVER.md)에 있습니다.
