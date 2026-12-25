# LineCraft 사용법

선의 노드와 직선은 GeoSystem으로 만들고, 메시는 MEP의 Model에서 꺼낸다. Line·Blueprint·Rule의 역할은 [개요](01.%20Overview.md)에서, 선을 글로 쓰는 방법은 [GDL Lines](03.%20GDL%20Lines.md)에서, Rule을 글로 쓰는 언어는 [SDL](02.%20SDL.md)과 [SDL Rule](04.%20SDL%20Rule.md)에서 설명한다. 선과 점을 직접 끌어 보려면 [LineCraft 예제](../../../../samples/03-Services/LineCraft/README.md)를 실행한다.

아래 코드는 다음 네임스페이스를 사용한다.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;   // MEP has a Segment as well
```

## 창살

선 두 개가 같은 노드에서 시작한다. 점의 자리는 Line에, 살의 모양은 Rule에 정한다.

```csharp
var corner = new Node(Vector3.Zero);
var right = new Node(new Vector3(7f, 0f, 0f));
var top = new Node(new Vector3(0f, 3f, 0f));
var bottomSegment = new Segment(corner, right);
var sideSegment = new Segment(corner, top);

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
    Console.WriteLine($"{point.Origin} {point.Distance}: {point.Position}");

var listener = new object();
across.EventHub.Connect(listener).OnUpdatedWhen(LineEvents.Settled, () => Console.WriteLine(across.Length));
across.EventHub.Disconnect(listener);
```

## 꺾인 보

여러 직선을 Route로 이어 선 하나로 쓴다.

```csharp
var nodes = new[]
{
    new Vector3(0f, 5f, 3f), new Vector3(0f, 5f, 0f), new Vector3(6f, 5f, 0f), new Vector3(6f, 5f, 3f),
}.Select(position => new Node(position)).ToArray();
var legs = nodes.Skip(1).Zip(nodes, (to, from) => new Segment(from, to)).ToArray();

var path = new Route<Vector3, Quaternion>();
foreach (var leg in legs) path.Append(new SegmentView(leg, true));

var line = new Line(path);
var section = new Section(
    new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(0.2f, -0.1f), new Vector2(-0.1f, -0.1f),
    new Vector2(-0.1f, 0.2f), new Vector2(-0.2f, 0.2f));
var beam = new Structure(model, new BeamRule(section, Corner.Block(0.05f)), line);
// One long bar with a block at both turns.
```

Section의 점은 어느 방향으로 돌아도 된다. 자기 자신과 교차하거나 넓이가 없으면 ArgumentException이 발생한다. Section.Open은 닫지 않은 단면을 만든다. 두께가 없는 면이 되며, 점을 적은 순서대로 나아갈 때 오른쪽이 보이는 쪽이다.

만든 뒤에는 Shape에서 설정을 바꾼다. 모서리마다 다르게 정할 수도 있다.

```csharp
var shape = beam.Blueprint.Shapes[0];
var turns = line.Points.Where(point => point.IsCorner).ToArray();

shape.SetCorner(turns[0], Corner.Mitered);                       // only this one goes on without a block
shape.Material = 1;
shape.EndReach = 0.5f;                                           // goes on for 0.5 behind the end
shape.HasSeamAt = _ => false;                                    // edges only at the ends and corners
```

## 바닥의 곡선과 면

Planar 선은 바닥에 놓인다. 곡선도 직선과 같은 방법으로 Line이 된다. 이 절의 코드는 이름이 겹치지 않도록 Planar 타입을 다음과 같이 적는다.

```csharp
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
```

기준선 하나와, 그 옆을 따라가는 선 둘을 만든다. 옆의 선은 GeoSystem의 OffsetShaper가 만든다.

```csharp
var bend = new Planar.ControlHandle(new Vector2(20f, 0f));
var curve = new Planar.QuadraticBezierShaper().CreateEntry();
curve.Values[ShaperValues.TargetSegmentLength] = 0.5f;
curve.Handles.Add(bend);
var road = new Planar.Segment(new Planar.Node(), new Planar.Node(new Vector2(20f, 20f)), curve);

