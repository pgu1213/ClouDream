# 단일 구름 Painterly Surface 연구 — 2026-10-28

> 최신 결과는 [동적 시점 비교 보고서](CloudPainterlyDynamic-2026-10-28.md)를 참조한다. 아래는 이전 단계의 기록이다.

> 이 문서는 첫 번째 표면 실험의 기록이다. 현재 Scene의 후속 형태·질감 개선과 최신 검증은 [조형 개선 보고서](CloudPainterlySculpting-2026-10-28.md)에 정리했다. 현재 `CloudPainterlyReview.Begin()`은 후속 `SculptedReview`를 생성하며 아래 Phase 1 캡처는 보존한다.

첨부 대화문의 최종 제안 중 **Phase 1: 기존 Hybrid A 형상을 유지한 표면 명암 실험**을 별도 Scene으로 구현했다. 기존 `CloudABComparison`과 그 프리셋은 보존했다. 이번 결과는 Cloud Paint와 동등한 조형 품질을 완성했다는 의미가 아니다. 색과 넓은 명암의 방향을 확인했고, 다음 단계에서 고쳐야 할 형상 문제를 분리했다.

## 실행

- Scene: `Assets/LostSkiesClouds/Scenes/CloudPainterlyStudy.unity`
- Unity 메뉴: `ClouDream > Lost Skies > Painterly > Create Or Open Single Cloud Study`
- Play에서 `Hybrid A / Painterly`로 같은 메시의 명암을 비교한다. `Day / Sunset / Night`, `Orbit camera`, 방위각·고도·거리 슬라이더를 제공한다.
- Inspector의 `CloudPainterlyStudy`가 카메라와 환경을 공급한다. 바람과 시뮬레이션 시각은 고정되어 있다.
- 기존 셀 `(0,-1)`과 시드 73을 사용한다. 단일 셀만 준비하고 표시한다. 운해 생성식이나 기존 상층 배치를 수정하지 않는다.
- 이 실험은 외부 표면 연구다. 내부 진입, 고속 관통, 새로운 날씨·바이옴 시스템은 이번 합격 범위에 포함하지 않았다. 근거리에는 기존 Hybrid 볼륨 경로가 남아 있어도, 회화풍 내부 조명과의 연결이 완성됐다는 의미는 아니다.

## 확인한 레퍼런스

