# LineCraft 사용법

선의 노드와 직선은 GeoSystem으로 만들고, 메시는 MEP의 Model에서 꺼낸다. Line·Blueprint·Rule의 역할은 [개요](README.md)에서 설명한다. 선과 점을 직접 끌어 보려면 [LineCraft 예제](../../../../samples/03-Services/LineCraft/README.md)를 실행한다.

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

선 두 개가 같은 노드에서 시작한다. 점의 자리는 Line에, 살의 모양은 Rule에 정한다.

```csharp
var corner = new Node(Vector3.Zero);
var right = new Node(new Vector3(7f, 0f, 0f));
var top = new Node(new Vector3(0f, 3f, 0f));
var bottomSegment = new LinearSegment(corner, right);
var sideSegment = new LinearSegment(corner, top);

var across = new Line(bottomSegment);
across.Divide(7);                                                // 6 points between 7 equal parts
var up = new Line(sideSegment);
var bar = up.AddPoint(new Location(0.5f, isForward: false));     // 0.5 below the top

var grid = new GridRule(
    new BeamRule(Section.Rectangle(0.06f, 0.07f)),               // the bars along across
    new BeamRule(Section.Rectangle(0.1f, 0.08f)));               // the bars along up
var model = new Model();
var window = new Structure(model, grid, across, up);             // 3 rails and 8 posts
```

노드를 옮기면 살이 따라온다. corner는 두 선이 함께 쓰지만 Model은 한 번만 알린다.

```csharp
right.Position = new Vector3(9f, 0f, 0f);
corner.Position = new Vector3(0f, -1f, 0f);
// The same 3 rails and 8 posts.
```

## 점의 이동과 추가

추가한 점은 Location으로 옮기고 Dispose로 없앤다. 양 끝과 모서리의 점은 선이 정하므로 옮기거나 없앨 수 없다.

```csharp
bar.Location = new Location(1f);                                 // 1 above the start
var extra = across.AddPoint(new Location(0.5f));                 // one more post
extra.Dispose();                                                 // and it is gone again
```

여러 변경을 묶으면 메시를 한 번만 그린다.

```csharp
using (window.Edit())
{
    corner.Position = Vector3.Zero;
    right.Position = new Vector3(7f, 0f, 0f);
    across.AddPoint(new Location(0.5f));
    across.AddPoint(new Location(6.5f));
}
```

Points는 양 끝, 추가한 점, 모서리를 선의 순서로 담는다. 화면에 손잡이를 그리거나 다른 물체를 놓을 때 쓴다. 점이 하나라도 달라지면 선이 Points를 알리고, 이를 따르는 선까지 모두 바뀌면 Settled를 알린다.

```csharp
foreach (var point in across.Points)
    System.Console.WriteLine($"{point.Origin} {point.Distance}: {point.Position}");

var listener = new object();
across.EventHub.Connect(listener).OnUpdatedWhen(LineEvents.Settled, () => System.Console.WriteLine(across.Length));
across.EventHub.Disconnect(listener);
```

## 꺾인 보

여러 직선을 Route로 이어 선 하나로 쓴다.

```csharp
var nodes = new[]
{
    new Vector3(0f, 5f, 3f), new Vector3(0f, 5f, 0f), new Vector3(6f, 5f, 0f), new Vector3(6f, 5f, 3f),
}.Select(position => new Node(position)).ToArray();
var legs = nodes.Skip(1).Zip(nodes, (to, from) => new LinearSegment(from, to)).ToArray();

var path = new Route<Vector3, Quaternion>();
foreach (var leg in legs) path.Append(new SegmentView(leg, true));

var line = new Line(path);
var section = new Section(
    new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(0.2f, -0.1f), new Vector2(-0.1f, -0.1f),
    new Vector2(-0.1f, 0.2f), new Vector2(-0.2f, 0.2f));
var beam = new Structure(model, new BeamRule(section, Corner.Block(0.05f)), line);
// One long bar with a block at both turns.
```

Section의 점은 어느 방향으로 돌아도 된다. 자기 자신과 교차하거나 넓이가 없으면 ArgumentException이 발생한다.

만든 뒤에는 Shape에서 설정을 바꾼다. 모서리마다 다르게 정할 수도 있다.