var offset = new Planar.OffsetShaper(road);
var baseline = new Line(road);                                   // on the ground: (x, y) becomes (x, 0, y)
var left = new Line(CreateWay(-3f));
var rightSide = new Line(CreateWay(3f));

Planar.Segment CreateWay(float side)
{
    var way = offset.CreateEntry();                              // each line has its own entry
    way.Values[Planar.OffsetShaper.From] = 0f;
    way.Values[Planar.OffsetShaper.To] = road.Length;
    way.Values[Planar.OffsetShaper.FromSide] = side;
    way.Values[Planar.OffsetShaper.ToSide] = side;
    way.Values[ShaperValues.TargetSegmentLength] = 0.5f;
    return new Planar.Segment(new Planar.Node(), new Planar.Node(), way);
}
```

Rule은 두 선 사이를 AddSurface로 채운다. 텍스처는 기준선을 따라간다.

```csharp
public class StripRule : Rule
{
    protected override void Build(Blueprint blueprint)
    {
        var lines = blueprint.BaseLines;
        var surface = blueprint.AddSurface(lines[1], lines[2]);
        surface.Along = lines[0];                                // V goes along it, U to its right
        surface.Height = 0.01f;                                  // above the lines
        surface.Material = 1;
    }
}
```

```csharp
var strip = new Structure(model, new StripRule(), baseline, left, rightSide);
var mesh = strip.Blueprint.Surfaces[0].Element;                  // one Poly that is seen from above
```

기준선을 움직이면 옆의 선과 면이 함께 따라온다. 선이 여러 개 움직이므로 Edit로 묶으면 한 번만 그린다. 옆의 선은 정한 거리까지 가므로, 기준선이 그보다 짧아지면 없어졌다가 길이가 돌아오면 다시 생긴다.

```csharp
using (strip.Edit()) bend.Position = new Vector2(22f, -2f);
```

선 하나가 시작으로 돌아오면 그 안쪽을 AddArea로 채운다. 선은 구간 여러 개를 이은 경로로 만든다.

```csharp
var corners = new[] { Vector2.Zero, new Vector2(0f, 8f), new Vector2(6f, 8f), new Vector2(10f, 0f) }
    .Select(position => new Planar.Node(position)).ToArray();
var around = new Route<Vector2, float>();
for (int i = 0; i < corners.Length; i++)
    around.Append(new SegmentView(new Planar.Segment(corners[i], corners[(i + 1) % corners.Length]), true));
var border = new Line(around);
```

```csharp
public class FloorRule : Rule
{
    protected override void Build(Blueprint blueprint) => blueprint.AddArea(blueprint.BaseLines[0]).Material = 2;
}
```

```csharp
var floor = new Structure(model, new FloorRule(), border);
var sheet = floor.Blueprint.Areas[0].Element;                    // follows the corners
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

선에 이름을 붙여 넘기면 Rule이 GetBaseLine으로 찾는다. AddPart는 두 점 사이만 따라가는 선을, AddProp은 모델이 놓일 자리를 만든다. 모델은 점을 저절로 따라가지 않으므로 OnSettled에서 옮긴다.

```csharp
public class LampRule : Rule
{
    protected override void Build(Blueprint blueprint)
    {
        var along = blueprint.GetBaseLine("along");
        var part = blueprint.AddPart(along, along.Points[0], along.Points[1]);    // ends at the second point
        blueprint.AddShape(part, Section.Rectangle(0.1f, 0.1f));

        blueprint.ForEach(along, point =>
        {
            var lamp = blueprint.AddProp("models/lamp.fbx");
            blueprint.OnSettled(() => lamp.MoveTo(point, new Vector2(0f, 0.05f)));    // 0.05 above the line
        });
    }
}
```

```csharp
var lamps = new Structure(model, new LampRule(), ("along", line));
```

## 글로 Rule 쓰기

SdlRule은 글을 읽어 Rule로 만든다. 글에서 blueprints로 찾을 Rule은 이름과 함께 넘긴다. 코드로 쓴 Rule과 다른 SdlRule을 모두 쓸 수 있다.

