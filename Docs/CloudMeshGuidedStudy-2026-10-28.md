# 메시를 안내자로 사용하는 구름 생성

기존 `CloudABComparison`과 `CloudPainterlyStudy` 씬을 보존하고 `Assets/LostSkiesClouds/Scenes/CloudMeshGuidedStudy.unity`를 추가했다. Unity 편집, 에셋 연결, GPU 실행, 컴파일 확인, Play 캡처는 ClouDream Unity MCP 인스턴스에서 수행했다.

## 채택한 원리와 구현

첨부 GIF의 편집 모드에는 단순한 입력 메시가 보이고, 약 4.1초의 `Optimize Viewport` 해제 이후에는 외곽과 표면에 작은 덩어리가 늘어난다. 후반부의 큰 명암 변화는 조명 회전에 해당한다. 이 관찰을 바탕으로 입력 메시와 최종 구름 형상, 조명을 분리했다. 원본 제품의 노드나 셰이더를 복원한 소스가 아니라 이 원리를 채택한 새 구현이다.

1. 실제 입력 메시 삼각형을 읽어 BVH를 구성한다. 최근접 삼각형 거리와 광선 교차의 홀짝 판정으로 내부/외부 거리장을 만든다.
2. 큰 덩어리, 중간 덩어리, 작은 돌기를 순서대로 합성한다. 중심은 이전 부피의 안쪽과 바깥쪽에 모두 존재할 수 있다. 바깥 덩어리도 본체에 침투하는 조건을 두어 분리된 구슬을 줄인다.
3. 원본 메시 경계로 최종 결과를 잘라내지 않는다. 큰 덩어리는 실루엣과 겹침을 바꾸고, 작은 덩어리는 낮은 분포율로 추가해 넓은 면을 남긴다.
4. 생성된 거리장을 기존 볼륨 렌더러에 연결한다. 새 전용 셰이더에서는 생성 부피를 빛 방향으로 조회한 광학 깊이 근사로 자기 그림자를 계산한다. 청록색 몸체, 밝은 전이, 크림색 봉우리를 연속적으로 연결한다.

새 형태는 `CloudFormationProfile`의 다형성 계약을 사용한다. 환경은 기존 `CloudPainterlyStudy : CloudEnvironmentSource`를 재사용한다. 기존 운해·날씨 생성기는 변경하지 않았다. 기존 광학 적분 코드에는 조명 함수 선택 지점만 추가했으며, 이전 씬은 기존 함수를 그대로 사용한다.

## 결과와 동적 확인

- [입력 메시 → 생성 구름 동시 회전 영상](D:/Dev/ClouDream/Docs/Validation/MeshGuidedStudy/Mesh-to-Cloud.mp4)
- [입력 거리장 영상](D:/Dev/ClouDream/Docs/Validation/MeshGuidedStudy/GuideVolume.mp4)
- [생성 구름 영상](D:/Dev/ClouDream/Docs/Validation/MeshGuidedStudy/GrownCloud.mp4)
- [비교 갤러리](D:/Dev/ClouDream/Docs/Validation/MeshGuidedStudy/index.html)

주요 영상은 실제 HDRP 카메라 렌더 240장을 20fps로 기록했다. 0~6초는 고정 조명의 전 방향 카메라 회전과 고도 변화, 6~9초는 고정 카메라의 태양 회전, 9~12초는 접근·후퇴이다. 입력 메시와 생성 결과는 같은 카메라 궤적을 사용한다. 입력 메시 모드는 원래 HDRP 하늘을, 볼륨 모드는 연구용 하늘을 사용하므로 두 배경은 다르다. 첨부 GIF의 원본 카메라 메타데이터가 없어 정확히 같은 촬영 경로를 복원했다고 주장하지 않는다.

