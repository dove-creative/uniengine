# GeoSystem

GeoSystem은 노드와 구간의 연결을 모델링하고, 그 위에서 위치와 경로를 조회하는 서비스이다.

## 목차

- 소개
- 구성
- 그룹 컨테이너
- 문장으로 편집하기
- World 구조
- 저장
- 협력 흐름
- 구현 범위

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 그래프의 연결과 공간 계산, 경로 참조를 계층별로 구성한다. |
| 목적 | 원본 그래프를 편집하면서 Pin·Clip·Route가 원본의 변화를 따라가도록 한다. |
| 구현 | Navigation의 연결 관리, 공통 Geometry·RouteSystem 계약, Planar의 2차원 계산과 Solid의 3차원 직선으로 나눈다. |

## 구성

| 계층 | 책임 | 문서 |
| --- | --- | --- |
| Navigation | 노드·구간 연결, 통행 옵션, BFS·DFS·DijkstraPathfinder 탐색 | [Navigation](Domain/Navigation.md) · [경로 탐색](Domain/Pathfinding.md) |
| Geometry | 제네릭 노드·구간 계약, 구간 내 Location, AStarPathfinder&lt;TPosition&gt; 탐색, 노드와 구간을 그리는 도구와 고르고 옮기는 도구 | [Geometry](Domain/Geometry.md) · [Network Creator](Domain/NetworkCreators.md) · [Network Manipulator](Domain/NetworkManipulators.md) |
| Geometry.Planar | Vector2 위치와 도 단위 Transform2D, 구간과 Shaper 계산, 구간이 두른 영역과 그 합집합 | [Geometry](Domain/Geometry.md) |
| Geometry.Solid | Vector3 위치와 Quaternion 회전, 구간 계산 | [Geometry](Domain/Geometry.md#3차원-구간) |
| RouteSystem·RouteSystem.Planar | 앵커 위치, 부분 구간, Route와 말단 조회, Tracer의 경로 추적과 Wheel 분기 선택 | [RouteSystem](Domain/RouteSystem.md) |
| Gdl | 점과 선을 만들고 고치는 문장, 그 실행과 되돌리기 | [GDL](GDL.md) |

공통 Geometry는 위치 타입 TPosition와 회전 타입 TRotation을 받는 제네릭 계약을 제공한다. 위치만 필요한 계약은 TPosition만 받고, 변환 조회 계약에서 TRotation을 추가한다. `IPositioned<TPosition>`는 위치 조회 계약이며, 연결 변경은 Navigation의 가변 계약에 둔다. Planar는 Vector2 위치와 float 회전으로, Solid는 Vector3 위치와 Quaternion 회전으로 이 계약을 구현한다. 제네릭 없는 기존 공통 계약은 좌표 형식과 무관한 연결 참조에 사용한다. 각 이름 앞에는 `BlackThunder.GeoSystem` 네임스페이스가 붙는다.

소스는 `src/03-Services/GeoSystem` 아래에서 좌표계 독립 코드인 Common, 평면 구현인 Planar, 3차원 구현인 Solid로 나누고, 문장으로 하는 편집과 World 구조, 저장은 Gdl과 World, Storage에 둔다. 평면 Geometry만은 `Common/02-Geometry/02-Geometry`에 둔다. Common에는 인터페이스뿐 아니라 NavNode·NavSegment 같은 기본 구현과 Location 같은 값 타입도 포함한다. Common은 폴더 분류에만 사용하며 공개 네임스페이스에는 넣지 않는다.

| 폴더 | 네임스페이스 |
| --- | --- |
| `Common/01-Navigation` | `BlackThunder.GeoSystem.Navigation` |
| `Common/02-Geometry` | `BlackThunder.GeoSystem.Geometry` |
| `Common/03-RouteSystem` | `BlackThunder.GeoSystem.RouteSystem` |
| `Common/02-Geometry/02-Geometry` | `BlackThunder.GeoSystem.Geometry.Planar` |
| `Planar/03-RouteSystem` | `BlackThunder.GeoSystem.RouteSystem.Planar` |
| `Solid/02-Geometry` | `BlackThunder.GeoSystem.Geometry.Solid` |
| `Gdl` | `BlackThunder.GeoSystem.Gdl` |
| `World` | `BlackThunder.GeoSystem.World` |
| `Storage` | `BlackThunder.GeoSystem.Storage` |

`Common/02-Geometry`의 인터페이스는 `Interfaces/`, 탐색 구현은 `Pathfinders/`, 입력 컬렉션·설정값·의존성 검사를 지원하는 도구는 `Tools/`에 둔다. 기본 구현과 값·결과 타입은 `Common/02-Geometry` 바로 아래에 둔다. 이 하위 폴더들은 폴더 분류이며 네임스페이스는 `BlackThunder.GeoSystem.Geometry`를 유지한다. 평면 Geometry를 담은 `02-Geometry/`만 `BlackThunder.GeoSystem.Geometry.Planar`를 사용하며, 그 아래 `Areas/`·`Interfaces/`·`Shapers/`·`Tools/`도 같다. Navigation의 `Pathfinders/`와 그 아래 `Tools/`도 `BlackThunder.GeoSystem.Navigation`을 사용한다.

네임스페이스는 기능을 기준으로 묶고 폴더는 공통 코드와 공간별 구현을 기준으로 묶는다. 본체 어셈블리와 Core의 EventHub·Infrastructure의 Transform2D·Transform3D 의존성은 유지한다.

## 그룹 컨테이너

NavGroup, `GeoGroup<P, R>`, `RouteGroup<P, R>`는 원소와 하위 그룹을 관리한다. 조회 계약은 Navigation → 위치 전용 Geometry → 위치·회전 Geometry → RouteSystem 순서로 확장하며 편집 계약은 각 계층의 원소 타입을 제한한다. 원소 폐기는 등록을 자동 제거하지만 그룹은 원소를 소유하지 않는다. 상세 규칙은 [그룹 컨테이너](Domain/Groups.md)를 따른다.

## 문장으로 편집하기

GDL은 노드와 구간을 짧은 문장으로 만들고, 옮기고, 나누고, 지우는 언어이다. GdlEditor가 글을 실행하며, 글 하나는 전부 되거나 전혀 되지 않고 하나씩 되돌릴 수 있다. 마우스로 그리는 Network Creator와 고르고 옮기는 Network Manipulator도 같은 문장을 만들어 실행하므로, 사람과 AI와 마우스가 한 가지 방법으로 편집한다. 문장의 표기와 규칙은 [GDL](GDL.md)을 따른다.

```text
DEFINE point p0 AS (0, 0)
DEFINE point p1 AS (10, 0)
DEFINE line  a  FROM p0, p1
MOVE p1 TO (10, 5)
```

## World 구조

GeoSystem은 망 전체를 ECS World에 두고, 편집이 필요한 부분만 Adaptor를 거쳐 OOP World의 도메인 객체로 만든다. 편집이 끝나면 Apply로 ECS World에 되돌려 쓰고 OOP 객체를 지운다. 그래서 큰 망의 데이터와 Tracer 이동 같은 대량 처리는 ECS가 맡고, 이벤트로 얽힌 편집은 편집하는 부분에서만 OOP로 한다.

| 구성 | 책임 |
| --- | --- |
| OOP World | 열린 편집이 꺼낸 부분의 도메인 객체. id 없이 참조로만 가리킨다. |
| Adaptor | 엔티티와 도메인 객체를 Kind별 변환 함수로 서로 바꾸고, 한 번에 끝나는 편집은 ECS World에서 바로 한다. |
| ECS World | 망 전체의 원본. id를 주고 메인 Event Hub로 변경을 알린다. |
| Agency | ECS World의 구현. 본체의 기본 Agency는 C# 객체로 담고, 유니티쪽은 Unity ECS와 Burst 시스템을 쓴다. |
| Save System | ECS World의 컴포넌트를 JSON으로 읽고 쓴다. |

구성과 일의 분담은 [World 구조](World/01.%20Structure.md)를, 꺼내는 범위와 잠금, Apply, 여러 편집의 규칙은 [편집](World/02.%20Editing.md)을 따른다.

## 저장

GeoSystem의 표준 저장 스키마는 ECS World가 담는 엔티티와 컴포넌트의 구성이며, Save System이 이 구성을 그대로 JSON으로 읽고 쓴다. 모든 엔티티는 Kind를 가지며, 직렬화 함수는 컴포넌트마다 둔다. 그래서 사용자 Kind는 자기 컴포넌트의 직렬화 함수만 더하면 저장할 수 있다. id는 ECS World가 주며 다시 쓰지 않는다. 저장은 그룹 단위로 하고 그룹의 일부만 골라 저장할 수도 있으며, 따로 저장한 데이터를 불러오면 같은 World에서 id가 같은 엔티티는 하나로 합쳐지고 그룹의 목록은 합집합이 된다. 엔티티의 구성과 저장·불러오기는 [메인 자료구조](Storage/01.%20Main%20Structure.md)를, Location·Hinge·Transform처럼 엔티티가 아닌 값의 형식은 [기타 저장구조](Storage/02.%20Other%20Structures.md)를, 이미 있는 엔티티와 합치는 기준은 [병합 규칙](Storage/03.%20Merge%20Rules.md)을 따른다.

## 협력 흐름

Geometry의 Network Creator는 외부 감지 결과를 받아 노드·구간 생성을 진행한다. Linear 구현은 새 노드 배치와 기존 노드 선택을 이어서 직선 구간을 만들며, 만드는 일은 GDL의 편집기나 넘겨받은 Factory가 한다. Bezier·Route는 공통 계약을 확장하는 인터페이스를 제공한다. 입력 감지와 그룹 등록은 외부에서 담당한다. 상세 규칙은 [Network Creator](Domain/NetworkCreators.md)를 따른다.

이미 있는 노드와 구간은 Network Manipulator로 고르고 옮긴다. 누르고 끌고 놓는 상태와 전환은 추상 클래스가 정하고, 무엇을 잡고 놓을 때 무엇을 할지는 상속한 클래스가 정한다. GDL 편집기를 쓰는 기본 구현이 있으며, 도메인은 자기 규칙으로 따로 만들 수 있다. 상세 규칙은 [Network Manipulator](Domain/NetworkManipulators.md)를 따른다.

객체는 자신이 의존하는 원본을 참조하고 원본의 EventHub를 구독한다. Node의 위치가 바뀌면 Segment가 형상을 갱신하고, SegmentPin·Clip·Route가 그 변화를 전달받는다. Shaper 항목의 교체와 Values·Handles 편집, Shaper 스스로의 변경도 같은 Shape 갱신 흐름을 따른다. 연결 요청은 직접 메서드로 수행하고, 알림은 변경된 상태를 관찰하는 용도로 사용한다.

연결 양쪽의 상태는 연결 알림 전에 일치해야 한다. 공간 계산 객체도 자신의 상태를 먼저 갱신한 뒤 알린다. 모든 통신은 동기 방식이며, 최상위 원본의 알림 도중에 의존 그래프 전체의 갱신이 이미 끝났다고 보장하지 않는다. 소비자는 필요한 계산 결과를 소유한 객체의 알림을 구독한다. 알림 중 동일 객체를 다시 변경하는 흐름과 다중 스레드 편집은 지원 범위가 아니다.

직선으로 Route를 구성하고 Tracer로 이동하는 코드는 [사용 예시](Usage.md)에서 다룬다.

## 구현 범위

Project-Index의 연결·앵커·경로 모델을 기준으로 Navigation, 평면 구간, NodePin·SegmentPin·Hold·Clip·SegmentView·Route를 제공한다. Tracer는 Route 추적과 연결 구간 주행을 지원하고, Wheel은 분기 예약과 이동 실패 기준을 관리한다. 구간은 Shaper의 항목이 없으면 직선이다. QuadraticBezierShaper·CubicBezierShaper는 항목의 Handle을 Hinge 점열로 바꾸고, OffsetShaper는 다른 구간의 옆을 따라가는 점열을, JoinShaper는 두 구간의 끝을 매끄럽게 잇는 점열을 만든다. 모든 구간은 Hinge의 점열이며, 조회는 그 직선 조각을 사용한다. Unity에 의존하지 않으며 System.Numerics의 벡터·쿼터니언과 Infrastructure의 Transform2D·Transform3D를 사용한다.

Solid는 노드와 구간만 제공하며, 3차원용 Shaper는 아직 없으므로 내장 기능으로는 직선만 만든다. 경로와 Pin·Clip은 좌표 형식과 무관한 공통 `Route<P, R>`·`SegmentPin<P, R>`·`Clip<P, R>`을 그대로 쓴다.

공통 `Segment<P, R>`는 연결·편집·갱신과 점열의 조회를 맡고, 공간마다 있는 ISegmentSpace 구현이 거리·회전·보간을 계산한다. 경로 탐색은 Navigation의 BFS·DFS·DijkstraPathfinder와 Geometry의 AStarPathfinder&lt;TPosition&gt;를 제공한다. 공통 Route와 `Route<P, R>`는 DijkstraPathfinder를 기본으로 끝점 사이의 경로를 구성하고, Planar.Route는 제네릭 구현을 상속하면서 기본 탐색기를 A*로 지정한다. Pin·Hold·Clip·Route의 공통 제네릭 구현이 원본 Geometry 계약에 공간 조회를 위임하며 Planar 타입은 평면 입력 제한과 편의 API를 제공한다. 노드·구간은 외부 속성 저장소 IPropertySubject를 지원한다. Circular Shaper, 3차원 곡선, 원본 변경에 따른 자동 재탐색은 후속 범위이다.

World 구조는 ECS World와 두 Agency, Adaptor를, 저장은 Save System을 제공한다. 내장 Kind는 위의 평면 객체 전부와 3차원 노드·직선·Handle이며, 3차원 Hold·Route·Tracer의 Kind와 Geometry `Path<P>`의 저장은 후속 범위이다.
