# Spatial System 사용 예시

Spatial System은 월드를 설정하고, 월드에 핸들을 등록하고, 월드에 질의하는 순서로 사용한다. 월드를 만드는 방법은 엔진마다 다르지만, 그 뒤에는 어느 엔진에서나 공통 CollisionSpace와 ColliderHandle을 사용한다.

별도 설명이 없으면 예제의 agency와 space는 서로 연결한 Agency와 Space이고, subject는 애플리케이션의 도메인 객체이다. 2D와 3D는 차원별 타입만 다르고 사용 방법은 같다.

도형을 옮기며 충돌 알림, 필터, 월드 범위와 질의의 결과를 직접 확인하려면 [Spatial System 시각화 예제](../../../../samples/01-Infrastructure/04-T.1-SpatialSystem/README.md)를 실행한다.

## 목차

1. 월드 설정 방법
    - 1-1. Rapier 월드
    - 1-2. Unity 매니저에 부착
    - 1-3. Unity 독립 월드
    - 1-4. 기존 Unity 물리 월드
    - 1-5. 월드 갱신
    - 1-6. 월드 범위
    - 1-7. 월드 해제
    - 1-8. Simplex 월드

2. 핸들 등록 및 삭제 방법
    - 2-1. 기본 형상 생성
    - 2-2. 기존 Unity Collider 연결
    - 2-3. Unity 고유 형상
    - 2-4. 연결 전에 만들기
    - 2-5. Snap
    - 2-6. 핸들 삭제

3. 질의 방법
    - 3-1. 일회성 질의와 필터
    - 3-2. Ray 공유
    - 3-3. 태그로 결과 고르기
    - 3-4. 현재 충돌 읽기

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

Unity 없이 사용할 수 있다. using은 space, agency 순으로 해제하며, 네이티브 월드는 agency를 해제할 때 사라진다. 네이티브 라이브러리는 Windows x64용이며 제약은 [Engine Binding](04.%20Engine%20Binding.md)의 Rapier 연결을 따른다.

### 1-2. Unity 매니저에 부착

매니저의 Add Component 메뉴에서 UniEngine → Collision Agency 3D Unity를 선택한다. 2D에서는 Collision Agency 2D Unity를 선택한다. 같은 차원의 PhysicsScene 하나에는 Agency 하나만 둔다.

```csharp
private CollisionSpace3D _space;

private void Awake()
{
    _space = new CollisionSpace3D();
    _space.Connect(GetComponent<CollisionAgency3DUnity>());
}

private void FixedUpdate() => _space.Update(UnityEngine.Time.fixedDeltaTime);
private void OnDestroy() => _space?.Dispose();
```

Agency는 매니저와 같은 Scene의 물리 월드를 Borrowed로 사용한다. 인스펙터에서는 다음 항목을 설정한다.

| 인스펙터 항목 | 기본값 | 적용 시점 |
| --- | --- | --- |
| Simulation Mode | External | Awake와 첫 연결 중 먼저 일어난 시점에 고정한다. 기본 PhysicsScene에서는 External만 지원한다. |
| Bounds Mode | None | Space가 처음 연결할 때 읽는다. None은 요청 없음이며 Logical·Physical은 해당 범위를 요청한다. |
| Min·Max | 각 축 −1·1 | 월드 좌표로 입력한다. 2D는 Vector2, 3D는 Vector3이다. Physical은 모든 축의 길이가 양수여야 한다. |

### 1-3. Unity 독립 월드

기존 Scene과 분리된 물리 월드가 필요하면 매개변수 없는 `Create`를 호출한다.

```csharp
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using UnityEngine;

public class SpatialComposition : MonoBehaviour
{
    private CollisionAgency3DUnity _agency;
    private CollisionSpace3D _space;

    private void Awake()
    {
        _agency = CollisionAgency3DUnity.Create();
        _space = new CollisionSpace3D();
        _space.Connect(_agency);
    }

    private void FixedUpdate() => _space.Update(Time.fixedDeltaTime);

    private void OnDestroy()
    {
        _space?.Dispose();
        if (_agency) _agency.Dispose();
    }
}
```

Create가 전용 Scene과 GameObject를 만들고, Agency를 해제할 때 함께 정리한다.

### 1-4. 기존 Unity 물리 월드

`Create`에 PhysicsScene이나 Scene을 전달하면 해당 물리 월드를 사용한다. 만든 Agency는 앞의 예제와 같이 Space에 연결한다.