회전 중 외곽의 추가 덩어리와 앞뒤 겹침이 바뀌며, 태양을 돌릴 때는 같은 부피 위에서 명암이 이동한다. 첫 후보는 작은 돌기가 전면을 덮어 거친 표면처럼 보였으므로 중간/작은 덩어리 분포와 경계 침식을 줄였다. 최종 후보는 넓은 그늘 면을 유지한다. 레퍼런스와 동일한 결과로 판정하거나 정량 유사도 점수를 부여하지는 않았다. 잔여 차이는 중간 크기 덩어리의 배치와 일부 광원 각도에서 밝은 면의 폭이다.

## 최소 검사

`Cloud-Bake.json` 기준:

- 입력: 1,748개 삼각형의 닫힌 메시. 최종 필드: 256³.
- 모든 입력/결과 복셀의 유한 값과 빈 도메인 경계 확인.
- 입력 내부 복셀 792,229개, 최종 내부 복셀 1,818,690개.
- 최종 내부 복셀 중 1,028,367개, 약 56.5%가 원본 메시 밖에 존재한다. 이 값은 노이즈 침식 전 등치 부피를 측정한 것으로 화질·유사도 점수가 아니다.
- 구 하나와 연결된 두 덩어리도 각각 실제 메시에서 128³ 필드로 베이크하고, 각 120프레임의 회전·태양 변화·접근 영상으로 확인했다. 예제 영상은 각 6초이다.

`Upper-Distribution-GPU.json` 기준: 공통 GPU 생성 커널로 16개 상층 셀, 574,992개 지점을 검사했다. 기존 배치 매개변수와 시드별 점유가 일치했고, GPU 값은 유한했으며 셀 경계는 비어 있었다. 고정 입력 재실행의 최대 차이는 0이었다. 날씨 동작은 변경하지 않아 날씨 전환 검사는 추가하지 않았다. C# 및 실제 사용 셰이더의 컴파일/Play 오류는 없었다.

## 조작과 재생성

새 씬의 Play 화면에서 `Input mesh`, `Guide volume`, `Grown cloud`를 전환한다. 카메라 회전과 태양 회전은 별도로 켜고 끌 수 있다.

설정은 `Assets/LostSkiesClouds/Presets/MeshGuidedStudy/Formation.asset`에 있다. 덩어리 간격, 크기, 분포율, 외부 성장 범위, 결합 폭, 시드를 조절할 수 있다. Play를 멈춘 뒤 `ClouDream > Lost Skies > Mesh Guided > Rebake Active Guide`를 실행하면 실제 입력 메시와 모든 생성 단계를 다시 베이크한다.

현재 변환기는 공유 정점으로 용접된 닫힌 메시를 지원하며, 입력 좌표는 셀 중심을 기준으로 한 미터이다. 예제 입력은 큰 덩어리 배치를 설계한 간단한 식에서 저해상도 메시로 추출했지만, 최종 거리장은 그 식이 아닌 저장된 메시 삼각형을 읽어 생성한다. 생성 결과는 오프라인 베이크이며, 실행 중 정점 편집을 실시간으로 다시 베이크하는 기능은 포함하지 않는다.

## 주요 소스

- `Runtime/CloudMeshGuidedFormationProfile.cs`: 공통 형태 계약과 베이크 설정.
- `Runtime/CloudMeshGuidedBaker.compute`: 메시 거리장과 세 단계의 외부 성장.
- `Runtime/CloudMeshGuidedSurface.shader`, `CloudMeshGuidedLighting.hlsl`: 독립 광학 표현.
- `Editor/CloudMeshGuideGeometry.cs`: 입력 예제, 폐곡면 검사, BVH.
- `Editor/CloudMeshGuidedStudyTools.cs`: 씬 분리, GPU 베이크, 재생성.
- `Runtime/CloudMeshGuidedStudyControls.cs`: 같은 시점의 입력/결과 비교.
- `Editor/CloudMeshGuidedCapture.cs`: 연속 카메라·태양 경로 기록.

위 소스 경로의 공통 접두사는 `Assets/LostSkiesClouds/`이다.
