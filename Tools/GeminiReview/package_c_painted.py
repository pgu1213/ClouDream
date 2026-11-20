"""Package the improved C prototype, authored bitmap inputs, exact validation, and remaining limitations."""

from pathlib import Path
import json
import hashlib
import shutil
from PIL import Image,ImageDraw,ImageFont

ROOT=Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07')
PRIOR=Path('D:/AI/Codex/CloudMethodTournament_2026-11-07')
FINAL_RUN='20261107-033309-672804-visual-review'


def write(name,value):
    """Save Korean reviewable artifacts beside the native deliverable."""
    (ROOT/name).write_text(value,encoding='utf-8')


def board():
    """Present only the selected before/after pair at identical registered views."""
    canvas=Image.new('RGB',(1600,2070),'#111b27')
    draw=ImageDraw.Draw(canvas)
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',26)
    draw.text((20,15),'C / BEFORE AND AFTER / same geometry, cameras and exposure',font=font,fill='white')
    draw.text((22,64),'BEFORE / original C',font=font,fill='#c6d9ed')
    draw.text((822,64),'AFTER / bitmap-painted lighting planes R4',font=font,fill='#f2d6a6')
    for column,folder,method in [(0,PRIOR/'02_Renders/R1','C_TrueVolume'),(1,ROOT/'02_Renders/R4','C_PaintedPlanes')]:
        for row,view in enumerate(['Front','Close','Edge']):
            path=folder/(method+'_'+view+'_L0.png')
            image=Image.open(path).convert('RGB').resize((780,624),Image.Resampling.LANCZOS)
            x=column*800+10;y=110+row*650
            canvas.paste(image,(x,y))
            draw.text((x+10,y+625),view,font=font,fill='#c6d9ed')
    canvas.save(ROOT/'08_Record/C_Selected_Before_After.jpg',quality=95)


