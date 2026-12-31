# Spatial System 사용 예시

Spatial System은 월드를 설정하고, 월드에 핸들을 등록하고, 월드에 질의하는 순서로 사용한다. 월드를 만드는 방법은 엔진마다 다르지만, 그 뒤에는 어느 엔진에서나 공통 CollisionSpace와 ColliderHandle을 사용한다. Unity에서 월드를 만들고 Collider를 등록하는 방법은 Unity 어댑터 패키지의 문서에 있다.

별도 설명이 없으면 예제의 agency와 space는 서로 연결한 Agency와 Space이고, subject는 애플리케이션의 도메인 객체이다. 2D와 3D는 차원별 타입만 다르고 사용 방법은 같다.

도형을 옮기며 충돌 알림, 필터, 월드 범위와 질의의 결과를 직접 확인하려면 [Spatial System 시각화 예제](../../../../samples/01-Infrastructure/04-T.1-SpatialSystem/README.md)를 실행한다.

## 목차

1. 월드 설정 방법
    - 1-1. Rapier 월드
    - 1-2. Simplex 월드
    - 1-3. 월드 갱신
    - 1-4. 월드 범위
    - 1-5. 월드 해제
    - 1-6. 2D 물리 월드

2. 핸들 등록 및 삭제 방법
    - 2-1. 기본 형상 생성
    - 2-2. 연결 전에 만들기
    - 2-3. Snap
    - 2-4. 핸들 삭제
    - 2-5. 강체
    - 2-6. 타일 지형
    - 2-7. 여러 도형을 하나로

3. 질의 방법
    - 3-1. 일회성 질의와 필터
    - 3-2. Ray 공유
    - 3-3. 태그로 결과 고르기
    - 3-4. 현재 충돌 읽기
    - 3-5. 막히지 않게 이동하기

## 1. 월드 설정 방법

월드는 Agency와 Space 한 쌍으로 이루어진다. Agency는 엔진의 물리 월드를 맡고, Space는 소비자가 그 월드를 사용하는 공통 창구이다. 둘을 따로 만들어 `space.Connect(agency)`로 한 번 연결한다.

월드가 여러 개 필요하면 월드마다 Agency와 Space를 한 쌍씩 만들고 각각 갱신한다.

### 1-1. Rapier 월드

```csharp
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;

using var agency = new CollisionAgency3DRapier();
using var space = new CollisionSpace3D();
space.Connect(agency);
```

using은 space, agency 순으로 해제하며, 네이티브 월드는 agency를 해제할 때 사라진다. 네이티브 라이브러리는 Windows x64용이며 제약은 [Engine Binding](04.%20Engine%20Binding.md)의 Rapier 연결을 따른다.

### 1-2. Simplex 월드

점·선분·삼각형을 찾을 때 사용한다. 메시의 점·변·면처럼 부피가 없는 형상이 이에 해당한다.

```csharp
using BlackThunder.UniEngine.Simplex;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Simplex;

using var agency = new CollisionAgency3DSimplex();
using var space = new CollisionSpace3D();
space.Connect(agency);

var colliderObject = agency.CreateSimplexCollider(new Simplex3D(new Vector3(0f, 1f, 0f)));
var handle = space.BindCollider(colliderObject, subject);

colliderObject.Shape = new Simplex3D(new Vector3(0f, 2f, 0f)); // moves it
var found = space.OverlapSphere(Vector3.Zero, 2f);             // handle, without an Update
```

`space.CreateBoxCollider` 같은 공통 형상은 만들 수 없고, 핸들의 Pose로 옮길 수도 없다. 이 밖의 제약은 [Engine Binding](04.%20Engine%20Binding.md)의 Simplex 연결을 따른다.

### 1-3. 월드 갱신

```csharp
space.Update(deltaTime);
```

Update는 바뀐 설정을 적용하고 엔진의 충돌 결과를 반영한 뒤 콜백을 호출한다. 물리 시간을 진행할지는 Agency의 진행 방식에 따라 다르다.

| 진행 방식 | 기본으로 사용하는 월드 | Update의 동작 |
| --- | --- | --- |
| Manual | Rapier·Simplex 월드, Unity의 독립 월드 | Unity와 Rapier의 2D 물리 월드는 물리를 한 번 진행한다. 그 밖의 Rapier와 Simplex는 시간을 진행하지 않고 충돌 판정만 갱신한다. |
| External | Unity의 기존 물리 월드 | 물리를 진행하지 않고 외부에서 진행한 결과를 반영한다. |

