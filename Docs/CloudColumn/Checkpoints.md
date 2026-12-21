# 보존한 버전과 복구 방법

지금의 구름 모양은 [낮은 적운과 구름산](Voyage.md)에서 정했고, [근거리 수증기와 산란광](NearClouds.md)을 더한 뒤 Classic을 비교 기준으로 삼았다. 이후 Fast는 비행 중 적은 수의 광선으로 윤곽과 움직임을 복원하는 데 집중했다. 다음 연구의 출발점은 [가림이 풀릴 때의 구름 복원](CloudReveal.md)이다.

## 어떤 버전을 열면 되는가

실행 경로는 프로젝트 루트의 `Builds/<폴더>/ClouDream.exe`다. 각 폴더의 런타임과 데이터도 필요하다. 표의 커밋은 소스 기준이다. 당시 빌드에는 로컬 씬이나 프로필 설정이 포함될 수 있다.

| 단계 | 소스 | 보존한 Windows 폴더 | 비교할 내용 |
| --- | --- | --- | --- |
| Classic 최종 | `94e314b` | `SkyVoyage-SoftSkies` | 근거리 질감과 원거리 조명 |
| Fast 도입 | `ff3ea7c` | `SkyVoyage-CloudFlight` | [구름 패스 비용과 화질](FlightGPU.md) |
| 깜빡임 보정 | `ae72d92` | `SkyVoyage-StableEdges` | [정지 화면과 역광 경계](TemporalEdges.md) |
| 깊이별 복원 | `2c143dd` | `SkyVoyage-DepthFlight` | [서로 다른 깊이의 이웃 광선](DepthFlight.md) |
| 한 광선의 두 구간 | `9aae88e` | `SkyVoyage-CloudIntervals` | [가까운 안개 뒤로 드러나는 구름](CloudIntervals.md) |
| 고속 비행과 시차 | `3708128` | `SkyVoyage-CloudMotion` | [고속 선회와 감속 시 잔상](CloudMotion.md) |
| 경계와 내부의 표본 밀도 | `cloud-fast-edges` | `SkyVoyage-CloudEdges` | [격자, 잔상, 경계 대비와 순간 변동](CloudEdges.md) |
| 가림 해제와 조명 복원 | `cloud-fast-reveal` | `SkyVoyage-CloudReveal` | [밝기 변화, 잔상과 감속 직후의 격자](CloudReveal.md) |

같은 장면에서 성능을 비교하려면 현재 프로젝트에서 Sampling만 Classic 또는 Fast로 바꾼다. 현재 Classic도 공통 수정 일부를 포함한다. Fast 도입 직전의 화면을 확인할 때는 첫 행의 빌드나 해당 태그를 사용한다. 플레이어에서 **P**로 선회, **V**로 상승을 확인한다.

## 다음 비행 실험에 쓸 자료

영상과 측정 결과는 `Screenshots/Column`에 있다. 실행 파일, 로컬 촬영 자료와 시험용 복제본은 Git에 포함되지 않는다.

- 월드와 형태 변화는 `ClouDream-SkyVoyage.mp4`, `Cumulus-Flight.mp4`, `NearFlight.mp4`에서 확인한다.
- Classic과 초기 Fast는 `CloudGPU.mp4`와 `CloudGPUMotion.mp4`, 깜빡임 보정은 `CloudStableEdges.mp4`와 `CloudStabilityMap.png`로 비교한다.
- 후속 다섯 단계는 `DepthFlight`, `CloudIntervals`, `CloudMotion`, `CloudEdges`, `CloudReveal` 이름의 MP4, PNG, CSV를 남겼다. CSV의 폴더명은 측정 출처다. 중간 폴더를 정리해도 묶음별 측정값은 CSV에 남는다.
- 가림 해제 연구는 `AeroR22T*`와 `AeroR22Tall*`이다. [현재 비교와 복원 방법](CloudReveal.md#비교와-복원)을 참고한다.
- 경계와 내부의 표본 밀도 연구는 `AeroE22C*`, 이전 Fast 재촬영은 `AeroE22Pre2*`, 전체 추적은 `AeroE22Full*`이다. [현재 비교 명령과 결과](CloudEdges.md#확인과-복구)를 참고한다.
- 시차 연구의 연속 프레임은 `AeroM21E*`, 직전 Fast는 `AeroM21Base*`다. 전체 추적 대조군은 `AeroDawnFull{Turn,Wide,Roll}`과 `AeroM21BaseFull{Roll4,Reverse,Brake}`다. `AeroM21ECtrl`과 `AeroM21ETrial`은 메인 카메라 한 쌍이다. 새 실험은 다른 폴더 이름으로 촬영한다.
- `Tools/CloudColumn`의 재검사 도구와 `.utmp/HorizonBuild`의 별도 시험 프로젝트를 유지했다. 복제본의 Library는 다음 실행 때 Unity가 다시 만든다. 원본 편집기의 Library와 복구 씬은 그대로 뒀다.

기준 측정이 재현되는지 확인하는 예시다. 프로젝트 루트에서 Python, NumPy, Pillow를 사용한다.

```powershell
python Tools/CloudColumn/compare.py Screenshots/Column/AeroDawnFullWide Screenshots/Column/AeroM21EWide --luma --pitch 21 15
```

기존 16장 기준으로 잔상 지표 4.037%, 경계 평균 오차 6.906이 나온다. 남은 과제는 일반 선회의 1080p 격자 흔적과 4K 순간 밝기 변동이다.

## 원본 작업을 유지하며 복구하기

현재 편집 중인 프로젝트를 덮어쓰지 않도록 필요한 버전만 별도 폴더로 꺼낸다. 각 명령은 독립적이다. 대상 폴더는 비어 있어야 한다.

```powershell
git worktree add --detach ../ClouDream-Classic cloud-classic-final-94e314b
git worktree add --detach ../ClouDream-Fast cloud-fast-motion-3708128
git worktree add --detach ../ClouDream-Edges cloud-fast-edges
git worktree add --detach ../ClouDream-Reveal cloud-fast-reveal
```

Unity Hub에서 해당 폴더를 열고 `Assets/ClouDream/Scenes/ClouDreamSky.unity`를 연다. 태그는 로컬에 있다. 다른 저장소로 옮길 때는 태그와 커밋 이력을 함께 보관한다. 태그가 없어도 위 표의 커밋이 있으면 태그 대신 커밋을 지정할 수 있다.

더 오래된 수직 구름은 [형태 개편 전 복원 절차](RestoreClouds.md)를 따른다. 초기 구현의 결정과 실험 결과는 [단계별 기록](../LayeredCloudImplementation/STATUS.md)에 남겼다. 개별 작업 지시와 중간 응답은 정리 직전 Fast 태그의 `Docs/LayeredCloudImplementation`에서 찾을 수 있다. Git에서 관리하지 않은 탈락 후보 빌드와 임시 프레임은 복구 대상에 포함되지 않는다.
