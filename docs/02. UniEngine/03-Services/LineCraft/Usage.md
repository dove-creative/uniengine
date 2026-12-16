# LineCraft 사용법

선의 노드와 직선은 GeoSystem으로 만들고, 메시는 MEP의 Model에서 꺼낸다. 축과 살의 규칙은 [개요](README.md)에서 설명한다. 선을 직접 끌어 보려면 [LineCraft 예제](../../../../samples/03-Services/LineCraft/README.md)를 실행한다.

아래 코드는 다음 네임스페이스를 사용한다.

```csharp
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
```

## 창살

축 두 개가 같은 노드에서 시작한다.

```csharp
var corner = new Node(Vector3.Zero);
var right = new Node(new Vector3(7f, 0f, 0f));
var top = new Node(new Vector3(0f, 3f, 0f));
var bottomLine = new LinearSegment(corner, right);
var sideLine = new LinearSegment(corner, top);

var across = new Axis(bottomLine)
{
    Marks = Marks.Cells(7),
    Section = Section.Rectangle(0.06f, 0.07f),
};
var up = new Axis(sideLine)
{
    Marks = Marks.At(new Location(0.5f, isForward: false)), // 0.5 below the top
    Section = Section.Rectangle(0.1f, 0.08f),
};

var model = new Model();
var window = new Structure(model, across, up);
var posts = window.GetBars(up);      // 8 Elements, from the start of across to its end
var rails = window.GetBars(across);  // 3 Elements, from the start of up to its end
```

GetBars는 그 축을 따라가는 살을 다른 축의 자리 순서로 반환한다.

노드를 옮기면 살이 따라온다. corner는 두 축이 함께 쓰지만 Model은 한 번만 알린다.

```csharp
right.Position = new Vector3(9f, 0f, 0f);
corner.Position = new Vector3(0f, -1f, 0f);
// The same 8 posts and 3 rails.

across.Marks = Marks.Spacing(1f);
// The bottom line is a little longer than 9, so there are 9 cells and 10 posts now.
```

## 꺾인 보

여러 직선을 Route로 이어 축 하나로 쓴다.

```csharp
var start = new Node(new Vector3(0f, 5f, 3f));
var turn = new Node(new Vector3(0f, 5f, 0f));
var end = new Node(new Vector3(6f, 5f, 0f));
var first = new LinearSegment(start, turn);
var second = new LinearSegment(turn, end);

var path = new Route<Vector3, Quaternion>();
path.Append(new SegmentView(first, true));
path.Append(new SegmentView(second, true));

var line = new Axis(path)
{
    Marks = Marks.Spacing(1f),
    Section = new Section(
        new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(0.2f, -0.1f), new Vector2(-0.1f, -0.1f),
        new Vector2(-0.1f, 0.2f), new Vector2(-0.2f, 0.2f)),
    Corner = Corner.Block(0.05f),
};
var beam = new Structure(model, line);  // one long bar with a block at the turn

line.Corner = Corner.Mitered;           // the same bar goes on around the turn
```

Section의 점은 어느 방향으로 돌아도 된다. 자기 자신과 교차하거나 넓이가 없으면 ArgumentException이 발생한다.

## 입체 틀

축 세 개를 주면 나머지 두 축의 자리마다 살이 하나씩 놓인다.

```csharp
var origin = new Node(new Vector3(20f, 0f, 0f));
var lines = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }
    .Select(way => new LinearSegment(origin, new Node(origin.Position + way * 4f))).ToArray();
var axes = lines.Select(each => new Axis(each)
{
    Marks = Marks.Cells(2),
    Section = Section.Rectangle(0.1f, 0.1f),
}).ToArray();

var box = new Structure(model, axes);   // 9 bars along every axis
axes[2].Section = null;                 // the third axis only gives places now
```

## 자리 조회와 알림

축의 Points는 양 끝, 중간 선, 모서리를 경로 순서로 담는다. 화면에 손잡이를 그리거나 다른 물체를 놓을 때 쓴다.

```csharp
foreach (var point in across.Points.Where(point => point.IsMark))
    System.Console.WriteLine($"{point.Distance}: {point.Position}");

var listener = new object();
across.EventHub.Connect(listener).OnUpdatedWhen(AxisEvents.Shape, () => System.Console.WriteLine(across.Length));
across.EventHub.Disconnect(listener);
```

## 메시 꺼내기

```csharp
var mesh = new MeshBuffer();
model.WriteTo(mesh);
// mesh.Positions and mesh.Normals are shared, and mesh.Indices has one list for each material number.
```

재질 번호는 축의 Material로 정한다.

## 정리

만든 쪽에서 폐기한다. Model을 폐기하면 그 안의 구조물이 먼저 끝나고, 축과 경로는 남는다.

```csharp
model.Dispose();
foreach (var axis in axes.Append(across).Append(up).Append(line)) axis.Dispose();
path.Dispose();
foreach (var segment in lines.Append(bottomLine).Append(sideLine).Append(first).Append(second))
{
    var nodes = segment.Nodes.ToArray();
    segment.Dispose();
    foreach (var node in nodes.Where(node => !node.Segments.Any())) node.Dispose();
}
```
