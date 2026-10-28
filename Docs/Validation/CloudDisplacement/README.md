# 변위 곡면 실험 검증 자료

최종 소스: `3a39bdb2f4c53f49b903b67e3b97e2a5bd4e96f569f1f4e284db8976e7aa69b9` · 기준 HEAD `0cb3654` · 커밋하지 않음.

- [구현·수치·남은 시각 문제](../../CloudDisplacement-Implementation-2026-10-19.md)
- [Development/Release 동일 소스·품질·성능 판정](Verification.json)
- [Development 요약](Development/Summary.json), [Release 요약](Release/Summary.json): P95/P99/최대, 누락, fallback, overflow, 논리 자원 별도 기록.
- [낮 촬영](Day-Report.json), [석양 촬영](Sunset-Report.json), [밤 촬영](Night-Report.json), [분리 윤곽](Day-Contours.json).
- [조명/색 변경의 투과율 보존](TransmissionPreserved.json), [색 전달 API 검사](ColorBinding.json).
- [A/G 왕복 촬영](Roundtrip-Report.json), [동일 포즈 차이](Roundtrip-Metrics.json).
- [A/C/E/F 실제 재투영](Orbit-Report.json), [소스 연결 근거와 한계](Orbit-SourceManifest.json).
- [G Play 8포즈·수명·날씨 검사](Play/Play-Validation.json), [두 번째 Play](Play-Repeat/Play-Validation.json).
- [256셀 GPU 검사](GPU-256Cells.json): 기존 공유 형태/6-tap 후보 검사이며 새 영점 보정을 256셀 전부에서 검증한 자료는 아님.
- [종료 상태](Editor-FinalState.json): Play OFF / 씬 저장 변경 없음 / 기본 A 유지.

HTML/PNG 시퀀스와 원본 프레임 CSV.GZ는 `Builds/Share/CloudDisplacement-20261019.zip`에 포함한다. 압축 해제 후 `index.html`을 열면 서버 없이 비교할 수 있다. `Builds/CloudDisplacement-Final2/`에 원본 측정 JSON도 보존한다.

정지 캡처는 1280×720, 왕복은 800×450, 성능은 1920×1080이다. PNG는 sRGB 디스플레이 색, T는 선형 물리 투과율이다. 이미지를 수정하거나 AI로 재생성하지 않았다. 컨셉 원본은 바이트 그대로 복사했다.

구조 비교의 우선 실험(P0/P1/P2)과 두께 조명/팔레트 후보를 구현했다. 운해 보조 곡면(P4), 경계 coverage(P5), 광역 그림자와 모든 LOD geomorph는 아직 구현하지 않았다. 현재 화면은 컨셉 아트 완성 판정이 아니며 특히 큰 그림자의 평평함과 지형 같은 운해가 남는다.
