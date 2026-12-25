# GeoSystem 사용 예시

노드 이동, Pin·Clip 조절과 Route 위 이동을 직접 확인하려면 [GeoSystem 시각화 예제](../../../../samples/03-Services/GeoSystem/README.md)를 실행한다.

평면 직선을 만든 뒤 일부 구간을 Clip으로 참조하고 Route에 넣는 예시이다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;

using var from = new Node(Vector2.Zero);
using var to = new Node(new Vector2(10f, 0f));
using var line = new Segment(from, to);
using var start = new SegmentPin(line, new Location(0.2f, LocationKind.Rate));
using var end = new SegmentPin(line, new Location(0.8f, LocationKind.Rate));
using var clip = new Clip(start, end);
using var route = new Route();
route.Append(new SegmentView(clip));

// Starts at the clip's To pin and travels toward its From pin.
if (route.TryGetTransform(new Location(1f, isForward: false), out var pose))
{
    // Position = (7, 0), Rotation = 180 degrees.
}

to.Position = new Vector2(20f, 0f);
// The clip and route now have length 12.
route.ClearNodes();
// The line and its endpoints remain connected.
```

공간 구현과 무관한 소비자는 같은 line을 제네릭 계약으로 받는다. 위치 조회에는 TPosition만 필요하며 회전까지 조회할 때 TRotation을 추가한다.

```csharp
IReadOnlySegment<Vector2> positions = line;
positions.TryGetPosition(new Location(0.5f, LocationKind.Rate), out var position);

IReadOnlySegment<Vector2, float> segment = line;
if (segment.TryGetTransform(new Location(1f), out var point, out var rotation))
{
    // point is Vector2; rotation is a float angle in degrees.
}
```

`Node<TPosition>`와 `Segment<TPosition, TRotation>`는 공통 기본 구현이다. 새로운 좌표계는 ISegmentSpace를 구현하여 Segment의 생성자로 넘기고, 모양이 다른 구간은 Shaper를 구현하여 만든다. 조회는 Segment가 Hinges에서 계산한다. 구간 인터페이스를 직접 구현할 수도 있으며, 직접 구현자는 TryGetLocation의 두 오버로드를 모두 제공한다.

3차원에서도 같은 방식으로 직선을 만들고 경로로 잇는다. 경로와 Pin은 공통 제네릭 구현을 쓴다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

using var start = new Solid.Node(Vector3.Zero);
using var corner = new Solid.Node(new Vector3(4f, 0f, 0f));
using var end = new Solid.Node(new Vector3(4f, 0f, 3f));
using var first = new Solid.Segment(start, corner);
using var second = new Solid.Segment(corner, end);

using var path = new Route<Vector3, Quaternion>();
path.ConnectNode(ConnectionSide.From, start);
path.ConnectNode(ConnectionSide.To, end);
using var pin = new SegmentPin<Vector3, Quaternion>(path, new Location(1f, isForward: false));
// path.Length = 7, pin.Position = (4, 0, 2).

end.Position = new Vector3(4f, 0f, 5f);
// path.Length = 9, pin.Position = (4, 0, 4).
```

실제 좌표에서 구간 내 거리를 찾을 때는 TryGetLocation을 사용한다. 다음 예시는 길이가 10인 직선에서 From으로부터 2만큼 떨어진 좌표를 조회한다.

```csharp
using var origin = new Node(Vector2.Zero);
using var destination = new Node(new Vector2(10f, 0f));
using var segment = new Segment(origin, destination);
var target = new Vector2(2f, 0f);

segment.TryGetLocation(target, out var forward);
// forward = Distance 2, IsForward true.
segment.TryGetLocation(target, out var backwardRate,
    isForward: false, kind: LocationKind.Rate);
// backwardRate = Rate 0.8, IsForward false; both results identify the same position.

segment.TryGetLocation(new Vector2(1.875f, 0f), 2f, 8f,
    out var bounded, out var errorSquared, epsilon: 0.125f);
// bounded = Distance 2; errorSquared = 0.015625.
```

