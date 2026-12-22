# RouteSystem

RouteSystem은 원본 그래프의 특정 위치와 부분 구간을 참조하고, 방향이 있는 구간 목록을 하나의 경로로 조회한다.

## 목차

- 공통 제네릭 구현
- Pin과 Hold
- Clip
- SegmentView와 Route
- Route 끝점 편집
- 말단 조회와 Tracer
- Wheel과 분기 예약
- 통신과 수명
- 위치에서 구간 내 거리 조회

## 공통 제네릭 구현

`IPin<P>`는 위치 조회를 제공하며 `NodePin<P>`, `SegmentPin<P, R>`, `Hold<P, R>`는 같은 P의 Geometry 노드로 연결할 수 있다. `Clip<P, R>`와 `Route<P, R>`는 읽기 전용 계약인 `IReadOnlySegment<P, R>`를 구현한다. 둘의 모양은 원본에서 나오므로 Shaper의 항목을 갖지 않는다. 원본의 위치·회전 조회에 위임하므로 공통 구현은 Vector2나 각도 표현에 의존하지 않는다. Hold의 Anchor는 `IPin<P>`이다.

Planar의 NodePin·SegmentPin·Hold·Clip·Route는 이 공통 구현에 Vector2·float를 지정하여 상속한다. 평면 입력 검사, 평면 Pin 생성과 Transform2D 조회를 유지한다. Planar.Segment와 Planar.Clip을 함께 받는 소비자는 Planar.IReadOnlySegment로 받는다.

비제네릭 IHold·IRoute·INodePin·ISegmentPin·IClip은 공통 참조·의존성 검사·말단 조회와 기존 소비자를 위해 유지한다. 별도의 제네릭 IHold·IRoute는 추가하지 않는다. 그룹에서 구체 구현체를 받는 규칙은 [그룹 컨테이너](Groups.md)를 따른다.

## Pin과 Hold

NodePin은 원본 노드의 위치를, SegmentPin은 원본 구간의 Location 위치를 따른다. 둘 다 노드이므로 별도 구간을 연결할 수 있다. Pin을 원본에 붙이는 Connect·Disconnect는 그래프 끝점의 ConnectNode·DisconnectNode와 구분한다.

Hold는 자신이 소유한 Pin을 통해 위치를 따른다. 노드와 구간 사이를 옮길 때 필요한 Pin으로 교체하며 이전 Pin은 폐기한다. 같은 종류의 앵커 이동에서는 Pin을 재사용한다. Hold는 Pin을 소유하지만 Pin이 가리키는 원본은 소유하지 않는다.

IsValid는 현재 앵커에서 유효한 위치를 얻을 수 있는지를 나타낸다. 앵커가 없거나 Location이 범위를 벗어나면 유효하지 않으며, Position에는 마지막으로 계산한 값이 남는다. 소비자는 IsValid를 함께 확인해야 한다. 앵커 또는 형상이 다시 유효해지면 갱신 알림으로 위치를 회복한다.

## Clip

Clip은 두 SegmentPin 사이를 하나의 구간으로 제공한다. 양끝 Pin이 같은 원본 구간을 가리킬 때 SegmentSource가 결정된다. Clip에 원본을 별도로 연결하는 API는 없다. 두 핀의 실제 From 기준 거리로 Clip.IsForward와 길이를 계산한다. 핀의 IsForward 값이 같거나 다른지만으로 Clip 방향을 결정하지 않는다.

Clip을 정방향으로 조회하면 자신의 From Pin에서 To Pin을 향하고, 역방향이면 To Pin에서 From Pin을 향한다. 원본에 대한 Clip 방향과 조회 방향을 조합하여 원본 위치와 회전을 구한다. 원본 불일치, 유효하지 않은 위치 또는 같은 위치의 핀은 유효하지 않은 Clip을 만든다. 핀을 옮기거나 재연결하여 회복할 수 있다. Clear는 끝점 연결을 비우며 핀과 원본을 폐기하지 않는다.

