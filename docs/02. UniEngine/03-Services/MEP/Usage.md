# MEP 사용법

MEP는 Model에 Element를 만들고, 점·변·면을 편집하고, 다른 메시를 그 위에 연결한 뒤 결과를 출력하는 순서로 사용한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다. 벽·창틀·고리를 직접 편집해 보려면 [MEP 예제](../../../../samples/03-Services/Mep/README.md)를 실행한다.

## 목차

1. 메시 만들기

2. 편집하기
    - 2-1. 이동과 묶기
    - 2-2. 나누기와 합치기
    - 2-3. 지우기

3. 층 연결하기
    - 3-1. 변의 한 지점에 붙이기
    - 3-2. 모양을 따라가기
    - 3-3. 구조 변경을 따라가기

4. 출력하기
    - 4-1. UV와 음영
    - 4-2. 메시 쓰기

5. 저장과 복원

## 1. 메시 만들기

꼭짓점은 앞에서 보았을 때 시계 방향으로 나열한다.

```csharp
using System.Numerics;
using BlackThunder.UniEngine.Mep;

var model = new Model();
var wall = model.CreateElement();
var window = wall.CreatePoly(
    new Vector3(1f, 1f, 0f), new Vector3(1f, 2f, 0f), new Vector3(3f, 2f, 0f), new Vector3(3f, 1f, 0f));
```

이웃한 Poly는 이미 있는 Vertex로 만든다. 같은 두 점을 잇는 Edge가 있으면 자동으로 함께 쓴다.

```csharp
var (left, right) = (window.Vertices[1], window.Vertices[2]);
var above = wall.CreatePoly(
    left, wall.CreateVertex(new Vector3(1f, 3f, 0f)), wall.CreateVertex(new Vector3(3f, 3f, 0f)), right);

var shared = window.Edges[1];      // the same object as above.Edges[3]
var other = shared.GetOther(window); // above
```

`Edges[i]`는 `Vertices[i]`와 다음 꼭짓점을 잇는다. 위치만 같은 점은 서로 다른 점이며, 하나로 만들려면 `Merge`를 사용한다.

## 2. 편집하기

### 2-1. 이동과 묶기

Vertex·Edge·Poly는 모두 `Move`로 옮긴다. Vertex는 `Position`을 직접 지정해도 된다.

```csharp
using (wall.Edit())
{
    window.Move(new Vector3(0.5f, 0f, 0f));
    window.Material = 1;
}
```

`Edit`로 묶으면 변경 알림을 묶음이 끝날 때 한 번만 보낸다. 묶지 않으면 호출마다 알린다.

### 2-2. 나누기와 합치기

```csharp
var added = shared.Split(0.25f); // shared now ends at the new Vertex, and added runs on from there
var middle = shared.To;
middle.Move(Vector3.UnitY * 0.2f);

shared.Merge(added);             // added and middle are disposed
```

Edge를 나누면 호출한 Edge가 `From` 쪽을 맡는다. 비율은 `From`이 0, `To`가 1이다. 화면에서 고른 위치처럼 비율을 모르면 `edge.GetRate(position)`으로 구한다.

```csharp
var upper = above.Split(above.Vertices[0], above.Vertices[2]); // cut from corner to corner
above.Merge(upper);

var piece = wall.Split(above);  // above moves to a new Element and stays the same object
wall.Merge(piece);              // the seam stays open
left.Merge(above.Vertices.Single(vertex => vertex.Position == left.Position));
```

- 합칠 Edge는 그 사이의 점에 다른 변이 없어야 한다. 점을 추가할 때 생긴 두 변은 언제든 다시 합칠 수 있다.
- Element를 합쳐도 위치가 같은 점은 이어지지 않는다. 이을 점마다 `Merge`를 호출한다.
- 점을 합치면 호출한 쪽의 위치가 남는다.

### 2-3. 지우기

`Dispose`로 지운다. 그 부분만 쓰던 점과 변도 편집이 끝날 때 사라진다.

```csharp
above.Dispose();
```

같은 자리에 다른 Poly를 만들려면 지우기와 만들기를 한 `Edit`로 묶는다. 그러면 함께 쓰던 점과 변이 그대로 남아 새 Poly가 이어받는다. `CreateVertex`로 만들고 한 번도 쓰지 않은 점은 남아 있으므로 직접 지운다.

## 3. 층 연결하기

위층은 같은 Model에 자기 Element를 만들고, 붙을 Poly나 Edge를 구독한다.

### 3-1. 변의 한 지점에 붙이기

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

### 3-2. 모양을 따라가기

다음 덮개는 창문 앞에 같은 모양의 Poly를 띄운다. 창문의 Vertex마다 자기 Vertex를 하나씩 대응시킨다.

