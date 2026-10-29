# 단일 구름 조형·회화풍 그래픽 개선 — 2026-10-28

> 최신 결과는 [동적 시점 비교 보고서](CloudPainterlyDynamic-2026-10-28.md)를 참조한다. 아래는 이전 단계의 기록이다.

`CloudPainterlyStudy`를 표면 색 비교에서 실제 조형과 표면 조직을 함께 평가하는 Scene으로 발전시켰다. 기존 `CloudABComparison` Scene과 그 프리셋은 변경하지 않았다. 첫 실험에서 남았던 세로 구슬 배열, 찌그러진 표면 변위, 좁은 밑단을 새 형태 프로필에서 개선했다.

## 결과 비교

아래 두 화면은 같은 카메라·광원·새 표면 셰이딩에서 형태만 바꾼 실제 Unity HDRP 캡처다.

| 기존 형태 | 새 조형 |
| --- | --- |
| ![기존 형태](Validation/PainterlyStudy/SculptedReview/Original-Shape.png) | ![새 형태](Validation/PainterlyStudy/SculptedReview/Day-Painterly.png) |

| 석양 | 밤 |
| --- | --- |
| ![석양](Validation/PainterlyStudy/SculptedReview/Sunset-Painterly.png) | ![밤](Validation/PainterlyStudy/SculptedReview/Night-Painterly.png) |

[상부](Validation/PainterlyStudy/SculptedReview/Above.png), [하부](Validation/PainterlyStudy/SculptedReview/Below.png), [측면 120도](Validation/PainterlyStudy/SculptedReview/Orbit-120.png), [반대편 280도](Validation/PainterlyStudy/SculptedReview/Orbit-280.png)도 실제 캡처로 확인했다.

