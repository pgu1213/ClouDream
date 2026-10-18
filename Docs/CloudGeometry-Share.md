# 구름 비교 자료를 웹GPT로 전달하기

`http://127.0.0.1:8768/`는 이 PC의 로컬 서버이므로 링크 자체를 외부 웹GPT에 전달하는 대신 파일로 첨부한다. 외부 게시·업로드·Git 커밋은 수행하지 않았다.

## 준비한 파일

- [웹GPT 검토용 ZIP — 약 42MB](../Builds/Share/CloudGeometry-20261018/ClouDream-WebGPT-Review.zip)
- [원본 회전 전체본 ZIP — 약 196MB](../Builds/Share/CloudGeometry-20261018/ClouDream-Offline-Full.zip)
- [복사할 검토 요청](../Builds/Share/CloudGeometry-20261018/ClouDream-WebGPT-Review/WEBGPT_PROMPT.txt)
- [바로 첨부할 설명·핵심 코드 텍스트](../Builds/Share/CloudGeometry-20261018/ClouDream-WebGPT-Review/CONTEXT_AND_CODE.txt)

웹GPT용 ZIP은 정지 원본 PNG 32장(투과율 포함), 회전 핵심 20장, 코드 스냅샷과 계측 자료를 포함한다. 전체본은 회전 원본 61프레임×4조건과 재생 페이지를 포함한다. 전체본을 압축 해제한 뒤 `index.html`을 브라우저로 열면 서버 없이 기존 비교 기능을 사용한다.

## 권장 첨부 순서

1. 웹GPT 검토용 ZIP을 압축 해제한다.
2. `CONTEXT_AND_CODE.txt`와 `Static`의 `Near-Smooth75.png`, `Near-Indirect.png`, `Near-Filtered1px.png`, `Near-Reference.png`를 첨부한다.
3. `WEBGPT_PROMPT.txt` 내용을 메시지에 복사해 보낸다.
4. 이어서 같은 네 조건의 `Wide-*.png`와 `Orbit`의 같은 번호 프레임을 비교하도록 전달한다.

ZIP 내부 이미지를 자동으로 시각 분석했다고 가정하지 않는다. 직접 PNG를 첨부하고 실제 확인한 이미지 이름을 답변에 적도록 요청하는 것이 명확하다. OpenAI 공식 문서도 웹 입력창에서 이미지 첨부·붙여넣기·드래그와 검토할 지점의 설명을 안내한다. [공식 이미지 입력 안내](https://learn.chatgpt.com/docs/image-inputs)

## 포함된 근거와 한계

- 현재 기준 HEAD `862c9cb` 이후 미커밋 소스를 동봉했다. GitHub의 이전 소스를 최신 구현으로 간주하지 않도록 명시했다.
- 런타임 소스 SHA-256는 검증 빌드의 `36b15d7ead30f0cb05ced6ae6b49aa10a12043c608002e2569441d1f95398457`와 일치한다.
- 모든 PNG는 실제 캡처와 바이트가 같다. 수정·보간·재색칠·손실 영상 변환은 하지 않았다.
- 원본 42회 벤치마크의 프레임 175,901행, GPU 스트림 85,050행을 gzip CSV로 보관했다. 전달본에서 다시 계산한 기본 후보의 Release P95 4.1654ms와 구름 GPU P95 1.995776ms가 기존 보고서와 일치했다.
- ZIP CRC, 603개 파일 해시, HTML 상대 링크, JavaScript 문법을 검사했다. 현재 이미지는 모두 Hybrid A 실험이며 과거 SurfaceB와의 A/B 영상이 아니다.
- 회전 핵심 5포즈만으로 전체 움직임을 판정하지 않도록 명시했다. 원본 재생은 120도/61포즈이며 게임 FPS를 뜻하지 않는다.

## 다시 내보내기

```powershell
python Tools/CloudAB/ExportReviewPackage.py --output Builds/Share/CloudGeometry-NewExport
```

이미 존재하는 내보내기 폴더를 덮어쓰지 않는다. 런타임 소스가 측정 당시와 달라지면 잘못된 근거 묶음을 만들지 않도록 중단한다. 새 캡처를 사용할 때는 `--static`, `--orbit` 경로를 함께 지정한다.

큰 ZIP과 원본은 Git에서 제외되는 `Builds/Share`에 둔다. 내보내기 스크립트와 이 안내서는 프로젝트에서 추적할 수 있으며, 전달 파일은 별도로 보관·첨부하면 된다.