```csharp
var defaultAgency = CollisionAgency3DUnity.Create(UnityEngine.Physics.defaultPhysicsScene);
var localAgency = CollisionAgency3DUnity.Create(existingLocalScene,
    SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
```

기본 PhysicsScene은 Borrowed·External로만 사용한다. 기존 로컬 Scene은 소유권과 진행 방식을 지정할 수 있으며, 생략하면 Owned·External이다. Owned이면 Agency를 해제할 때 Scene도 언로드하므로, Scene을 유지하려면 Borrowed를 지정한다.

여러 일반 Scene이 하나의 PhysicsScene을 공유하면 같은 Agency에 연결한다.

### 1-5. 월드 갱신

```csharp
space.Update(deltaTime);
```

Update는 바뀐 설정을 적용하고 엔진의 충돌 결과를 반영한 뒤 콜백을 호출한다. 물리 시간을 진행할지는 Agency의 진행 방식에 따라 다르다.

| 진행 방식 | 기본으로 사용하는 월드 | Update의 동작 |
| --- | --- | --- |
| Manual | Rapier·Simplex 월드, Unity 독립 월드 | Unity는 물리를 한 번 진행한다. Rapier와 Simplex는 시간을 진행하지 않고 충돌 판정만 갱신한다. |
| External | Unity 매니저에 부착, 기존 Unity 물리 월드 | 물리를 진행하지 않고 외부에서 진행한 결과를 반영한다. |

External에서도 설정·관계·콜백 처리를 위해 Update를 호출한다. 새 물리 단계가 없으면 마지막 접촉점으로 Stay를 전달한다. Rapier에서는 형상을 만들거나 옮긴 뒤 Update를 호출해야 질의 결과가 정확하다. Simplex의 질의는 바로 정확하며 접촉만 Update를 기다린다.

### 1-6. 월드 범위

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

Agency가 범위를 요청하면 Space는 연결할 때와 요청이 바뀔 때 그 값을 적용한다. Unity Agency에서는 인스펙터의 Bounds 설정이 요청이다. 예를 들어 3D에서 Bounds Mode를 Physical로, Min을 (−100, 0, −100)으로, Max를 (100, 50, 100)으로 설정하면 연결할 때 벽 여섯 개가 만들어진다.

연결한 뒤에는 인스펙터의 값을 편집하고 **Apply Bounds**를 눌러야 변경된다. 오류가 표시되면 값을 고쳐 다시 적용한다. 기존 범위와 벽은 유효한 설정을 적용할 때까지 유지한다. None을 적용하면 범위와 벽을 해제한다.

### 1-7. 월드 해제

Agency와 Space는 만든 쪽이 각각 해제한다. 한쪽을 해제해도 다른 쪽은 해제되지 않는다.

| 해제한 것 | 함께 해제되는 것 | 남는 것 |
| --- | --- | --- |
| Space | 소속 핸들과 공유 질의 | Agency |
| Agency | Collider Object 전체, Owned인 물리 월드 | Space와 핸들. 연결이 끊긴 상태로 남는다. |

Agency를 해제해도 Borrowed 원본은 유지하며, 시스템이 바꾼 레이어 override와 계측 설정을 복구한다. GameObject의 레이어는 되돌리지 않는다.

Agency가 먼저 사라지면 Space는 Disconnected를 받는다.

```csharp
space.Disconnected += RebuildWorld;
```

RebuildWorld는 소비자 메서드이다. 끊긴 Space는 다시 연결할 수 없으므로 새 Agency와 새 Space를 만든다.

Unity에서는 다음 사항에 유의한다.

- Agency 컴포넌트를 비활성화해도 연결은 유지된다.
- Agency 컴포넌트를 파괴하거나 그 Scene을 언로드하면 연결이 끊긴다.
- 매니저에 부착한 Agency를 코드에서 Dispose하면 설정과 함께 Disposed 상태의 컴포넌트가 매니저에 남는다. 새 연결에는 새 컴포넌트를 사용한다.
- 기본 PhysicsScene을 공유하는 Scene 일부를 언로드해도 다른 Scene의 연결은 끝나지 않는다.

### 1-8. Simplex 월드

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

## 2. 핸들 등록 및 삭제 방법

핸들은 월드에 등록한 Collider 하나를 나타낸다. 등록할 Collider에 따라 방법을 고른다.

| 등록할 Collider | 방법 |
| --- | --- |
| 새 기본 형상 | `space.CreateBoxCollider` 등 |
| 기존 Unity Collider | `agency.CreateColliderObject`로 감싼 뒤 `space.BindCollider` |
| 새 Unity 고유 형상 | `agency.CreateUnityCollider<T>`로 만든 뒤 `space.BindCollider` |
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

