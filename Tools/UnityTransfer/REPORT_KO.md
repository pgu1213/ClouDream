# Blender 회화적 구름 → Unity 실제 이식 시험

2026-11-11 · 대상 프로젝트 `D:/Dev/testCloud`

**결론: 시험한 정지 카메라·베이크 광원 조건에서는 시각적 이식에 성공했다.** 소형·중형·대형의 붓면, 따뜻한 양부, 청보라 음부, 골짜기 차폐와 부드러운 외곽이 유지된다. 픽셀 완전 일치는 아니며 Unity 최외곽이 약간 더 또렷하다. 게임 월드에 배치할 수 있는 완성된 실시간 렌더러라는 판정은 아니다.

## 직접 볼 자료

- [정면: 소형·중형·대형 비교](Blender_Unity_Front.jpg) — 왼쪽 Blender, 오른쪽 실제 Unity Play.
- [근접 비교](Blender_Unity_Close.jpg), [측면 비교](Blender_Unity_Side.jpg), [다른 베이크 태양 방향](Blender_Unity_NewSun.jpg).
- [실제 원근 카메라 비교](Blender_Unity_Perspective.jpg), [차분을 증폭한 진단 이미지](Blender_Unity_Difference.jpg).
- `03_Captures`: Unity 원본 PNG 13장 및 일반 Play 프레임·누적 횟수 JSON.
- `01_Reference`: 대응 Blender 원본 PNG 13장. 원근 조건 1장은 Blender MCP로 별도 렌더했다.
- `CloudVolumeTransfer.unitypackage`: 새 씬·소스·3D 필드를 내보낸 독립 패키지. 약 351.5MB. HDRP 17.6 환경이 필요하며 새 프로젝트 재임포트/플레이어 빌드는 시험하지 않았다.
- `06_Source`: 실제 사용한 C#/HLSL, 원본 필드 변환 및 MCP 자동화 소스.
- `02_Export`: 원본 3D 밀도·법선·차폐 필드를 변환한 half-float raw 18개와 축·크기·SHA-256 계약. 약 1.264GB.
- `04_Evaluation`: Gemini에 전달한 고정 패킷, 실제 이미지 읽기·모델 검사, 평가 원문.
- `05_Validation`: RGB 비교, 일반 Play 진행 증거, 씬 재개방·셰이더·콘솔 MCP 결과, 패키지 내용/해시, 외곽 차분 통계.

## 무엇을 Unity에 구현했는가

Blender 완성 이미지를 붙여 보이는 방식이 아니다. S02(소형 리본), M01(중형 탑), L02(대형 층상 구름)의 실제 3D 밀도/법선/태양 차폐를 각각 6개 Texture3D로 옮겼다. 두 밀도장의 카메라 광선 적분을 Compute Shader에서 수행하고 HDRP Custom Pass로 출력한다. 모든 형태에 같은 셰이더, 팔레트, 공통 스타일 해시를 사용했다. 자산별 화풍 보정값은 추가하지 않았다.

미세한 가시 밀도와 넓은 명암용 볼륨을 별도로 적분하고, 원시 광학 모멘트를 먼저 시간 누적한 다음 원본 WarmShoulder 팔레트를 적용한다. 단순히 Blender 재질을 Unity 표준 재질로 자동 변환한 결과가 아니라, 해당 표시 원리를 GPT가 새 Unity 렌더러로 구현한 시험이다. Cloud Paint의 원본 내부 소스를 복원했다고 주장하지 않는다.

원본 `CloudShapeSuite_2026-11-11` 라이브러리·R2 필드와 기존 CloudLobe03 Unity 에셋은 변경하지 않았다. ClouDream 운해/날씨 시스템에도 연결하지 않았다.

## 실제 시험 조건과 결과

Unity 6000.6.7f1 / HDRP 17.6.0 / D3D12 / Linear / RTX 4080에서 1024×820 일반 GameView를 사용했다. 노출·후처리는 기준 비교용 카메라에서 끄고 Blender 원본의 카메라·배경·베이크 태양 방향을 맞췄다. 이 조건을 임의 HDRP Volume 설정으로 일반화하지 않는다.

S02/M01/L02 각각 정면·근접·측면·다른 태양 방향의 4조건, M01 원근 카메라 1조건으로 총 13쌍을 비교했다. 일반 Play 루프에서 128프레임 누적 완료 후 `WaitForEndOfFrame`/`ScreenCapture`로 촬영했다. 직교 배치 12건은 요청보다 129프레임 뒤의 캡처임을 기록했다. `Camera.Render`를 호출해 정지 화면만 생성한 검증이 아니다.

| 자산 | 정면 L0 | 근접 L0 | 측면 L0 | 정면 L3 |
|---|---:|---:|---:|---:|
| S02 | 1.638 | 0.683 | 1.884 | 1.452 |
| M01 | 1.291 | 0.580 | 1.228 | 0.972 |
| L02 | 1.773 | 0.635 | 1.980 | 1.416 |

수치는 가시 구름 영역의 평균 절대 RGB 채널 차이이며 0~255 기준이다. M01 원근 조건은 1.274다. 마스크는 Blender 배경과 5단계 초과 차이 나는 픽셀로 정의했다. 알파 동일성이나 물리 조명 정확도의 증명은 아니다. 배경에도 약 1단계의 채널 차이가 있다. 전체 시험 중 최대 개별 채널 차이는 111로, 평균만 보고 픽셀 완전 일치라고 표현하면 안 된다.

별도 외곽 분석에서는 전체 뷰의 큰 차이 픽셀(최대 채널 차이 >16) 중 약 52~81%가 마스크 외곽 ±3픽셀 띠에 있었다. 근접에서는 내부 붓면의 미세 톤 경계 차이도 남는다. `silhouette_differences.json`은 RGB 임계 마스크 기반 진단이므로 실제 광학 알파 경계와 동일하지 않다.

