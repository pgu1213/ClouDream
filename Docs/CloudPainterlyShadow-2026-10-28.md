# 구름 그늘의 점무늬 제거 — 2026-10-28

> 후속 작업에서 첨부 GIF의 각도 변화와 명암 단계를 분석해 그늘의 디테일을 다시 추가했다. 최신 구현과 영상은 [단계별 명암 기록](CloudPainterlyShadowStages-2026-10-28.md)을 참조한다. 아래는 점무늬 제거 단계의 기록이다.

`CloudPainterlyStudy`의 그림자 표현을 수정했다. 기존 구름 형상, 실루엣, 팔레트 색, 광원 배치와 `CloudABComparison` Scene은 유지했다.

## 원인

이전 작업의 `CloudPainterlyLighting.hlsl`은 그늘의 색에 `0.85 + PainterlyGrain(position) * 0.30`을 곱했다. 이 3D Worley 조직의 작은 밝고 어두운 무늬가 넓은 청색 면 전체에 독립적인 점처럼 드러났다. 미세 법선이 하늘 채움광과 명암에 영향을 주는 것도 이를 강조했다.

같은 시점에서 색 조직만 다시 켜는 분리 렌더를 수행했으며 점무늬가 다시 나타나는 것을 확인했다. 이 진단 이미지는 `Validation/PainterlyStudy/Shadow/Diagnosis`에 보존했다. 정지 진단은 원인 분리를 위한 것이고 최종 그래픽 판단은 아래 연속 카메라 경로를 함께 사용했다.

## 수정

- 그늘의 색 그레인을 별도 값으로 분리하고 현재 Palette에서 0으로 설정했다.
- 큰 명암과 하늘 채움광은 360m 이웃을 보는 형상 법선으로 결정한다. 그늘의 작은 요철 혼합은 0.08로 줄이고, 직접 빛받는 부분에서는 기존 0.23까지 부드럽게 복원한다.
- 색면의 작은 변화도 직접광이 닿는 정도에 따라 줄여 어두운 면에 작은 반점을 재생성하지 않게 했다.
- 평평한 단색 면으로만 남지 않도록, 위쪽 입체 필드의 세 구간으로 넓은 하늘광 가림을 근사한다. 이는 노이즈 무늬를 더하는 대신 큰 덩어리의 겹침과 오목한 부분에 연결된 낮은 대비의 명암을 만든다.

`CloudPainterlyStyleProfile`에 `shadowGrain`, `shadowDetail`, `shadowFormScale`을 추가했다. GPU 데이터는 `_PainterlyShadowShape`의 x=미세 법선 비중, y=형상 법선 범위(m), z=색 그레인 강도로 보낸다. 새 조형 필드를 사용하는 회화풍 연구 경로에서 적용하며 제작용 기존 셰이더 경로는 바꾸지 않는다. 형상 필드의 재생성이나 새로운 이미지 에셋은 필요하지 않았다.

## 동적 확인

수정 전후를 같은 광원과 384개 연속 카메라 포즈로 렌더했다. 24fps, 16초이며 360° 회전·고도 변화 뒤 접근과 후퇴를 포함한다. 회전의 주요 방향과 접근 구간의 연속 프레임에서 그늘의 작은 점무늬가 사라지고 큰 음영이 이어지는 것을 확인했다. [레퍼런스의 회전 GIF](https://assets.superhivemarket.com/store/productimage/1266630/image/xlarge-3906e5ff633fe2a797508c5ff05ca070.gif)에서도 그늘의 큰 색면과 작은 조직의 관계를 다시 관찰했다. 제품 내부의 구현을 복원했다거나 전체 외형이 동일하다는 의미는 아니다.

- [수정 전후 동기화 영상 — 왼쪽 이전 / 오른쪽 수정](Validation/PainterlyStudy/Dynamic/Shadow-Comparison.mp4)
- [수정 후 단독 영상](Validation/PainterlyStudy/Dynamic/Shadow-After.mp4)
- [레퍼런스와 함께 비교하는 페이지](Validation/PainterlyStudy/Dynamic/index.html)

Unity MCP로 셰이더 적용, Play 렌더, Console 오류 0건을 확인했다. 다른 회귀·성능 검사와 날씨 검사는 반복하지 않았다.