Rapier의 2D 공간에서는 `space.Refresh()`로 시간을 진행하지 않고 설정과 자세를 반영하고 콜백을 받을 수 있다.

External에서도 설정·관계·콜백 처리를 위해 Update를 호출한다. 새 물리 단계가 없으면 마지막 접촉점으로 Stay를 전달한다. Rapier에서는 형상을 만들거나 옮긴 뒤 Update를 호출해야 질의 결과가 정확하다. Simplex의 질의는 바로 정확하며 접촉만 Update를 기다린다.

### 1-4. 월드 범위

```csharp
var bounds = new SpatialBounds<Vector2>(new Vector2(-100f, -50f), new Vector2(100f, 50f));
space.SetBounds(bounds);
if (space.Bounds is SpatialBounds<Vector2> area)
{
    var inside = area.Contains(new Vector2(120f, 10f));
    var limited = area.Clamp(new Vector2(120f, 10f));
}

space.SetBounds(bounds, SpatialBoundsMode.Physical);
space.ClearBounds();
```

첫 설정은 Logical이다. 이때 HasBounds는 true이며 예제의 inside는 false, limited는 (100, 10)이다. Physical로 바꾸면 경계에 고정된 벽이 생긴다. ClearBounds를 호출하면 Bounds는 null, BoundsMode는 None, HasBounds는 false가 된다.

Agency가 범위를 요청하면 Space는 연결할 때와 요청이 바뀔 때 그 값을 적용한다.

### 1-5. 월드 해제

Agency와 Space는 만든 쪽이 각각 해제한다. 한쪽을 해제해도 다른 쪽은 해제되지 않는다.

| 해제한 것 | 함께 해제되는 것 | 남는 것 |
| --- | --- | --- |
| Space | 소속 핸들과 공유 질의 | Agency |
| Agency | Collider Object 전체, Owned인 물리 월드 | Space와 핸들. 연결이 끊긴 상태로 남는다. |

Agency를 해제해도 Borrowed 원본은 유지한다.

Agency가 먼저 사라지면 Space는 Disconnected를 받는다.

```csharp
space.Disconnected += RebuildWorld;
```

RebuildWorld는 소비자 메서드이다. 끊긴 Space는 다시 연결할 수 없으므로 새 Agency와 새 Space를 만든다.

### 1-6. 2D 물리 월드

중력과 힘으로 움직이는 물체가 필요하면 CollisionSpace2D 대신 PhysicalSpace2D를 사용한다.

```csharp
using var agency = new PhysicalAgency2DRapier();
using var space = new PhysicalSpace2D { Gravity = new Vector2(0f, -9.81f) };
space.Connect(agency);

const float step = 1f / 120f;
elapsed += frameTime;
while (elapsed >= step)
{
    space.Update(step);
    elapsed -= step;
}
```

Update는 받은 시간만큼 물리를 한 단계 진행한다. 결과가 프레임 속도에 따라 달라지지 않도록 예제처럼 일정한 간격으로 나누어 호출한다. elapsed와 frameTime은 앱이 관리하는 남은 시간과 이번 프레임의 시간이다.

## 2. 핸들 등록 및 삭제 방법

핸들은 월드에 등록한 Collider 하나를 나타낸다. 등록할 Collider에 따라 방법을 고른다.

| 등록할 Collider | 방법 |
| --- | --- |
| 새 기본 형상 | `space.CreateBoxCollider` 등 |
| 2D 타일 지형 | `space.CreateTileCollider` |
| 여러 도형으로 된 2D 형상 | `space.CreateCompositeCollider` |
| 새 점·선분·삼각형 | `agency.CreateSimplexCollider`로 만든 뒤 `space.BindCollider` |

### 2-1. 기본 형상 생성

```csharp
var callbacks = new ColliderCallbacks<Vector3>(
    triggerEnter: info => Console.WriteLine($"Entered {info.Subject}"),
    triggerExit: info => Console.WriteLine($"Exited {info.Subject}"));
var sensor = space.CreateBoxCollider(subject, Vector3.One,
    callbacks: callbacks, layers: 1U, masks: 2U | 4U);
sensor.IsTrigger = true;

space.CreateBoxCollider("wall", Vector3.One,
    new Transform3D(new Vector3(0.8f, 0f, 0f), Quaternion.Identity), layers: 2U);
space.Update(deltaTime);
```

Update에서 sensor와 wall이 겹친 것을 발견하여 'Entered wall'을 출력한다. 2D는 Box·Circle·Capsule, 3D는 Box·Sphere·Capsule을 만들 수 있다.

