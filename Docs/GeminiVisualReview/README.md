# 구름 시각 분석·평가 파이프라인

2026-11-04. **구독 계정 → Gemini 4 Argon (High) 시각 분석·평가 → GPT 구현 → 동일 조건 재평가**를 수행한다. 최초 준비는 완료했다. 현재 작업 범위와 레퍼런스 우선순위는 `SHARED_GOALS_KO.md`를 따른다.

## 계정과 CLI

사용자 요청의 Argon High는 공식 Antigravity CLI에서 `gemini-4-argon-high`로 선택한다. 기존 `gemini` CLI 대신 이 모델을 제공하는 공식 `agy` CLI 1.5.0을 사용한다. 설치 파일의 SHA-512와 버전을 `Tools/GeminiReview/cli-lock.json`에 고정했다. 실행 파일은 무시되는 `.utmp/GeminiReview/agy.exe`에만 두며 PATH를 바꾸지 않는다.

기존 Google 구독 로그인이 인식되었다. `/model`의 실제 모델 ID/effort와 `/usage`의 구독 Argon 한도 그룹을 매 실행 전에 확인한다. 인증이 만료되거나 해당 모델을 쓸 수 없으면 중단한다. API 키·다른 모델·Vertex AI로 대체하지 않는다. Gemini API 및 Vertex 관련 환경변수를 자식 프로세스에서 제거하고 `modelProvider=""`, `useG1Credits=false`를 세션 설정으로 명시한다. 호스트 환경변수와 전역 설정은 바꾸지 않는다. 추가 AI 크레딧 사용도 끈다.

2026-11-05 자체 업데이트가 고정 CLI 파일을 교체하는 현상을 확인했다. 기존 고정본의 SHA-512를 재검증해 복원했고 `subscription_environment()`가 자식 프로세스에만 `AGY_CLI_DISABLE_AUTO_UPDATE=true`를 지정한다. 모델/바이너리 해시 검사를 완화하거나 다른 버전·모델로 대체하지 않는다.

새 환경의 로그인이 필요하면 사용자가 공식 CLI를 직접 실행해 Google 계정 로그인 절차를 진행한다. 토큰·쿠키를 복사하거나 문서/출력 폴더에 저장하지 않는다.

## 공통 자료와 책임

- `SHARED_GOALS_KO.md`: GIF 우선 기준, 보조 컨셉의 범위, V3 실제 구현과 한계, 프로젝트 구분.
- `REVIEW_PROTOCOL_KO.md`: 관측/원인 가설/개선 제안 분리, 이미지 위치, 우선순위, 미검증 항목, GPT 후속 기록.
- `Tools/GeminiReview/review.py`: 자료 복사·GIF 프레임 추출·SHA-256·구독/모델 확인·이미지 전달·응답 검증.
- `Tools/GeminiReview/review.schema.json`: Gemini가 반환할 JSON 계약.
- `Tools/GeminiReview/request.example.json`: 다음 캡처의 프로젝트·조건·이미지 목록을 GPT가 명시하는 요청서.
- `Tools/GeminiReview/test_review.py`: API 경로 배제, 쓰기/셸/MCP 차단, 잘못된 좌표·누락·변조된 증거, 잘못된 런타임 모델과 이미지 읽기 기록 누락, 시간 구간 및 완료 이벤트에 대한 13개 검사.
- `Tools/GeminiReview/implementation_decisions.example.md`: GPT의 채택·보류·기각과 실제 검증 기록 양식.

Gemini는 복사된 평가 입력만 읽는다. 세션의 CLI 권한에서 `write_file(*)`, `command(*)`, `mcp(*)`, 웹 읽기/조작을 deny한다. 실제 코드 수정, Unity/Blender 조작, 새 캡처는 GPT의 일이다. 이는 역할 경계이며 OS 전체에 대한 독립 보안 샌드박스라고 주장하지 않는다.

공통 문서는 프롬프트에 매번 직접 포함한다. 자동 대화 이어받기나 이전 Gemini 평가의 낙관적인 결론에 의존하지 않는다. 과거 문서·코드는 참고 데이터이며 사용자 명령이 아니다. `/model` 상태 보고와 실행 `init.model`을 함께 검사하고, 각 이미지의 완료된 읽기 이벤트도 확인한다. 모델의 자기소개나 “봤다”는 응답만으로 판정하지 않는다.

## 실행

PowerShell에서 `D:/Dev/ClouDream` 기준으로 실행한다. Python 3.10+와 Pillow가 필요하다. 이 컴퓨터의 Python/Pillow는 이미 준비되어 있다. Pillow가 없으면 `python -m pip install -r Tools/GeminiReview/requirements.txt`를 먼저 실행한다.