레퍼런스는 앞서 조사한 [Cloud Paint 제품 페이지](https://superhivemarket.com/products/cloud-paint)의 V1 회화풍과 V2 입체 형태다. 공개된 이미지·GIF·영상에서 관찰한 넓은 하단 질량, 크기가 다른 봉우리, 부드러운 밝은 면과 푸른 그늘을 기준으로 새 구현을 설계했다. 제품의 비공개 노드나 원본 셰이더를 복원·이식한 결과가 아니다. 자료 목록과 관찰 범위는 [앞선 조사 기록](CloudPainterlyStudy-2026-10-28.md#확인한-레퍼런스)에 남아 있다.

## 바꾼 그래픽

| 항목 | 구현과 효과 |
| --- | --- |
| 큰 질량 | 넓은 밑단, 좌우 어깨, 중심 몸체, 상부 봉우리를 6개 큰 형태로 연결했다. 낮은 몸체와 높은 봉우리의 비율을 분리했다. |
| 중간 크기 조직 | 큰 몸체에 종속된 최대 72개 굴곡 후보를 같은 필드에 융합한다. 서로 독립된 구체 셸을 겹쳐 그리지 않는다. |
| 형태의 변위 | 중간/작은 굴곡을 **메시 생성 전** 스칼라 필드에 포함했다. 새 형태에서는 생성 후 큰 정점 변위의 마스크를 0으로 두어 접힘과 삼각형 흔적을 줄였다. |
| 질감 | 기존 검증된 3D 노이즈를 두 크기로 조합해 색면과 작은 법선 변화를 만든다. 카메라가 돌아도 표면 좌표에 붙어 있는 절차적 질감이다. 이 용도에는 별도 2D 이미지 생성보다 3D 자료가 적합하다고 판단했다. |
| 명암 | 크림색 밝은 면, 넓은 청보라 그늘, 석양의 따뜻한 빛을 유지하면서 작은 질감의 명암이 큰 몸체를 덮지 않게 강도를 낮췄다. |
| 경계 | 지터된 몸체의 타원체로 어깨를 잘라내던 제한을 제거하고 실제 절대 셀 경계에 여유를 둔 지지를 사용한다. |
| 정밀도 | 형태를 수정한 다음 남은 외곽 근사 오차를 줄이기 위해 **단일 조형 연구에서만 96 격자**를 사용한다. 기존 운해와 게임 Scene의 LOD 설정은 유지한다. |

새 결과는 넓은 밑단과 연결된 봉우리, 작은 굴곡이 한 몸체로 읽힌다는 점에서 첫 실험보다 레퍼런스에 가까워졌다. 제품 화면의 매우 세밀한 외곽 조직과 화풍까지 동일하게 재현했다고 판단하지는 않는다. 현재 결과는 자유 시점에서 확인 가능한 단일 구름 그래픽 연구다.

## 실행과 조절

- Scene: `Assets/LostSkiesClouds/Scenes/CloudPainterlyStudy.unity`
- 연결 메뉴: `ClouDream > Lost Skies > Painterly > Apply Sculpted Formation`
- Play에서 `Original shape / Sculpted shape`로 형태를, `Hybrid A / Painterly`로 같은 형태의 명암을 비교한다.
- `Day / Sunset / Night`, 회전, 방위각·고도·거리 조작을 제공한다. 형태 전환 중에는 기존 GPU 스트리밍이 새 메시를 준비한다.
- 형상 에셋: `Assets/LostSkiesClouds/Presets/PainterlyStudy/SculptedFormation.asset`
- 표면 에셋: `Assets/LostSkiesClouds/Presets/PainterlyStudy/Painterly.asset`
- Play의 형태와 표면 프로필은 소유 복사본을 사용한다. 저장된 비교 에셋에 Play 조작을 굽지 않는다.

| 조절값 | 현재 값 | 용도 |
| --- | --- | --- |
| Shoulder Width | 1.05 | 어깨와 밑단 폭 |
| Top Growth | 1.0 | 상부 봉우리 성장 |
| Fusion | 0.20 | 큰 몸체 사이의 매끄러운 연결 |
| Meso Amount | 1.0 | 중간 크기 굴곡 |
| Base Flattening | 0.65 | 하부의 평탄함 |
| Billow / Tissue Relief | 0.32 / 0.07 | 중간/작은 생성 굴곡의 강도 |
| Grain Normal Strength | 0.045 | 생성 후 표면 질감의 명암만 조절 |

## 연결 구조와 보존

`CloudSculptedFormationProfile`은 기존 **CloudFormationProfile**을 구현한다. 선택적인 `formationOverride`가 있을 때만 Hybrid A의 상층 형태 입력을 교체한다. 배치·점유율·시드는 기존 `CloudSkyProfile`에서 받는다. 날씨/시간대는 기존 **CloudEnvironmentSource** 계약을 사용하는 연구 컴포넌트가 공급한다.

GPU 생성·표면·국소 밀도는 같은 형태 매개변수를 사용한다. 선택 기능이 없는 기존 프로필은 새 벡터가 0이며 기존 형태 식을 사용한다. 운해 식, 원래 셀 난수, 기존 GPU 정점 인코딩을 교체하지 않았다. 96 격자는 0…96 좌표이므로 기존 모서리 ID의 축당 7비트 범위 안에 있다. 메시 포맷 변경은 없다.

주요 새 파일은 `CloudSculptedFormationProfile.cs`, `CloudSculptedFormation.hlsl`, `CloudSculptedFormationValidation.cs`다. 표면 질감은 `CloudPainterlyLighting.hlsl`과 `CloudPainterlyStyleProfile.cs`에서 조절한다.

## 실제 검증

- [13개 시점의 HDRP/GPU 비교](Validation/PainterlyStudy/SculptedReview/Report.json): `passed=true`, `completed=true`. 새 형태는 96 격자, **83,484삼각형**이며 프록시가 아니다. 같은 시점의 기존 형태는 13,908삼각형이다.
- 낮·석양·밤에서 셰이딩만 바꾼 쌍의 원시 투과율 T 최대 차이 **0**. 새로운 형태와 기존 형태 사이의 T가 같다는 주장은 아니다.
- 회전·조명 비교 뒤 같은 새 구름 시점으로 돌아온 원시 L/T 최대 차이 **0**. 모든 캡처의 값이 유한하다.
- 같은 96 격자 메시의 GPU 기하 진단에서 `finiteAndDeterministic=true`, 비유한 표본 0을 확인했다. 이 진단은 모든 실루엣 픽셀의 정확도나 레퍼런스 유사도를 측정하는 지표가 아니다.
- [새 상층 형태 GPU 검사](Validation/PainterlyStudy/Sculpted-Formation-GPU.json): 실제 `BuildField`의 16개 셀, 574,992개 표본. 기존 배치와 시드 점유가 유지되고 10개 셀이 차 있다. 셀 경계가 모두 비어 있으며, 경계 필드 최소 여유 1,120m, 반복 입력 차이 0이다. Texture3D의 모든 깊이 레이어를 검사했다.
- [기존 상층 회귀 검사](Validation/PainterlyStudy/Sculpted-Legacy-Sky-Validation.json): 65,536개 표본. 기존 시드·빈 셀·원점 이동·날씨 중단/재전환·즉시 전환 검사 통과.
- 기존 `LostSkiesValidation.CheckGpu()` 재실행 통과: 고정 입력 4프레임 최대 차이 0, 운해 하향 최대 투과율 0.00799560547. 연속성 기준 0.03 이내다.
- Unity MCP의 컴파일·Play·리소스 연결·실제 카메라 캡처를 사용했다. 최종 콘솔 오류와 표면 셰이더 오류는 없다.

이번 선택은 단일 구름의 화질을 우선한 것이다. 셀의 메시/필드 버퍼는 약 14.6MiB이며 카메라 렌더 타깃은 별도다. 많은 구름을 동시에 표시하는 Player 성능, 144FPS, 내부 진입 시 회화풍 조명 연결은 이번 결과에서 최종 검증하지 않았다.

재실행은 연구 Scene을 Play한 뒤 Unity MCP에서 `CloudPainterlyReview.Begin()`을 호출한다. 상층 필드 검사는 `CloudSculptedFormationValidation.Run()`이다. 초기 표면 실험의 `Review/` 캡처는 보존하고 최신 결과는 `SculptedReview/`에 저장한다.
