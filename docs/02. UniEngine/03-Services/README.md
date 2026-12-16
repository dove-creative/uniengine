# Services

UniEngine의 공통 기능을 조합하여 특정 응용 문제를 해결하는 서비스 계층이다.

## 목차

- 소개
- 정의된 범위

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 상태 기계·Mesh 편집·그래프 모델링·카메라 조작을 다룬다. |
| 목적 | 특정 응용 문제를 해결하는 기능을 UniEngine의 공통 기반 위에서 구성한다. |
| 구현 상태 | StateMachines.Usm은 FSM·BT 실행을 제공하며, StateMachines.Scp는 기존 클립 재생기를 이관한 초안이다. CameraSystem은 2D 맵형과 3D 자유형·플라이형 카메라를 제공한다. MEP는 메시의 편집과 변경 전달을 제공한다. |

## 정의된 범위

| 분류 | 설계 항목 | 정의된 역할 |
| --- | --- | --- |
| 상태 기계 | [StateMachines](StateMachines/README.md) | USM의 FSM·행동 트리·병렬 진행, Scp의 조건 기반 클립 재생 |
| Mesh 편집 | [MEP](MEP/README.md) | 연결된 점·변·면으로 메시를 편집하고 변경을 위층 메시에 전달하는 Mesh Extension Package |
| 그래프 모델링 | [GeoSystem](GeoSystem/README.md) | Navigation 연결, 평면 공간 계산과 경로 참조 |
| 카메라 조작 | [CameraSystem](CameraSystem/README.md) | 월드 범위 안에서 2D 맵형·3D 자유형·3D 플라이형 시점을 조작하는 카메라 |

StateMachines.Usm은 Node·Work·Transitioner를 직접 조립하여 FSM·BT·Parallel을 구성하고 외부 호출로 실행한다. EventStream과 독립적이다. StateMachines.Scp는 클립·조건·Sequence·Delay로 재생 흐름을 구성하는 기존 구현을 보존하며, 정식 설계는 후속 범위이다. GeoSystem은 Navigation·평면 직선·PolySegment·Pin·Clip·Route와 경로 탐색을 제공한다. PolySegment는 PolylineShaper·QuadraticBezierShaper·CubicBezierShaper를 지원하고 Circular·Offset은 후속 범위이다. MEP는 점·변·면의 나누기와 합치기, UV와 음영, 저장과 복원을 제공하며, 밀어내기·모따기 같은 모델링 도구와 Unity Mesh 연결은 포함하지 않는다.