핸들을 옮길 때는 Pose를 바꾼다. Unity 독립 월드의 물체는 화면 객체와 분리되어 있으므로 조립부가 자세를 전달한다.

```csharp
private void FixedUpdate()
{
    var position = transform.position;
    var rotation = transform.rotation;
    _sensor.Pose = new Transform3D(
        new System.Numerics.Vector3(position.x, position.y, position.z),
        new System.Numerics.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
    _space.Update(UnityEngine.Time.fixedDeltaTime);
}
```

Unity에서 기본 형상에 필요한 내부 고정 강체와 ColliderObject3DUnity 중계는 엔진 연결 코드가 구성한다. 이 기능은 공개 강체 운동 API가 아니다.

### 2-2. 기존 Unity Collider 연결

```csharp
var colliderObject = agency.CreateColliderObject(existingCollider, SpatialOwnership.Borrowed);
var handle = space.BindCollider(colliderObject, subject,
    new ColliderCallbacks<Vector3>(collisionEnter: info => OnContact(info.Subject)));
```

agency는 CollisionAgency3DUnity, existingCollider는 그 물리 월드에 있는 Unity Collider, OnContact는 소비자 메서드이다. Collider Object는 원본 Collider를 감싼 엔진 쪽 객체이며, space가 같은 Agency에 연결된 뒤에 핸들로 등록할 수 있다.

- 기존 원본의 기본 소유권은 Owned이므로 원본을 유지하려면 Borrowed를 지정한다.
- 같은 원본을 중복 연결할 수 없다.
- `layers`를 생략하면 원본 GameObject의 레이어를 핸들의 Layers로 쓴다. 지정하면 GameObject의 레이어가 바뀐다.
- 핸들의 실제 타입은 원본의 형상을 따른다. existingCollider가 BoxCollider이면 handle은 BoxCollider3D이다.
- `handle.ColliderObject`는 연결한 colliderObject와 같은 객체이다. Agency가 관리하는 전체 목록은 `agency.ColliderObjects`에서 확인한다.
- 여러 Collider를 같은 Subject에 연결해도 [Engine Binding](04.%20Engine%20Binding.md)의 Trigger 식별 제한은 그대로 적용된다.

### 2-3. Unity 고유 형상

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.PolygonCollider2D>();
var polygon = space.BindCollider(colliderObject, subject);
((UnityEngine.PolygonCollider2D)colliderObject.Source).SetPath(0, new[]
{
    new UnityEngine.Vector2(-1f, -1f),
    new UnityEngine.Vector2(1f, -1f),
    new UnityEngine.Vector2(0f, 1f),
});
space.Update(deltaTime);
```

agency는 CollisionAgency2DUnity이다. polygon은 ColliderHandle2D이며, 공통 핸들이 다루지 않는 원본 값은 Collider Object의 Source로 편집한다. 형상 편집과 물리 관측 시점은 Unity의 동기화 규칙을 따른다.

### 2-4. 연결 전에 만들기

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

### 2-5. Snap

SnapHandle은 월드 위치를 받아 스냅할 위치를 계산하는 핸들이다. 스냅용 Collider를 기존 Collider와 별도로 만들려면 연결하지 않은 Collider Object를 준비한다.

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.BoxCollider>();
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

agency는 CollisionAgency3DUnity이고 Vector3는 System.Numerics의 타입이다. Snap은 자기 Collider Object와 충돌 상태를 가지며, 계산 결과의 적용은 소비자가 맡는다.

### 2-6. 핸들 삭제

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

Unity에서 원본 Collider만 외부에서 파괴하면 다음 접근이나 Update에서 발견한다. 중계 컴포넌트나 GameObject의 파괴, Scene 언로드도 원본 소멸로 이어진다.

## 3. 질의 방법

질의는 연결된 핸들만 찾으며, 물리 시간을 진행하거나 핸들의 충돌 상태를 바꾸지 않는다. 목적에 따라 방법을 고른다.

| 목적 | 방법 |
| --- | --- |
| 필요할 때 한 번 찾기 | Space의 Raycast·RaycastAll·Overlap 계열 |
| 같은 질의의 결과를 여러 곳에서 매 틱 읽기 | 광선은 `Ray<P>`, 점은 `Pointer<P>` |
| 핸들과 지금 충돌 중인 상대 읽기 | 핸들의 Collisions |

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
