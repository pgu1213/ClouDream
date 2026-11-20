# 구름 산출물 저장 공간 정리 — 2026-11-17

`D:/AI/Codex`의 구름 작업 산출물 중 **1,598개 파일 / 11.89GiB (12.76GB)**를 삭제했다.

원래 산출물 기준 **27.97 → 16.09GiB**, 약42.5% 감소다. 아래 정리 기록 파일의 작은 추가 용량은 별도다.

| 삭제 항목 | 확보 용량 |
|---|---:|
| 최종 R2 이전의 R1 베이크 결과 | 7.928GiB |
| C 보강 실험의 중간 배열·기각 후보 캐시 | 1.424GiB |
| P10 이전 Cotton P8/P9 볼륨 | 0.235GiB |
| 현재 blend가 남아 있는 자동 백업 blend1 | 0.135GiB |
| Unity 임포트를 마친 임시 raw18개 | 1.177GiB |
| 원본 영상에서 다시 추출 가능한 프레임 PNG | 0.285GiB |
| 최신 하늘 패키지로 대체된 과거 내보내기4개 | 0.702GiB |

## 보존 및 확인

- 최신 `CloudContourDetail_2026-11-12` 폴더 전체를 보존했다. 최종 씬 패키지, Blender 메시/LOD, 소스·이동 영상·비교·Gemini 기록을 포함한다.
- `CloudShapeSuite`의 R2 데이터 전체, 최종 Blender 라이브러리·입력 메시·스타일 소스와 재베이크 입력 SDF/guide/grid/thickness를 보존했다. R1 폴더를 통째로 삭제하지 않았다.
- C 최종 R5의 blend와 C_FineOpacity/C_PaintLighting VDB, Cotton 최종 blend와 P10 VDB를 보존했다.
- 모든 보고서·평가 결과·Gemini 동결 패킷·검증 수치·비교 보드·재현 소스를 보존했다. 영상 프레임 캐시를 제외한 기존 렌더 이미지도 보존했다.
- 원본 참고 영상과 프레임 시각 색인·전 프레임 연락시트, 최초 고해상도 Unity 이식 패키지를 보존했다.
- 보존 대상 **968개 콘텐츠의 SHA-256이 삭제 전후 동일**하다. 삭제 목록 밖의 기존 **9,193개 파일이 모두 존재하고 크기도 동일**하다.
- `D:/Dev/testCloud`, `D:/Dev/ClouDream`의 Unity 코드·에셋·씬은 정리 대상으로 삼지 않았다. 이번 변경은 산출물과 정리 도구/기록이다.

## 과거 체크포인트를 다시 실행할 때

과거 보고서는 생성 당시의 전체 파일 구성을 기록한다. 이번에 제거한 R1/P8/P9/High/Nested/Lite 후보의 캐시나 임시 raw를 필요로 하는 과거 실험은 보존된 제작·변환 코드로 해당 데이터를 다시 만들어야 한다. 기각 후보의 모든 과거 blend를 즉시 재렌더할 수 있다는 뜻은 아니다. 최종 선택된 Blender 산출물의 필수 상대 경로 VDB는 유지했다.

구형 FieldExplore/ProceduralWorld/SkyEnvironment/Fixed 독립 unitypackage는 삭제했다. 실제 Unity 프로젝트와 각 단계 소스·보고서는 남겼으며, 재사용 내보내기는 최신 `CloudSkyEnvironment_Contour.unitypackage`를 사용한다. 최초 단일 이식 비교의 `CloudVolumeTransfer.unitypackage`는 별도로 보존했다.

참고 영상의 `02_AllFrames/*.png`는 원본 `01_Source/source.mp4`에서 다시 추출할 수 있다. 프레임 타임스탬프 index와 평가에 제공한 연락시트·패킷은 그대로다.

## 감사 기록

- `cleanup_plan.json`: 삭제 파일별 정확한 경로·용량·수정 시각·선정 이유와 보존 파일별 해시.
- `deleted_files.jsonl`: 실제 삭제 완료 파일과 UTC 시각.
- `verification.json`: 전체 누락/크기 및 주요 콘텐츠 해시 검사 결과.
- `inventory_before.json.gz`: 정리 전 전체 파일 목록.

디스크 여유 공간은 다른 프로세스의 쓰기에도 영향을 받으므로, 확보 용량은 실제 삭제 완료 파일 바이트 합계로 계산했다. 보존 파일의 무결성 검사이며 Unity Play나 Blender 재렌더를 다시 수행한 결과는 아니다.