- **Subject:** 필수이며 생성 후 바꿀 수 없다. 여러 핸들에 같은 Subject를 주면 상대는 이들을 하나의 대상으로 관찰한다.
- **콜백:** 생성할 때 한 번 전달한다. Subject가 같아도 핸들마다 따로 호출한다.
- **Layers·Masks:** 레이어 번호가 아닌 uint 비트이다. Layers는 이 형상이 무엇인지 나타내며 비트 하나만 지정한다. Masks는 무엇과 부딪히는지 나타내며 `2U | 4U`처럼 여러 비트를 지정할 수 있다. 양쪽의 Layers와 상대 Masks가 모두 겹쳐야 충돌한다.
- **설정 변경:** Enabled·IsTrigger·Layers·Masks 변경은 다음 Update에 적용한다.

핸들을 옮길 때는 Pose를 바꾼다. 공간의 물체는 화면 객체와 분리되어 있으므로 둘의 자세를 맞추는 일은 앱이 맡는다.

```csharp
sensor.Pose = new Transform3D(new Vector3(0f, 2f, 0f), Quaternion.Identity);
space.Update(deltaTime);
```

### 2-2. 연결 전에 만들기

Space를 Agency에 연결하기 전에도 형상을 미리 만들 수 있다.

```csharp
var space = new CollisionSpace2D();
var box = space.CreateBoxCollider(subject, Vector2.One);
box.Enabled = false;
space.Connect(agency);
space.Update(deltaTime);
```

연결 전의 box는 생성 값과 Enabled 설정만 보관하며 질의·알림에 나타나지 않는다. Connect가 Agency로 엔진 원본을 만들고, 보관한 값은 다음 Update에 적용한다. 연결 전에 지정하지 않은 엔진 값을 읽으면 InvalidOperationException이다.

핸들만 먼저 만들어 두었다가 Collider Object에 연결할 수도 있다. 형상별 핸들은 같은 형상의 Collider Object에만 연결되며, 다르면 ArgumentException이다.

```csharp
var box = new BoxCollider3D(space, subject);
box.Connect(colliderObject);
```

### 2-3. Snap

SnapHandle은 월드 위치를 받아 스냅할 위치를 계산하는 핸들이다. 스냅용 Collider를 기존 Collider와 별도로 만들려면 연결하지 않은 Collider Object를 준비한다.

```csharp
var colliderObject = agency.CreateSimplexCollider(new Simplex3D(
    new Vector3(-5f, 0f, -5f), new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, -5f)));
var snap = new SnapHandle<Vector3>(space, subject, p => new Vector3(p.X, 1f, p.Z));
snap.Connect(colliderObject);
```

질의로 찾은 핸들이 `ISnapHandle<P>`이면 스냅 위치를 얻는다.

```csharp
if (space.Raycast(origin, direction, out var hit) && hit.Collider is ISnapHandle<Vector3> target)
{
    var desiredPosition = target.GetDesiredPoint(hit.Point);
}
```

agency는 CollisionAgency3DSimplex이다. Snap은 자기 Collider Object와 충돌 상태를 가지며, 계산 결과의 적용은 소비자가 맡는다.

### 2-4. 핸들 삭제

```csharp
handle.Dispose();
```

Dispose는 관계를 정리하고 생성할 때 전달한 disposed 콜백을 한 번 호출한다. Exit는 보장하지 않는다. Collider Object가 함께 해제되는지는 등록한 방법에 따라 다르다.

| 등록한 방법 | Collider Object |
| --- | --- |
| `space.CreateBoxCollider` 등 | 핸들과 함께 해제된다. |
| `space.BindCollider`, `handle.Connect` | 남는다. 원본과의 연결까지 끝내려면 만든 쪽이 colliderObject도 Dispose한다. |

Collider Object나 Agency가 먼저 사라지면 핸들은 해제되지 않고 연결이 끊기며 disconnected 콜백을 받는다.

```csharp
var callbacks = new ColliderCallbacks<Vector3>(
    disposed: () => Forget(subject), disconnected: () => Rebuild(subject));
```

Forget·Rebuild는 소비자 메서드이다. 진행 중이던 관계는 다음 Update에 Exit로 끝난다. 끊긴 핸들은 다시 연결할 수 없으므로 새로 만든다.

### 2-5. 강체

PhysicalSpace2D에서는 강체를 만들고 그 강체에 형상을 붙인다.

```csharp
var ball = space.CreateBody(subject, BodyType2D.Dynamic, new Transform2D(new Vector2(0f, 5f), 0f));
ball.CreateCircleCollider(0.5f).Friction = 0.6f;
ball.Mass = 2f;
ball.AddForce(new Vector2(4f, 0f), ForceMode2D.Impulse); // 2 meters per second at once

space.CreateBoxCollider("floor", new Vector2(20f, 1f));  // stands still without a body
space.Update(step);
var position = ball.Position;
```