## SegmentView와 Route

공통 SegmentView는 Geometry.IReadOnlySegment 타입의 Source와 IsForward를 보유하는 불변 값이다. 기존 Planar.SegmentView도 유지하며 Source를 Planar.IReadOnlySegment로 제한한다. 두 네임스페이스를 함께 가져오면 별칭이나 전체 이름으로 구분한다. IsForward는 Source의 방향을 따를지를 나타낸다. EventHub나 별도 수명이 없으며 경로 편집 기능도 없다.

비제네릭 RouteSystem.Route는 Geometry의 읽기 전용 구간 계약과 View 관리·끝점 편집·구독·수명·Properties·TraversalOptions를 제공한다. `Route<P, R>`는 이를 상속하여 P·R 타입 검사와 위치·회전 조회를 추가한다. Planar.Route는 제네릭 구현을 상속하며 평면 타입 검사와 기본 A* 탐색기를 제공한다. Views는 IReadOnlyList<ISegmentView>이며 입력 View의 Source·IsForward를 스냅샷으로 저장한다.

Append는 앞이나 뒤에 View를 추가하고 입력의 Source·IsForward를 불변 스냅샷으로 저장한다. Remove는 지정한 Source가 경로의 맨 앞 또는 맨 뒤에 있을 때 한 View를 제거한다. 양쪽 모두 같은 Source이면 앞쪽을 먼저 제거한다. 경로 길이는 각 View의 길이를 합산하고, 같은 Source가 반복되어도 하나의 구독을 유지하여 한 번의 원본 갱신으로 다시 계산한다.

Planar의 Route와 Clip은 `IReadOnlySegment<Vector2, float>`로 조회할 수 있다. NodePin·SegmentPin·Hold도 `INode<Vector2>`로 사용할 수 있으므로 소비자가 구체 클래스에 의존하지 않고 위치와 연결을 조회할 수 있다.

Views가 있으면 From·To는 첫 View와 마지막 View의 방향에서 결정된다. Nodes는 원본 구간들의 노드를 참조 기준으로 중복 없이 열거한다. 수동 View 편집 후에는 이 목록에서 끝점을 다시 유도하며 마지막 View를 제거하면 양끝도 비운다. 목록 순서와 연결 가능성은 호출자가 구성하며 Append는 인접 View의 연속성을 강제하지 않는다. 정확한 구간 경계에서는 현재 조회 방향으로 먼저 도달한 View의 회전을 반환한다.

Clip과 Route는 TraversalOptions를 기본값 Both로, CostPerUnit을 기본값 1로 독립 보관한다. 자신의 From→To가 Forward이며 원본 옵션이나 SegmentView·Clip의 원본 방향에서 자동 환산하지 않는다. 원본이 Blocked이어도 Clip·Route의 공간 조회는 가능하고, Clip을 통한 탐색은 Clip 자신의 옵션을 따른다. Route는 원본 노드의 Segments에 자동 등록하지 않으므로 Views에 넣는 것만으로 탐색 가능한 새 간선이 생기지는 않는다.

## Route 끝점 편집

IRoute는 `bool TryConnectNode(ConnectionSide side, INavNode node)`를 제공한다. ConnectNode는 같은 연결을 수행하되 도달할 경로가 없으면 InvalidOperationException을 던진다. 두 API 모두 끝점 교체 시 반대쪽 끝점을 유지하고 From→To 전체를 다시 탐색한다. From을 바꾸면 새 From에서 기존 To로 탐색한다.

