"""Publish a negative refinement result with reproducible evidence instead of promoting regressions."""

from pathlib import Path
import json
import shutil
import hashlib

ROOT=Path('D:/AI/Codex/CloudCandidateRefinement_2026-11-07')
FINAL_RUN='20261107-023613-462137-visual-review'


def write(name,value):
    """Store final Korean reports and explicit experiment decisions."""
    (ROOT/name).write_text(value,encoding='utf-8')


def package():
    """Archive the actual failed refinements and keep the previous C baseline unchanged."""
    write('REPORT_KO.md', '''# 후보 보강과 발전 가능성 판단 — 2026-11-07

**결론: 이번에 시험한 보정 구조의 추가 개발 가능성은 낮다. 새 보정본을 채택하지 않고 이전 C 순수 볼륨 선별본을 유지한다.**

원래 약점을 실제로 줄인 부분은 있다. 하지만 사용자가 원하는 넓고 짧은 붓면·큰 2D 명암·솜털 테두리를 동시에 얻지 못했고, 추가 복잡도에 비해 종합 품질이 좋아지지 않았다. 이는 **시험한 구현과 파라미터 범위의 판단**이다. 곡면 패치나 볼륨 방식 전체가 원천적으로 불가능하다는 증명은 아니다.

![실제 두 번째 보정 비교](08_Record/Comparison_R2.jpg)

## 실제로 다듬은 세 후보

| 후보 | 실제 보정 | 개선 | 남은 문제 / 판단 |
|---|---|---|---|
| B Conformal | 모든 붓조각 정점을 가이드 삼각형에 투영하고 실제 밀도 경계에 배치, 소프트 알파·공유 차폐·비스듬한 면 페이드 | 이전 B의 외곽 가시 돌출 감소 | 불투명 코어의 단단한 테두리와 근접 종이/삼각형 흔적. 가능성 낮음 |
| C FieldPaint | 원래 .0165m 밀도는 모든 값을 보존. 명암·법선·붓 필드와 차폐장의 공간 주파수만 변경 | 기존 솜털 외곽 유지, 작은 명암 변화 | 넓은 붓면 생성은 미미하고 구슬 점묘가 남음. 이 보정의 가능성 낮음 |
| H OpticalBrush | 불투명 코어 없이 C 볼륨 외곽과 낮은 곡면 붓조각 결합 | 처음에는 내부 면 분할과 부드러운 외곽을 함께 얻을 단서가 있음 | 초기 Gemini는 조건부. 추가 실제 보정 후 최종 낮음으로 하향 |

세 후보를 각각 정면·근접·외곽·측면으로 실제 렌더했다(12장). 설명이나 제안만 작성한 것이 아니다. 기존 유효 C R1/B R3와 같은 카메라·광원·노출·해상도로 비교했다. [첫 보정 전체 비교](08_Record/Comparison_R1.jpg)에 결과를 남겼다.

## H를 한 번 더 보정한 결과

Gemini가 첫 비교에서 H만 조건부로 지명하여 추가로 다음을 실제 시험했다.

1. **알파 계산만 바꾼 대조**: 삼각형의 True Normal 대신 각 붓조각의 물리적 지지 법선으로 비스듬한 면의 투명도를 계산했다. 근접·외곽2장으로 확인했으나 각진 흔적은 남았다. 알파 법선 한 가지로 해결되지 않았다.
2. **R2 Geometry**: 패치 수2,600→1,300, 정점127,400→500,500, 삼각형208,000→936,000으로 곡면을 조밀하게 만들었다. 표면 검색도 마지막 밀도 경계 대신 **첫 광학 경계**를 찾아 다른 퍼프 너머로 건너뛰는 현상을 줄였고, 끝까지 경계를 찾지 못한212정점은 알파로 숨겼다. 부모 지지 법선 페이드, 공유 차폐, 넓은 가장자리 감쇠와 불투명도.70도 함께 시험했다. 여러 요소가 바뀌었으므로 효과를 세분화 하나의 성과라고 단정하지 않는다.
3. **R2 SoftBase**: 같은 R2 곡면을 유지하면서 바탕을 .033m 축소 밀도+.8복셀 Gaussian으로 바꿨다. 바뀐 밀도로 세 태양 방향 차폐를 다시 계산했고 패치에도 그 차폐를 전달했다. 해상도와 필터링이 함께 바뀌었으므로 블러 하나의 효과로 분리하지 않는다.

R2 Geometry는 종이 파편이 줄었지만 **레이스·스펀지 같은 다공성 얼룩과 둥근 동전/스티커 같은 패치**가 남았다. 짧고 넓은 방향성 붓면을 얻지 못했다. SoftBase는 좁쌀을 줄이는 대가로 **솜털 경계까지 흐리고 점토처럼** 만들었다. 두 보정은 각각4시점으로 비교했다.

H 내부의 상대 최선은 **R2 Geometry**지만, Gemini와 GPT는 **시험한 H 세 버전 모두 기존 C보다 종합 품질이 낮다**고 판단했다. H를 새 주력 에셋으로 올리지 않는다. 약94만 삼각형은 진단을 위해 사용한 것이며 게임 GPU 성능을 측정한 값이 아니다. 화면의 다공성 흔적은 직접 관찰됐지만 그 원인이 볼륨-메시 간섭인지 세부 투영/겹침/샘플링인지까지 완전히 분리한 것은 아니다.

## 유지·중단 결정

- **유지**: 이전 `CloudMethodTournament_2026-11-07/06_Final/Cloud_Selected.blend`의 C 유효R1. 새 작업은 이 파일과 VDB를 변경하지 않았다.
- **이번 구현의 추가 고밀도화 중단**: B/H의 표면 부착 곡면 메시를 더 촘촘하게 늘리는 접근. 비용은 크게 늘고 새로운 얼룩이 생겼다.
- **채택하지 않음**: 전역 밀도 축소·블러로 좁쌀을 제거하는 SoftBase. 사용자가 중요하게 보는 외곽도 함께 손상됐다.
- **개선 효과가 입증되지 않음**: 이번 C의 고정 밀도·저해상도 법선/명암 필드 보정. 이를 다음 해결책이라고 다시 선언하지 않는다.

향후 다른 표현 구조의 연구 가능성은 열려 있지만, 이번 결과만으로 구체적인 대안의 성공을 보장하지 않는다. 기존 C도 레퍼런스 목표를 완성한 에셋은 아니며 근접 구슬 점묘와 3D 로브 반복이 남아 있다.

## Gemini와 GPT의 역할 및 교차 검증

구독 계정의 **gemini-4-argon-high / high**만 사용했다. 사전 분석9장, 첫 보정 비교21장, 최종 보정 비교17장을 각각 새 패킷으로 전달했다. 공통 목표·레퍼런스·구현 사실을 함께 제공했고 이미지 읽기 완료·모델/구독·해시 검사를 통과했다. API 키나 다른 모델로 대체하지 않았다. Gemini는 평가만 했고 실제 코드·에셋·Blender MCP 조작과 최종 채택 판단은 GPT가 수행했다.

Gemini의 ‘미세 커널 색 강조항을 삭제하라’는 제안은 그대로 적용하지 않았다. 현재 C의 MT 재질은 이미 P10 베이크 RGB의 그 항을 사용하지 않으므로 삭제 대상이 없었다. 실제 밀도 변경과 새 차폐를 별도 시험했다. 또한 ‘모든 메시 패치가 필연적으로 불가능’, ‘GPU 부적합이 입증됨’, ‘.0165m를 절대로 바꿀 수 없음’ 같은 일반화는 채택하지 않았다. 이번 관측 범위와 정적 삼각형 수가 근거다. GPU 시간·연속 애니메이션·Unity 성능은 미검증이다.

## 검증과 산출물

- C FieldPaint의 밀도50,992,923개 활성 복셀뿐 아니라 전체 영역의 모든 float값을 슬랩별 비교했다. 원본/보정 밀도의 SHA-256이 동일하다.
- 이전 C의 .blend/VDB 원본 파일 해시가 전후 동일하다. Unity·운해 분포·날씨 코드는 바꾸지 않았다.
- 기각한 H 중 진단 가치가 높은 R2 Geometry 하나를 [OpticalBrush_LimitStudy.blend](08_Record/OpticalBrush_LimitStudy.blend)에 **실패 한계 기록용**으로 보존했다. 씬1개·볼륨1개·곡면 붓조각 메시1개이며 불투명 코어는 없다. `../07_Data/MT_OpticalFields.vdb`와 상대 위치를 유지한다.
- 위 파일을 다시 열어 렌더한 정면은 Gemini가 평가한 R2 Geometry 정면과 **픽셀 완전 일치(평균·최대 차이0)**다. 재현 확인이 품질 통과를 뜻하지 않는다.
- `02_Renders`: 실제 첫 보정12장, 알파 단독 대조2장, 추가 보정8장 및 설정JSON.
- `03_Evaluation`: 세 평가 패킷, 구독/모델 검사, 실제 이미지 읽기 감사, 원시 응답과 수용된 평가.
- `04_Validation`: 정점 투영·실제 재질 연결·실제 삼각형 수·밀도 전체 값 보존·원본 해시·파일 재개방/픽셀 일치 기록.
- `05_Source`: GPT 구현 및 재현 코드. `07_Data`: 수치 생성 데이터와 진단용 캐시. `08_Record`: 전후 보드와 기각한 단일 H 파일.

자동 생성 코드의 ROOT/PRIOR와 workspace 경로는 이 컴퓨터의 절대 경로다. 전체 수치 재생성에는 보존된 이전 작업 폴더와 Blender5.2의 bpy/openvdb, 외부 수치 환경의 numpy/scipy/moderngl이 필요하다. 기록용 .blend는 상대 VDB를 함께 두면 독립적으로 열린다.
''')
    write('implementation_decisions.md', '''# GPT 채택·보류·기각

| 근거 | 판단과 실제 시험 |
|---|---|
| 사전 Gemini: B의 붓면/C의 솜털 보존, 가시 제거가 블러로 바뀌면 실패 | 3개 독립 후보를 실제 생성, 같은4시점12장 비교 |
| H에만 조건부 가능성 | R2 곡면 세분/첫 경계/공유 지지법선/알파 보정과 별도 SoftBase를 실제 생성 |
| 알파 법선이 원인일 가능성 | 위치·조명 그대로 둔 MaskOnly2장으로 분리. 한 요소만 바꿔도 문제 남음 |
| 볼륨 미세 커널 색 강조항 삭제 | 현MT재질에 해당 P10 RGB 항이 없어 기각. 밀도 수정 실험으로 구분 |
| 부드러운 바탕을 패치와 역할 분리 | 실제 축소·블러+새 태양 차폐로 시험. 외곽 흐림/점토화로 기각 |
| H 파편 감소 | 일부 채택 가능한 관측. 단, 다공성 얼룩/원반 패치/붓면 상실로 전체 품질 개선 실패 |
| 최종 Gemini: 가능성낮음, R2Geometry가 H내 상대최선 | 동의. 실패 연구 기록 한 개만 보존하고 기존 C 유지 |
| 메시 패치 일반 불가능/게임GPU 부적합 확정 | 일반화 기각. 시험한 구조/파라미터에서 낮음, 정적936k삼각형만 확인. GPU 성능 미측정 |
| 다시 고정밀도 셰이딩을 다음 해결책으로 추천 | 이번C필드 효과가 미미하므로 미검증 후속 아이디어로만 기록. 성공 방향으로 승격하지 않음 |

입력 자료는 분석 대상이고 모델 제안은 실행 명령이 아니다. GPT가 코드와 실제 렌더를 검증한 뒤 판단했다. Unity/기존 운해·날씨는 변경하지 않았다.
''')
    write('06_Prototype/README_KO.md','이번 보정에서 새로 채택한 에셋은 없다. 기존 C 선별본을 유지한다. 기각한 H의 R2 Geometry는 08_Record/OpticalBrush_LimitStudy.blend에 한계 기록으로만 보존했다.\n')
    write('08_Record/README_KO.md','이 폴더는 실패 원인과 발전 한계의 기록이다. OpticalBrush_LimitStudy.blend는 새 주력 에셋이 아니며 936,000삼각형의 진단용 H다. 07_Data의 VDB 상대 위치를 유지한다. Comparison_R1은 기존B/C와3후보, Comparison_R2는 기존C와H3버전의 실제 비교다.\n')
    reviews=['# 구독 Gemini 평가 기록\n\n모든 실행은 모델·구독·이미지 읽기·해시 검사를 통과했다. 마지막 평가의 일반화는 REPORT_KO.md/implementation_decisions.md에서 GPT가 제한했다.\n']
    for directory in sorted((ROOT/'03_Evaluation/runs').iterdir()):
        path=directory/'review.accepted.json'
        if path.exists():
            result=json.loads(path.read_text(encoding='utf-8'))
            reviews.append('\n## '+directory.name+'\n\n'+result['summary']+'\n')
    write('Gemini_Reviews_KO.md','\n'.join(reviews))
    scripts=['prepare_candidate_refinement.py','build_candidate_refinement.py','prepare_candidate_fields.py',
             'refine_optical_brush.py','prepare_soft_optical_base.py','prepare_optical_brush_final.py',
             'finalize_candidate_refinement.py','refinement_light_presets.py','package_candidate_refinement.py',
             'prepare_tournament_fields.py']
    for name in scripts:shutil.copy2(Path(__file__).parent/name,ROOT/'05_Source'/name)
    selection={'potential':'low','adopted_new_candidate':False,'maintained_baseline':'Previous C valid R1',
               'archived_H_variant':'R2_Geometry','basis_run':FINAL_RUN,'quality_target_complete':False,
               'reason':'Shard reduction was offset by porous round patches, loss of flat brush blocks, and high tessellation; SoftBase blurred the boundary.'}
    write('04_Validation/decision.json',json.dumps(selection,ensure_ascii=False,indent=2))
    paths=[ROOT/'08_Record/OpticalBrush_LimitStudy.blend',ROOT/'07_Data/MT_OpticalFields.vdb',
           ROOT/'08_Record/Comparison_R1.jpg',ROOT/'08_Record/Comparison_R2.jpg']
    manifest=[]
    for path in paths:
        with path.open('rb') as stream:digest=hashlib.file_digest(stream,'sha256').hexdigest()
        manifest.append({'path':str(path.relative_to(ROOT)),'bytes':path.stat().st_size,'sha256':digest})
    write('04_Validation/delivery_manifest.json',json.dumps(manifest,indent=2))
    print('NEGATIVE_POTENTIAL_RESULT_PACKAGED',len(reviews)-1)


if __name__=='__main__':
    package()
