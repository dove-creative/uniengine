# MEP 사용법

MEP는 Model에 Element를 만들고, 점·변·면을 편집하고, 다른 메시를 그 위에 연결한 뒤 결과를 출력하는 순서로 사용한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다. 벽·창틀·고리를 직접 편집해 보려면 [MEP 예제](../../../../samples/03-Services/Mep/README.md)를 실행한다.

## 목차

1. 메시 만들기
    - 1-1. 외곽선으로 만들기
    - 1-2. 점과 면을 직접 잇기

2. 편집하기
    - 2-1. 이동과 묶기
    - 2-2. 점 추가와 제거
    - 2-3. 선 나누기
    - 2-4. 떼어 내기와 붙이기
    - 2-5. 지우기와 다시 채우기
    - 2-6. 가까운 점 합치기

3. 찾기
    - 3-1. 반경으로 찾기
    - 3-2. 통과하는 면 찾기

4. 층 연결하기
    - 4-1. 변의 한 지점에 붙이기
    - 4-2. 모양을 따라가기
    - 4-3. 구조 변경을 따라가기

5. 출력하기
    - 5-1. UV와 음영
    - 5-2. 메시 쓰기

6. 저장과 복원

## 1. 메시 만들기

### 1-1. 외곽선으로 만들기

`CreatePoly`는 외곽선을 삼각형으로 채우고 변마다 Segment를 하나씩 만든다. 꼭짓점은 앞에서 보았을 때 시계 방향으로 나열한다.

```csharp
using System.Numerics;
using BlackThunder.UniEngine.Mep;

var model = new Model();
var wall = model.CreateElement();
var window = wall.CreatePoly(
    new Vector3(1f, 1f, 0f), new Vector3(1f, 2f, 0f), new Vector3(3f, 2f, 0f), new Vector3(3f, 1f, 0f));

var top = window.Segments[1]; // from Vertices[1] to Vertices[2]
```

`Segments[i]`는 `Vertices[i]`와 다음 꼭짓점을 잇는다. 이 사각형은 Vertex 4개, Segment 4개, Edge 5개, Face 2개로 이루어진다.

### 1-2. 점과 면을 직접 잇기

이미 있는 Vertex로 면을 만들면 그 사이의 Edge를 함께 쓴다. `CreateFace`는 삼각형 하나를, `CreateFaces`는 외곽선을 채우는 데 필요한 만큼을 만든다.

```csharp
var left = wall.CreateVertex(new Vector3(1f, 3f, 0f));
var right = wall.CreateVertex(new Vector3(3f, 3f, 0f));
var above = wall.CreateFaces(top.From, left, right, top.To);

var ridge = wall.CreateSegment(left, right);
var isAttached = left.Poly == window; // true
```

- 새 점과 면은 창문과 Vertex를 함께 쓰므로 같은 Poly에 속한다.
- `CreateFaces`는 Segment를 만들지 않는다. 의미가 있는 선은 `CreateSegment`에 이어진 Vertex를 차례로 넘겨 만든다. Edge 하나는 Segment 하나에만 속한다.
- 위치만 같은 점은 서로 다른 점이다. 하나로 만들려면 `Merge`를 사용한다.
- 외곽선이 꼬였거나 넓이가 없으면 `CreateFaces`는 예외를 낸다. 실패할 수 있는 자리에는 `TryCreateFaces`를 사용한다.

## 2. 편집하기

### 2-1. 이동과 묶기

Vertex·Edge·Segment·Face·Poly는 모두 `Move`로 옮긴다. Vertex는 `Position`을 직접 지정해도 된다.

```csharp
using (wall.Edit())
{
    top.Move(new Vector3(0f, 0.2f, 0f));
    foreach (var face in above) face.Material = 1;
}
```

`Edit`로 묶으면 변경 알림을 묶음이 끝날 때 한 번만 보낸다. 묶지 않으면 호출마다 알린다.

Element 여러 개를 함께 바꾸거나 만들고 없앨 때는 Model의 `Edit`로 묶는다. Model만 한 번 알리고, Element는 각자 바로 알린다.

```csharp
using (model.Edit())
{
    top.Move(new Vector3(0f, -0.2f, 0f));
    var panel = model.CreateElement();
    panel.CreatePoly(new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 1f), new Vector3(1f, 0f, 1f));
}
```

### 2-2. 점 추가와 제거

