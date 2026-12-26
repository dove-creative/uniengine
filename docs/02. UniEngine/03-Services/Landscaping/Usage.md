# Landscaping 사용법

Landscaping은 소품을 만들고 옮기는 코드를 연결한 뒤, 범위마다 배치 작업을 만들어 편집하고 확정하는 순서로 사용한다.

예제의 space는 물리 엔진에 연결한 CollisionSpace3D이다. 각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다.

## 목차

1. 소품 연결
    - 1-1. 소품과 Factory
    - 1-2. Placer
    - 1-3. Landscaper 만들기

2. 배치하기
    - 2-1. 점
    - 2-2. 선
    - 2-3. 다각형
    - 2-4. 반전

3. 밀도 검사의 대상 정하기

4. 2D에서 사용하기

## 1. 소품 연결

### 1-1. 소품과 Factory

소품은 IProp을 구현한다. 다각형 배치에도 사용할 소품은 `ISpatialProp<P>`를 구현해 자기 Collider를 제공하고, 폐기할 때 함께 정리한다.

```csharp
using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

public class Pebble : ISpatialProp<Vector3>
{
    public ColliderHandle<Vector3> Collider => Body;
    public SphereCollider3D Body { get; }
    public float Size { get; }
    public float Turn { get; } // degrees
    public bool IsFlipped { get; set; }

    public Pebble(CollisionSpace3D space, float size, float turn)
    {
        Size = size;
        Turn = turn;
        Body = space.CreateSphereCollider(this, 0.1f * size);
        Body.SetTags(new[] { "decor", "pebble" });
    }

    public void Dispose() => Body.Dispose();
}

public class PebbleFactory : IPropFactory
{
    private readonly CollisionSpace3D _space;
    public PebbleFactory(CollisionSpace3D space) => _space = space;

    public IProp Create(Random random)
    {
        var size = 0.9f + 0.2f * (float)random.NextDouble();
        var turn = 360 * (float)random.NextDouble();
        return new Pebble(_space, size, turn);
    }
}
```

Factory는 전달받은 random으로만 외형과 태그를 정한다. 편집 중에 소품을 다시 만들어도 같은 모습이 되게 하기 위해서이다.

### 1-2. Placer

Placer는 미리보기 소품을 옮기고, 확정한 소품을 넘겨받는다. 옮길 때는 위치와 함께 선의 방향, 각도, 반전을 받는다.

```csharp
public class PebblePlacer : IPropPlacer<Vector3>
{
    public List<IProp> Placed { get; } = new();

    public void Move(IProp prop, PropPlacement<Vector3> placement)
    {
        var pebble = (Pebble)prop;
        var line = placement.Direction;
        var turn = placement.HasDirection ? MathF.Atan2(-line.Z, line.X) * 180 / MathF.PI : pebble.Turn;
        var radians = (turn + placement.Angle) * MathF.PI / 180;

        pebble.Body.Pose = new Transform3D(placement.Point, Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians));
        pebble.IsFlipped = placement.IsFlipped;
    }

    public void Place(IReadOnlyList<IProp> props) => Placed.AddRange(props);
}
```

선에 놓을 때는 소품의 X축을 선의 방향에 맞추고 각도만큼 Y축으로 돌린다. 점과 다각형에는 방향이 없으므로 Factory에서 무작위로 정한 Turn을 사용한다.

Place가 예외 없이 끝나면 소품의 소유권이 앱으로 넘어간다. 이후의 이동과 폐기는 앱이 맡는다.

### 1-3. Landscaper 만들기

```csharp
var placer = new PebblePlacer();
var landscaper = new Landscaper<Vector3>(
    new[] { new PebbleFactory(space) }, placer,
    spatial: new LandscapeSpatial3D(space));
```

- Factory를 여러 개 전달하면 소품마다 하나를 같은 확률로 고른다.
- 점과 선만 놓는다면 spatial을 생략할 수 있다.
- seed를 지정하면 같은 순서로 만든 작업이 같은 배치를 낸다.

## 2. 배치하기

작업은 using으로 감싼다. 확정하지 않고 끝나면 미리보기 소품이 정리된다.

### 2-1. 점