| 생성자 | 탐색기 선택 |
| --- | --- |
| RouteSystem.Route() | DijkstraPathfinder |
| `RouteSystem.Route<P, R>()` | PathfinderAdapter로 감싼 DijkstraPathfinder |
| `RouteSystem.Route<P, R>(IPathfinder<P>)` | 지정한 위치 타입 탐색기 |
| RouteSystem.Planar.Route() | AStarPathfinder&lt;Vector2&gt;(Vector2.Distance) |
| RouteSystem.Route(IPathfinder) | Navigation 탐색기 |
| RouteSystem.Planar.Route(IPathfinder&lt;Vector2&gt;) | 위치 타입이 지정된 탐색기 또는 PathfinderAdapter&lt;Vector2&gt; |

기본 제공자는 생성자에서 선택하며 노드 타입을 보고 실행 중 탐색기를 바꾸지 않는다. Planar 기본 A*의 최단 경로 보장에는 거리 휴리스틱이 실제 남은 비용을 과대평가하지 않아야 한다는 조건이 있다. CostPerUnit이 1보다 작은 구간처럼 거리보다 비용이 작은 구간을 사용하면 조건에 맞는 탐색기나 DijkstraPathfinder를 명시적으로 전달한다.

| 상태와 요청 | 결과 |
| --- | --- |
| 빈 Route에 첫 끝점 연결 | 지정한 끝점만 보관, 탐색 없음 |
| 반대쪽 끝점 연결 | 양끝 사이의 경로 탐색 |
| 점유된 끝점을 다른 노드로 연결 | 전체 경로 재탐색 후 교체 |
| 현재 끝점에 같은 노드 연결 | 성공, 탐색·알림 없음 |
| 출발점=도착점 | 양끝이 같은 노드, 빈 Views, Length=0 |
| 한쪽 DisconnectNode | Views를 비우고 반대쪽 끝점만 유지 |
| Clear·ClearNodes | Views·양쪽 끝점·구독을 모두 비움 |

Views가 없는 상태에서도 저장된 끝점을 Nodes에 포함한다. IsIsolated는 Views와 양끝이 모두 없을 때만 true이다. 길이 0 상태의 Planar 공간 조회는 기존 규칙대로 false를 반환한다. DisconnectNode(node)는 해당 노드와 일치하는 끝점을 해제하고 양끝이 같은 노드이면 둘 다 제거한다. null·무관한 노드나 이미 빈 쪽의 해제는 아무 변화가 없다.

TryConnectNode가 false를 반환하거나 탐색·결과 검증이 실패하면 기존 끝점·Views·길이·구독을 보존한다. 탐색 결과는 요청한 양끝·연속성·구간 타입·통행 방향·의존 순환을 검사한 뒤 반영한다. null 노드·미정의 side·폐기 또는 호환되지 않는 노드는 인자 오류이며, 폐기된 Route의 끝점 편집은 ObjectDisposedException이다. 입력이나 탐색기 오류를 도달 불가 false로 숨기지 않는다.

연결 성공은 상태와 구독을 완성한 뒤 Connect|Shape를, 기존 끝점·경로 교체는 Connect|Disconnect|Shape를 한 번 발행한다. 해제는 Disconnect|Shape이며 무변경 요청은 알리지 않는다. 관찰자 예외는 호출자에게 전달하지만 이미 완료된 경로는 유지한다. 원본 형상은 계속 따라가되 원본 연결·통행 옵션 변경에 따른 자동 재탐색은 수행하지 않는다. 탐색·편집 도중 그래프 변경과 재진입 편집은 지원하지 않는다.

기존 IRoute 직접 구현자는 TryConnectNode 계약을 추가해야 한다. 공통과 Planar 네임스페이스를 함께 가져오는 소비자는 Route 타입을 별칭이나 전체 이름으로 구분한다.

## 말단 조회와 Tracer

Route의 TryGetTerminalSegment는 Route 기준 Location을 실제 말단 Segment와 그 Segment 기준 Location으로 변환한다. 중첩 Route의 View 방향과 Clip의 시작·끝을 모두 반영한다. 힌트를 받는 오버로드의 hintIndex와 반환 index는 Route의 From에서부터 세는 말단 구간 순번이다. 같은 Segment가 여러 번 등장하면 각각 다른 순번을 갖는다. 힌트가 오래되었거나 범위를 벗어나도 일반 조회와 같은 결과를 반환한다. 빈 경로나 범위 밖 위치에서는 false, null Segment, 기본 Location, index -1을 반환한다.

