# Services

UniEngine의 공통 기능을 조합하여 특정 응용 문제를 해결하는 서비스 계층이다.

## 목차

- 소개
- 정의된 범위

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 상태 기계·Mesh 편집·그래프 모델링·카메라 조작·소품 배치·구조물 생성·교통망을 다룬다. |
| 목적 | 특정 응용 문제를 해결하는 기능을 UniEngine의 공통 기반 위에서 구성한다. |
| 구현 상태 | StateMachines.Usm은 FSM·BT 실행을 제공하며, StateMachines.Scp는 기존 클립 재생기를 이관한 초안이다. CameraSystem은 2D 맵형과 3D 자유형·플라이형 카메라를 제공한다. MEP는 메시의 편집과 변경 전달, 주변의 점·변·면 찾기를 제공한다. Landscaping은 소품 배치의 계산과 미리보기 수명을 제공한다. LineCraft는 선과 그 위의 점으로 보와 창살, 두 선 사이의 면과 선이 두른 면을 만들며, 선과 Rule을 코드나 글로 쓴다. UniTraffic은 도로를 행과 칸으로 나눈 차로 표와 그 편집, 교차로에서 차로를 잇는 규칙, 이들을 평면의 기준선 위에 얹은 포장과 차선의 메시를 제공한다. 도로를 쓰는 글은 모양만 정하고 보류했다. |

## 정의된 범위

| 분류 | 설계 항목 | 정의된 역할 |
| --- | --- | --- |
| 상태 기계 | [StateMachines](StateMachines/README.md) | USM의 FSM·행동 트리·병렬 진행, Scp의 조건 기반 클립 재생 |
| Mesh 편집 | [MEP](MEP/README.md) | 연결된 점·변·면으로 메시를 편집하고 변경을 위층 메시에 전달하는 Mesh Extension Package |
| 그래프 모델링 | [GeoSystem](GeoSystem/README.md) | Navigation 연결, 평면·3차원 공간 계산과 경로 참조 |
| 카메라 조작 | [CameraSystem](CameraSystem/README.md) | 월드 범위 안에서 2D 맵형·3D 자유형·3D 플라이형 시점을 조작하는 카메라 |
| 소품 배치 | [Landscaping](Landscaping/README.md) | 점·선·다각형에 소품을 흩뿌리고 미리 본 결과를 확정하거나 취소하는 배치 |
| 구조물 생성 | [LineCraft](LineCraft/01.%20Overview.md), [SDL](LineCraft/02.%20SDL.md), [SDL Line](LineCraft/03.%20SDL%20Line.md), [SDL Rule](LineCraft/04.%20SDL%20Rule.md), [사용법](LineCraft/Usage.md) | 선과 점, 그리고 무엇을 만들지 정하는 Rule로 보와 창살의 메시를 만들고 선이 바뀌면 함께 바꾸는 생성기 |
| 교통망 | [UniTraffic](UniTraffic/01.%20Overview.md), [TDL](UniTraffic/02.%20TDL.md) | 도로와 교차로로 이루어진 교통망에서 차로와 노면의 선을 정하고 LineCraft로 메시를 만드는 서비스 |

StateMachines.Usm은 Node·Work·Transitioner를 직접 조립하여 FSM·BT·Parallel을 구성하고 외부 호출로 실행한다. EventStream과 독립적이다. StateMachines.Scp는 클립·조건·Sequence·Delay로 재생 흐름을 구성하는 기존 구현을 보존하며, 정식 설계는 후속 범위이다. GeoSystem은 Navigation·평면 직선·PolySegment·Pin·Clip·Route와 경로 탐색을 제공한다. PolySegment는 PolylineShaper·QuadraticBezierShaper·CubicBezierShaper와, 다른 구간의 옆을 따라가는 OffsetShaper, 두 구간의 끝을 잇는 JoinShaper를 지원하고 Circular는 후속 범위이다. MEP는 점·변·면의 나누기와 합치기, 반경 검색과 통과하는 면 찾기, UV와 음영, 저장과 복원을 제공하며, 밀어내기·모따기 같은 모델링 도구와 Unity Mesh 연결은 포함하지 않는다. Landscaping은 2D·3D 배치와 밀도 검사를 제공하며, 소품의 표시와 편집기 연결은 포함하지 않는다. LineCraft는 보·창살·입체 틀·판을 만드는 기본 Rule, 글로 쓰는 선과 Rule, 꺾이는 선의 모서리, 평면 곡선을 따라가는 살, 두 선 사이나 선 하나의 안쪽을 채우는 면을 제공하며, 3차원 곡선은 후속 범위이다. UniTraffic은 교통망의 의미와 도로·교차로의 선을 맡고, 메시는 LineCraft로 만든다. LineCraft와 UniTraffic은 별도 라이브러리로 분리할 예정이므로 다른 모듈은 이들을 참조하지 않으며, LineCraft를 쓰는 모듈은 UniTraffic뿐이다.