검색 범위는 항상 구간 From 기준 실제 거리이다. 시작·끝을 뒤집으면 같은 오차의 후보를 선택하는 검색 순서가 바뀐다. 결과의 isForward만 바꾸는 것은 후보 선택에 영향을 주지 않는다. Clip·Route에서도 해당 객체 자체의 범위와 Location을 사용한다.

구간의 모양을 바꿀 때는 Shaper로 항목을 만들어 구간에 넣는다. 항목은 그 구간에만 쓰는 수치 설정과 절대 위치 Handle을 가진다. 다음 예시는 이차 베지어를 만든 뒤 제어점을 이동하고 직선으로 되돌린다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;

using var from = new Node(Vector2.Zero);
using var to = new Node(new Vector2(6f, 0f));
using var handle = new ControlHandle(new Vector2(3f, 4f));
var entry = new QuadraticBezierShaper().CreateEntry();
entry.Values[ShaperValues.TargetSegmentLength] = 0.25f;
entry.Handles.Add(handle);
using var curve = new Segment(from, to, entry);

handle.Position = new Vector2(3f, 2f);
// Length, spatial queries, and dependent pins are already updated here.
curve.TryGetTransform(new Location(0.5f, LocationKind.Rate), out var pose);

curve.ShaperEntry = null;
// It is the straight line from (0, 0) to (6, 0) now, and its connections are still there.
curve.ShaperEntry = entry;
// The entry has kept its inputs, so the curve is back.
```

Shaper 하나로 항목을 여러 개 만들어 구간마다 하나씩 넣는다. 항목 하나를 두 구간에 넣을 수는 없다. CubicBezierShaper는 Handle 2개를 순서대로 받는다. 필요한 Handle 수가 맞지 않으면 Length는 0이고 Try 조회가 실패하며, 입력을 갖추면 즉시 회복한다. 나눈 자리는 Hinges로 읽는다. Handle의 소유권은 호출자에게 있으므로 여러 항목이 공유할 수 있다. 노드 이동은 형상의 끝점을 갱신하고 중간 Handle의 절대 위치는 유지한다.

다른 구간의 옆을 따라가는 선은 OffsetShaper로 만든다. 거리는 기준 구간을 따라 재고, 옆 거리는 오른쪽이 양수이다.

```csharp
using var start = new Node(Vector2.Zero);
using var finish = new Node(new Vector2(10f, 0f));
using var baseline = new Segment(start, finish);
using var offset = new OffsetShaper(baseline);

using var left = new Node();
using var right = new Node();
var beside = offset.CreateEntry();
beside.Values[OffsetShaper.From] = 2f;
beside.Values[OffsetShaper.To] = 8f;
beside.Values[OffsetShaper.FromSide] = 1f;
beside.Values[OffsetShaper.ToSide] = 3f;
using var border = new Segment(left, right, beside);
// The shaper puts left to (2, -1) and right to (8, -3).

finish.Position = new Vector2(0f, 10f);
// The border follows: left = (1, 2), right = (3, 8).

foreach (var hinge in border.Hinges) Draw(hinge.Position);
```

Draw는 소비자가 제공하는 함수이다. 여러 선이 끝 노드를 함께 쓰는 규칙은 [Geometry](Domain/Geometry.md#끝-노드)를 따른다.

두 구간의 끝을 매끄럽게 잇는 곡선은 JoinShaper로 만든다. 곡선의 양끝 노드는 직접 정한다.

```csharp
using var west = new Segment(new Node(new Vector2(-20f, 0f)), new Node(new Vector2(-5f, 0f)));
using var north = new Segment(new Node(new Vector2(0f, 5f)), new Node(new Vector2(0f, 20f)));
using var join = new JoinShaper(west, ConnectionSide.To, north, ConnectionSide.From);