`ITracer<TPosition, TRotation>`은 Route, 현재 말단 Segment, Location, IsForward, Wheel과 상태를 제공한다. PlaceOnRoute는 Route 기준 위치에서 시작하고, PlaceOnSegment는 지정한 말단 위치에서 Segment 기준 주행을 시작한다. 배치가 실패하면 기존 위치를 보존한다. RouteLocation은 위치 기준과 관계없이 Route에서의 자리이다. TryGetTransform으로 현재 위치와 회전을 읽는다. 모든 구간이 Hinge의 점열이므로 Tracer는 마지막에 있던 직선 조각을 기억하고 다음 조회에서 그 조각을 먼저 확인한다. 같은 조각 안에서 이어지는 조회는 점열의 길이와 관계없이 바로 답을 얻는다.

| 위치 기준(LocationBasis) | Route를 추적할 때 | Route 폐기 또는 현재 뷰 제거 |
| --- | --- | --- |
| Route | 보관한 Route 기준 Location을 현재 경로에서 해석한다. | Route와 위치가 유효하면 새 말단을 찾고, 위치 기준을 잃으면 Derailed가 된다. |
| Segment | 현재 말단과 말단 기준 Location을 보관한다. 앞선 구간이 길어져도 말단 내 위치를 유지한다. | 말단이 유효하면 그 위치에서 Rolling으로 전환한다. |

USM의 첫 Selector는 유효한 말단을 가진 OnTrack과 Derailed를 구분한다. OnTrack의 두 번째 Selector는 Route를 따라가는 Tracking과 연결 구간을 따라가는 Rolling을 구분한다. IsForward는 Tracking 중에는 Route, Rolling 중에는 말단의 방향이다. 값을 뒤집으면 같은 위치에서 반대쪽을 바라본다.

Move는 유한한 0 이상의 거리를 받아 한 번에 여러 구간을 진행하고 성공 여부와 실제 종료 상태, 남은 거리를 돌려준다. 정상적인 Route 끝과 출구 없는 말단 끝에서는 성공하며 초과 거리만 남는다. Wheel의 기본값 Derailed(0)는 Segment 기준에서 Rolling을 허용한다. TrackingFailure(1)는 Tracking을 계속할 수 없는 지점에서 실패하고 유효한 위치를 보존한다. 이미 Rolling인 상태에서는 요청한 거리 전체가 남는다.

DetachRoute는 해당 트레이서의 Route 참조를 해제한다. 같은 Route를 쓰는 다른 트레이서는 계속 추적한다.

Derailed가 된 트레이서는 궤도에서 마지막으로 가졌던 자세를 유지하며, TryGetTransform이 그 자세를 돌려준다. SetTransform은 트레이서를 궤도에서 내려 지정한 자세에 둔다. 한 번도 자세를 가진 적이 없는 트레이서만 TryGetTransform이 false를 반환한다. PlaceOnRoute나 PlaceOnSegment로 다시 궤도에 올린다.