힘에 따라 움직이는 물체는 Dynamic, 코드로 옮기는 물체는 Kinematic으로 만든다. 강체를 옮기면 붙은 형상도 함께 움직이므로 형상의 Pose는 바꾸지 않는다. 계속 미는 힘은 매 단계 AddForce를 호출하고, `ball.Dispose()`는 붙은 형상까지 함께 해제한다. 나머지 설정은 [Physical System](03.2.%20Physical%20System.md)을 따른다.

### 2-6. 타일 지형

타일로 그린 바닥과 벽은 칸의 목록으로 한 번에 만든다. Rapier의 2D 공간에서 사용할 수 있다.

```csharp
var cells = new List<Vector2Int>();
for (var x = 0; x < 20; x++) cells.Add(new Vector2Int(x, -1)); // the top of this floor is y = 0
var ground = space.CreateTileCollider(map, new Vector2(0.5f, 0.5f), cells);

cells.Remove(new Vector2Int(5, -1));
ground.Cells = cells; // opens a hole
```

칸 (x, y)는 칸 크기의 x배에서 x+1배까지를 차지한다. 목록을 고친 뒤에는 Cells에 다시 지정해야 반영된다. 지형 전체가 Collider 하나이므로 어느 칸에 닿았는지는 접점의 위치로 구한다.

### 2-7. 여러 도형을 하나로

상자, 원, 캡슐, 볼록 다각형을 모아 Collider 하나로 만든다. Rapier의 2D 공간에서 사용할 수 있으며, 강체에는 `body.CreateCompositeCollider`로 붙인다.

```csharp
var car = space.CreateBody("car", BodyType2D.Dynamic, new Transform2D(new Vector2(0f, 1f), 0f));
var shape = car.CreateCompositeCollider(new[]
{
    CompositePart2D.Box(new Vector2(2f, 0.5f)),
    CompositePart2D.Polygon(new Vector2(-0.7f, 0.25f), new Vector2(0.7f, 0.25f), new Vector2(0.4f, 0.7f),
        new Vector2(-0.4f, 0.7f)),
    CompositePart2D.Circle(0.25f, new Vector2(-0.6f, -0.25f)),
    CompositePart2D.Circle(0.25f, new Vector2(0.6f, -0.25f)),
});

shape.Parts = damagedParts; // replaces all parts at once
```

부품의 위치와 각도는 Collider 안에서의 값이다. 부품마다 다른 Subject나 콜백이 필요하면 Collider를 따로 만든다. 부품의 배치와 한계는 [Collision System](03.1.%20Collision%20System.md)의 복합 형상을 따른다.

## 3. 질의 방법

질의는 연결된 핸들만 찾으며, 물리 시간을 진행하거나 핸들의 충돌 상태를 바꾸지 않는다. 목적에 따라 방법을 고른다.

| 목적 | 방법 |
| --- | --- |
| 필요할 때 한 번 찾기 | Space의 Raycast·RaycastAll·Overlap 계열 |
| 같은 질의의 결과를 여러 곳에서 매 틱 읽기 | 광선은 `Ray<P>`, 점은 `Pointer<P>` |
| 핸들과 지금 충돌 중인 상대 읽기 | 핸들의 Collisions |
| 핸들이 막히지 않고 갈 수 있는 거리 알기 | 2D 핸들의 CastMove·CastRotate |

### 3-1. 일회성 질의와 필터

```csharp
if (space.Raycast(new Vector2(0f, 5f), -Vector2.UnitY, out var hit))
    Console.WriteLine($"{hit.Collider.Subject} at {hit.Distance}");

var hits = space.OverlapCircle(Vector2.Zero, 3f, new SpatialQueryFilter(4U));
```

`SpatialQueryFilter(4U)`는 Layers에 4U 비트가 있는 핸들만 찾는다. 질의는 Layers만 거르므로 Masks로 충돌이 차단된 형상도 찾을 수 있다.

Raycast만 필요하고 형상 생성·Pose·Overlap이 필요 없는 소비자는 차원별 타입 대신 `CollisionSpace<Vector2>`나 `CollisionSpace<Vector3>`를 받을 수 있다.

### 3-2. Ray 공유

다음은 오른쪽으로 20만큼 조회하는 예이다. Ray는 공간의 QueryManager와 이름을 전달해 한 번 만들고, 월드와 질의를 차례로 갱신한다.