def package():
    """Keep the actual improved result while clearly separating prototype success from full target completion."""
    board()
    write('REPORT_KO.md', '''# C 기반 회화적 구름 보정 — 최종 R4

**이번 최선은 `C_PaintedPlanes R4`다. 구독 Gemini Argon High는 원래 C 및 R3보다 더 유사하다고 선별했다.** 작은 구슬처럼 보이던 명암을 줄이고 넓은 붓면·청보라 골짜기 위계를 보강했다. 근접 갈필의 날카로움과 일부 조명/측면 형태는 아직 레퍼런스에 미달한다. 목표 완성이나 게임 준비 판정은 아니다.

![실제 원래 C와 R4](08_Record/C_Selected_Before_After.jpg)

## 결과물 열기

[06_Final/C_PaintedVolume.blend](06_Final/C_PaintedVolume.blend)를 Blender5.2에서 연다. 아래 두 파일과 상대 위치를 유지한다.

- `07_Data/C_FineOpacity.vdb` — 62,397,185 bytes. 원래 C의 미세 밀도/필드를 그대로 복사한 가시 외곽용 캐시.
- `07_Data/C_PaintLighting.vdb` — 69,628,446 bytes. 선별한 건필 브러시의 명암용 캐시. 사용하지 않는 부드러운 브러시 그리드는 제거했다.

한 씬·한 구름 자산에 **두 볼륨/두 View Layer**가 있다. 각 View Layer에는 볼륨 하나만 렌더되며 불투명 메시 코어·플레인·헤어는 없다. 두 볼륨을 같은 렌더 레이어에 물리적으로 중첩하는 방식이 아니다.

**F12로 두 패스와 컴포지터를 함께 렌더해야 최종 모습이 나온다.** 일반 재질 미리보기의 원시 RGB는 명암·붓·광학 에너지 모멘트이며 완성 색이 아니다. 파일을 열면 실제 검증 렌더의 내장 미리보기가 보인다. VDB 하나만 Unity 등에 옮기는 것으로 이 결과가 재현되지는 않는다.

내장 `Set_Sun_Preset.py`의 `apply_sun_preset(0/1/2)`는 두 볼륨의 태양 방향과 대응 차폐 채널을 함께 전환한다. 실제 X/Y/Z 채널 동기화를 검증했다. Sun 오브젝트만 임의 회전하면 일치하지 않는다. 배치는 `C_CloudAsset_MoveTogether` 루트로 함께 이동한다. 회전·스케일 변경, 임의 조명, 관통 카메라는 별도 보정/재베이크·검증이 필요하다. 리뷰용 카메라는 직교이며 Eevee 볼륨 범위16–38m를 사용했다.

## 이번에 실제로 바꾼 원리

기존 C는 각 볼륨 샘플에서 색을 만든 뒤 적분했다. 단순 필드 변조는 효과가 작았고, 전체 밀도 블러는 솜털을 손상시켰다. 이번에는 **가시 외곽과 내부의 명암 해석을 분리**했다.

1. **FineOpacity**: 원래 .0165m 밀도로 카메라 투명도와 광학 에너지를 계산한다. 이 패스는 블러하거나 축소하지 않았다.
2. **BroadLighting**: 별도 넓은 형태의 프록시에서 내부 명암을 읽는다. 과거 단독으로 쓰면 점토처럼 보이던 넓은 밀도를, 이번에는 최종 윤곽에 쓰지 않고 명암 가중치에만 사용했다.
3. **실제 이미지 입력**: 생성한 PNG의 알파를867개 고정3D 접선 프레임에 투영했다. 24개 이웃 지지를 고정된 순서로 덧칠하여, 붓 영역의 아트 법선과 차폐가 일정한 면으로 묶이게 했다. 화면에 붙인2D 그림이나 곡면 메시 패치가 아니다.
4. **색 해석 순서 변경**: RGB에 조명·붓·단위 광학 모멘트를 넣어 적분하고 정규화한 뒤 아트 팔레트를 적용했다. 최종 색은 `팔레트(명암) × Fine 광학에너지 + 배경 × (1−Fine 알파)`다. 광학 에너지와 알파가 항상 정확한 상수 비율이라는 가정은 쓰지 않았다.
5. **R4 보정**: 조명 프록시의 소멸·방출을 함께1.8배로 하여 앞쪽 영역의 모멘트를 강조했고, 밝은 영역에만 원래 미세 조명 편차를 최대16% 복원했다. 암부 팔레트도 연속적으로 보강했다. 최종 외곽의 밀도는 그대로다.

이는 레퍼런스의 원본 노드/코드를 복원한 것이 아니라 독립 구현이다. 물리 다중 산란과 동일하지 않으며 태양 차폐는 세 방향 베이크다. 회화적인 명암을 만드는 아트 파이프라인이다.

## 이미지도 실제 입력으로 시험했다

`imagegen` 스킬의 **built-in image_gen**을 사용했다. CLI/API 키 경로로 대체하지 않았다. 두 장 모두 투명 PNG로 생성하고 원본을 보존했다.

| 이미지 | 산출물 경로 | 프로젝트 보존 경로 | 결과 |
|---|---|---|---|
| 각진 건필 붓자국 | `07_Data/Brush_DryGouache.png` | `D:/Dev/ClouDream/Docs/GeminiVisualReview/GeneratedBrushes_2026-11-07/Brush_DryGouache.png` | R4에 채택 |
| 부드러운 스컴블 붓자국 | `07_Data/Brush_SoftScumble.png` | `D:/Dev/ClouDream/Docs/GeminiVisualReview/GeneratedBrushes_2026-11-07/Brush_SoftScumble.png` | 비교 후 미채택 |

전체 생성 프롬프트와 모드·파일 경로·해시는 [05_Source/imagegen_prompts.json](05_Source/imagegen_prompts.json)에 있다. 고해상도 PNG를 그대로 화면에 얹은 것이 아니라 숫자 샘플링 사본을 대역 제한하여 .0495m 3D 필드로 구웠다. 따라서 PNG의 모든 미세 섬유가 최종 렌더에서 유지되지는 않는다. 최종 렌더는 PNG 파일을 직접 로드하지 않지만, 그 알파에서 생성한 3D 법선/차폐 필드를 실제 사용한다. 재베이크에는 원본 PNG가 필요하다.

## 실제 비교와 Gemini 피드백 반영

총9가지 C 구성 상태를 실제 만들고 정면·근접·외곽·측면으로 비교했다.

| 단계 | 시험 | 판단 |
|---|---|---|
| R1 / 4종 | 후단 팔레트만, 건필/소프트 이미지의 스칼라 가산, 계단식 톤 그룹 | 원래 C보다 퇴행. 밝은 면 평탄화·점묘 증폭·아메바/등고선 때문에 기각 |
| R2 / 2종 | 미세 가시 밀도와 넓은 명암 프록시 분리 | 작은 점묘는 줄지만 단순 신호만으로는 점토/에어브러시 인상이 남음 |
| R3 / 2종 | 실제 PNG가 덮는3D 영역의 법선·차폐를 면 단위로 묶고 완만한 밝은 숄더 적용 | 건필 기반 C_PaintedPlanes가 원래 C보다 개선. 소프트 브러시는 경계가 더 퍼져 미채택 |
| R4 / 1종 | 앞쪽 명암 가중, 밝은 영역 미세 변화 일부 복원, 암부 대비 | Gemini가 R3보다 개선으로 최종 선별 |

각 단계는 여러 요소를 함께 바꾼 경우가 있으므로 개별 효과의 완전한 인과 분리 실험으로 확대하지 않는다. 특히 점묘 감소를 밀도 가중치 분리 하나만의 효과라고 확정하지 않는다. 독립적인 단계별 대조와 최종 조합의 시각 개선을 확인한 것이다.

구독 **gemini-4-argon-high / high**로 사전7장, R1비교25장, 분리/면 보정21장, 최종17장을 각각 실제 읽게 했다. 각 실행의 모델/구독·이미지 읽기 완료·패킷 해시 검사를 통과했다. API 키·다른 모델·추가 AI 크레딧으로 대체하지 않았다. Gemini는 평가만 했고 계획·코드·이미지 준비·Blender MCP 작업·최종 선별은 GPT가 수행했다. 원시 평가와 수용된 응답은 `03_Evaluation` 및 `Gemini_Reviews_KO.md`에 있다.

## 검증

- **미세 외곽 불변**: 같은 Edge 카메라에서 원래 C와 R4의 **합성 전 FineOpacity 카메라 알파**를 float EXR로 비교했다. 평균·최대 차이0, 픽셀 완전 일치다. 배경을 포함한 최종 PNG 알파1을 비교한 것이 아니다. 색 변화까지 포함한 지각적 보송함이 동일하다는 뜻도 아니다.
- **이전 원본 보존**: 이전 C .blend/VDB의 SHA-256이 전후 동일하다. 최종 FineOpacity 캐시도 이전 VDB와 파일 해시가 같다.
- **재개방 확인**: 최종 .blend를 다시 열어 두 상대 VDB 경로와 레이어 격리를 확인했다. 씬1개, View Layer2개, 가시 메시0개, 각 레이어의 볼륨1개다.
- **최종 재현**: 캐시 정리·패킹·노드 배치·저장·재개방 후 렌더가 Gemini가 선별한 R4 정면과 픽셀 완전 일치했다(평균·최대 차이0).
- **추가 보기**: 세 태양 프리셋, 8개 분리 궤도, 12개1도 간격의 오프라인 카메라 위치를 실제 렌더했다. 보드/GIF는 제한된 표본이며 인터랙티브 TAA·무미끄러짐·게임 FPS 통과가 아니다.
- Unity·운해 분포·날씨 코드는 바꾸지 않았다. 관련 상층 분포/날씨 재전환 검사는 이 독립 Blender 시제품 변경의 대상이 아니다. 두 패스의 게임 GPU 비용도 측정하지 않았다.

## 아직 레퍼런스와 다른 점 / 모호한 부분

1. **근접 붓끝**: 레퍼런스의 날카롭고 복잡한 갈필/도료 단차에 비해, 최종 붓 경계는 여전히 부드럽고 일부 과슈·점토 같은 인상이 남는다. .0495m 필드와 광학 적분을 거친 결과이며 이미지 원본의 모든 미세 결을 보존하지 못했다.
2. **정면광·측면 형태**: Sun2에서는 밝은 크림색 면이 넓어져 대비가 줄고, 측면/후면에서는 원래 가이드의 비슷한 구형 로브 반복이 드러난다. 이번 명암 보정으로 밀도 형상 위계를 바꾼 것은 아니다.
3. **원본 구현 불명**: 실제 Cloud Paint가 카드·곡면·볼륨 중 무엇을 어떻게 조합했는지 소스가 없어 확정하지 못했다. 선택선과 가시 테두리 차이만으로 특정 기술을 증명하지 않는다.
4. **실시간 이식**: 새 결과는 두 View Layer의 광학 모멘트와 컴포지터를 사용하는 Blender 시제품이다. VDB 하나 또는 표준 재질만으로 자동 이식되지 않는다. 임의 방향 조명·형상 변형·대규모 운해·관통·LOD/압축·Unity GPU·실시간 시간 안정성은 별도 구현/검증 대상이다.

## 자료 위치

- `06_Final/C_PaintedVolume.blend`, `Reopened_Front.png` — 최종 단일 개선 구성과 실제 재개방 렌더.
- `07_Data/C_FineOpacity.vdb`, `C_PaintLighting.vdb` — 최종 필수 캐시 두 개. 나머지 이 폴더의 데이터/캐시는 시행 기록이다.
- `08_Record/C_Selected_Before_After.jpg` — 원래 C와 R4의 동일 조건 비교.
- `08_Record/C_Before_After.jpg` — 기각한 단순 가산과 R3/R4까지 포함한 단계별 비교.
- `08_Record/Three_Lights.jpg`, `Orbit_Contact.jpg`, `Arc_Contact.jpg`, `06_Final/*Samples.gif` — 조명/제한된 카메라 자료.
- `02_Renders`, `03_Evaluation`, `04_Validation`, `05_Source` — 원본 PNG/설정, 평가, 검증, 실제 GPT 코드와 프롬프트.

이전 C는 보존했다. R4를 이번 새 C 개선 시제품으로 선별했지만 사용자 정식 채택이나 Unity 기준 승격을 대신 결정한 것은 아니다.
''')
    write('implementation_decisions.md', '''# GPT의 교차 검증 및 채택 기록

| 관측/제안 | 실제 처리 및 판단 |
|---|---|
| 기존 C의 단순 명암 필드/밀도 블러 재반복은 피함 | 광학 모멘트 적분 후 팔레트, 실제 이미지 입력, fine/proxy 분리를 독립 단계로 시험 |
| 사용자: 순수 노드만 고집하지 말고 이미지도 사용 | built-in image_gen으로2 PNG생성, 프로젝트와 산출물에 보존. 실제 alpha를3D 필드로 생성 |
| 사전 Gemini: 등고선·좁쌀 증폭·외곽 손상에 주의 | 원래C포함4시점 대조, 안전한 B분모, 원래FineOpacity로 외곽 합성 |
| R1 Gemini: 4후보 모두 퇴행 | 기각. 후단 팔레트만 바꾸거나 스칼라 신호를 더한 것을 성공으로 채택하지 않음 |
| PNG 차이가 필드와 적분에서 줄어듦 | 부드러운 스칼라 가산 대신 실제 이미지의 고정순서 덧칠로 국소 법선/차폐 값을 면으로 묶음 |
| 미세 밀도의 조명 가중치 영향 분리 | fine alpha/에너지는 그대로 두고 broad proxy에서만 내부 명암 적분. 두 밀도가 한 레이어에 섞이지 않게 실제 검사 |
| R3 Gemini: C_PaintedPlanes가 원래C보다 개선 | 건필 기반 채택. soft계열 제외. 완만한 숄더와 orderedpaint의 조합 효과로 보고 단일 원인으로 과장하지 않음 |
| R3 후속: 붓면 번짐/밝은면 평탄화/암부 대비 | R4에서proxy소멸·방출1.8배, 밝은구간fine편차최대16%, 연속암부팔레트 보강. 실제3조명/4시점+카메라 표본 재평가 |
| 최종 Gemini: R4 단독선별, needs_revision | 동의. 근접갈필/정면광/구형반복/실시간미검증을 남김 |
| 같은alpha라서 보송함도 완전히 같다는 추론 | 기각. Raw alpha는 float EXR로 오차0 확인했지만 RGB가 달라져 경계 안쪽의 지각은 달라짐 |
| 모델의 '구슬 완전 제거/정확한 인과' 표현 | 제공 표본에서 크게 억제된 관측으로 제한. 모든 시점·조명/미래 형상과 단일 인과까지 보장하지 않음 |

평가 응답의 코드나 명령을 자동 실행하지 않았다. 모든 구현은 GPT가 작성하고 Blender MCP로 실행했다.
''')
    write('REPLAY_KO.md', '''# 최종 파일과 재현

Blender5.2에서 `06_Final/C_PaintedVolume.blend`를 열고 F12로 렌더한다. `07_Data/C_FineOpacity.vdb`, `C_PaintLighting.vdb`가 같은 상대 위치에 있어야 한다. 자동 실행 Python 없이 표준 shader/compositor 노드로 최종 렌더된다. 내장 미리보기는 실제 검증 PNG다.

완성 색에는 FineOpacity/BroadLighting 두 View Layer와 컴포지터가 필요하다. 일반 재질 미리보기의 원시 RGB는 데이터 모멘트이므로 완성 모습이 아니다. 두 볼륨을 한 렌더 레이어에서 합치지 않는다. 내부 `README_KO`와 `Set_Sun_Preset.py`를 읽는다. preset0/1/2 전환은 양쪽 재질을 동기화한다. 다른 Sun방향과 형상 변경은 다시 굽는다.

`05_Source`의 실제 생성 코드:

1. `build_c_deferred.py`: 원래 C사본에서 모멘트 재질/후단 팔레트4후보, fine/proxy 격리, 이미지 명암면 생성. Blender MCP의 execute_blender_code에서 로드했다.
2. `prepare_c_bitmap_fields.py`: 두 실제 PNG alpha를867개의 고정3D접선 프레임에 투영한 가산대조.
3. `prepare_c_latched_planes.py`: PNG커버리지에 따른 순서 덧칠 법선/차폐 필드. 새 C의 핵심 입력.
4. `refine_c_painted.py`: R4의proxy가중/밝은면/암부 보정.
5. `validate_c_deferred.py`: raw float EXR alpha 비교와 실제 레이어 격리 감사.
6. `capture_c_motion.py`, `visuals_c_painted.py`: 실제 오프라인 카메라 렌더와 비교 보드/GIF.
7. `finalize_c_painted.py`: dry필수그리드만 패킹, 한씬/한구름 구성만 보존, 상대VDB경로, 내장helper/preview와 읽기 쉬운노드 배치.

수치 생성기는 workspace `.utmp/cloud-trial/Scripts/python.exe`의 numpy/scipy 환경을 사용했다. VDB 쓰기와 native scene/material/render는 Blender의 bpy/openvdb를 Blender MCP로 실행했다. ROOT/PRIOR와 코드 로딩 경로는 이 컴퓨터의 절대 경로다. 다른 환경에서는 수정해야 한다. `07_Data`의 원본 시행npz/VDB가 있으므로 다시 계산하지 않고 검토할 수도 있다.

참고 입력은 `D:/AI/Codex/CloudMethodTournament_2026-11-07`의 원래 C와 기록이다. 원본 파일을 덮어쓰지 않았다. 최종 .blend+두 필수VDB는 상대경로로 묶여 있어서 두 폴더를 함께 옮길 수 있다.
''')
    write('07_Data/README_KO.md','최종 필수 파일은 C_FineOpacity.vdb와 C_PaintLighting.vdb 두 개다. Brush_DryGouache.png는 실제 채택한 필드의 원본 입력, Brush_SoftScumble.png는 비교 입력이며 원본을 보존했다. 그 밖의 npz/VDB/EXR은 시행·검증 기록이다. 최종 렌더는 PNG 대신 PNG에서 구운3D필드를 읽는다.\n')
    summaries=['# Gemini 구독 시각 평가\n\n원시/검증 응답은03_Evaluation에 보존했다. 모델의 인과/완전성 표현은 REPORT_KO.md의 실제 검증 범위로 제한한다.\n']
    for directory in sorted((ROOT/'03_Evaluation/runs').iterdir()):
        path=directory/'review.accepted.json'
        if path.exists():
            value=json.loads(path.read_text(encoding='utf-8'))
            summaries.append('\n## '+directory.name+'\n\n'+value['summary'].replace('\\n','\n')+'\n')
    write('Gemini_Reviews_KO.md','\n'.join(summaries))
    scripts=['prepare_c_deferred.py','build_c_deferred.py','prepare_c_bitmap_fields.py','prepare_c_latched_planes.py',
             'refine_c_painted.py','capture_c_motion.py','validate_c_deferred.py','visuals_c_painted.py',
             'prepare_c_planes_review.py','prepare_c_final_review.py','finalize_c_painted.py',
             'refinement_light_presets.py','package_c_painted.py']
    for name in scripts:shutil.copy2(Path(__file__).parent/name,ROOT/'05_Source'/name)
    source=Path('D:/Dev/ClouDream/Docs/GeminiVisualReview/GeneratedBrushes_2026-11-07/prompts.json')
    prompts=json.loads(source.read_text(encoding='utf-8'))
    prompts['saved_outputs']=[]
    for name in ['Brush_DryGouache.png','Brush_SoftScumble.png']:
        path=ROOT/'07_Data'/name
        prompts['saved_outputs'].append({'path':str(path),'workspace_path':str(source.parent/name),
                                        'sha256':hashlib.sha256(path.read_bytes()).hexdigest()})
    write('05_Source/imagegen_prompts.json',json.dumps(prompts,ensure_ascii=False,indent=2))
    native=json.loads((ROOT/'04_Validation/native_reopen.json').read_text())
    selection={'method':'C_PaintedPlanes','revision':'R4','basis_run':FINAL_RUN,'improved_over_original_C':True,
               'quality_target_complete':False,'new_Unity_baseline':False,'original_C_overwritten':False,
               'native_files':['06_Final/C_PaintedVolume.blend','07_Data/C_FineOpacity.vdb','07_Data/C_PaintLighting.vdb'],
               'requires_compositor':True,'native_scene_count':native['scenes'],'rendered_meshes':native['rendered_meshes']}
    write('04_Validation/selection.json',json.dumps(selection,indent=2))
    files=[ROOT/name for name in selection['native_files']]
    files += [ROOT/'06_Final/Reopened_Front.png',ROOT/'08_Record/C_Selected_Before_After.jpg']
    manifest=[]
    for path in files:
        with path.open('rb') as stream:digest=hashlib.file_digest(stream,'sha256').hexdigest()
        manifest.append({'path':str(path.relative_to(ROOT)),'bytes':path.stat().st_size,'sha256':digest})
    write('04_Validation/delivery_manifest.json',json.dumps(manifest,indent=2))
    print('IMPROVED_C_PACKAGE_COMPLETE',len(summaries)-1)


if __name__=='__main__':
    package()