```csharp
var edge = top.Edges[0];
var added = edge.Split(0.25f); // edge now ends at the new Vertex, and added runs on from there
var point = edge.To;
point.Move(Vector3.UnitY * 0.2f);

var count = top.Edges.Count;   // 2, and top is still the same Segment

edge.Merge(added);             // added and point are disposed
```

Edge를 나누면 호출한 Edge가 `From` 쪽을 맡는다. 비율은 `From`이 0, `To`가 1이다. 화면에서 고른 위치처럼 비율을 모르면 `edge.GetRate(position)`으로 구한다.

점을 없애면 그 점에 닿아 있던 Face는 합친 변의 먼 쪽 끝으로 옮겨 간다. 이때 다음 경우에는 예외가 나고 아무것도 바뀌지 않는다.

- 합친 변이 놓일 자리에 이미 Face가 있다. 꺾인 선의 양쪽에서 안쪽 변이 하나씩 지나갈 때 생길 수 있다.
- 합친 변의 옆에 남는 Face가 없다.

점을 멀리 옮긴 선에서 점을 없앨 때는 2-5처럼 주변 Face를 먼저 지우면 거부되지 않는다.

### 2-3. 선 나누기

Segment는 점을 추가하거나 꺾어도 하나로 남는다. 선의 의미를 나누려면 직접 나눈다.

```csharp
var rest = ridge.Edges[0].Split();      // ridge has a Vertex in the middle now
var half = ridge.Split(rest.From);      // ridge keeps the side of From
ridge.Merge(half);
ridge.Edges[0].Merge(ridge.Edges[1]);
```

### 2-4. 떼어 내기와 붙이기

```csharp
var roof = window.Split(above);   // a Poly of its own; the Vertices and Edges at the seam were copied
var piece = wall.Split(roof);     // roof moves to a new Element and stays the same object

wall.Merge(piece);                // back in the same Element, but not attached
window.Merge(roof);               // joins the Vertices at the same place
```

- `Poly.Split`에 넘기는 Face는 서로 붙어 있어야 한다. 경계에 Segment가 있었으면 떼어 낸 쪽에도 같은 Segment가 생긴다.
- `Poly.Merge`는 두 Poly에서 가까운 점을 짝지어 잇는다. 거리의 기본값은 0.0001이며 둘째 인수로 정한다.
- 점 하나만 다룰 때는 `vertex.Split(faces)`와 `vertex.Merge(other)`를 사용한다. 합치면 호출한 쪽의 위치가 남는다.

### 2-5. 지우기와 다시 채우기

`Dispose`로 지운다. 그 부분만 쓰던 점과 변도 편집이 끝날 때 사라진다.

점을 옮겨도 Face는 다시 나뉘지 않는다. 모양이 크게 바뀌어 Face가 뒤집힐 수 있으면 지우기와 채우기를 한 `Edit`로 묶는다. 묶음이 끝날 때까지는 점과 변이 남아 있으므로 선과 그 구독이 그대로 유지된다.

```csharp
using (wall.Edit())
{
    foreach (var face in above) face.Dispose();
    left.Move(new Vector3(1.5f, -0.5f, 0f));
    above = wall.CreateFaces(top.From, left, right, top.To);
}
```

새 Face의 재질과 UV는 기본값이므로 필요하면 다시 정한다. 채우지 못해도 앞에서 지운 Face는 돌아오지 않는다. 자리가 없을 수 있으면 `TryCreateFaces`로 확인하고, 실패하면 같은 `Edit` 안에서 점과 Face를 이전대로 되돌린다.

`CreateVertex`로 만들고 한 번도 쓰지 않은 점은 남아 있으므로 직접 지운다.

### 2-6. 가까운 점 합치기

```csharp
var count = wall.Weld(0.001f);     // every Vertex of the Element; how many are gone
wall.Weld(window.Vertices, 0.05f); // only these
```

- 목록에서 앞선 점이 남고 위치도 그대로이다. 합친 점의 자리에서 다시 반경을 재지 않으므로, 늘어선 점들이 줄줄이 하나로 모이지 않는다.
- 합쳐지는 두 점을 함께 쓰던 Face는 지운다. 반경이 변의 길이보다 길면 작은 Face가 사라진다.
- 한 변에 Face가 셋이 되거나 같은 쪽에 둘이 되는 점은 합치지 않고 남긴다. 예외는 나지 않는다.
- 변경 알림은 한 번만 보낸다.

두 점만 합칠 때는 `vertex.Merge(other)`를, 다른 Poly를 이을 때는 `Poly.Merge`를 사용한다.

## 3. 찾기

### 3-1. 반경으로 찾기

