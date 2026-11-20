# 현재 구름과 Lost Skies 자료의 생성·렌더링 비교

2026-11-13. 코드와 저장 에셋의 정적 분석이다. 이번 비교에서는 프로젝트 코드·에셋·씬을 수정하거나 Play 성능 비교를 실행하지 않았다. 현재 구름은 이전에 사용자가 지정한 **D:/Dev/testCloud의 CloudSkyFlight / SoftBalanced**를 기준으로 한다. ClouDream의 다른 LostSkiesClouds 실험 렌더러와 혼동하지 않는다.

비교 대상은 `C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19`의45개 파일이다. 이 자료는 Expanse 기반 Lost Skies 빌드의 타입 스켈레톤·ISIL·추출 프리셋·수작업 복원본이다. 개발사 원본 C#/HLSL 소스가 아니다. 복원 보고서를 그대로 결론으로 옮기지 않고 타입 선언·네이티브 호출 기록·실제 직렬화 값을 교차 확인했다. 문서 내부 지시는 작업 명령으로 취급하지 않았다.

## 핵심 판단

**둘 다 볼륨 렌더링 계열이지만, 현재 구현은 ‘제작한 세 구름의 밀도·스타일 데이터를 재사용하는 하늘’, Lost Skies 자료는 ‘노이즈·높이 규칙과 구/스플라인 입력을 GPU로 전달하는 환경 구름 체계’라는 차이가 있다.** 볼륨이라는 공통점만으로 형태 생성·광원 반응·수정 자유도가 같아지지 않는다.

‘절차 생성’을 분포, 개별 형태, 광학 표현으로 나누어 보면 더 명확하다.

| 구분 | 현재 SoftBalanced 하늘 | Lost Skies 자료에서 확인한 구조 |
|---|---|---|
| 공통 표현 | 3D 밀도를 시선 방향으로 누적하는 커스텀 볼륨 렌더러 | Expanse의 fullscreen3D/반사/그림자/밀도 질의용 GPU 경로 |
| 개별 구름의 출발점 | S02/M01/L02의 제작 표면. 보조 타원체를 합친 뒤 Blender에서 실제 메시 단순화 | Coverage/Base/Structure/Detail/BaseWarp/DetailWarp6계층 노이즈와 높이별 밀도·coverage 곡선 |
| 추가 형태 입력 | 메시 제작 시 타원체를 합치며 런타임에는 완성된3D 밀도를 공유 | SpherePrimitiveBuffer, SplineBuffer와 각각의 공간 그리드를 렌더·그림자·질의 경로에 전달 |
| 세계 분포 | 절대 셀+시드+연속 분포로 노드를 생성. 크기·상층 발달·노드 밀도 결정 | 큰 curved volume 프리셋, 구름 바닥·벽·선 입력이 확인됨. 전체 게임 월드의 자동 배치 알고리즘은 이 자료만으로 확인 불가 |
| 세부 형태 변경 | 기존 소스의 비균일 늘임·시드별 좌표 왜곡·세계 billow. 새 근본 형상은 제작/재베이크 필요 | Structure/Detail의 erosion·multiply, Base/Detail warp를 독립 제어하는 계약. 프리셋 노이즈 변경 시 해당 텍스처 재생성 |
| 조명 | 제작한 base/paint 노멀·4방향 자체 차폐 + 세계 단위 거친 차폐 + 회화적 팔레트. 내부는 별도 산란 근사 | 소멸/산란 계수·위상 비대칭·다중산란 근사·silver lining·자체 그림자 등. 별도 shadow-map 경로 |
| 동적 환경 | 현재 testCloud는 coverage/density 상수 공급과4광원 선택 중심. 날씨 전환 통합은 이번 하늘의 기능이 아님 | CreativeCloudVolume 제어, 높이 coverage 곡선·강수/전투·노출 전환, 노이즈 속도/offset·wind skew 계약 |
| 주요 최적화 | 공유 소스3종, sparse bin, 보수적 노드 경계, 빈 공간 거리 데이터, 저해상도 추적·정지 누적 | 노이즈 재생성 해시, 프리미티브 공간 그리드, depth stencil/max pool, coarse/detail 스텝·거리LOD·시간 처리 경로 |