```csharp
using (var point = landscaper.Point())
{
    point.Start(new Vector3(1, 0, 1));
    point.SetPoint(new Vector3(2, 0, 1)); // moves the same prop
    point.Place();
}
```

### 2-2. 선

간격은 월드 길이이다. 두 번째 값은 간격에 대한 흔들림의 비율이며 0에서 1까지이다.

```csharp
using (var line = landscaper.Linear(0.5, 0.4))
{
    line.Start(new Vector3(0, 0, -5));
    line.SetEndpoint(new Vector3(4, 0, -5)); // 9 props
    line.Place();
}
```

소품은 선과 나란히 놓인다. 선에서 틀어질 수 있는 각도는 최소와 최대로 정하며 단위는 도이다. 아무 방향으로나 놓으려면 -180과 180을 지정한다.

```csharp
using (var line = landscaper.Linear(0.5, minAngle: -15, maxAngle: 15))
{
    line.Start(new Vector3(0, 0, -8));
    line.SetEndpoint(new Vector3(4, 0, -8));
    line.Place();
}
```

### 2-3. 다각형

포인터를 움직이는 동안 AddPreview로 임시 꼭짓점을 옮기고, 클릭하면 Decide로 확정한다. 마지막 꼭짓점을 되돌리려면 RemoveLastPoint를 사용한다.

```csharp
using (var area = landscaper.Poly(1.5))
{
    area.Start(new Vector3(0, 0, 10));
    foreach (var corner in new[] { new Vector3(6, 0, 10), new Vector3(6, 0, 16), new Vector3(0, 0, 16) })
    {
        area.AddPreview(corner);
        area.Decide();
    }

    if (!area.Place()) Console.WriteLine("The outline crosses itself or has no area.");
}
```

구역의 외곽선을 이미 알고 있으면 Start와 편집 없이 Place에 꼭짓점을 모두 전달한다. 꼭짓점마다 미리보기를 계산하지 않으므로 훨씬 빠르며, 같은 시드라면 결과는 하나씩 확정했을 때와 같다.

```csharp
using (var area = landscaper.Poly(1.5))
{
    area.Place(new[] { new Vector3(10, 0, 10), new Vector3(16, 0, 10), new Vector3(16, 0, 16) });
}
```

임시 꼭짓점은 배치에 포함되지 않으므로, 마지막 꼭짓점도 Decide로 확정한 뒤에 Place를 호출한다. Place가 false를 반환하면 작업은 편집 상태로 남아 꼭짓점을 고칠 수 있다.

### 2-4. 반전

작업을 만들 때 randomFlip을 켜면 소품의 절반 정도가 뒤집힌다. 점·선·다각형에서 모두 사용할 수 있다.

```csharp
using (var area = landscaper.Poly(1.5, randomFlip: true))
{
    area.Place(new[] { new Vector3(20, 0, 10), new Vector3(26, 0, 10), new Vector3(26, 0, 16) });
}
```

## 3. 밀도 검사의 대상 정하기

다각형 배치는 주변에 같은 종류의 소품이 이미 있으면 그 자리를 비운다. 기본으로는 소품의 태그를 모두 가진 객체만 센다. 위의 자갈은 decor와 pebble을 모두 가진 객체만 피한다.

장식물이라면 종류와 관계없이 피하게 하려면 조회 태그를 지정한다. 이때는 채택된 자리의 소품만 만들므로 미리보기도 더 가볍다.

```csharp
using var sparse = landscaper.Poly(0.5, new[] { "decor" });
```

지면처럼 항상 닿아 있는 Collider는 검사에서 빠져야 한다. 소품에 태그를 주고 지면에는 같은 태그를 주지 않거나, 지면의 충돌 레이어를 조회에서 제외한다.

```csharp
const uint Props = 1U << 0; // the ground uses another layer
var spatial = new LandscapeSpatial3D(space, new SpatialQueryFilter(Props));
```

## 4. 2D에서 사용하기

위치 타입을 Vector2로 바꾸고 CollisionSpace2D와 LandscapeSpatial2D를 사용한다. 소품의 Collider는 CircleCollider2D 같은 2D 핸들로, 자세는 Transform2D로 바꾼다. Transform2D의 회전은 도 단위이므로 선 방향의 각도에 받은 각도를 더하면 된다. 작업을 만들고 편집하는 방법은 같다.
