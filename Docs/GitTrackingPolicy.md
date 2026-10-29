# Git 추적 범위와 로컬 베이크 데이터

2026-10-29 기준, 소스와 최신 V4 평가 결과만 가볍게 공유하도록 추적 범위를 정리했다.
제외 대상은 작업 폴더에서 삭제하지 않고 Git 인덱스에서만 제거한다.

## 저장소에 남기는 파일

- `Assets/`의 C#, 셰이더, Compute/HLSL, 씬, 입력 메시, 프리셋, 재질과 `.meta`.
- 공통 실행 리소스인 `Resources/CloudNoise/`와 작은 `CellularPatches.asset`.
- `Packages/`, `ProjectSettings/`, `Tools/`, `AgentScripts/`, 작업 규칙.
- 구현·설계 Markdown 문서와 최종 콘셉트 이미지.
- `Docs/Validation/PaintReviewV4/`의 비교 영상·상방 회전 영상 각 1개,
  비교·시간 순서·상방 검토 이미지 3개, Coverage/Runtime-Diagnostic/Upper-GPU JSON,
  Hull/Skin 베이크 검사 JSON. 허용 파일은 `.gitignore`에 명시한다.

## 로컬에만 남기는 파일

- Unity 캐시·빌드·로그, Screenshots, Reference, Backups, Benchmarks, 첨부 파일과 Python 캐시.
- `Docs/Validation/`의 이전 버전 평가 자료, 원시 프레임과 대량 측정 자료.
- `Docs/CloudRedesignEvidence/`, `Docs/ReferenceAnalysis/`의 패키지와 추출 자료.
- 연구 프리셋의 `SurfaceField.asset`, `MacroHull.asset`,
  MeshGuidedStudy의 `*-Cloud.asset`/`*-Guide.asset`, CloudPaint의 `PuffField.asset`.

베이크 결과의 `.meta`는 GUID 보존을 위해 추적한다. 그 외 프리셋·노이즈까지
일괄 제외하지 않는다. 제외 자료를 옮기려면 Git과 별도로 복사해야 한다.
과거 문서의 로컬 자료 링크는 새 clone에서 열리지 않을 수 있다.

## 새 clone에서 연구 씬 사용

현재 작업 폴더의 렌더 데이터는 그대로 유지된다. 새 clone에는 위의 큰 Texture3D가
없으므로 연구 씬을 Play하기 전에 로컬 자료에서 복사하거나 재베이크해야 한다.
이 상태의 clone만으로 연구 씬의 화면이 즉시 재현된다고 보장하지 않는다.

재베이크는 Play를 중단하고 ClouDream 인스턴스를 고정한 Unity MCP로 수행한다.
현재 코드가 제공하는 진입점은 다음과 같다. 네임스페이스는
`ClouDream.LostSkies.Editor`이며, 빌더는 씬과 프리셋을 갱신하므로 사용자 편집을 먼저 보관한다.

1. MeshGuidedStudy 씬을 열고 `CloudMeshGuidedStudyTools.RebakeActiveGuide()`로
   공통 foundation의 `Cloud-Cloud.asset`/`Cloud-Guide.asset`를 생성한다.
   예제 필드는 `CloudMeshGuidedStudyTools.BakeSimpleExamples()`로 생성한다.
2. `CloudSurfaceStudyTools.Build()` → `CloudComicStudyTools.Build()` →
   `CloudPaintProposalStudyTools.Build()` → `CloudPaintReviewV2StudyTools.Build()` →
   `CloudPaintReviewV3StudyTools.Build()` → `CloudPaintReviewV4StudyTools.Build()` 순으로
   필요한 단계까지 실행한다. 이전 프리셋과 foundation을 사용하는 의존 순서다.
3. 이전 Painterly CloudPaint 연구가 필요하면 `CloudPuffFieldTools.Bake()`를 사용한다.
4. Unity MCP로 컴파일·셰이더 오류와 해당 씬의 Play/GPU 결과를 검증한다.

위 절차는 기존 베이크 진입점을 정리한 것이며, 이번 Git 정리 작업에서
새 clone 전체의 재베이크를 실행한 결과는 아니다.

## 커밋 복구와 push

정리 전 미전송 커밋은 로컬 전용 ref
`refs/local-backups/pre-size-reduction-20261029`에 보관한다.
`git show refs/local-backups/pre-size-reduction-20261029`로 확인할 수 있다.
이 ref는 일반 `git push origin main`에 포함되지 않는다.
작업 중이던 소스의 차이와 제외 파일 목록은 로컬 `Backups/GitSizeReduction-20261029/`에 보관한다.

이미 원격에 있는 커밋 이력은 변경하지 않는다. 이번에 교체하는 것은 원격에 아직
없는 마지막 커밋 1개이므로 원격이 그대로라면 `git push origin main`을 사용한다.
강제 push는 필요하지 않다. 원격의 기존 대용량 이력과 로컬 복구 ref는 남기 때문에
`.git` 폴더의 디스크 사용량이 이번 정리만으로 줄어들지는 않는다.

다음 평가 버전을 공유할 때는 이 문서와 `.gitignore`의 허용 목록을 함께 갱신한다.