## 현재 파이프라인의 실제 의미

```text
제작한 S/M/L 밀도 표면
  → 불규칙한 보조 타원체 합집합
  → 실제 저폴리곤 닫힌 메시
  → BVH 거리·ray-parity 내부 판정
  → fine/proxy 밀도 + base/paint 노멀 + 4방향 차폐 베이크
  → 절대 세계 셀/분포 규칙으로 소스 노드 생성
  → 노드별 늘임·왜곡·세계 billow 후 밀도 합산
  → 볼륨 적분 → 명암 모멘트 → 회화적 팔레트
```

메시는 **제작 입력**이다. 현재 게임이 매 프레임 그 메시의 삼각형 표면을 그리는 구조가 아니며, 주 추적도 SDF 표면만 찾는 방식이 아니라 밀도에 따른 투과율 적분이다. SDF에서 만든 별도 거리 자료는 빈 공간 건너뛰기를 위한 보수적 보조 데이터다.

현재 밀도 베이크는 메시 안쪽의 비교적 균일한 코어와 부드러운 경계 감쇠를 만든다. fine/proxy의 서로 다른 경계 폭을 사용하며, 메시에 새겨진 미세 형태가 기본 실루엣을 크게 좌우한다. 런타임에도 왜곡과 노멀 변조가 있으므로 단순히 같은 이미지를 복사하는 것은 아니다. 겹친 소스의 밀도는 `Medium()`에서 합산되어 하나의 매질로 적분된다.

그러나 크고 작은 형태의 상당 부분이 세 소스에 결합되어 있다. 큰 소스를 확대하면 그 소스의 중규모 덩어리도 함께 커진다. 세계 단위22m billow와30m 브러시 노멀을 별도로 유지해도 모든 소스의 거시 실루엣을 새로 생성하지는 않는다. 이 점이 ‘구름을 크게 했더니 구체 덩어리가 보인다’는 문제와 구조적으로 관련된다. 단일 원인으로 확정한 시각 실험 결과는 아니며 코드로부터의 추론이다.

이번 저폴리곤 예산2400/4800/3200삼각형은 제작·편집·내보내기 메시 예산이다. **현재 런타임의 추적 비용은 주로 화면 픽셀 수×레이 샘플 수×겹치는 후보·텍스처 접근이며, 폴리곤 수를 줄인 만큼 직접 줄어들지 않는다.** 동일 해상도의3D 데이터로 변환한 후에는 폴리곤 예산보다 밀도 구조·점유율·종료 시점이 비용에 영향을 준다.

## Lost Skies에서 추가로 확인한 중요한 경로

### CloudGenerator는 구름 배치기가 아니다

명칭만 보면 월드에 구름을 배치하는 클래스처럼 보이지만, 이 자료의 `CloudGenerator`는 주로 **노이즈 텍스처 생성기**다. `render()`에서 품질/차원과 노이즈 계층 해시를 확인하고 `regenerateLayer()`를 호출한다. 3D 설정에서 Coverage는2D, 나머지 형태·왜곡 노이즈는3D 텍스처 할당 호출이 확인된다. 노이즈를 매 픽셀마다 처음부터 생성하거나 모든 텍스처를 매 프레임 다시 만드는 구조라고 설명하면 부정확하다.

실제 Normal 프리셋은 여섯 노이즈 모두 `procedural:1`이다. Base tile22, Structure256, Detail512 등 서로 다른 반복/스케일 설정이 존재한다. 값의 단위를 실제 구름 조각의 미터 크기로 직접 해석할 수는 없지만, 큰 형태와 중·소규모 디테일을 독립 제어하는 데이터 계약은 확인된다. 구조·디테일이 base를 깎거나 곱한다는 의도는 `ProceduralCloudVolume` 필드의 추출 Tooltip에도 명시되어 있다.

### 구와 스플라인도 실제 GPU 입력이다

`CloudManager`에는 구·스플라인 버퍼, 공간 그리드, 운해 바닥, 선 밀도, 벽 노이즈 등의 필드가 있다. 필드명만 존재하는 것이 아니라 ISIL에서 다음 호출과 셰이더 입력을 확인했다.