```csharp
var ray = new Ray<Vector2>(space.QueryManager, "sight", origin, Vector2.UnitX, 20f);

space.Update(deltaTime);
space.QueryManager.Update();
var hits = ray.Hits;
if (hits.Count > 0) ShowTarget(hits[0].Collider.Subject, hits[0].Point);
```

origin은 시작점이고 ShowTarget은 앱의 표시 함수이다. 다음 틱에 같은 두 Update를 실행하면 정지한 광선 안으로 들어온 물체도 찾는다. 일시 중지는 `ray.Enabled = false`를 사용한다. 더 쓰지 않으면 `ray.Dispose()`로 없애고, 그대로 두면 space를 해제할 때 함께 해제된다.

ray를 전달받지 않은 곳에서는 이름으로 같은 질의를 찾는다.

```csharp
if (space.QueryManager.TryFind("sight", out var query) && query.Hits.Count > 0)
    ShowTarget(query.Hits[0].Collider.Subject, query.Hits[0].Point);
```

점을 포함한 대상을 찾을 때는 `Pointer<P>`를 같은 방법으로 사용한다. 조건은 Position 하나이다. 겹친 2D 대상은 핸들의 Z가 작은 것부터 나온다. 화면 위치로 조회하는 예제는 [Selection System 사용법](../04-T.2-SelectionSystem/Usage.md)의 공유 질의 절을 참고한다.

### 3-3. 태그로 결과 고르기

```csharp
rock.SetTags(new[] { "stone", "decor" });
var stones = new List<ColliderHandle<Vector2>>();
foreach (var hit in space.OverlapCircle(center, radius))
{
    if (hit.Tags.Contains("stone")) stones.Add(hit);
}
```

rock은 ColliderHandle2D이고 Contains는 System.Linq의 확장 메서드이다. 태그는 즉시 반영되며 충돌·콜백·질의 필터를 바꾸지 않으므로, 소비자가 질의 결과에서 직접 고른다. 같은 Subject의 핸들마다 다른 태그를 붙일 수 있다.

### 3-4. 현재 충돌 읽기

핸들의 Collisions는 마지막 Update에서 확인한 상대를 Subject별로 모은 목록이다. Filtered는 Layers·Masks로 거른 읽기 전용 View를 만든다.

```csharp
var view = handle.Filtered(layers: 1U, masks: 2U);
foreach (var other in view.Collisions)
{
    object opponentSubject = other.Subject;
    foreach (var contact in other.Contacts)
    {
        IColliderHandle<Vector3> opponent = contact.Handle;
        foreach (var point in contact.ContactPoints)
        {
            var position = point.Position;
            var towardSelf = point.Normal;
            var separation = point.Separation;
        }
    }
}
```

- 상대의 여러 핸들이 같은 Subject를 가지면 하나의 CollisionInfo 아래 여러 Contact로 나타난다. Contact.Handle은 상대 핸들의 읽기 인터페이스이다.
- CollisionInfo.ContactPoints는 모든 Contact의 접촉점을 모은 것이다. Trigger의 점 목록은 비어 있다.
- 목록을 보관하면 이후 Update에서도 값이 유지된다.

충돌 결과만 읽는 소비자에게는 `IColliderHandle<Vector3>`나 View를 전달한다. 둘 다 핸들의 수명을 소유하지 않으며 IDisposable을 요구하지 않는다. 설정 변경과 해제는 핸들을 보유한 조립부가 맡는다.

### 3-5. 막히지 않게 이동하기

CastMove와 CastRotate는 핸들을 옮기지 않고 갈 수 있는 비율을 알려 준다. Rapier의 2D 공간에서 사용할 수 있다.

```csharp
void Move(Vector2 translation)
{
    var free = translation * player.CastMove(translation).Fraction;
    player.Pose = new Transform2D(player.Pose.Position + free, player.Pose.Rotation);
}

Move(new Vector2(0f, fall));
Move(new Vector2(walk, 0f));
```

player는 ColliderHandle2D이다. 한 번의 검사는 처음 막힌 곳에서 끝나므로, 바닥을 누르며 걷는 움직임은 세로와 가로를 나누어 검사한다. 앞서 옮긴 자세는 Update 없이 다음 검사에 반영된다.

막은 상대와 닿은 곳은 결과에서 읽는다. 표면에 가까이 있는 상대를 모두 찾을 때는 OverlapCollider를 사용한다.

```csharp
var result = player.CastRotate(30f);
if (result.IsBlocked) ShowTarget(result.Collider.Subject, result.Point);

var touching = space.OverlapCollider(player, 0.005f);
```