```csharp
var place = new Vector3(1f, 1f, 0f);
var vertices = model.FindVertices(place, 0.1f); // nearest first
var edges = model.FindEdges(place, 0.1f);
var faces = model.FindFaces(place, 0.1f);

var others = vertices.Where(vertex => vertex.Element != wall);
```

변과 면은 가장 가까운 자리까지의 거리로 찾는다. 긴 변의 한가운데 옆에서도 그 변을 찾으며, 거리가 반경과 같은 것도 포함한다. 같은 Model의 모든 Element에서 찾으므로 필요하면 결과를 거른다.

### 3-2. 통과하는 면 찾기

```csharp
foreach (var collision in model.FindCollisions())
{
    var (face, other) = (collision.Face, collision.Other);
    var (from, to) = (collision.From, collision.To); // the line on which they pass through each other
}

var withOther = wall.FindCollisions(otherElement);   // Face is of wall, Other is of otherElement
```

`model.FindCollisions()`는 한 Element 안에서 통과하는 면도 찾는다. 자기 자신만 확인하려면 `wall.FindCollisions(wall)`을 사용한다. 옆의 Face와 변을 함께 쓰거나 면에 닿기만 한 것은 결과에 없다.

모든 Face를 살펴보므로 끄는 동안 매번 확인하기보다 편집을 마친 뒤에 확인한다.

## 4. 층 연결하기

위층은 같은 Model에 자기 Element를 만들고, 붙을 Segment나 Edge를 구독한다.

### 4-1. 변의 한 지점에 붙이기

```csharp
internal class Lamp : IDisposable
{
    private readonly EdgePin _pin;

    public Lamp(Edge edge)
    {
        _pin = new EdgePin(edge, 0.5f);
        _pin.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
        Place();
    }

    private void Place()
    {
        // _pin.Transform: X along the Edge, Z the way the surface faces
    }

    public void Dispose() => _pin.Dispose();
}
```

핀은 Edge가 움직이거나 기울 때만 알린다. Edge가 나뉘고 합쳐져도 제자리에 남으므로 따로 처리할 것이 없다. Edge가 지워지면 핀도 폐기된다.

### 4-2. 모양을 따라가기

다음 띠는 선을 따라 앞으로 나온 면을 만든다. 선의 Vertex마다 벽에 붙는 점과 앞으로 나온 점을 하나씩 둔다.

```csharp
internal class Trim : IDisposable
{
    public Element Element { get; }

    private readonly Segment _line;
    private readonly Dictionary<Vertex, (Vertex Back, Vertex Front)> _vertices = new();
    private readonly Dictionary<Edge, Face[]> _faces = new();

    public Trim(Segment line)
    {
        _line = line;
        Element = line.Element.Model.CreateElement();

        using (Element.Edit())
        {
            foreach (var vertex in line.Vertices) AddPair(vertex);
            foreach (var edge in line.Edges) Fill(edge);
            Place();
        }

        line.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
        foreach (var edge in line.Edges) Follow(edge);
    }

    private void AddPair(Vertex vertex) =>
        _vertices.Add(vertex, (Element.CreateVertex(vertex.Position), Element.CreateVertex(vertex.Position)));

    private void Fill(Edge edge)
    {
        // Edges[i] joins Vertices[i] and the next one, whichever way the Edge itself runs.
        var index = _line.Edges.ToList().IndexOf(edge);
        var (from, to) = (_vertices[_line.Vertices[index]], _vertices[_line.Vertices[index + 1]]);

        _faces[edge] = new[]
        {
            Element.CreateFace(from.Back, to.Back, to.Front),
            Element.CreateFace(from.Back, to.Front, from.Front),
        };
    }

    private void Place()
    {
        using (Element.Edit())
        {
            foreach (var vertex in _line.Vertices)
            {
                var (back, front) = _vertices[vertex];
                back.Position = vertex.Position;
                front.Position = vertex.Position + _line.Edges[0].Normal * 0.1f;
            }
        }
    }

    public void Dispose() => Element.Dispose();
```

`CreateFace`는 아직 자리를 정하지 않은 점으로도 만들 수 있으므로, 구조를 먼저 만들고 `Place`로 위치를 정한다. 선의 점이 늘거나 줄지 않는다면 `Follow`는 필요 없다.

### 4-3. 구조 변경을 따라가기

선의 Edge가 나뉘거나 합쳐지면 띠도 그 자리만 바꾼다.