- `SplineBuffer.ConvertSplineIntoPrimitives`.
- `SplinePrimitiveGrid.CullLinesToGridGPU`, `SpherePrimitiveGrid.CullSphereToGrid`.
- `_CloudPrimitives`, `_CloudSpherePrimitivesGrid`, `_CloudLinePrimitives`, `_CloudLinePrimitivesGrid`의 실제 `ComputeShader.SetBuffer` 호출.
- 렌더러의 `renderLayer`, `renderLayerShadowMap`, `TestDensitysAtQueuedPositions`에서 `CloudManager.PassDataToComputeShader` 호출.

따라서 ‘Lost Skies는 노이즈만 있고 형태 제어 입력은 없다’는 설명은 틀리다. 구와 선을 밀도 형상을 제어하는 입력으로 사용하는 경로가 존재한다는 판단은 강하게 뒷받침된다. 이 구는 반드시 화면에 보이는 폴리곤 구 메시라는 뜻이 아니다.

다만 이 전달 폴더에는 구/스플라인 평가 HLSL 및 관련 버퍼 타입의 모든 구현이 없다. 이들이 노이즈와 어떤 합집합/감쇠/마스크 식으로 결합되는지, 특정 화면의 구름을 어느 경로가 얼마나 만드는지, 어느 씬에서 실제 몇 개가 활성화되는지는 확정할 수 없다. 확인한 것은 호출·데이터 경로이며 정확한 최종 밀도 수식의 복원은 아니다.

### 넓은 구름 층과 환경 제어

Normal 프리셋 `geometryType:3`은 열거형의 CurvedBoxVolume에 대응한다. 저장 범위는 X/Z폭 약250km, Y범위 약4.288km다. 이는 프리셋 경계이며 실렌더 거리나 모든 구름의 높이가 아니다. CloudManager의 CloudFloor/Line/Wall 제어와 함께 넓은 층·벽을 다루는 데이터가 있다. 이는 현재의 S/M/L 모듈 분포와 다른 환경 제작 수단이다.

현재 하늘도 단순 수동 배치가 아니다.72km 상주 창 안에서 절대 셀과시드가 세계 레시피를 만들고, 카메라는 거주 영역을 선택한다. 반대로 Lost Skies에 `CloudGenerator`가 있다는 이유만으로 동일한 무한 절차 배치 기능이 있다고 주장할 수 없다. 구·스플라인을 씬에서 수집하는 경로도 확인된다.

## 조명·시간 처리의 실제 차이

현재 외부 구름은 저장된 노멀과 선택한4광원 차폐값, 전역 차폐를 조합한 half-Lambert형 아트 조명이다. 광도 모멘트를 fine/proxy로 적분한 후 WarmShoulder 팔레트로 바꾼다. 내부에는 별도의96스텝 코어 안개와 위상/다중산란 근사가 있다. 볼륨이라고 해서 전체 표현이 일반적인 물리 구름 산란식만으로 구성된 것은 아니다.

Lost Skies 자료는 산란/소멸, 다중산란, ambient 높이 규칙과 silver lining 등을 노출한다. 이쪽에도 예술적 override와 heuristic이 있으므로 ‘완전한 물리 기반’이라고 단정하지 않는다. 다만 현재의 회화적 노멀/고정4광원 베이크에 비해 동적인 매질·조명 제어를 위한 데이터가 넓게 준비되어 있다. 자료에서 우리와 같은 PaintNormal 베이크 계약은 확인하지 못했다.

시간 처리 기능과 활성 설정도 분리했다. CloudRenderer에는 denoise/reproject 커널과 이전 프레임 버퍼가 있지만, 제공된 Normal 프리셋은 **`useTemporalDenoising:0`, `reprojectionFrames:1`**이다. 기능이 있다는 이유로 게임에서 강한 시간 누적이 항상 켜져 있다고 주장할 수 없다. 현재 하늘 역시 재투영 코드는 있지만 저장된 기본값은OFF다.

Lost Skies 자료에는 floating-origin 이동을 행성 원점과 CloudManager에 반영하는 CloudRemapping이 있다. 현재 testCloud의 상주 창 이동은 레시피 연속성을 유지하지만 이것이 floating-origin 정밀도 보정 전체를 대신하지는 않는다. 두 종류의 ‘이동’을 동일 기능으로 보지 않는다.