```csharp
var panes = new Dictionary<string, Rule>
{
    ["window_top"] = new PanelRule(0.02f, material: 1),
    ["window_bottom"] = new PanelRule(0.02f, material: 2),
};
var text = @"
    DEFINE h    AS baselines['horizontal']
    DEFINE v    AS baselines['vertical']
    DEFINE beam AS square(0.1)
    DEFINE wt   AS blueprints['window_top']
    DEFINE wb   AS blueprints['window_bottom']

    SHAPE beam m FROM h, v
    DIVIDE m FROM h.points x, v.points y
        DROP x.index % 2 != 0 AND y.index BETWEEN 1 AND last

    FILL wb AT y.index BETWEEN first AND 1 FROM m
    FILL wt AT y.index BETWEEN 1 AND last FROM m";
var glazed = new Structure(model, new SdlRule(text, panes), ("horizontal", across), ("vertical", up));
```

글에 잘못이 있으면 SdlException이 줄과 칸, 이유를 알린다. 문법은 SdlRule을 만들 때 모두 확인하므로 지금의 구조물은 그대로 남는다. 선과 Blueprint의 이름은 적용할 때 확인하며, 그때는 이전 Rule이 만든 것이 이미 없으므로 이전 Rule을 다시 적용한다.

```csharp
var previous = glazed.Blueprint.Rule;

try
{
    glazed.Blueprint.Rule = new SdlRule(text.Replace("window_top", "roof"), panes);
}
catch (SdlException exception)
{
    Console.WriteLine(exception.Message);                        // Line 5, column 20: There is no blueprint 'roof'.
    if (glazed.Blueprint.Rule != previous) glazed.Blueprint.Rule = previous;
}
```

## 글로 축 쓰고 고치기

축을 GDL의 편집기에서 쓰고, GdlLines로 그 이름을 선으로 만든다. Structure에 그대로 넘기면 모두 이름과 함께 축이 된다.

```csharp
var editor = new GdlEditor<Vector3>(new SolidGdlSpace());
editor.Run(@"
    DEFINE point corner AS (0, 0, -5)
    DEFINE line horizontal FROM corner, (7, 0, -5)
    DEFINE line vertical   FROM corner, (0, 3, -5)

    DEFINE points posts ON horizontal INTO 7
    DEFINE point  rail  ON vertical AT 0.5 FROM last");

var frame = new GdlLines(editor, "horizontal", "vertical");
var lattice = new Structure(model, new SdlRule(text, panes), frame);    // the same Rule on other lines
```

만든 뒤에는 문장으로 고친다. 글 하나가 끝나면 구조물이 한 번 따라오고, 되돌리면 함께 돌아온다.

```csharp
editor.Run("MOVE corner BY (0, -1, 0) DROP rail");
editor.Run("SPLIT horizontal AT p5 INTO horizontal, rest DEFINE horizontal AS horizontal, rest MOVE p5 BY (0, 0, 1)");
editor.Undo();                                                   // straight again
```

글에 잘못이 있으면 GdlException이 줄과 칸, 이유를 알리고 아무것도 바뀌지 않는다. 선은 이름으로 찾으며 다른 선과 같이 쓴다. 축 하나를 여러 구조물에 쓸 수도 있다.

```csharp
var sill = new Structure(model, new BeamRule(Section.Rectangle(0.2f, 0.1f)), frame["horizontal"]);
```

끄는 동안에는 문장 하나를 계속 바꾼다. 그러면 기록에는 마지막 자리만 남는다.

```csharp
void Drag(string node, Vector3 position, bool isFirst)
{
    using var edit = lattice.Edit();                             // the way back and the new place are drawn once
    if (!isFirst) editor.Undo();
    editor.Run($"MOVE {node} TO {editor.Space.Write(position)}");
}
```