using var turn = new Segment((Node)west.To, (Node)north.From, join.CreateEntry());
join.TryGetCorner(west.To.Position, north.From.Position, out var corner);
// The curve turns at corner = (0, 0): a quarter of a circle around (-5, 5).
```

객체의 결과를 관찰할 때는 해당 객체의 EventHub에 리스너를 등록한다. GeoEvents는 복합 값이므로 마스크로 확인한다.

```csharp
var listener = new object();
route.EventHub.Connect(listener).OnUpdatedWhere(
    flags => (flags & (int)BlackThunder.GeoSystem.Navigation.GeoEvents.Shape) != 0,
    () => ObserveLength(route.Length));

// Release the subscription when the consumer no longer needs it.
route.EventHub.Disconnect(listener);
```

ObserveLength는 소비자가 제공하는 콜백이다. 전체 의존 관계의 갱신 완료를 원본 Node의 알림에서 추정하지 말고, 사용할 Route·Clip 등의 결과 알림을 구독한다.

통행 방향과 목표를 지정하여 탐색할 수 있다. 다음 예시의 직선 Length는 유클리드 거리이므로 A* 휴리스틱으로 Vector2.Distance를 사용한다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;

using var origin = new Node(Vector2.Zero);
using var destination = new Node(new Vector2(10f, 0f));
using var road = new Segment(origin, destination);
road.TraversalOptions = TraversalOptions.Forward;
origin.Properties.Add("name", "Origin");

var search = new AStarPathfinder<Vector2>(Vector2.Distance);
if (search.TryPathfind(origin, new[] { destination }, out var path))
{
    var current = path.From;
    foreach (var arrow in path.Arrows)
    {
        // Each arrow refers to the traversed segment and its destination node.
        current = arrow.To;
    }
    // With origin among the targets, Arrows is empty and current remains origin.
}

IPathfinder cheapest = new DijkstraPathfinder();
bool reverse = cheapest.TryPathfind(destination, new[] { origin }, out var reversePath);
// reverse is false and reversePath is null under Forward-only traversal.
road.TraversalOptions = TraversalOptions.Both;
reverse = cheapest.TryPathfind(destination, new[] { origin }, out reversePath);
// The new search now succeeds. Existing path results keep their references and order.

origin.Dispose();
string name = origin.Properties.Get<string>("name");
origin.Properties.Remove("name");
// Dispose does not clear Properties or dispose its values; the caller manages cleanup.
```

구간 수가 적은 경로에는 BfsPathfinder, 열거 순서의 첫 경로에는 DfsPathfinder를 사용한다. 임의 비용 그래프에서는 거리 휴리스틱이 실제 비용을 과대평가하지 않는지 확인하고, 추정 근거가 없으면 0을 반환하거나 DijkstraPathfinder를 사용한다. 상세 계약은 [경로 탐색](Domain/Pathfinding.md)을 참고한다.

Route의 끝점을 연결하면 경로를 찾아 Views로 반영한다. 경로 교체가 실패하면 기존 결과를 유지한다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.Geometry;
using Route = BlackThunder.GeoSystem.RouteSystem.Planar.Route;

using var a = new Node(Vector2.Zero);
using var b = new Node(Vector2.UnitX);
using var c = new Node(new Vector2(2f, 0f));
using var isolated = new Node(new Vector2(5f, 0f));
using var ab = new Segment(a, b);
using var bc = new Segment(b, c);
using var journey = new Route(); // Planar defaults to A* with Vector2.Distance.
journey.ConnectNode(ConnectionSide.From, a); // No search until both endpoints exist.
bool connected = journey.TryConnectNode(ConnectionSide.To, c);
// connected = true, From = a, To = c, Views = [ab, bc].

bool replaced = journey.TryConnectNode(ConnectionSide.To, isolated);
// replaced = false; the previous a-to-c route remains intact.
journey.DisconnectNode(ConnectionSide.To);
// From = a, To = null, Views is empty.
journey.ConnectNode(ConnectionSide.To, b);
// The entire a-to-b route is searched again.

