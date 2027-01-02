# GatherBuddy Reborn

GatherBuddy Reborn은 Final Fantasy XIV의 기존 GatherBuddy 플러그인을 기반으로 커뮤니티에서 개발한 파생 플러그인입니다. 채집과 관련된 다양한 기능을 제공하며, NavReborn 또는 MappingTheRealm을 이용한 자동 이동 경로 기능도 지원합니다.

## 주요 기능

- **자동 채집(AutoGather)**: 자원을 최대 10묶음(각 999개)까지 자동으로 채집합니다.
- **자원 대기열**: 원하는 자원을 목록에 추가하면 각 자원을 최대 10묶음까지 채집합니다.
- **원예가/광부 자동화**: 게임 내의 원예가(BTN) 및 광부(MIN) 채집 아이템을 찾아 자동으로 채집합니다. 최초 설정 이후에는 별도의 조작이 필요하지 않습니다.

**참고:** 완전 자동 이동 및 채집 기능을 사용하려면 NavReborn 또는 MappingTheRealm 플러그인이 필요합니다. 자세한 내용은 아래 링크를 확인하세요.

## 설치 방법

1. 게임 채팅창에 `/xlsettings`를 입력합니다.
2. 열린 설정 창에서 **Experimental(실험 기능)** 탭으로 이동합니다.
3. 아래쪽의 **Custom Plugin Repositories(사용자 지정 플러그인 저장소)** 항목을 찾습니다.
4. 다음 저장소 주소를 첫 번째 빈 입력란에 복사해 붙여 넣습니다.

```
https://raw.githubusercontent.com/FFXIV-CombatReborn/CombatRebornRepo/main/pluginmaster.json
```

5. **+** 버튼을 클릭하고 새로 추가된 항목 옆의 체크 표시가 활성화되어 있는지 확인합니다.
6. 오른쪽 아래의 **저장 아이콘**을 클릭합니다.

이제 Dalamud 플러그인 설치 창의 **Available Plugins(사용 가능한 플러그인)** 탭에서 저장소에 포함된 플러그인을 확인할 수 있습니다.

이 단계에서는 플러그인이 설치되는 것이 아니라 설치 가능한 목록에 추가되는 것입니다. 목록에서 실제로 사용할 플러그인을 선택해 설치하세요.

## 기여하기

1. 이 저장소를 포크(Fork)합니다.
2. 변경 사항을 적용합니다.
3. 변경 사항을 테스트합니다.
4. `main` 브랜치를 대상으로 Pull Request(PR)를 생성합니다.

## 관련 링크

- 자동 이동에는 [NavReborn](https://github.com/FFXIV-CombatReborn/NavReborn) 또는 [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm)이 필요합니다.
- 원본 번역은 [Crowdin](https://crowdin.com/project/gatherbuddy-reborn/)에서 참여할 수 있습니다.

## 출처 및 감사의 말

GatherBuddy Reborn과 여러 기능은 많은 개발자와 기여자가 만든 기존 프로젝트를 기반으로 합니다. 이들의 선행 작업이 없었다면 GatherBuddy Reborn은 지금과 같은 도구로 발전할 수 없었을 것입니다. 아래에 이름을 올린 개인 및 프로젝트가 GatherBuddy Reborn을 공식적으로 보증하거나 후원한다는 의미는 아닙니다.

- Dalamud 및 FFXIVLauncher의 모든 기여자
- [Artisan](https://github.com/PunishXIV/Artisan): Taurenkey, pksage, Limiana 외 기여자
- [GatherBuddy](https://github.com/Ottermandias/GatherBuddy): Ottermandias 외 기여자
- [vnavmesh](https://github.com/awgil/ffxiv_navmesh): awgil, xanderscore 외 기여자