마우스로 새 선을 그리는 방법은 GeoSystem의 [사용 예시](../GeoSystem/Usage.md#문장으로-편집하고-되돌리기)에 있다. GdlLines를 폐기하면 이 선을 축으로 쓰던 구조물이 끝나고, 편집기의 점과 선은 남는다.

```csharp
frame.Dispose();                                                 // lattice and sill end as well
```

## 모델 놓기

Structure의 Props에는 모든 Blueprint가 놓은 모델의 경로·위치·방향이 들어간다. 모델을 불러와 화면에 놓는 일은 사용하는 쪽이 맡는다.

```csharp
var pillars = new Structure(model, new SdlRule(@"
    DEFINE beam   AS square(0.2)
    DEFINE pillar AS 'models/pillar.fbx'
    SHAPE beam m FROM baseline
    PLACE pillar AT (0, -0.1) FROM m.points"), line);

pillars.EventHub.Connect(listener).OnUpdatedWhen(StructureEvents.Props, () =>
{
    foreach (var prop in pillars.Props) Console.WriteLine($"{prop.ModelPath}: {prop.Position} {prop.Rotation}");
});
nodes[0].Position += Vector3.UnitZ;                              // all pillars, reported once
```

점이 남아 있는 모델은 같은 Prop으로 남으므로, 화면의 모델을 Prop마다 하나씩 만들어 두고 위치와 방향만 옮길 수 있다. 없어진 모델은 IsDisposed로 알 수 있다.

## 입체 틀

선 세 개를 주면 나머지 두 선의 점마다 살이 하나씩 놓인다.

```csharp
var origin = new Node(new Vector3(20f, 0f, 0f));
var edges = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }
    .Select(way => new Segment(origin, new Node(origin.Position + way * 4f))).ToArray();
var axes = edges.Select(edge => new Line(edge)).ToArray();
foreach (var axis in axes) axis.Divide(2);

var thin = new BeamRule(Section.Rectangle(0.1f, 0.1f));
var box = new Structure(model, new GridRule(thin, thin, thin), axes);    // 9 bars along every axis
box.Blueprint.Rule = new GridRule(thin, thin, null);                     // the third axis only gives places now
```

GridRule은 박스 안쪽에도 살을 세운다. 글로 쓰면 살이 겉면에만 놓이고, 판으로 채울 면도 고를 수 있다.

```csharp
var shell = new Structure(model, new SdlRule(@"
    DEFINE a     AS baselines['width']
    DEFINE b     AS baselines['height']
    DEFINE c     AS baselines['depth']
    DEFINE beam  AS square(0.1)
    DEFINE glass AS blueprints['glass']

    SHAPE beam m FROM a, b, c
    DIVIDE m FROM a.points, b.points y, c.points
    FILL glass AT y.index BETWEEN first AND last FROM m",
    new Dictionary<string, Rule> { ["glass"] = new PanelRule(0.02f, material: 1) }),
    ("width", axes[0]), ("height", axes[1]), ("depth", axes[2]));    // 24 bars, and 16 panes on the four walls
```

## 부모를 따라가는 선

다른 자리에 있는 선이 같은 점을 쓰게 하려면 부모를 정한다. 길이가 같아야 하며, 다르면 ArgumentException이 발생한다.

```csharp
var front = new Segment(new Node(new Vector3(0f, 0f, 5f)), new Node(new Vector3(7f, 0f, 5f)));
var follower = new Line(front, across);                          // has a point for each one of across
```

## 메시 꺼내기

```csharp
var mesh = new MeshBuffer();
model.WriteTo(mesh);
// mesh.Positions and mesh.Normals are shared, and mesh.Indices has one list for each material number.
```

## 정리

만든 쪽에서 폐기한다. Model을 폐기하면 그 안의 구조물이 먼저 끝나고, 선과 경로는 남는다. GDL의 문장으로 만든 점과 선도 같으며, 편집기는 지운 것만 폐기한다.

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

// What the sentences have made. Lines let go of their points first.
var things = editor.Names.SelectMany(editor.Find).Distinct().OrderBy(thing => thing is INode).ToArray();
editor.Dispose();
foreach (IDisposable thing in things) thing.Dispose();
```