using var custom = new Route(new PathfinderAdapter<Vector2>(new DijkstraPathfinder()));
using var common = new BlackThunder.GeoSystem.RouteSystem.Route(); // Defaults to DijkstraPathfinder.
```

원본 노드의 Segments에는 journey 자체를 추가하지 않는다. 수동 Append·Remove로 View 목록을 편집할 수도 있으며, 기존의 자동 형상 갱신과 Properties·TraversalOptions 계약은 그대로 적용된다.

## Tracer로 Route에서 연결 구간으로 이동

[Tracer와 Wheel 시각화 예제](../../../../samples/03-Services/GeoSystem/README.md#tracer와-wheel)에서 두 위치 기준을 비교하고 분기 예약을 직접 실행할 수 있다.

앞 예제의 Planar Route와 제네릭 RouteSystem 타입을 함께 사용한다. Segment 기준은 Route가 정리되어도 현재 말단을 보관한다. 분기 예약 1은 다음 분기의 두 번째 출구를 뜻한다.

```csharp
var tracer = new BlackThunder.GeoSystem.RouteSystem.Tracer<Vector2, float>();
var basis = BlackThunder.GeoSystem.RouteSystem.LocationBasis.Segment;
if (tracer.PlaceOnRoute(journey, new Location(0f), basis))
{
    tracer.Wheel.ReservedRoutes.Enqueue(1);
    tracer.DetachRoute();
    bool moved = tracer.Move(5f, out var endState, out var remaining);
    if (tracer.TryGetTransform(out var position, out var rotation))
        System.Console.WriteLine($"{moved} {endState} {position} {rotation} {remaining}");
}
```

[상위 구성](README.md)

## 제네릭 Route와 그룹

평면 Geometry도 공통 제네릭 Route·Hold와 그룹에 그대로 등록할 수 있다. 원소는 호출자가 소유하고 그룹은 등록만 관리한다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

using var from = new Planar.Node(Vector2.Zero);
using var to = new Planar.Node(new Vector2(10f, 0f));
using var line = new Planar.Segment(from, to);
using var hold = new Hold<Vector2, float>();
using var route = new Route<Vector2, float>();
hold.MoveTo(line, new Location(3f));
route.Append(new SegmentView(line));

using var geometry = new GeoGroup<Vector2, float>();
using var services = new RouteGroup<Vector2, float>();
geometry.AddNode(from);
geometry.AddNode(to);
geometry.AddSegment(line);
services.AddHold(hold);
services.AddRoute(route);
geometry.AddGroup(services);

// Direct geometry membership contains two nodes; recursive enumeration includes the hold.
foreach (var node in geometry.EnumerateNodes())
{
    Vector2 position = node.Position;
}

IReadOnlyGeoGroup<Vector2, float> routeView = services;
// routeView.Nodes and routeView.Segments expose the registered hold and route.
route.Dispose();
// services.Routes is now empty; line and its endpoints remain alive.
```

조회·편집 인터페이스와 공유·중첩·수명 규칙은 [그룹 컨테이너](Domain/Groups.md)를 따른다.

## Linear Network Creator

외부 입력에서 현재 감지 결과를 갱신하고, Begin으로 생성을 시작한다. Update는 상태만 갱신하고 TryConfirm이 노드·구간을 확정한다. 다음 예시는 Geometry 네임스페이스를 사용하며 평면 타입에 별칭을 지정한 경우이다.

