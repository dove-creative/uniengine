# Services

UniEngine의 공통 기능을 조합하여 특정 응용 문제를 해결하는 서비스 계층이다.

## 목차

- 소개
- 정의된 범위

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 상태 기계·Mesh 편집·그래프 모델링·카메라 조작·소품 배치·구조물 생성·교통망·화면 순서·모델과 텍스처의 선택을 다룬다. |
| 목적 | 특정 응용 문제를 해결하는 기능을 UniEngine의 공통 기반 위에서 구성한다. |
| 구현 상태 | StateMachines.Usm은 FSM·BT 실행을 제공하며, StateMachines.Scp는 클립을 조건에 따라 재생하고 진행을 저장했다가 이어 가는 재생기의 초안이다. GeoSystem은 노드와 구간의 연결과 공간 계산, 경로 추적을 제공하고, 만들고 고치는 일을 코드나 문장으로 한다. CameraSystem은 2D 맵형과 3D 자유형·플라이형 카메라를 제공한다. MEP는 메시의 편집과 변경 전달, 주변의 점·변·면 찾기를 제공한다. Landscaping은 소품 배치의 계산과 미리보기 수명을 제공한다. LineCraft는 선과 그 위의 점으로 보와 창살, 두 선 사이의 면과 선이 두른 면을 만들며, 선과 Rule을 코드나 글로 쓴다. 글로 쓴 선은 만든 뒤에도 문장으로 고친다. UniTraffic은 가상 선 하나를 따라 놓이는 차선들과 그 편집, 교차로에서 차선을 잇는 규칙, 포장과 빗금과 선의 설계, 땅을 칸으로 나누어 만드는 메시, 점을 찍어 곧은 도로를 긋고 꺾인 곳과 만나는 곳을 교차로로 잇는 Brush를 제공한다. ScreenSystem은 열린 화면의 순서와 입력 허용을 제공한다. Direct Mapping은 모델과 텍스처의 연결과 그 저장, 자리마다 비율에 따라 하나를 고르는 선택을 제공한다. |

## 정의된 범위

| 분류 | 설계 항목 | 정의된 역할 |
| --- | --- | --- |
| 상태 기계 | [StateMachines](StateMachines/README.md) | USM의 FSM·행동 트리·병렬 진행, Scp의 조건 기반 클립 재생 |
| Mesh 편집 | [MEP](MEP/README.md) | 연결된 점·변·면으로 메시를 편집하고 변경을 위층 메시에 전달하는 Mesh Extension Package |
| 그래프 모델링 | [GeoSystem](GeoSystem/README.md), [GDL](GeoSystem/GDL.md) | Navigation 연결, 평면·3차원 공간 계산과 경로 참조, 문장으로 하는 편집 |
| 카메라 조작 | [CameraSystem](CameraSystem/README.md) | 월드 범위 안에서 2D 맵형·3D 자유형·3D 플라이형 시점을 조작하는 카메라 |
| 소품 배치 | [Landscaping](Landscaping/README.md) | 점·선·다각형에 소품을 흩뿌리고 미리 본 결과를 확정하거나 취소하는 배치 |
| 구조물 생성 | [LineCraft](LineCraft/01.%20Overview.md), [SDL](LineCraft/02.%20SDL.md), [GDL Lines](LineCraft/03.%20GDL%20Lines.md), [SDL Rule](LineCraft/04.%20SDL%20Rule.md), [사용법](LineCraft/Usage.md) | 선과 점, 그리고 무엇을 만들지 정하는 Rule로 보와 창살의 메시를 만들고 선이 바뀌면 함께 바꾸는 생성기 |
| 교통망 | [UniTraffic](UniTraffic/01.%20Overview.md) | 차선으로 도로와 교차로를 이루고 그 노면을 설계하여 메시로 만드는 서비스. 도로는 [TDL](UniTraffic/02.%20TDL.md)의 문장이나 마우스로 긋는다. |
| 화면 순서 | [ScreenSystem](ScreenSystem/README.md) | 열린 화면을 쌓아 다음에 닫을 화면과 지금 입력을 받을 화면을 정하는 서비스 |
| 모델과 텍스처의 선택 | [Direct Mapping](DirectMapping/README.md) | 놓을 자리마다 어떤 모델과 텍스처를 쓸지 정하는 서비스 |

StateMachines.Usm은 Node·Work·Transitioner를 직접 조립하여 FSM·BT·Parallel을 구성하고 외부 호출로 실행한다. EventStream과 독립적이다. StateMachines.Scp는 클립·조건·Sequence로 재생 흐름을 구성하고 다시 하기와 중첩, 상태의 내보내기와 복원을 제공하며, 정식 설계는 후속 범위이다. GeoSystem은 Navigation·평면 직선·PolySegment·Pin·Clip·Route와 경로 탐색을 제공한다. PolySegment는 PolylineShaper·QuadraticBezierShaper·CubicBezierShaper와, 다른 구간의 옆을 따라가는 OffsetShaper, 두 구간의 끝을 잇는 JoinShaper를 지원하고 Circular는 후속 범위이다. 구간이 두른 영역은 서로 겹치게 놓고 합칠 수 있다. MEP는 점·변·면의 나누기와 합치기, 반경 검색과 통과하는 면 찾기, UV와 음영, 저장과 복원을 제공하며, 밀어내기·모따기 같은 모델링 도구와 Unity Mesh 연결은 포함하지 않는다. Landscaping은 2D·3D 배치와 밀도 검사를 제공하며, 소품의 표시와 편집기 연결은 포함하지 않는다. LineCraft는 보·창살·입체 틀·판을 만드는 기본 Rule, 글로 쓰는 선과 Rule, 꺾이는 선의 모서리, 평면 곡선을 따라가는 살, 두 선 사이나 선 하나의 안쪽을 채우는 면을 제공하며, 3차원 곡선은 후속 범위이다. UniTraffic은 교통망의 의미와 노면의 설계, 메시를 모두 맡으며, 교통망은 평면에만 놓인다. LineCraft와 UniTraffic은 별도 라이브러리로 분리할 예정이므로 다른 모듈은 이들을 참조하지 않는다.
