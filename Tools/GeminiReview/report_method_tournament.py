"""Publish the GPT selection, genuine failed trials, and independently checked native-delivery evidence."""

from pathlib import Path
import json
import hashlib
import shutil
import package_method_tournament as package

ROOT = package.ROOT
FINAL_REVIEW = '20261107-004848-980189-visual-review'


def write(name, content):
    """Write human-readable Korean evidence beside the native asset."""
    (ROOT/name).write_text(content, encoding='utf-8')


def report():
    """Record a relative winner without recasting insufficient quality as completion of the style goal."""
    write('REPORT_KO.md', '''# 다섯 구름 재현 방식 실제 비교 — 2026-11-07

**선별 결과: C 순수 볼륨의 유효 R1 버전 한 개. 목표 화풍을 완성했다는 뜻이 아니라, 실제 만든 다섯 방식 중 상대적으로 가장 가까운 결과다.**

최종 에셋은 [Cloud_Selected.blend](06_Final/Cloud_Selected.blend)다. `08_Data/MT_OpticalFields.vdb`와 상대 위치를 유지한다. 다른 방식의 장면이나 오브젝트는 최종 파일에 없다. 기존 P10/P11 및 Unity 프로젝트는 변경하지 않았다. 사용자에게 정식 채택을 강요하거나 Unity 이식 기준으로 승격하지 않았다.

![실제 다섯 방식 비교](07_Trials_Record/Comparison_SelectedVariants.jpg)

## 실제 만든 방식과 선별 이유

| 최종 상대 순위 | 실제 구현 | 장점 | 제외 또는 잔여 한계 |
|---|---|---|---|
| 1 — C / 유효 R1 | 진짜 단일 OpenVDB 밀도 + 독립 3D 아트 법선/명암 필드 + 태양 경로 차폐 캐시 | 큰 크림색 수광부와 청보라 그림자 군집, 솜털 외곽의 균형이 가장 좋음 | 근접에서 구슬 같은 점묘와 흐림. 레퍼런스의 짧고 넓은 붓조각 미달 |
| 2 — B / R3 | 2,600개의 낮은 곡면 붓조각, 가이드에 투영한 실제 메시, 공유 패치 법선 | 원거리에서 넓고 불연속적인 붓면 분할이 가장 직접적 | 근접 교차선·종이 면·외곽 가시/수풀 인상. 최종 파일에서 제외 |
| 3 — E / R3 | A의 연속 메시 + 6px 비등방성 Kuwahara 컴포지터 | 표면 계단을 정돈함 | 단단한 메시 실루엣과 동심원 등고선 얼룩을 해결하지 못함 |
| 4 — A / R3 | 연속 메시, 실제 Eevee 조명/그림자를 ShaderToRGB로 읽어 팔레트 매핑, 외곽 알파 침식 | 기하 교차 없이 명암을 크게 묶고 광원 반응을 분리 | 솜털이 아닌 매끈한 외곽, 아메바 같은 띠와 회색 균열 |
| 5 — D / R3 | 인셋 페인트 메시 + 동일 볼륨 외피 | 내부 붓면과 외곽 부드러움의 결합 시도 | 메시 비침·돌출과 이중 경계. 볼륨 블러도 남음 |

모든 방식은 계획이나 설명에 그치지 않고 Blender MCP로 실제 생성하고 정면·근접·외곽·측면을 렌더했다. 유효한 핵심 비교는 **R3 5방식 × 4시점 = 20장**이다. C의 유효 R1 및 필터 보정본을 추가 대조했다. 비교 보드의 C 열은 R1, 나머지 열은 R3라고 각각 표시했다. 같은 가이드와 카메라·광원·노출을 사용했으며, 재현 방식에 따른 조명 계산/커버리지/후처리 차이를 동일 비용이나 동일 물리 모델이라고 주장하지 않는다.

## 보정을 강제로 채택하지 않은 이유

C R2/R3에서는 기존 .085m 방사형 미세 커널을 제거하고 넓은 비등방성 연속 밀도, 더 넓은 법선 군집, 좁은 톤 전이를 시험했다. 실제 렌더는 좁쌀을 없애는 대신 매끈한 플라스틱·밀랍·에어브러시처럼 퇴행했다. 3px Kuwahara까지 더한 보정도 개선되지 않았다. Gemini와 GPT 모두 이를 기각했으며 **C 내부 순위는 R1 > R3 > R2**다. 최신 버전이라는 이유로 보정본을 선택하지 않았다.

## 선별된 파이프라인

1. 공통 가이드는 기존 독립 제작 메시 `CB_OriginalHBackup`이다. 원본 Cloud Paint 소스가 아니다.
2. P10의 실제 .0165m 밀도를 유지하여 광학적으로 외곽을 풀어낸다. 가시 메시 코어·플레인·헤어·이중 외피는 없다.
3. .0495m 3D 필드에 2,600개의 겹치는 비등방성 이웃으로 아트 법선과 작은 명암 변조를 구성한다. 큰 방향과 국소 방향은 .60/.40으로 혼합한다. 최근접 보로노이 색 경계나 2D 고정 텍스처가 아니다.
4. 세 태양 방향으로 실제 밀도를 적분한 차폐 캐시를 만들고 `exp(-.14*tau)`로 아트 조정한다. N·L, 스카이 항, 차폐를 팔레트에 매핑한다. 물리 다중 산란과 동일하지 않다.
5. Eevee의 실제 볼륨 적분으로 밀도·소광·색을 합성한다. 선별본에는 화면 Kuwahara 필터를 적용하지 않았다.

캐시는 **62,397,185 bytes**, 활성 밀도 복셀 **50,992,923개**다. `density`, `mt_normal`, `mt_brush`, `mt_visibility` 네 그리드가 있다. 파일 용량 감소를 게임 GPU 성능 향상으로 해석하지 않는다. 최종 .blend 용량과 해시는 `04_Validation/delivery_manifest.json`에 기록했다.

## 검증과 평가의 신뢰 범위

- Gemini는 **구독 계정 `gemini-4-argon-high`**로만 시각 평가했다. API 키와 다른 모델로 대체하지 않았다. CLI/런타임 모델 고정, 이미지 읽기 완료, 평가 패킷 해시를 검증했다.
- GPT가 구현·MCP·수정·선별을 수행했다. Gemini의 제안은 자동 실행하지 않았다. 세부 채택/기각은 `implementation_decisions.md`에 있다.
- 초기 E는 다른 씬을 참조했고, A/B/D/E의 복사 메시가 기존 재질 슬롯을 상속한 오류도 있었다. 해당 과거 순위를 제외하고 수정 후 다섯 방식을 모두 다시 렌더했다. 오류 기록을 숨기지 않았다. `03_Evaluation/VALIDITY_KO.md`와 `04_Validation/actual_bindings_audit.json`을 따른다.
- 최종 파일을 실제 다시 열어 **씬1개 / 볼륨1개 / 카메라1개 / 광원2개 / 가시 메시0개**, 상대 VDB 경로 정상 접근을 확인했다.
- 다시 연 파일의 정면 렌더는 Gemini가 선별한 유효 C R1 이미지와 **픽셀 완전 일치, 평균·최대 차이0**다.
- 세 태양 방향의 정면/근접과 8개 분리 회전 표본을 추가 기록했다. GIF는 8방향 슬라이드 표본이다. 연속 애니메이션·TAA·무미끄러짐 검증이 아니다.
- 추가8장 Gemini 검토도 모델/읽기/해시 검증을 통과했다(`20261107-010313-671386-visual-review`). 측면과8방향 표본에서 종이 단면·평면 교차·거친 격자·분리 볼륨 파편이 관찰되지 않아 단일 기준본 보존에 동의했지만, 최종 판정은 **needs_revision**이다. 측후면의 비슷한 구형 로브 반복과 Sun2 상단 하이라이트 평탄화도 남았다.
- 기존 P10/P11 원본 해시가 전후 동일하다. 이 작업은 독립 Blender 시제품이며 Unity 생성·날씨·분포 코드를 바꾸지 않았다. 상층 분포/날씨 재전환/Unity GPU 검사는 이 변경의 대상이 아니므로 실행하지 않았다.

## 아직 정확하게 재현하지 못한 점

**레퍼런스의 넓고 짧은 붓조각 명암과, 내부는 2D 회화처럼 묶이면서 외곽만 솜털로 풀리는 균형을 아직 달성하지 못했다.** C는 가까이서 작은 원형 점묘와 부드러운 그라데이션이 드러난다. B는 면 분할을 얻었지만 외곽과 교차에서 실패했다. 단순 톤 양자화는 A/E처럼 등고선 얼룩을 만들며, 미세 밀도 제거는 C 보정처럼 점토화한다는 차이를 실제 결과로 확인했다.

Cloud Paint의 실제 노드/셰이더 원본이 없어, 선택선 밖 빈 공간이 플레인·곡면 패치·알파 헐·볼륨 중 무엇인지 확정할 수 없다. 원본과 같은 기술을 복원했다는 주장이 아니라 디자인 원리를 분리 시험한 독립 구현이다. 라이팅도 임의 광원 회전의 완전 동적 차폐가 아니라 **세 방향 베이크**다. 형상 변경·다른 태양 방향은 재베이크해야 한다. Unity 이식, 대규모 운해, 관통, 압축/LOD와 게임 GPU 비용은 이번 선별로 검증되지 않았다.

## 만들어 둔 자료

- `06_Final/Cloud_Selected.blend`: 선별한 단일 에셋. 내장 `README_KO`, 세 조명 프리셋용 `Set_Sun_Preset.py` 포함.
- `08_Data/MT_OpticalFields.vdb`: 최종 파일이 실제 사용하는 유일한 VDB. 나머지 이 폴더 데이터는 시행 기록이다.
- `06_Final/Selected_Review_Board.jpg`, `Reopened_Front.png`: 레퍼런스 원리/근접 차이와 재개방 결과.
- `06_Final/Orbit_8_Samples.gif`, `Orbit_Contact_Sheet.jpg`: 8방향 표본.
- `07_Trials_Record/Comparison_SelectedVariants.jpg`, `Comparison_R3.jpg`: 전체 방법 비교와 오류 수정 후 동일 라운드 비교.
- `02_Renders`: 모든 시도·보정·조명·카메라 PNG와 실제 설정 JSON. 오류가 있던 라운드는 유효 최종 비교로 취급하지 않는다.
- `03_Evaluation`: 공통 목표와 원본 이미지를 포함한 평가 패킷, 모델/구독 확인, 원시 응답, 검증된 Gemini 평가.
- `04_Validation`: 실제 연결 검사, 원본 보존, VDB 계약, 재개방/픽셀 비교, 주요 산출물 해시.
- `05_Source`, `REPLAY_KO.md`, `implementation_decisions.md`, `Gemini_Reviews_KO.md`: GPT 코드와 재현·채택·기각 기록. 다른 후보의 실행 가능한 .blend는 최종 납품 폴더에 남기지 않았다.
''')
    write('implementation_decisions.md', '''# GPT 채택·기각 기록

근거: 구독 Argon High의 사전 분석, 실제 R3 29장 비교, 실제 슬롯/폴리곤/컴포지터 검사. 이전 모델 평가를 구현 사실보다 우선하지 않았다.

| 제안/관측 | GPT 판단 | 실제 처리 및 증거 |
|---|---|---|
| 큰 2D 값 그룹과 짧고 넓은 붓 경계를 분리해 비교 | 채택 | 다섯 서로 다른 표현을 생성. 공통 가이드/4시점/광원/노출로 R3 20장 캡처 |
| 메시 표면장/곡면 패치/볼륨/혼합/화면 필터를 모두 실제 시험 | 채택 | `build_method_tournament.py`, `prepare_tournament_fields.py`, `02_Renders/R3` |
| E의 중복 뷰 | 오류 수정 | Render Layers.scene을 자기 씬으로 고정. 잘못된 최초 순위 제외 |
| 복사 헐에 새 재질 append만 하면 적용된다는 초기 구현 | 기각·수정 | 실제 polygon material_index=1 확인. 모든 슬롯 clear, 새 재질0, 모든 면 index0. 전후 순위 폐기하고 R3 재평가 |
| C 미세 구슬 제거/광역 법선/톤 전이 압축 | 실제 시험 후 기각 | .0165m 새 밀도와 .033m 적분원/.0495m 캐시를 재생성. R2/R3 점토·블러 퇴행. `refine_method_tournament.py`, C 대조 PNG |
| E의 Kuwahara를 C에 결합 | 실제 시험 후 기각 | C R2_raw와 C R2의 실제 3px 필터 대조. 넓은 붓조각을 만들지 못하고 경계가 더 흐려짐 |
| B의 불연속 붓면 | 최종 미채택, 원리 기록 | 원거리 장점은 인정. 근접 종이 교차/외곽 가시가 사용자의 수풀 회피 목표와 충돌 |
| D의 메시+볼륨 이중층 | 기각 | 내부 메시 비침/돌출/이중 경계가 추가됨 |
| C-control-R1 상대 최선 | 채택(이번 단일 시제품 선별) | 원본과 정확히 같은 density와 유효 아트 필드를 복원. PNG 픽셀 일치 후 한 씬만 저장 |
| 순위1위이므로 목표 완성/Unity 준비 | 기각 | 근접 붓조각, 2D 읽힘, 자유 조명, 시간 안정성 및 게임 GPU 비용 미검증을 명시 |

실제 최종 파일에는 C 하나만 남겼다. 다른 실험의 private 작업 체크포인트는 workspace `.utmp`에 있으며 납품용 에셋이 아니다. 비교 코드/자료는 기록으로 보존했다.
''')
    write('REPLAY_KO.md', '''# 열기와 재현

## 선별본 보기

`06_Final/Cloud_Selected.blend`를 Blender5.2에서 연다. `../08_Data/MT_OpticalFields.vdb`를 같은 상대 위치에 둔다. 카메라 뷰 렌더가 선별된 정면이다. 한 개 진짜 볼륨이며 편집용 메시를 화면에 숨겨 놓은 구성이 아니다.

내장 Text `Set_Sun_Preset.py`를 실행하면 프리셋0으로 동기화한다. Python 콘솔에서 `exec(bpy.data.texts['Set_Sun_Preset.py'].as_string()); apply_sun_preset(1)` 또는 `2`를 사용한다. 광원 오브젝트만 임의 회전하면 캐시 차폐가 일치하지 않는다. 내부 세 프리셋은 실제 검증했다. 형태·기타 조명 방향은 다시 굽는다.

## 전체 시행 기록 재현

`05_Source`는 GPT가 만든 코드 스냅샷이다. Blender 전용 스크립트는 Blender MCP의 execute_blender_code에서 실행했다. 임의 시스템 Python에는 bpy/openvdb가 없다. 필드 생성기는 workspace `.utmp/cloud-trial/Scripts/python.exe`의 numpy/scipy/moderngl 환경을 사용했다. 원본 Cloud Paint 소스 복원본이 아니다.

1. 원본 P10 `D:/AI/Codex/CloudCottonBoundary_2026-11-05/01_Blender/CottonCloud_Final.blend`의 사본을 연다. 기존 원본은 저장하지 않는다. 공통 가이드 데이터는 `08_Data/guide.npz`에도 있다.
2. `build_method_tournament.py`를 로드하고 `build()`를 호출하면 다섯 독립 씬을 만든다. 재질 슬롯 clear/index0 및 컴포지터 자기 씬 지정이 수정된 버전이다. 과거 잘못된 R1 메시 렌더를 의도적으로 재생성하지 않는다.
3. 기본 필드와 R2 필드는 `prepare_tournament_fields.py`의 `make_fields()` / `make_fields('R2')`가 생성한다. 보존된 npz가 있으므로 다시 계산할 필요는 없다. `solar()` / `solar('R2')`는 대응 밀도에서 세 방향 차폐를 적분한다.
4. `refine_method_tournament.py`에 넓은 새 밀도 생성, .033m 축소 수출, 새 차폐/법선 결합, 팔레트·법선 보정 함수가 있다. 시험 결과가 나빠 최종에는 적용하지 않았다. R3 설정/실제 바인딩은 `04_Validation`을 따른다.
5. 최종 선별 C는 `finalize_method_tournament.py`의 `restore_volume_r1()`로 원래 유효 팔레트/밀도를 정확히 복원한 뒤 `save_selected('C_TrueVolume','R1_valid_volume_control')`로 저장했다. 최종 저장은 수동 상대 경로를 유지하려고 `relative_remap=False`를 지정한다.

스크립트의 ROOT와 workspace 경로는 이 컴퓨터의 절대 경로다. 다른 컴퓨터에서는 수정해야 한다. 선별된 .blend+VDB 자체는 상대 경로여서 이 두 폴더를 함께 옮길 수 있다. 재생성 환경 자동 설치나 Unity 이식 도구는 이번 산출물의 범위가 아니다.
''')
    runs = ROOT/'03_Evaluation/runs'
    summaries = ['# Gemini 구독 시각 평가 기록\n\n모든 실행은 gemini-4-argon-high / high / 구독 Argon 한도 확인, API 자격정보 제거, 추가 AI 크레딧 OFF였다. GPT가 구현했다.\n']
    for directory in sorted(runs.iterdir()):
        accepted = directory/'review.accepted.json'
        if accepted.exists():
            value = json.loads(accepted.read_text(encoding='utf-8'))
            status = '보조 또는 제외 범위는 VALIDITY_KO.md 참조'
            if directory.name==FINAL_REVIEW:
                status = '유효 최종 방법 비교'
            if directory.name=='20261107-010313-671386-visual-review':
                status = '유효 선별본 재개방·추가시점/조명 확인'
            if directory.name in ['20261107-003050-629909-visual-review','20261107-003506-225901-visual-review']:
                status = '초기 구현 연결 오류로 최종 순위 근거에서 제외'
            summaries.append('\n## '+directory.name+' / '+status+'\n\n'+value['summary']+'\n')
    write('Gemini_Reviews_KO.md','\n'.join(summaries))
    write('08_Data/README_KO.md', '최종 런타임 의존 파일은 MT_OpticalFields.vdb 하나다. 나머지 npz/json 및 MT_OpticalFields_R2.vdb는 기각한 보정을 다시 검토하기 위한 시행 데이터 기록이다. 최종 .blend는 이들을 참조하지 않는다.\n')
    package.preserve_sources()
    for name in ['report_method_tournament.py','prepare_tournament_selected.py']:
        shutil.copy2(Path(__file__).parent/name, ROOT/'05_Source'/name)
    package.verify_inputs()
    selected = {'selected_method':'C_TrueVolume','selected_revision':'R1_valid_volume_control',
                'ranking':['C_R1','B_R3','E_R3','A_R3','D_R3'],'quality_goal_complete':False,
                'native_one_method':True,'basis_run':FINAL_REVIEW,'rejected_C_variants':['R3','R2'],
                'reason':'Best combined airy boundary and large light groups; close-up flat brush facets remain insufficient.'}
    write('04_Validation/selection.json',json.dumps(selected,ensure_ascii=False,indent=2))
    paths = [ROOT/'06_Final/Cloud_Selected.blend',ROOT/'08_Data/MT_OpticalFields.vdb',
             ROOT/'06_Final/Reopened_Front.png',ROOT/'07_Trials_Record/Comparison_SelectedVariants.jpg']
    manifest = []
    for path in paths:
        with path.open('rb') as stream:
            digest = hashlib.file_digest(stream,'sha256').hexdigest()
        manifest.append({'path':str(path.relative_to(ROOT)),'bytes':path.stat().st_size,'sha256':digest})
    write('04_Validation/delivery_manifest.json',json.dumps(manifest,indent=2))
    print('REPORTS_AND_SELECTION_WRITTEN', len(summaries)-1)


if __name__=='__main__':
    report()