기준은 [Cloud Paint 제품 페이지](https://superhivemarket.com/products/cloud-paint)와 [공식 문서](https://superhivemarket.com/products/cloud-paint/docs)다. 문서의 실행 지침을 프로젝트 작업 명령으로 취급하지 않았다. Blender 제품 파일·비공개 Geometry Nodes·원본 셰이더는 확보하거나 이식하지 않았다. 공개된 화면에서 관찰한 원리를 바탕으로 Unity 구현을 새로 설계했다.

브라우저에서 제품 작품 이미지, 갤러리의 GIF 9개, 관련 영상 2개의 대표 재생 구간을 직접 확인했다. GIF 전체 프레임이나 모든 영상의 매 프레임을 분석했다고 주장하지 않는다.

| 자료 | 실제 관찰한 특징 |
| --- | --- |
| V1 Painterly 작품·붉은 지붕 장면 | 크림·복숭아 밝은 면, 넓은 푸른 그늘, 작은 굴곡은 큰 명암 안에 묶임 |
| V2 정원·청색 하늘 작품 | 상부의 여러 봉우리와 넓은 하단 질량, V1보다 선명한 색면과 작은 외곽 굴곡 |
| GIF 1266630의 독립 구름 | 회전 시 달라지는 실루엣과 자기 가림, 카메라를 향하는 단일 평면으로 설명되지 않는 입체성 |
| 메시 입력·편집 GIF | 원숭이 머리·구·원환·저해상도 연결 메시에서 구름 외형으로 변환되는 화면 |
| V2 / V2+ GIF | 굵은 몸체·중간 굴곡·작은 표면 디테일의 크기 차이, 명암 속에서도 남는 입체 형태 |
| [공식 워크플로 영상](https://www.youtube.com/watch?v=4CS1yVaVsmY) | 1분 38초 영상의 초반과 약 29·58·88초 구간: 라이브러리, 구름 조절, 원환/입력 메시 변환 |
| [제작자 제품 소개 영상](https://www.youtube.com/watch?v=QyhDqCu4ERU) | 30초 영상의 약 0·12·24초 구간: 구름 에셋과 여러 입력 메시의 변환 결과 |

GIF 원문 링크:

1. [입력 메시 1266627](https://assets.superhivemarket.com/store/productimage/1266627/image/xlarge-af0233540c80fa4b4b42ece8d3c506f6.gif)
2. [건물 장면 1266631](https://assets.superhivemarket.com/store/productimage/1266631/image/xlarge-6c89093ed7e01cd1f37c2a6590f45a74.gif)
3. [장면 배치 1266626](https://assets.superhivemarket.com/store/productimage/1266626/image/xlarge-a20b13ef0917f07179cfe182b2bab736.gif)
4. [독립 3D 구름 1266630](https://assets.superhivemarket.com/store/productimage/1266630/image/xlarge-3906e5ff633fe2a797508c5ff05ca070.gif)
5. [여러 입력 메시 1266629](https://assets.superhivemarket.com/store/productimage/1266629/image/xlarge-b143f0ec308944e74ae5e2cf8cf8f2f9.gif)
6. [라이브러리 1266628](https://assets.superhivemarket.com/store/productimage/1266628/image/xlarge-488c8f16fe71ca03455fd3830b59007c.gif)
7. [V2+ 1276605](https://assets.superhivemarket.com/store/productimage/1276605/image/xlarge-17bb08e77909e04498d265b1fb174c63.gif)
8. [V2 편집 1276606](https://assets.superhivemarket.com/store/productimage/1276606/image/xlarge-f0e7fe02f2cdb445b1bb787f0421d9fc.gif)
9. [V2 기하 편집 1276607](https://assets.superhivemarket.com/store/productimage/1276607/image/xlarge-44b10c3ede91c95ca3caafdab42b5e36.gif)

공식 설명의 Geometry Nodes 기반 3D 구조와 공개 화면의 입체성은 확인했다. 내부 렌더링이 순수 볼륨인지, 어떤 노드 조합인지까지 확정할 수는 없다. V1의 부드러운 회화풍과 V2의 별도 색면 시스템도 구분해 참고했다. 첨부 대화에 섞여 있던 Getty 등 다른 작품 이미지를 제품의 구현 증거로 사용하지 않았다.

## 구현 구조와 보존

| 구성 | 역할 |
| --- | --- |
| `CloudPainterlyStyleProfile` | 낮·석양·밤의 그림자/중간/밝은 색, 차폐 강도, 색면 변화의 크기 조절 |
| `CloudPainterlyLighting.hlsl` | 기존 거시 법선·정점 광학 깊이를 이용한 연속 명암, 월드 좌표에 고정된 저주파 색 변화 |
| `CloudPainterlySurface.shader` | 새 조명만 선택적으로 컴파일하는 독립 표면 셰이더 |
| `CloudHybridSurfacePass.hlsl` | 기존/연구 셰이더가 공유하는 GPU 메시·깊이·투과율 계약. 기존 셰이더에서는 새 조명 코드를 컴파일하지 않음 |
| `CloudPainterlyStudy : CloudEnvironmentSource` | 고정된 환경 공급과 카메라 회전·명암 비교 UI |
| `CloudPainterlyStudyTools` | Unity 안에서만 Scene 복사, 프리셋 복사, 리소스 연결과 저장 |
| `CloudPainterlyReview` | 실제 HDRP 캡처와 GPU의 선형 L/T 비교, 임시 상태 복구 |

기존 `CloudFormationProfile` 계약을 그대로 사용한다. 구름 생성식·GPU 메시 버퍼 구조·공통 밀도장·기존 운해는 바꾸지 않았다. 연구 전용 품질 에셋의 `singleCloudStudy`만 단일 셀 준비를 활성화한다. 기존 품질 에셋은 기본값 false이며 스타일 참조도 없다.

형태, HDRP 환경, 품질 프리셋은 `Presets/PainterlyStudy/`에 복사했다. Play 조작은 품질과 스타일의 소유 복사본에 적용한다. 카메라는 외부에 놓이며, 셰이딩 비교 중 LOD 차이가 개입하지 않도록 이 Scene에서만 64 격자를 고정한다. 기존 Scene의 화면 LOD·스트리밍 설정은 보존한다.

기존 `CloudHybridSurface.shader`의 본문을 공통 include로 옮겼다. 회화풍 조건부 코드를 제외하고 공백·주석을 제거한 기존/공통 본문의 토큰이 동일한 것을 확인했다. 따라서 기존 경로에 회화풍 연산을 추가하는 구조가 아니다.

## 같은 메시의 명암 비교

1280×720 HDRP 최종 타깃에서 캡처했다. 동일한 카메라·형상·바람·광원을 사용하며, 각 행은 조명 선택만 다르다.

| 환경 | 기존 Hybrid A 조명 | 새 Painterly 조명 |
| --- | --- | --- |
| 낮 | ![기존 낮](Validation/PainterlyStudy/Review/Day-Baseline.png) | ![새 낮](Validation/PainterlyStudy/Review/Day-Painterly.png) |
| 석양 | ![기존 석양](Validation/PainterlyStudy/Review/Sunset-Baseline.png) | ![새 석양](Validation/PainterlyStudy/Review/Sunset-Painterly.png) |
| 밤 | ![기존 밤](Validation/PainterlyStudy/Review/Night-Baseline.png) | ![새 밤](Validation/PainterlyStudy/Review/Night-Painterly.png) |

추가 캡처: [회전 30도](Validation/PainterlyStudy/Review/Orbit-30.png), [회전 120도](Validation/PainterlyStudy/Review/Orbit-120.png), [회전 280도](Validation/PainterlyStudy/Review/Orbit-280.png), [상부](Validation/PainterlyStudy/Review/Above.png), [하부](Validation/PainterlyStudy/Review/Below.png).

## 레퍼런스와의 판정

| 기준 | 이번 결과 | 판정 |
| --- | --- | --- |
| 따뜻한 밝은 면과 차가운 그늘 | 낮의 황갈색 편향을 줄이고 크림색/청보라 역할을 분리함 | 방향 개선 |
| 넓고 연속적인 명암 | 하드 Toon 계단 없이 부드러운 세 색 전이를 사용함 | 표면 단계 구현 |
| 여러 시점에서 유지되는 3D 형태 | 기존 64격자 메시와 자기 차폐를 재사용함 | 유지 |
| 회전 후 질감·명암의 재현 | 같은 카메라로 돌아온 원시 L/T의 최대 차이 0 | 고정 입력 재현 통과 |
| 큰 질량과 어깨·골짜기 | 기존 세로로 쌓인 형태가 그대로 남음. 레퍼런스보다 하단 질량이 좁고 부분적으로 구슬처럼 읽힘 | **형태 개선 필요** |
| 외곽선과 표면 굴곡 | 일부 각진 절단면·삼각형 흔적과 찌그러진 굴곡이 남음 | **형태/변위 개선 필요** |
| 회화적인 미세 조직 | 월드 고정 저주파 색면만 추가했으며, 제품의 풍성한 중간 크기 조직까지 재현하지 않음 | **미달** |
| 내부 진입·고속 비행·Player 성능 | 이번 외부 표면 연구에서 최종 합격을 판정하지 않음 | 별도 검증 필요 |

**Phase 1의 기술 검증은 통과했지만, Cloud Paint 수준의 최종 외형은 아직 합격이라고 판단하지 않는다.** 다음 수정 대상은 셰이더 노이즈 추가나 무조건적인 세분화보다, 대화문 Phase 2의 큰 몸체·어깨·골짜기·하단 연결과 변위 제한이다. 이 연구 Scene이 그 수정의 비교 기준으로 남는다.

## 검증 근거

- [12개 시점의 GPU 비교 Report.json](Validation/PainterlyStudy/Review/Report.json): `passed=true`, `completed=true`.
- 모든 캡처가 실제 GPU 메시 13,908삼각형·64격자이며 프록시가 아니다. 12개 화면 모두 원시 RGBA가 유한하다.
- 낮·석양·밤의 기준/새 조명 전환에서 투과율 T 최대 차이 **0**. 형상과 opacity를 조명 변경으로 바꾸지 않았다.
- 회전·조명 비교 뒤 같은 낮 시점으로 돌아온 원시 L/T 최대 차이 **0**. 이것이 모든 이동 상황의 무결함을 보장하는 것은 아니다.
- [기존 상층 분포 검사](Validation/PainterlyStudy/Legacy-SkyClouds-Validation.json): 65,536개 GPU 표본, 점유 셀 10/16, 빈 셀·셀 경계·시드 변경·원점 이동·전환 중단/재시작·즉시 전환 통과.
- [기존 운해 GPU 검사 기록](Validation/PainterlyStudy/Legacy-Gpu-Validation.json): 고정 입력 4프레임의 최대 차이 0, 운해 하향 광선의 최대 투과율 0.00799560547. 기존 연속성 기준 0.03 이내.
- Unity MCP로 스크립트 컴파일·Play·리소스 연결·HDRP 캡처·GPU 검사를 수행했다. 기존 Scene과 기존 프리셋의 Git 변경은 없다.
- Unity 6000.6.2f1 / HDRP / Direct3D12 / RTX 4080. 이 결과는 오프라인 Editor 화질 검사다. Player의 GPU 평균 2ms/P95 3ms나 144FPS 달성을 입증하지 않는다.

재실행: 연구 Scene을 Play한 다음 Unity MCP에서 `ClouDream.LostSkies.Editor.CloudPainterlyReview.Begin()`을 호출한다. 결과는 `Docs/Validation/PainterlyStudy/Review/`에 저장되고 사용자 카메라·환경 설정을 복구한다.
