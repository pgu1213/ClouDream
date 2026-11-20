"""Package the real trial, cross-check decisions, visual reviews, and measured limitations."""

import json
import hashlib
from pathlib import Path
import shutil
from datetime import datetime
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT=Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
SOURCE=Path('D:/AI/Codex/CloudCottonBoundary_2026-11-05')
HERE=Path(__file__).resolve().parent


def digest(path):
    """Hash large cache files incrementally without changing or copying them."""
    hasher=hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda:stream.read(1024*1024),b''):
            hasher.update(block)
    return hasher.hexdigest()


def read(relative):
    """Read a trial measurement as UTF-8 JSON."""
    return json.loads((ROOT/relative).read_text(encoding='utf-8'))


def write(relative,value):
    """Write reviewable JSON beside the delivered artifacts."""
    (ROOT/relative).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')


def make_board():
    """Show original and native-resolution ablations without retouching their pixels."""
    board=Image.new('RGB',(1920,1120),(19,29,42))
    draw=ImageDraw.Draw(board)
    font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',24)
    columns=[('P10 / matched-camera baked RGB',ROOT/'03_Renders/Native_A_Front.png',ROOT/'03_Renders/Native_A_Close.png'),
             ('P11 B / unaccented light',ROOT/'03_Renders/Native_B_Front.png',ROOT/'03_Renders/Native_B_Close.png'),
             ('P11 F / tangent color field',ROOT/'03_Renders/Native_F_Front.png',ROOT/'03_Renders/Native_F_Close.png')]
    for index,(title,front,close) in enumerate(columns):
        draw.text((index*640+16,12),title,font=font,fill='white')
        for row,path in enumerate([front,close]):
            image=Image.open(path).convert('RGB')
            image.thumbnail((640,512),Image.Resampling.LANCZOS)
            board.paste(image,(index*640,50+row*530))
    board.save(ROOT/'03_Renders/Native_Comparison.png')


def reviews():
    """Reject incomplete/unpinned reviews and retain all accepted visual findings in Korean."""
    records=[]
    sections=['# Gemini 시각 평가 원문\n\n구독 `gemini-4-argon-high`. 순서: 사전 분석 → R1 평가 → 보정 R2 최종 평가. GPT가 구현했고 모델 의견을 자동 실행하지 않았다.\n']
    for run in sorted((ROOT/'04_Evaluation/runs').glob('*-visual-review')):
        if not (run/'review.accepted.json').exists():
            continue
        data=json.loads((run/'review.accepted.json').read_text(encoding='utf-8'))
        audit=json.loads((run/'event_audit.json').read_text(encoding='utf-8'))
        assert audit['runtime_model']=='gemini-4-argon-high'
        assert audit['all_selected_images_read'] and audit['only_read_or_completion_tools_observed']
        records.append({'run':run.name,'verdict':data['verdict'],'image_count':len(data['seen_images']),'model':audit['runtime_model'],'summary':data['summary']})
        sections += ['\n## '+run.name+' / '+data['verdict']+'\n\n'+data['summary']+'\n']
        for finding in data['findings']:
            sections += ['\n### '+finding['id']+'\n\n'+finding['image_id']+' '+str(finding['region_xywh'])+'\n\n관측: '+finding['observation']+'\n\n가설: '+finding['hypothesis']+'\n\n제안: '+finding['suggestion']+'\n\n검증: '+finding['verification']+'\n']
        sections += ['\n미평가: '+ '\n'.join(data['not_assessable'])+'\n']
    assert len(records)==3,'Require before, R1, and R2 completed reviews.'
    (ROOT/'Gemini_Reviews_KO.md').write_text(''.join(sections),encoding='utf-8')
    write('05_Validation/review_audit.json',records)
    return records