망 전체의 트레이서는 ECS World가 같은 규칙으로 움직인다. 방법은 [Tracer 이동](../World/01.%20Structure.md#tracer-이동)을 따른다.

## Wheel과 분기 예약

Rolling에서 Wheel은 접점에서 나갈 수 있는 구간을 연결 순서대로 열거한다. 들어온 구간을 제외하고, 양끝 연결과 출발 방향의 TraversalOptions, 진입 위치를 확인한다. 연결된 Clip으로 들어가면 트레이서의 Segment는 실제 말단을 가리키고, Wheel은 Clip의 반대쪽 Pin에서 다음 출구를 찾는다. 단일 출구이면 그대로 진행한다. 분기에서는 ReservedRoutes에 넣은 인덱스를 FIFO로 사용한다. 예약은 실제로 분기를 통과한 경우에만 한 개 소비한다.

유효한 예약이 없으면 진입 방향과 각 후보의 진출 방향 사이의 최소 각도를 고른다. 동률은 앞선 후보, 측정 가능한 각도가 하나도 없으면 후보 0을 선택한다. Planar는 접점의 도 단위 회전을 사용한다. 다른 회전 표현은 Tracer 생성자에 두 회전 사이의 각도를 구하는 함수를 전달할 수 있다.

## 통신과 수명

각 객체는 자신이 참조하는 원본의 EventHub를 구독한다. RouteEvents는 Navigation 플래그와 같은 연결·형상·Traversal = 16 비트를 사용하며 Location = 8을 유지한다. All은 이 비트를 모두 포함한다. SegmentPin의 Location 편집은 Location과 Shape를 함께 알린다. Route·SegmentPin의 형상 갱신 구독은 연결·형상 변경만 받으므로 원본 Traversal 변경은 파생 Shape 알림으로 전달되지 않는다. 재연결 시 이전 원본 구독을 해제하며, 이후 이전 원본의 갱신이나 폐기는 영향을 주지 않는다.

원본의 폐기는 그 원본을 참조하는 Pin·Clip·Route와 Pin을 소유한 Hold의 수명에 전파된다. 반대로 참조 객체를 폐기해도 원본은 폐기하지 않는다. 원본 노드와 구간의 단순 연결 해제는 원본 폐기와 다르며, Pin·Clip은 살아 있는 상태에서 유효성을 잃었다가 회복할 수 있다.

Route는 사용 중인 Source 구간을 구독하고, Views 없이 끝점만 보관하는 동안에는 해당 노드의 폐기를 구독한다. 끝점을 비우거나 View 경로로 교체하면 이전 단독 끝점 구독을 해제한다. 의존 순환 검사는 공통 Geometry에서 수행하며 View 없는 Route의 저장된 끝점도 포함한다.

Pin·Hold·Clip은 기반 클래스의 객체별 Properties를 사용하고 Route도 독립 저장소를 지연 생성한다. 원본과 공유하지 않으며 Properties 편집은 자동 알림을 발행하지 않는다. 원본 폐기로 연쇄 Dispose되더라도 각 Properties의 내용과 페이로드는 유지된다. 폐기 후 저장소 접근과 정리는 사용자 책임이다.

## 위치에서 구간 내 거리 조회

제네릭 Clip·Route의 TryGetLocation은 호출 대상 자체의 Location을 반환한다. Clip은 자신의 From Pin에서부터, Route는 자신의 From에서부터 거리를 센다. 결과의 isForward·kind 변환은 이 거리를 기준으로 적용한다.

검색 범위를 각 말단 구간의 From 기준 거리로 변환하고, 말단 조회가 반환한 공간 오차의 제곱을 비교한다. 원본 전체에서 고른 단일 후보를 Clip 범위로 거르는 방식은 사용하지 않는다. 따라서 자기 교차하는 원본의 첫 후보가 Clip 밖에 있어도 내부의 다른 후보를 찾는다. 역방향 View·Clip에서는 하위 검색 순서도 반전하여 호출 대상의 검색 순서를 유지한다. 같은 Segment의 반복과 중첩 Route도 각각의 등장 위치로 취급한다.

기본 조회의 동률은 호출 대상의 From 기준 첫 위치이며 반환 방향과 무관하다. 범위 조회는 지정한 startDistance에서 endDistance로 향하는 순서를 사용한다. 호출별 허용 오차가 없으면 Clip·Route 자신의 Epsilon을 사용하고, 선택한 허용 오차를 말단 조회에 전달한다. 연결·형상·Pin 위치 변경 이후에는 갱신된 구간 범위를 조회한다.