```csharp
internal class Cover : IDisposable
{
    public Element Element { get; }

    private readonly Poly _window;
    private readonly Dictionary<Vertex, Vertex> _vertices = new();

    public Cover(Poly window)
    {
        _window = window;
        Element = window.Element.Model.CreateElement();
        foreach (var vertex in window.Vertices) _vertices.Add(vertex, Element.CreateVertex(vertex.Position));
        Element.CreatePoly(window.Vertices.Select(vertex => _vertices[vertex]).ToArray());
        Place();

        window.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
        foreach (var edge in window.Edges) Follow(edge);
    }

    private void Place()
    {
        using (Element.Edit())
        {
            foreach (var vertex in _window.Vertices)
                _vertices[vertex].Position = vertex.Position + _window.Normal * 0.1f;
        }
    }

    public void Dispose() => Element.Dispose();
```

창문의 꼭짓점 수가 변하지 않는다면 `Follow`는 필요 없다.

### 3-3. 구조 변경을 따라가기

창문의 변이 나뉘거나 합쳐지면 덮개도 대응하는 변만 나누고 합친다.

```csharp
    private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
    {
        if (change.Type == MeshEvents.Split) SplitSide(edge, (Edge)change.Other);
        if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeSides((Edge)change.Other);
    });

    private void SplitSide(Edge edge, Edge added)
    {
        _vertices[edge.From].TryGetEdge(_vertices[added.To], out var side);
        side.Split();
        _vertices.Add(edge.To, side.To);
        Follow(added);
    }

    private void MergeSides(Edge removed)
    {
        _vertices.Remove(removed.From.IsDisposed ? removed.From : removed.To, out var vertex);
        vertex.Edges[0].Merge(vertex.Edges[1]);
    }
}
```

- Split과 Merge는 바로 전달되고, 편집이 끝나면 Shape가 이어진다. 위의 예에서 새 점의 위치는 이때 `Place`가 맞춘다.
- Merge는 남는 쪽과 없어지는 쪽에 모두 전달되므로, 한쪽에서만 처리하려면 `IsDisposed`로 구분한다.
- 아래층의 점을 나누거나 Element를 나누면 Poly의 점과 변이 복사본으로 바뀔 수 있다. 이런 편집까지 따라가는 층은 Vertex의 Split·Merge와 Edge의 Replace에서 `change.Other`로 구독을 옮긴다.

## 4. 출력하기

### 4-1. UV와 음영

```csharp
wall.ProjectUV(2f); // one texture covers two units
wall.Smooth(30f);   // Polys that differ by up to 30 degrees blend into each other
```

`ProjectUV`는 Poly가 향한 쪽에서 텍스처를 입힌다. Poly 하나를 다른 평면에 맞추려면 `poly.ProjectUV(origin, u, v)`를, 꼭짓점 하나의 UV를 정하려면 `poly.SetUV(vertex, uv)`를 사용한다. 변 하나의 음영은 `edge.IsSmooth`로 정한다.

둘 다 호출한 시점의 모양으로 계산하므로, 모양을 바꾼 뒤 다시 맞추려면 다시 호출한다. 변을 나누면 새 점의 UV는 양 끝 사이의 값이 된다.

### 4-2. 메시 쓰기

```csharp
var buffer = new MeshBuffer();

if (model.TryWriteTo(buffer))
{
    foreach (var (material, indices) in buffer.Indices)
    {
        // three indices for each triangle, into buffer.Positions, Normals, and UVs
    }
}
```

`Element.TryWriteTo`로 Element 하나만 쓸 수도 있다. 버퍼에 이미 있는 내용 뒤에 더하므로 다시 쓰려면 `Clear`를 먼저 호출한다. 외곽선이 꼬인 Poly가 있으면 false를 반환하고 버퍼를 바꾸지 않는다.

편집할 때마다 메시를 갱신하려면 Model의 알림을 구독한다. 여러 층이 함께 바뀌어도 한 번만 호출된다.

```csharp
model.EventHub.Connect(this).OnUpdated(WriteMesh);
```

## 5. 저장과 복원

편집을 끝낼 때 Element와, 도메인 객체가 쓰던 부분의 번호를 저장한다.

```csharp
var data = wall.Save();
var windowIndex = window.Index;
model.Dispose();

// later
model = new Model();
wall = model.CreateElement(data);
window = wall.Polys[windowIndex];
```

번호는 부분을 지우면 바뀔 수 있으므로 저장할 때 함께 읽는다. 이벤트 구독은 저장되지 않으며 위층을 만들면서 다시 연결한다.

ElementData는 배열만 가지므로 벡터 변환기를 등록해 JSON으로 저장할 수 있다.

```csharp
using System.Text.Json;
using BlackThunder.UniEngine.Utilities.Json;

var options = new JsonSerializerOptions().AddUniEngineConverters();
var text = JsonSerializer.Serialize(data, options);
var loaded = JsonSerializer.Deserialize<ElementData>(text, options);
```

배열의 길이나 번호가 맞지 않는 데이터로 복원하면 ArgumentException이 발생하고 Model은 바뀌지 않는다.
