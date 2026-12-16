# Simplex 사용법

Simplex는 SimplexWorld3D에 형상을 추가하고, 필요할 때 범위를 주어 찾는 순서로 사용한다. 콜백과 레이어가 필요하거나 엔진을 바꿀 수 있어야 하면 [Spatial System](../04-T.1-SpatialSystem/Usage.md)으로 사용한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다.

## 목차

1. 형상 추가와 이동

2. 찾기
    - 2-1. 범위로 찾기
    - 2-2. 광선으로 찾기

3. 통과하는 삼각형 찾기

## 1. 형상 추가와 이동

항목의 타입은 자유롭게 정한다. 항목마다 형상을 하나 가지며, 같은 항목에 다시 지정하면 형상이 바뀐다.

```csharp
using System.Numerics;
using BlackThunder.UniEngine.Simplex;

var world = new SimplexWorld3D<string>();

world.Set("point", new Simplex3D(new Vector3(0f, 1f, 0f)));
world.Set("line", new Simplex3D(new Vector3(-5f, 0f, 1f), new Vector3(5f, 0f, 1f)));
world.Set("floor", new Simplex3D(Vector3.Zero, new Vector3(0f, 0f, 4f), new Vector3(4f, 0f, 0f)));

world.Set("point", new Simplex3D(new Vector3(0f, 2f, 0f))); // moves it
world.Remove("line");
```

## 2. 찾기

### 2-1. 범위로 찾기

```csharp
var near = world.OverlapSphere(Vector3.Zero, 1f);                    // floor
var along = world.OverlapCapsule(Vector3.Zero, Vector3.UnitY, 1f);   // point, floor
var inside = world.OverlapBox(Vector3.Zero, Quaternion.Identity, Vector3.One);
```

상자의 크기는 전체 길이이다. 결과에는 거리가 없으므로 가까운 순서가 필요하면 `shape.GetDistance(position)`으로 정렬한다.

### 2-2. 광선으로 찾기

```csharp
foreach (var hit in world.Raycast(new Vector3(1f, 3f, 1f), -Vector3.UnitY, 10f))
{
    // hit.Item is floor, at (1, 0, 1), 3 away, and hit.Normal points up
}
```

방향의 길이는 1이 아니어도 되며 거리는 항상 좌표의 단위이다.

## 3. 통과하는 삼각형 찾기

```csharp
world.Set("wall", new Simplex3D(
    new Vector3(1f, -0.5f, 1f), new Vector3(1f, 3.5f, 1f), new Vector3(1f, 3.5f, 9f)));

foreach (var pair in world.FindCrossings())
{
    var (from, to) = (pair.Crossing.From, pair.Crossing.To); // between (1, 0, 1) and (1, 0, 2)
    var wayOut = pair.Crossing.Normal * pair.Crossing.Depth; // takes floor, the first one, out of wall
}
```

살펴볼 필요가 없는 쌍은 `FindCrossings((first, second) => …)`처럼 조건을 주어 뺀다. 두 삼각형만 비교할 때는 SimplexWorld3D 없이 `first.TryCross(second, out var crossing)`을 사용한다.