```csharp
    private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
    {
        if (change.Type == MeshEvents.Split) SplitSide(edge, (Edge)change.Other);
        if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeSides(edge, (Edge)change.Other);
    });

    private void SplitSide(Edge edge, Edge added)
    {
        using (Element.Edit())
        {
            Clear(edge);
            AddPair(edge.To);
            Fill(edge);
            Fill(added);
        }

        Follow(added);
    }

    private void MergeSides(Edge edge, Edge removed)
    {
        using (Element.Edit())
        {
            Clear(edge);
            Clear(removed);
            _vertices.Remove(_vertices.Keys.Single(vertex => vertex.IsDisposed));
            Fill(edge);
        }
    }

    private void Clear(Edge edge)
    {
        _faces.Remove(edge, out var faces);
        foreach (var face in faces) face.Dispose();
    }
}
```

- Split과 Merge는 바로 전달되고, 편집이 끝나면 Shape가 이어진다. 위의 예에서 새 점의 위치는 이때 `Place`가 맞춘다.
- Merge는 남는 쪽과 없어지는 쪽에 모두 전달되므로, 한쪽에서만 처리하려면 `IsDisposed`로 구분한다.
- 위의 예는 자기 면을 지우고 다시 만든다. 띠의 변에 다른 층이 다시 붙는다면 [MEP 예제](../../../../samples/03-Services/Mep/README.md)의 창틀처럼 자기 Edge도 `Split`·`Merge`로 나누고 합쳐야 그 층의 구독이 유지된다.
- 띠만 먼저 없애는 경우가 있으면 `Dispose`에서 `Disconnect(this)`로 선과 Edge의 구독도 끊는다.
- 선 옆의 면을 떼어 내면 선이 복사본으로 바뀔 수 있다. 이런 편집까지 따라가는 층은 Segment의 Replace에서 `change.Other`로 구독을 옮긴다.

## 5. 출력하기

### 5-1. UV와 음영

```csharp
wall.ProjectUV(2f); // one texture covers two units
wall.Smooth(30f);   // Faces that differ by up to 30 degrees blend into each other
```

`ProjectUV`는 Face가 향한 쪽에서 텍스처를 입힌다. Face 하나를 다른 평면에 맞추려면 `face.ProjectUV(origin, u, v)`를, 꼭짓점 하나의 UV를 정하려면 `face.SetUV(vertex, uv)`를 사용한다. 변 하나의 음영은 `edge.IsSmooth`로 정한다.

둘 다 호출한 시점의 모양으로 계산하므로, 모양을 바꾸거나 면을 다시 채운 뒤에는 다시 호출한다. 변을 나누면 새 점의 UV는 양 끝 사이의 값이 된다.

### 5-2. 메시 쓰기

```csharp
var buffer = new MeshBuffer();
model.WriteTo(buffer);

foreach (var (material, indices) in buffer.Indices)
{
    // three indices for each triangle, into buffer.Positions, Normals, and UVs
}
```

`Element.WriteTo`로 Element 하나만 쓸 수도 있다. 버퍼에 이미 있는 내용 뒤에 더하므로 다시 쓰려면 `Clear`를 먼저 호출한다.

편집할 때마다 메시를 갱신하려면 Model의 알림을 구독한다. 여러 층이 함께 바뀌어도 한 번만 호출된다.

```csharp
model.EventHub.Connect(this).OnUpdated(WriteMesh);
```

## 6. 저장과 복원

편집을 끝낼 때 Element와, 도메인 객체가 쓰던 부분의 번호를 저장한다.

```csharp
var data = wall.Save();
var (polyIndex, topIndex) = (top.Poly.Index, top.Index);
model.Dispose();

// later
model = new Model();
wall = model.CreateElement(data);
top = wall.Polys[polyIndex].Segments[topIndex];
```

Vertex·Edge·Segment·Face의 번호는 자기 Poly 안에서의 번호이다. 번호는 편집하면 바뀔 수 있으므로 저장할 때 함께 읽는다. 이벤트 구독은 저장되지 않으며 위층을 만들면서 다시 연결한다.

ElementData는 배열만 가지므로 벡터 변환기를 등록해 JSON으로 저장할 수 있다.

```csharp
using System.Text.Json;
using BlackThunder.UniEngine.Utilities.Json;

var options = new JsonSerializerOptions().AddUniEngineConverters();
var text = JsonSerializer.Serialize(data, options);
var loaded = JsonSerializer.Deserialize<ElementData>(text, options);
```

배열의 길이나 번호가 맞지 않는 데이터로 복원하면 ArgumentException이 발생하고 Model은 바뀌지 않는다.