```csharp
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using PlanarNode = BlackThunder.GeoSystem.Geometry.Planar.Node;
using PlanarSegment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

var detection = new Detection<Vector2>(Vector2.Zero);
using var group = new GeoGroup<Vector2, float>();
using var creator = new LinearGeometricNetworkCreator<Vector2>(
    () => detection,
    (Detection<Vector2> hit, out INode<Vector2> node) =>
    {
        node = new PlanarNode(hit.Position);
        return true;
    },
    (INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> segment) =>
    {
        segment = new PlanarSegment(
            (BlackThunder.GeoSystem.Geometry.Planar.INode)from,
            (BlackThunder.GeoSystem.Geometry.Planar.INode)to);
        return true;
    });

creator.Begin();
Confirm();
detection = new Detection<Vector2>(new Vector2(5, 0));
creator.Update();
Confirm();
creator.Finish();

void Confirm()
{
    if (!creator.TryConfirm(out var result)) return;
    if (result.IsNewNode) group.AddNode(result.Node);
    if (result.Segment != null) group.AddSegment((IReadOnlySegment<Vector2, float>)result.Segment);
}

// The caller owns confirmed objects; the creator and group do not dispose them.
foreach (var segment in group.Segments.ToArray()) segment.Dispose();
foreach (var node in group.Nodes.ToArray()) node.Dispose();
```

기존 노드를 선택하려면 Detection의 node 인자에 전달한다. 구간 위의 Pin·Hold를 만드는 Factory는 Detection.Segment.TryGetLocation으로 위치를 해석한다. Factory를 넘긴 Creator는 구간을 스스로 나누지 않는다. 취소와 실패·소유권 규칙은 [Network Creator](Domain/NetworkCreators.md)를 따른다.

그린 것을 되돌리거나 문장으로도 고치려면 Factory 대신 편집기를 넘긴다. 쓰는 방법은 다음 절에 있다.

## 문장으로 편집하고 되돌리기

[GDL](GDL.md)의 글을 편집기에서 실행한다. 화면에 그릴 목록은 Added와 Removed로 맞춘다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;

using var editor = new GdlEditor<Vector2>(new PlanarGdlSpace());
editor.Added += Show;
editor.Removed += Hide;
editor.Selection = () => selectedObjects;