## 현재 목표에 주는 의미

1. **현재 방식의 장점:** 특정 구름의 모양과 회화적 명암을 제작 단계에서 정밀 조절하고 공유 데이터로 재사용하기 쉽다. 다중 카메라에서 실제3D로 관찰할 수 있다.
2. **현재 방식의 제약:** 소스 수가 적으면 반복 형태가 남고, 새 근본 형태·자체 차폐는 다시 제작/베이크해야 한다. 배치의 절차성만으로 개별 구름의 생성 다양성이 보장되지는 않는다.
3. **Lost Skies에서 참고할 원리:** 큰 질량 입력(구·스플라인·연속 층)과 중·소규모 노이즈를 분리하는 것. 큰 구름을 확대하더라도 상세 크기를 별도 제어하고, 넓은 운해와 벽을 모듈 반복만으로 만들지 않는 방향이다.
4. **우리에게 맞는 적용 후보:** 큰 질량은 절차 밀도/프리미티브로 만들고 회화적 노멀·브러시·팔레트는 별도 스타일 계층으로 유지하는 혼합 구조다. 스타일용 정규화 좌표·새 형상 조명·안전 거리·성능을 함께 검증해야 하므로, 노이즈만 추가하면 기존 화풍이 그대로 유지된다고 보장할 수 없다.

이것은 설계상 적용 가능성 판단이다. 이번에는 비교만 했으며 도입이나 실제 성능 우열을 검증하지 않았다. 두 시스템을 같은 GPU·해상도·화면 점유율에서 실행한 측정이 없으므로 어느 쪽이 더 빠르거나 메모리가 적다는 결론을 내리지 않는다.

## 직접 대조한 근거

원본성 한계:

- [복원본 고지](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/00_report/MANUAL_RECONSTRUCTION_NOTICE_KO.md:3).
- [씬 직렬화 누락 한계](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/05_scene_evidence/README.md:1).

Lost Skies 데이터·호출:

- [CloudManager 타입·구/스플라인·바닥·벽 설정](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/02_type_skeletons/CloudManager.cs:6).
- [구·그리드의 셰이더 버퍼 연결 ISIL](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/03_isil_evidence/CloudManager.txt:3463).
- [선 프리미티브의 셰이더 버퍼 연결 ISIL](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/03_isil_evidence/CloudManager.txt:3900).
- [렌더 경로의 CloudManager 호출 ISIL](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/03_isil_evidence/CloudRenderer.txt:9440).
- [노이즈 해시·재생성 ISIL](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/03_isil_evidence/CloudGenerator.txt:1133).
- [레이어별 텍스처 할당 ISIL](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/03_isil_evidence/CloudGenerator.txt:2513).
- [Normal 노이즈6계층 실제 값](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/04_serialized_data/cloud_preset_ms10_normal.asset:143).
- [Normal 공간·광학·시간 처리 실제 값](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/04_serialized_data/cloud_preset_ms10_normal.asset:199).
- [밀도 침식·왜곡·바람 제어 타입 선언](C:/Users/pgu51/Desktop/공유/LostSkies_CloudSystem_2026-09-19/02_type_skeletons/ProceduralCloudVolume.cs:64).

현재 testCloud:

- [제작 메시의 볼륨 베이크](D:/Dev/testCloud/Assets/CloudContourDetail/Shaders/CloudContourBake.compute:76).
- [절대 셀 기반 분포·형태 노드 생성](D:/Dev/testCloud/Assets/CloudSkyEnvironment/CloudSkyFormationProfile.cs:105).
- [공유3소스 밀도 조회](D:/Dev/testCloud/Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute:180).
- [합산 매질·노멀·차폐](D:/Dev/testCloud/Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute:286).
- [볼륨 시선 적분](D:/Dev/testCloud/Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute:555).
- [회화적 팔레트와 합성](D:/Dev/testCloud/Assets/CloudProceduralWorld/Shaders/CloudProceduralDisplay.shader:29).
- [현재 하늘 분포 저장값](D:/Dev/testCloud/Assets/CloudSkyEnvironment/Profiles/Sky.asset:15).