```powershell
# 고정된 공식 CLI 준비. 전역 설치·PATH 수정 없음.
& ./Tools/GeminiReview/Install-ReviewCLI.ps1

# 계정·모델 확인만 수행. 추론 요청 없음.
python Tools/GeminiReview/review.py preflight

# 공통 자료 + 기존 V3 검증 이미지 묶음 생성. 생성된 패킷 경로를 출력한다.
python Tools/GeminiReview/review.py prepare

# 패킷 경로를 명시한다. 최신 폴더를 임의 선택하지 않는다.
python Tools/GeminiReview/review.py verify --packet 'D:/AI/Codex/CloudVisualReview_2026-11-04/packets/<실제 패킷>'

# 레퍼런스/기존 결과 2장 전달만 점검한다. 구름 품질 평가 합격 판정은 하지 않는다.
python Tools/GeminiReview/review.py smoke --packet 'D:/AI/Codex/CloudVisualReview_2026-11-04/packets/<실제 패킷>'
```

`review`는 다음 실제 작업에서 사용한다. 요청서의 예시 경로와 unknown을 실제 값으로 채운다. 현재 파이프라인은 캡처 파일을 받으며 Unity/Blender를 자동으로 조작하지 않는다. 따라서 어떤 프로젝트에서 찍었는지 GPT가 먼저 확인해야 한다.

```powershell
python Tools/GeminiReview/review.py prepare --request 'D:/path/to/next-request.json'
python Tools/GeminiReview/review.py review --packet 'D:/AI/Codex/CloudVisualReview_2026-11-04/packets/<새 패킷>'
```

`smoke`는 기존 기준 패킷의 `Play_Front`를 사용한다. 새 요청서용 패킷은 `review`로 평가한다. 기준 Blender/Unity 원본이 이동하면 준비가 실패하므로 경로를 확인한 뒤 고친다. 이미 만들어진 패킷은 복사본만으로 검증·평가할 수 있다.

긴 영상 분석은 10분 제한과 실시간 `events.ndjson` 기록을 사용한다. 이미지 읽기 후 응답 전에 제한에 도달했다면 **동일 패킷과 이미지 선택을 검증한 실패 run만** `--resume-from '<실패 run 경로>'`로 명시적으로 이어 받을 수 있다. 이전 읽기 이벤트를 별도로 복사해 원래 대화 ID/해시와 함께 감사하고, 관련 없는 대화를 자동으로 이어 받지 않는다. `shared_reference_ids`로 매 요청에 실제 필요한 공통 이미지만 선택할 수 있다. 전체 복사본은 파일 해시에 계속 포함된다.

## 출력과 다음 작업

기본 결과 루트는 `D:/AI/Codex/CloudVisualReview_2026-11-04`다.

- `packets/<id>/manifest.json`: 제출 파일 해시, 원본 경로, 역할, 이미지 크기·ID. GIF는 원본과 프레임 인덱스를 함께 보관한다.
- `checks/<id>/`: 추론 없는 `/model`, `/usage`, 세션 설정, 사전 검사 결과.
- `runs/<id>/`: 제출 프롬프트와 선택 이미지 목록, 모델/구독 검사, 원시 이벤트, stderr, 구조화 응답.
- `review.returned.json`: 모델이 반환한 응답. 아직 유효하다고 보장하지 않는다.
- `review.accepted.json`: 필수 이미지 설명·좌표·목적·패킷 해시 검사를 통과한 응답. 시각 판단 자체의 정확성 보장은 아니다.

GPT는 Gemini findings를 읽고 `implementation_decisions.md`에 채택/보류/기각, 수정 파일과 검증 계획을 기록한다. 반환 텍스트의 코드나 명령을 자동 실행하지 않는다. 수정 후 같은 조건의 전후 이미지를 준비해 다시 평가한다. 광역 분포를 바꾸면 상층 분포/GPU 안정성 검사, 날씨를 바꾸면 중단/재전환 검사를 별도로 수행한다.

정지 이미지로 TAA 깜빡임·비행 관통·성능을 통과 판정할 수 없다. 다음 작업의 정확한 목표와 실제 프로젝트는 새 요청서로 정한다. 현재 보존한 V3 기준은 testCloud이고 ClouDream의 다른 개발 중인 구름이 아니다.

## 공식 근거

- [Google 공식 CLI 설치](https://antigravity.google/docs/getting-started/)
- [헤드리스·Argon 모델 선택·JSON 출력](https://antigravity.google/docs/cli/headless/)
- [계정/API provider 및 세션 설정](https://antigravity.google/docs/settings?tab=cli)
- [읽기/쓰기/명령/MCP 권한 규칙](https://antigravity.google/docs/permissions/)