```csharp
var shape = beam.Blueprint.Shapes[0];
var turns = line.Points.Where(point => point.IsCorner).ToArray();

shape.SetCorner(turns[0], Corner.Mitered);                       // only this one goes on without a block
shape.Material = 1;
shape.EndReach = 0.5f;                                           // goes on for 0.5 behind the end
```

## Rule 쓰기

Rule을 상속하여 Build에서 무엇을 만들지 정한다. 다음 Rule은 세로 선의 점마다 얇은 가로대를, 가로 선의 점마다 기둥을 놓는다.

```csharp
public class FenceRule : Rule
{
    private static readonly Section _rail = Section.Rectangle(0.05f, 0.1f);
    private static readonly Rule _post = new BeamRule(Section.Rectangle(0.12f, 0.12f));

    protected override void Build(Blueprint blueprint)
    {
        var (along, up) = (blueprint.BaseLines[0], blueprint.BaseLines[1]);

        // Runs for every point that is there, and for every one that comes later.
        blueprint.ForEach(up, point =>
        {
            if (point.Distance > 0f) blueprint.AddShape(blueprint.AddLine(along, point), _rail);
        });
        blueprint.ForEach(along, point => blueprint.AddChild(_post, blueprint.AddLine(up, point)));
    }
}
```

Build와 ForEach의 코드는 한 번만 실행하므로, 그 안에서 읽은 값은 나중에 바뀌어도 반영되지 않는다. 자리에 따라 계속 달라져야 하는 설정은 OnSettled에 등록한 코드에서 정한다.

Blueprint의 Rule을 바꾸면 같은 선과 점으로 다시 만든다.

```csharp
window.Blueprint.Rule = new FenceRule();
```

Support Line의 점은 부모의 점을 따라가는 FollowPoint이다. DeltaPosition으로 선을 따라 앞이나 뒤로 옮긴다.

```csharp
var rail = window.Blueprint.Shapes[0].Line;
foreach (var point in rail.Points.OfType<FollowPoint>().Where(point => point.Origin == PointOrigin.Added))
    point.DeltaPosition = 0.1f;                                  // the seams of this rail lie 0.1 behind the posts
```

나중에 추가되는 점의 DeltaPosition은 0에서 시작한다. 모든 점에 적용하려면 Rule에서 그 선에 ForEach를 등록한다.

## 입체 틀

선 세 개를 주면 나머지 두 선의 점마다 살이 하나씩 놓인다.

```csharp
var origin = new Node(new Vector3(20f, 0f, 0f));
var edges = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }
    .Select(way => new LinearSegment(origin, new Node(origin.Position + way * 4f))).ToArray();
var axes = edges.Select(edge => new Line(edge)).ToArray();
foreach (var axis in axes) axis.Divide(2);

var thin = new BeamRule(Section.Rectangle(0.1f, 0.1f));
var box = new Structure(model, new GridRule(thin, thin, thin), axes);    // 9 bars along every axis
box.Blueprint.Rule = new GridRule(thin, thin, null);                     // the third axis only gives places now
```

## 부모를 따라가는 선

다른 자리에 있는 선이 같은 점을 쓰게 하려면 부모를 정한다. 길이가 같아야 하며, 다르면 ArgumentException이 발생한다.

```csharp
var front = new LinearSegment(new Node(new Vector3(0f, 0f, 5f)), new Node(new Vector3(7f, 0f, 5f)));
var follower = new Line(front, across);                          // has a point for each one of across
```

## 메시 꺼내기

```csharp
var mesh = new MeshBuffer();
model.WriteTo(mesh);
// mesh.Positions and mesh.Normals are shared, and mesh.Indices has one list for each material number.
```

## 정리

만든 쪽에서 폐기한다. Model을 폐기하면 그 안의 구조물이 먼저 끝나고, 선과 경로는 남는다.

```csharp
model.Dispose();
foreach (var each in axes.Append(follower).Append(across).Append(up).Append(line)) each.Dispose();
path.Dispose();
foreach (var segment in edges.Concat(legs).Append(front).Append(bottomSegment).Append(sideSegment))
{
    var ends = segment.Nodes.ToArray();
    segment.Dispose();
    foreach (var node in ends.Where(node => !node.Segments.Any())) node.Dispose();
}
```