최종 씬 저장·재개방 후 18개 Texture3D와 Custom Pass/Compute/Display 참조가 모두 유효했고, Texture2D 에셋은 0개였다. 최종 컴파일 상태는 완료, Compute/Display 셰이더 메시지와 콘솔 경고·오류는 0개다. Play 종료 및 임시 자동 틱 해제, 원래 백그라운드 실행 설정(false) 복구도 확인했다. Unity 패키지는 도구 호출의 동기 응답 시간 안에 완료 결과가 오지 않았지만 실제 생성이 완료되었고, gzip/tar 끝까지 읽기와 필수 에셋 포함·경로 범위·SHA-256 검사를 통과했다.

## Gemini 평가와 GPT 판단

구독 계정의 **gemini-4-argon-high**가 26개 원본 이미지를 모두 읽었다. CLI 및 런타임 모델, 이미지 읽기 완료, 패킷 해시가 검증됐다. API 키/다른 모델로 대체하지 않았다. Gemini는 시각 평가만 수행했고 코드·에셋은 GPT가 만들었다.

평가 원문: `04_Evaluation/runs/20261111-113021-470868-visual-review/review.accepted.json`.

- 시각적 이식 성공: 크기군별 붓면·색조·차폐 유지. 근접/측면/다른 베이크 광원/원근 조건에서 추가된 큰 형태 왜곡이나 회색화가 관찰되지 않음.
- P2: Unity 실루엣 1~2픽셀이 조금 더 선명하고 미세 계단감이 있음.
- P3: 상단 림의 기존 이중선 경향이 조금 더 선명하며, 일부 내부 톤 경계가 약 1픽셀 이동함.

GPT는 이를 제한적인 정지 이식 통과로 채택한다. 원본의 기존 구형 로브 반복과 미세 림 문제를 새 엔진 회귀로 분류하지 않는다. 외곽 샘플링 원인은 EEVEE와 직접 레이마칭의 필터/적분 차이라는 가설이며 확정하지 않았다. 전역 블러나 자산별 색 보정은 이번 시험에 추가하지 않았다. 세부 채택/보류는 `implementation_decisions.md`에 기록한다.

## 아직 구현하지 않았거나 검증하지 못한 부분

1. **지형/불투명 오브젝트 깊이 합성은 미구현**이다. 현재 패스는 기준 배경을 포함한 전체 카메라 화면을 출력한다. 게임 장면의 깊이와 올바르게 합성하는 기능이 이미 된 것으로 보면 안 된다.
2. 640 레이 스텝과 정지 128프레임 누적을 사용한다. 정지 수렴 후에는 적분을 멈추므로 그때의 FPS는 실제 이동 렌더 비용이 아니다. 카메라 이동 시 누적을 초기화하며, 시간 재투영/TAA·고스팅·비행 관통·실시간 GPU 비용은 통과 판정하지 않았다.
3. 태양 차폐는 4방향 베이크 데이터다. 이번 비교는 L0/L3를 사용했다. Unity Directional Light를 자유 회전해도 새 차폐가 자동 생성되지 않는다. 일반 HDRP 조명·SSS·구름 간 그림자도 구현하지 않았다.
4. 압축/희소화/LOD 없이 dense half-float 3D 텍스처를 CPU 읽기 가능 상태로 둔다. 원시 필드가 약 1.264GB이며 게임 배포용 메모리 최적화는 남아 있다.
5. 이전 9개 구름 중 대표 3개만 Unity에서 시험했다. 임의 메시·열린 메시·얇은 형상·베이크 뒤 비균일 스케일의 동일 품질은 보장하지 않는다. 원본에 있던 실패 범위도 이식으로 해결되지 않는다.
6. 독립 실험이므로 아직 ClouDream의 `CloudFormationProfile`/`CloudEnvironmentSource` 계약, 운해, 날씨 전환과 연결하지 않았다. 해당 시스템을 수정하지 않아 이번에 상층 분포/날씨 재전환 시험을 실시하지 않았다.

## 다시 보는 방법

열려 있는 **testCloud**에서 `Assets/CloudVolumeTransfer/Scenes/CloudVolumeTransferTest.unity`를 열고 Game 탭을 활성화한 뒤 Play한다. 기본은 L02 정면 L0이고, 화면이 정지하면 128샘플까지 수렴한다. 느린 첫 수렴과 이후 정지 표시를 실시간 성능으로 혼동하지 않는다.

카메라의 `CloudTransferRenderer.Asset`에 S02/M01/L02의 `Data/<ID>/Cloud.asset`을 연결하고 VolumeRoot 크기와 카메라를 변경하면 실제 3D 필드를 다른 시점에서 볼 수 있다. 정확한 대응 조건은 `06_Source/Unity/Editor/CloudTransferEditor.cs`의 `SetView`가 제공하며, MCP 호출 예시는 `06_Source/Requests`에 있다. `SunIndex`는 0~3 범위의 베이크 방향 선택이다. 이전 `CloudLobe03Review.unity`가 아닌 이번 새 씬을 열어야 한다.

재현 스크립트의 NumPy/Pillow 환경은 ClouDream의 `.utmp/cloud-trial/Scripts/python.exe`를 사용했다. Unity 에디터 조작은 `mcp_client.py`/`operate.py`가 실제 로컬 Unity MCP 서버를 통해 수행하며 testCloud 인스턴스를 고정한다. 소스와 평가 기록은 재현 자료이며 사용자의 정식 채택을 대신하지 않는다.