editor.Run(@"
    DEFINE point p0 AS (0, 0)
    DEFINE point p1 AS (10, 0)
    DEFINE line  a  FROM p0, p1 WITH quadratic((5, 4))
");

try
{
    // Nothing of a text is done when one of its sentences fails.
    editor.Run("MOVE p1 TO (12, 0) MOVE nobody TO (0, 0)");
}
catch (GdlException error)
{
    ShowMistake(error.Line, error.Column, error.Message);
}

editor.Run("DROP selected");
editor.Undo();                                  // the same objects are back

var line = (Segment)editor.Find("a")[0];
```

같은 편집기에 마우스로 그린다. 누를 때마다 문장이 되고, 선의 중간을 누르면 선이 나뉜다.

```csharp
using var creator = new LinearGeometricNetworkCreator<Vector2>(() => detection, editor);
creator.Begin();

void OnPointerPressed(bool isSpecialKeyDown)
{
    creator.IsAttaching = isSpecialKeyDown;     // only attach a point to a line, and do not split it
    creator.TryConfirm(out _);
}
```

이름으로 객체를 찾는 Find는 묶음도 찾으므로 목록을 돌려준다.

## 마우스로 고르고 옮기기

같은 편집기에 GdlManipulator를 연결하고 포인터의 움직임을 그대로 전한다. 놓을 때 문장 하나가 실행되므로 되돌리기도 한 번이다.

```csharp
using var hand = new GdlManipulator<Vector2>(editor) { Snap = SnapToGrid };
editor.Selection = () => hand.Selected;         // the word selected in a text

void OnPointerPressed(Vector2 position, bool isShiftDown)
{
    hand.IsAdding = isShiftDown;
    hand.DragDistance = 4f / pixelsPerUnit;     // a click may tremble by 4 pixels
    hand.Press(position, Detect(position));     // the place itself, and what is there
}

void OnPointerMoved(Vector2 position)
{
    hand.Move(position);
    if (hand.Dragged.Count > 0) ShowPreview(hand.Origin, hand.Target);
}

void OnPointerReleased()
{
    // Nothing has changed when it is canceled. The reason is there if GDL has refused the drag.
    if (hand.Release() == ManipulatorResult.Canceled && hand.Refusal != null) ShowMistake(hand.Refusal);
}

void OnPointerLost() => hand.Cancel();
void OnDeletePressed() => hand.DropSelected();
```

다른 규칙이 필요하면 NetworkManipulator를 상속한다. 다음은 점을 x축으로만 밀고, 끄는 동안 바로 옮기는 예시이다. 상태와 클릭의 구분은 추상 클래스가 맡으므로 할 일만 적는다.

```csharp
class Slider : NetworkManipulator<Vector2>
{
    private Vector2 _origin;
    private Node Point => (Node)Held;

    protected override bool TryHold(Detection<Vector2> detection, out object held)
    {
        held = detection.Node as Node;
        return held != null;
    }

    protected override float Measure(Vector2 from, Vector2 to) => Vector2.Distance(from, to);
    protected override void Click() { }
    protected override void BeginDrag() => _origin = Point.Position;
    protected override void Drag() => Point.Position = _origin + new Vector2(Position.X - Start.X, 0f);
    protected override bool EndDrag() => true;

    protected override void TakeBack()
    {
        if (!Point.IsDisposed) Point.Position = _origin;
    }
}
```

전환과 규칙의 전체 목록은 [Network Manipulator](Domain/NetworkManipulators.md)에 있다.

직접 그리고 고쳐 보려면 [GeoSystem 시각화 예제](../../../../samples/03-Services/GeoSystem/README.md)의 편집기를 연다.

## World에서 편집하고 저장

망 전체를 ECS World에 두고, 필요한 부분만 도메인 객체로 꺼내 고친다. 구성과 규칙은 [World 구조](World/01.%20Structure.md)와 [편집](World/02.%20Editing.md)을 따른다.

```csharp
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.Storage;
using BlackThunder.GeoSystem.World;

using var world = new GeoAgencyBasic();        // on Unity ECS: new GeoAgencyUnity()
var adaptor = new GeoAdaptor(world);
world.EventHub.Connect(world).OnUpdated(change => Redraw(change.Created, change.Changed, change.Deleted));

// New objects get their ids from Apply.
var edit = adaptor.Open();
var from = new Node(Vector2.Zero);
var to = new Node(new Vector2(10f, 0f));
var line = new Segment(from, to);
edit.Include(line);
var ids = edit.Apply();
var (toId, lineId) = (ids[to], ids[line]);

// Edits in one step need no objects. A copy has its own nodes, and here it starts where the first line ends.
var next = adaptor.Duplicate(new[] { lineId }, new Vector2(10f, 0f))[lineId];
adaptor.Disconnect(next, ConnectionSide.From);
adaptor.Connect(next, ConnectionSide.From, toId);

// The world moves its tracers all at once.
var tracer = adaptor.CreateTracer();
adaptor.PlaceOnSegment(tracer, lineId, new Location(4f));
var moves = new[] { new TracerMove(tracer, 8f) };
world.MoveTracers(moves);
world.TryGet<TracerData>(tracer, out var data);
// The tracer is on the next line, 2 from its start: data.Transform is at (12, 0).

// Other edits take the part that they change out of the world.
using (var bend = adaptor.Open(toId))
{
    bend.Get<Node>(toId).Position = new Vector2(10f, 5f);
    bend.Apply();
}
```

Save System은 그룹을 JSON으로 저장하고, 다른 World에 같은 id로 되살린다. 규칙은 [저장과 불러오기](Storage/01.%20Main%20Structure.md#저장과-불러오기)를 따른다.

```csharp
var saveSystem = new GeoSaveSystem(world);
var group = adaptor.CreateGroup(lineId, next, tracer);
var (worldJson, groupJson) = (saveSystem.SaveWorld(), saveSystem.Save(group));

using var restored = new GeoAgencyBasic();
var loader = new GeoSaveSystem(restored);
loader.LoadWorld(worldJson);
loader.Load(groupJson);
```