def package():
    """Validate preservation and generate explicit adopt/defer decisions for the user's review."""
    records=reviews()
    make_board()
    density=read('05_Validation/native_density_equality.json')
    assert density['all_source_extent_density_voxels_identical']
    assert density['density_raw_slab_sha256'][0]==density['density_raw_slab_sha256'][1]
    baseline=np.array(Image.open(ROOT/'03_Renders/Native_B_Alpha.png'))
    painted=np.array(Image.open(ROOT/'03_Renders/Native_F_Alpha.png'))
    alpha_difference=int(np.max(np.abs(baseline[...,3].astype(int)-painted[...,3].astype(int))))
    assert alpha_difference==0
    original_alpha=np.array(Image.open(ROOT/'03_Renders/Native_A_Alpha.png'))
    original_alpha_difference=int(np.max(np.abs(original_alpha[...,3].astype(int)-baseline[...,3].astype(int))))
    reopened=np.array(Image.open(ROOT/'05_Validation/Reopened_Native_F_Front.png'))
    submitted=np.array(Image.open(ROOT/'03_Renders/Native_F_Front.png'))
    reopened_difference=int(np.max(np.abs(reopened.astype(int)-submitted.astype(int))))
    assert reopened_difference==0
    assert read('05_Validation/reopened_native.json')['scene']=='P11_NativeTrial'
    assert all(item.get('alpha_max_abs_diff_from_A',0)==0 for item in read('05_Validation/ablation.json'))
    assert all(item.get('rgba_max_abs_diff',0)==0 for item in read('05_Validation/ablation.json'))
    previous=json.loads((SOURCE/'manifest_sha256.json').read_text(encoding='utf-8'))['files']
    preserved=[]
    for relative in ['01_Blender/CottonCloud_Final.blend','07_Volume/Cotton_P10.vdb']:
        entry=next(item for item in previous if item['path'].replace('\\','/')==relative)
        current=digest(SOURCE/relative)
        matches=current==entry['sha256']
        item={'path':str(SOURCE/relative),'sha256':current,'original_manifest_matches':matches,
              'last_write_local':str(datetime.fromtimestamp((SOURCE/relative).stat().st_mtime))}
        if not matches:
            # Do not overwrite a pre-task save merely to satisfy an older delivery manifest.
            assert relative=='01_Blender/CottonCloud_Final.blend'
            trial_started=(ROOT/'01_Source/attached_discussion.md').stat().st_ctime
            assert (SOURCE/relative).stat().st_mtime < trial_started
            backup=Path(str(SOURCE/relative)+'1')
            item['historical_backup_matches']=digest(backup)==entry['sha256']
            item['preexisting_manifest_difference']=True
            item['note']='Current .blend last saved20:33 before trial artifacts20:45; historical .blend1 matches old manifest. Current source was left as found, not restored over the pre-task save.'
            assert item['historical_backup_matches']
        preserved.append(item)
    runtime=read('02_Data/runtime.json')
    benchmark=read('05_Validation/GPU_benchmark.json')
    lines=[]
    for mode in ['A_Baked_Control','B_CoarseLight','C_OneDepthPaint','D_TwoDepthPaint','E_PerStepPaint']:
        values=[]
        for view,skip in [('external',False),('external',True),('interior',False),('interior',True)]:
            item=next(item for item in benchmark if item['mode']==mode and item['view']==view and item['skipping']==skip)
            values.append(f"{item['median_ms']:.3f}")
        lines.append('| '+mode+' | '+' | '.join(values)+' |')
    cache=ROOT/'02_Data/P11_native_fields_R2.vdb'
    cache_mb=cache.stat().st_size/1e6
    checks={'source_assets_preserved':preserved,'native_density_exact':True,'native_edge_alpha_max_abs_diff_u8':alpha_difference,
            'GPU_mode_alpha_exact':True,'GPU_occupancy_skip_RGBA_exact':True,'motion':read('05_Validation/motion.json'),
            'browser_test':read('05_Validation/viewer_test.json'),'Unity_assets_modified':False,
            'native_cache_bytes':cache.stat().st_size,'runtime_nominal_texture_bytes':runtime['runtime_texture_bytes'],
            'matched_original_to_native_alpha_max_difference':original_alpha_difference,
            'reopened_render_pixel_max_difference':reopened_difference}
    write('05_Validation/final_checks.json',checks)
    (ROOT/'implementation_decisions.md').write_text('''# GPT 교차 검증 및 시범 선택

첨부 대화는 제안·분석 자료다. 그 안의 질문/60FPS·2ms 예산/채택 표현은 사용자 지시나 현재 프로젝트의 측정 사실로 취급하지 않았다. 시제품만 구현했으며 정식 채택은 사용자 결정 전이다.

| 자료 제안 | 실제 P10과의 교차 검증 | 시범 결정 |
|---|---|---|
| Blender 조형→밀도 베이크 | P10에 이미 구현. 실제 가이드SDF·정적VDB·밀도/색 있음 | 기존 밀도를 재사용. 새 기능처럼 보고하지 않음 |
| 밀도와 조명 분리 | 기존 RGB에 방향광·캐비티·팔레트까지 고정 베이크 | 동적 normal/cavity+색상 필드로 교체한 별도 Blender B/F 및 GPU B..E 구현 |
| 저해상도 조명장 | 구현한 것은 법선+캐비티 입력장이다. irradiance/shadow/LPV가 아님 | 개념을 변형해 도입. 물리 조명 캐시라고 하지 않음 |
| 대표 깊이 한 곳/두 곳 붓터치 | R1에서 넓은 얼룩·이중선. 깊이 평균은 실제 표면점 보장 안 됨 | C 유지; D는 베이스 조명을 매 샘플 적분하고 색상 보정만 근사, 깊이차 신뢰도 억제. E가 성능상 비슷해서 최적화로 추천하지 않음 |
| 고정 공간 붓터치 | 로컬 좌표만 고정하면 덩어리 결과 무관한 가로 얼룩이 생김 | Argon 의견 반영: 가이드 접선 방향3D색상 커널3200개, 방향/크기 분산. 가시 기하는 추가 안 함 |
| Occupancy / max hierarchy | 평균 mip은 얇은 밀도 손실 위험. 조회 수와 GPU 시간 다름 | trilinear footprint 포함 최대 계층8/16/32. 켜짐/꺼짐 float RGBA 완전 일치. GPU는 자주 느려 기본OFF |
| Neural lighting | 외부 벤치마크는 다른 조명 근사·다른 장치/엔진. P10은 이미 아트 조명 | 미도입 |
| EmberGen 규모 sparse simulation/26방향·LPV | 원문 X 직접 접근 실패. 첨부 AI 수치만으로 우리 효과 확정 불가 | 미도입. 큰 sparse 수치가 게임 성능을 입증하지 않음 |
| Canem Shorts 미확인 | 외부 AI는 못 봤지만 우리는 이전 작업에서1474프레임 분석 완료 | 기존 확인된 커스텀 법선/NdotL 원리와 교차. 원본 노드나 소스를 복제했다고 하지 않음 |

## Gemini 반영

사전: 원형 점묘·큰 명암·솜털 경계를 분리 비교하라는 기준을 채택했다.
R1: 고정축 브러시 얼룩과 대표 깊이 이중선 지적을 채택했다. R2에서 접선3D필드 및 깊이차 신뢰도/베이스 적분을 적용했다.
최종 의견 원문은 Gemini_Reviews_KO.md의 마지막 평가가 우선한다. 모델의 제안이나 ready_for_gpt_review는 사용자 최종 채택이 아니다.

## 검증 범위

새 Blender 씬/독립 GPU 실험만 변경했다. Unity, 운해 분포, GPU 분포 생성기, 날씨 계약은 수정하지 않았으므로 상층 분포·날씨 재전환 검사 대상 변경이 없다. 단일 구름의 OpenGL 안정성/성능은 별도로 실측했다. Unity 성능이나 운해 전체 안정성으로 확대하지 않는다.
''',encoding='utf-8')
    (ROOT/'REPORT_KO.md').write_text(f'''# 회화적 구름 시범 도입 — P11

**정식 채택 전 비교 시제품이다. P10 원본 및 Unity 파일은 변경하지 않았다.** 첨부 대화를 실제 P10 코드/데이터와 교차 검증했고, 구독 계정 `gemini-4-argon-high`로 사전·R1·R2 시각 평가3회를 수행했다. Gemini는 이미지 평가만, 구현은 GPT가 수행했다.

## 먼저 열어볼 결과

- [오프라인 인터랙티브 비교](06_Prototype/PainterlyCloudTrial.html): 다운로드/외부 서버 없이 Chrome/Edge로 연다. A..E 전환, 회전, 태양 방향, 강도, 내부 통과, 알파, 스킵 비교. 실제 브라우저에서 셰이더/조작 검증 완료.
- [Blender 원본 해상도 시제품](06_Prototype/PainterlyNativeTrial.blend): 활성 `P11_NativeTrial`. `P11_Painted`/`P11_Unaccented` 재질 비교. **../02_Data/P11_native_fields_R2.vdb를 함께 유지**한다. 텍스트 `P11_사용안내_KO`와 Shader Editor의 EDIT SUN VECTOR/EDIT BRUSH AMPLITUDE를 참고한다. 실제 씬 Sun 회전에 자동 연결한 상태는 아니다.
- [전후 비교 보드](03_Renders/Native_Comparison.png), [회전 비교 GIF](03_Renders/Compare_Orbit.gif), [진입/이탈 비교 GIF](03_Renders/Compare_Flight.gif).

전후 보드의P10색상 대조군은 이번에Native B/F와 **같은 카메라·해상도·노출·볼륨 구간**으로 재렌더했다. Gemini가읽은기존P10Close는다른시점이어서정성비교였고,보드의새Native_A_Close는정합시점대조군이다. 후보F자체를추가변경한것은아니다.

![같은 원본 밀도의 네이티브 비교](03_Renders/Native_Comparison.png)

## 무엇을 시범 도입했나

1. **밀도와 조명 입력 분리**: P10의 density는 그대로 두고, 베이크 RGB 대신 거친 가이드 법선/캐비티를 별도 저장해 런타임 NdotL·Sky Wrap·팔레트를 계산한다. 원래도 아트 라이팅과3스톱 팔레트를 쓰고 있었으므로 새 물리 산란을 최적화한 것은 아니다.
2. **색상에만 적용한 접선 방향 붓터치**: 가이드 표면 면적을 기준으로3200개 지점을 뽑아, 표면의 위쪽 흐름에 접하는 방향과 분산된 회전을 갖는 부드러운3D 커널을 색상 필드로 굽는다. 가시 플레인/헤어/껍질을 추가하지 않았다. 길이.35~.85m/폭.09~.19m/두께.20m는 이 시제품의 예술적 선택이며 레퍼런스 실측값이 아니다.
3. **대표 깊이 근사**: C는 한 지점, R1의D는 두 구간을 시험했다. R1 이중선을 반영해 R2의D는 기본 조명을 계속 체적 적분하고 **붓터치 보정만** 두 위치에서 계산한다. 두 위치 간 거리가.08~.28m로 벌어지면 보정을 줄인다. 이웃 구름이 겹치는 일반 해법이나 실제 표면 복원은 아니다.
4. **보수적 빈 공간 탐색**: 밀도 평균 mip이 아닌 최대 점유 계층을 만들고, 삼선형 보간이 참조하는 이웃까지 포함해 비어 있음이 확인된 셀만 건너뛴다. 기준 샘플 격자를 유지한다. Nubis³의 압축 SDF 구현을 복제한 것이 아니다.

## 두 시제품의 차이

| 항목 | Blender 네이티브 B/F | 별도 GPU/HTML A..E |
|---|---|---|
| 밀도 | 원본.0165m, 전체 밀도 값 동일 |3배 블록 평균.0495m,R16F,미세 경계 손실 있음 |
| 조명/붓터치 | 볼륨 샘플마다 계산,법선/캐비티/브러시VDB | 같은 밀도로 색상·깊이 근사 분리 비교 |
| 최적화 시험 | Blender 렌더러는 교체 안 함 | AABB,조기 종료,최대 점유 스킵,GL GPU 타이머 |
| 시간 표현 | 정적 밀도,조명 입력 편집 가능 | 정적 밀도,카메라/조명 실시간 조정 |

**낮은 밀도 해상도에 따른 손실을 붓터치 개선이나 손실 없는 압축으로 설명하지 않는다.** 네이티브와 GPU는 다른 렌더러라 직접 픽셀/성능 비교 대상이 아니다. B는 색 점묘를 제거한 대조지만 법선 해상도도 다르므로 원형 점묘 원인이 색 항 하나뿐이라고 실험적으로 확정하지 않는다.

## 수치 검증

- 네이티브: 원본/새 캐시의 전체 source extent FLOAT 밀도 해시가 동일하다. 활성 밀도 복셀50,992,923개와.0165m 복셀 크기도 동일하다. B/F Edge의8bit 알파 차이 최대 **0**.
- 정합 시점P10색상 대조군A와Native B의Edge 알파 차이는 **{original_alpha_difference}/255**다. VDB공간범위와렌더러볼륨등록차이가원인후보지만이실험만으로확정하지않았다. 시각적100%보존주장보다이수치를우선한다.
- GPU: 같은 밀도의 A..E 알파 최대 차이 **0**, Front/Close/Edge/Side의 스킵 켜짐/꺼짐 float RGBA 차이 **0**. 조회 수는 크게 줄었지만 시간 이득과는 별개다.
- 회전72+진입/이탈72프레임을 B/D/E로 캡처했다. 모든 표본에서 모드 간 알파 차이0, 정지 반복 float 차이0. Gemini에 제공한 연속 표본은 각 경로4프레임뿐이며144프레임 전부의 시각 평가·무미끄러짐 인증이 아니다. TAA/히스토리는 쓰지 않았다.
- 원본 VDB 약421.7MB → 네이티브 시제품 VDB **{cache_mb:.1f}MB(디스크 파일 크기)**. 밀도는 그대로지만 고해상도 베이크 RGB를 제거하고 다른 저해상도 표현으로 바꾼 결과다. 같은 색상 품질을 보존한 압축이나 GPU 메모리 감소율로 해석하지 않는다.
- GPU nominal texture payload는 대조RGB 포함 **{runtime['runtime_texture_bytes']/1048576:.2f}MiB**, 대조RGB 제외 시 **{runtime['production_texture_bytes_without_baseline_color']/1048576:.2f}MiB**. 실제 HTML은 비교를 위해 대조RGB도 올린다. 렌더 타깃/드라이버 패딩/임시버퍼/브라우저 메모리는 제외다.
- 저장한 Blender 파일을 다시 열어 `P11_NativeTrial`만 남고 재질/상대VDB 경로가 유지되는지 확인했다. 재렌더 Front와 평가 PNG의 픽셀 차이는 **0**이다.
- 원본 VDB는 이전 전달 manifest 해시와 일치한다. 원본 .blend는 이번 작업 이전20:33에 저장돼 과거 manifest와 달랐고, 이전 `.blend1`은 과거 해시와 일치한다. 작업 자료 최초 생성은20:45다. 현재 .blend를 과거본으로 덮어쓰지 않았으며 이 선행 차이는 `final_checks.json`에 별도 기록했다. 이번 작업 시작 시 .blend 해시를 미리 고정한 것은 아니므로 과거 manifest 전체 일치라고 보고하지 않는다.

## GPU 실측 — 최적화의 실제 득실

RTX4080, native OpenGL3.3,1920×1080,step.02475m,같은 밀도·카메라·float MRT.12회 워밍업 후9개 GPU elapsed query,각8draw의 중앙값(ms). 업로드/CPU readback은 제외하고 **디버그 카운터 MRT 비용은 포함**한다. 측정 오차와 클럭 변동이 있어 작은 차이는 확정 이득으로 보지 않는다.

| 모드 | 외부 스킵OFF | 외부 ON | 내부 OFF | 내부 ON |
|---|---:|---:|---:|---:|
{chr(10).join(lines)}

**보정한D는 매 샘플E보다 뚜렷하게 빠르지 않았다.** 기반 조명을 계속 적분하고 대표점 검증을 추가하면서 절감한 붓터치 조회의 이득이 작아졌다. 스킵은 특히 내부에서 추가 조회 비용이 더 크므로 기본OFF다. 이 결과로 Unity60FPS/구름2ms 예산 통과를 주장하지 않는다. 엔진 통합,다중 구름,불투명 물체 깊이 합성,상층 운해,날씨,시간 재투영은 이번 시제품에 없다.

## Gemini 최종 시각 의견

아래는 모델 원문 요약이다. 그 안의 “100% 보존”, “픽셀 수준 동일”, “완전히 제거”는 시각 평가자의 표현으로 보존한다. **GPT가 확인한 정확한 범위는 전체 밀도 값 일치, B/F Edge 알파 일치, 재오픈 Front 픽셀 일치다.** 모든 시점의 체감 경계가 원본 P10과100% 같다는 검증이나 시각적 결함의 완전 해결을 뜻하지 않는다. 점묘 감소도 법선 해상도와 색 항을 함께 바꿨으므로 단일 원인으로 확정하지 않는다.

{records[-1]['summary']}

판정 `{records[-1]['verdict']}`는 GPT 검토용 모델 의견이다. 최종 도입 승인이 아니다. 상세 좌표·가설·모든 평가 원문은 [Gemini_Reviews_KO.md](Gemini_Reviews_KO.md)에 있다.

## 교차 검증에서 제외/보류한 제안

Blender 조형→VDB는 이미 P10에 있으므로 중복 개발하지 않았다. Neural lighting·대규모 sparse simulation·복잡한LPV는 도입하지 않았다. X 게시물의 세부 조명 수치는 원문 접근 실패로 독립 확인하지 못했으며 다른 AI의 인용만으로 구현 근거로 삼지 않았다. 외부AI가 확인 못한 Canem 영상은 우리에게는 이미 전 프레임 분석 기록이 있다.

개념 근거는 [Guerrilla Nubis³ 공식 발표](https://www.guerrilla-games.com/read/nubis-cubed)와 [Charles Grassi의 조명 비교 원문](https://charlesgrassi.dev/blog/neural-volumetric-clouds/)을 확인했다. 전자의 탐색/조명 분리,후자의 동일 루프에서 조명만 대조하는 원칙을 참고했고 원본 제품 소스를 가져왔다고 표현하지 않는다. 원문의 다른GPU/다른조명 벤치마크는 우리 성능으로 전용하지 않았다.

## 전달과 남은 한계

방향성 스트로크는 개선 시험이며 레퍼런스의 붓결·깊은 골짜기·다중 크기 위계가 완성된 것은 아니다. 저해상도 법선은 색 점묘를 줄이면서 왁스/도자기 같은 매끈함도 만들 수 있다. 대표 깊이 방법은 시점에 따라 색이 변할 수 있고 단일 정적 구름의144표본으로 일반 안정성을 보장하지 않는다. 붓터치의 절대 크기·광학 밀도는 레퍼런스 원본 없이 맞춘 시제품 수치다.

Blender에는 density-preserving B/F만,대표 깊이·스킵은 별도 GPU 실험에만 구현했다. 기존 Unity 에셋·씬은 변경하지 않았다. 사용자가 결과를 보고 정식 도입을 결정할 수 있도록 모든 대조군을 남겼다.

원본 첨부/출처는01_Source,밀도·필드/계약은02_Data,전후·144연속표본은03_Renders,3회 평가 패킷/원시응답/구독·모델감사는04_Evaluation,수치·GPU·해시는05_Validation,실행 결과물은06_Prototype,재현 코드는07_Source에 있다.
''',encoding='utf-8')
    source_folder=ROOT/'07_Source'
    source_folder.mkdir(exist_ok=True)
    for name in ['review.py','cli-lock.json','review.schema.json','prepare_painterly_trial.py','export_painterly_fields.py',
                 'build_painterly_blender.py','run_painterly_trial.py','painterly_trial.frag','capture_painterly_motion.py',
                 'painterly_viewer.js','package_painterly_viewer.py','test_painterly_viewer.py','report_painterly_trial.py']:
        shutil.copyfile(HERE/name,source_folder/name)
    for name in ['SHARED_GOALS_KO.md','REVIEW_PROTOCOL_KO.md']:
        shutil.copyfile(HERE.parent.parent/'Docs/GeminiVisualReview'/name,source_folder/name)
    (ROOT/'README_KO.md').write_text('''# P11 도입 전 비교

1. REPORT_KO.md에서 채택·보류와 비교의 한계를 먼저 확인합니다.
2. 06_Prototype/PainterlyCloudTrial.html을 Chrome/Edge로 엽니다. 네트워크나API키는 필요 없습니다. A..E,태양,회전,통과,알파를 비교합니다. 스킵 기본OFF는 측정 결과에 따른 선택입니다.
3. Blender는06_Prototype/PainterlyNativeTrial.blend → P11_NativeTrial 씬입니다. ../02_Data/P11_native_fields_R2.vdb를 함께 보존합니다. P11_Painted와P11_Unaccented 재질이 비교 대상이고 P11_사용안내_KO 텍스트가 들어 있습니다.
4. HTML은밀도해상도축소GPU실험,Blender는원본밀도해상도보존시험입니다. 두 결과를같은렌더러/같은해상도라고보면안됩니다.

재현: Python가상환경에 numpy/scipy/moderngl/Pillow/playwright를설치한뒤07_Source 스크립트사용. 절대원본경로는이작업환경기준이므로다른PC에서는수정이필요합니다. 사용자검토는코드실행없이HTML/Blender로가능합니다.

기존P10·Unity에정식도입하지않았습니다. 결과를보고선택할수있도록시제품과기각후보를함께제공합니다.
''',encoding='utf-8')
    files=[]
    for path in sorted(ROOT.rglob('*')):
        if path.is_file() and path.name not in ['manifest_sha256.json','delivery_check.json']:
            files.append({'path':path.relative_to(ROOT).as_posix(),'bytes':path.stat().st_size,'sha256':digest(path)})
    write('manifest_sha256.json',{'files':files})
    mismatches=[item['path'] for item in files if digest(ROOT/item['path'])!=item['sha256']]
    write('delivery_check.json',{'checked_files':len(files),'mismatches':mismatches,'total_bytes':sum(item['bytes'] for item in files)})
    assert not mismatches
    print(json.dumps({'files':len(files),'reviews':len(records),'final_verdict':records[-1]['verdict'],
                      'native_cache_MB':cache_mb,'alpha_difference':alpha_difference,'mismatches':mismatches},ensure_ascii=False))


if __name__=='__main__':
    package()
