# Spatial System 사용 예시

조립부가 엔진별 Agency를 만들어 공통 CollisionSpace에 연결하고, 소비자는 공통 CollisionSpace와 ColliderHandle을 사용한다. 아래 예제의 Subject는 애플리케이션 도메인 객체이며, 콜백은 생성할 때 한 번 전달한다. 각 객체는 만든 쪽이 해제한다.

## 월드 범위

다음 예제에서 space는 이미 생성한 CollisionSpace2D이다. 3D에서는 Vector3로 같은 동작을 수행한다.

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

Agency가 범위를 요청하면 Space는 연결할 때와 요청이 바뀔 때 그 값을 적용한다. Unity Agency에서는 인스펙터의 Bounds 설정이 요청이다.

## 월드 Ray 공유

다음은 2D 공간에서 오른쪽으로 20만큼 조회하는 예이다. Ray는 공간의 관리자와 이름을 전달해 한 번 만들고, 월드와 질의를 별도로 갱신한다.

```csharp
var ray = new Ray<Vector2>(space.QueryManager, "sight", origin, Vector2.UnitX, 20f);

space.Update(deltaTime);
space.QueryManager.Update();
var hits = ray.Hits;
if (hits.Count > 0) ShowTarget(hits[0].Collider.Subject, hits[0].Point);
```

origin은 시작점이고 ShowTarget은 앱의 표시 함수이다. 다음 틱에 같은 두 Update를 실행하면 정지한 광선 안으로 들어온 물체도 찾는다. 일시 중지는 `ray.Enabled = false`를 사용한다. 더 쓰지 않으면 `ray.Dispose()`로 없애고, 그대로 두면 space를 폐기할 때 함께 폐기된다.

ray를 전달받지 않은 곳에서는 이름으로 같은 질의를 찾는다.

```csharp
if (space.QueryManager.TryFind("sight", out var query) && query.Hits.Count > 0)
    ShowTarget(query.Hits[0].Collider.Subject, query.Hits[0].Point);
```

3D에서는 `Ray<Vector3>`를 사용한다. 화면 좌표에서 시작하는 질의는 `Pointer<P>`를 사용하며, Unity 카메라로 투영할 때는 `UnityScreenProjection`의 함수를 전달한다. 화면 좌표 예제는 [Selection System의 공유 Pointer 예제](../04-T.2-SelectionSystem/Usage.md)를 참고한다. 일회성 질의는 질의 객체를 만들지 않고 Raycast·RaycastAll이나 Overlap 계열을 호출한다.

## 공통 소비자

```csharp
using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

public sealed class ContactSensor : IDisposable
{
    public BoxCollider3D Shape { get; }

    public ContactSensor(CollisionSpace3D space, object subject,
        Action<CollisionInfo<Vector3>> entered, Action<CollisionInfo<Vector3>> exited, Action disposed = null)
    {
        var callbacks = new ColliderCallbacks<Vector3>(
            triggerEnter: entered, triggerExit: exited, disposed: disposed);
        Shape = space.CreateBoxCollider(subject, Vector3.One,
            callbacks: callbacks, layers: 1U, masks: 2U | 4U);
        Shape.IsTrigger = true;
    }

    public void Dispose() => Shape.Dispose();
}
```

Subject는 필수이며 생성 후 고정한다. 서로 다른 ColliderHandle에 같은 Subject를 주면 상대는 그들을 하나의 CollisionInfo 아래 여러 Contact로 관찰한다. 자기 Handle별 콜백은 독립적이다. Contact.Handle은 상대 원본 Handle의 읽기 인터페이스이다.

## 연결 전에 만들기

Space는 Agency에 연결하기 전에도 만들 수 있고, 그 Space에서 형상을 미리 만들 수 있다.

```csharp
var space = new CollisionSpace2D();
var box = space.CreateBoxCollider(subject, Vector2.One);
box.Enabled = false;
space.Connect(agency);
space.Update(deltaTime);
```

연결 전의 box는 생성 값과 Enabled 설정만 보관하며 질의·알림에 나타나지 않는다. Connect가 Agency로 엔진 원본을 만들고, 보관한 값은 다음 Update에 적용한다. 연결 전에 지정하지 않은 엔진 값을 읽으면 InvalidOperationException이다.

## Unity 조립

### 매니저에 직접 부착

매니저의 Add Component 메뉴에서 UniEngine → Collision Agency 3D Unity를 선택한다. 2D에서는 Collision Agency 2D Unity를 선택한다. 같은 차원의 PhysicsScene 하나에는 Agency 하나만 둔다.

| 인스펙터 항목 | 기본값 | 적용 시점 |
| --- | --- | --- |
| Simulation Mode | External | Awake와 첫 연결 중 먼저 일어난 시점에 고정한다. 기본 PhysicsScene에서는 External만 지원한다. |
| Bounds Mode | None | Space가 처음 연결할 때 읽는다. None은 요청 없음이며 Logical·Physical은 해당 범위를 요청한다. |
| Min·Max | 각 축 −1·1 | 월드 좌표로 입력한다. 2D는 Vector2, 3D는 Vector3이다. Physical은 모든 축의 길이가 양수여야 한다. |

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

이 조립부는 매니저와 같은 Scene의 물리 월드를 Borrowed로 사용한다. Agency는 스스로 물리를 진행하지 않는다. 로컬 월드에 Manual을 지정하면 위의 Update 호출마다 물리를 한 번 진행한다.

예를 들어 Bounds Mode를 Physical로, Min을 (−100, 0, −100)으로, Max를 (100, 50, 100)으로 설정하면 연결 시 벽 여섯 개가 만들어진다. 연결한 뒤에는 값을 편집하고 **Apply Bounds**를 눌러야 변경된다. 오류가 표시되면 값을 고쳐 다시 적용한다. 기존 범위와 벽은 유효한 설정을 적용할 때까지 유지한다. None을 적용하면 범위와 벽을 해제한다.

Agency를 비활성화해도 Space는 유지된다. 이 조립부가 Space를 Dispose해도 매니저의 Agency는 남는다. Agency를 Dispose하거나 컴포넌트를 파괴하면 Space와 소속 Handle은 해제되지 않고 연결이 끊기며 Disconnected를 받는다. 끊긴 Space는 다시 연결할 수 없으므로 새 연결에는 새 컴포넌트와 새 Space를 사용한다. 매니저에는 설정과 함께 Disposed 상태의 컴포넌트가 남는다.

### 독립 월드 생성

```csharp
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;
using U = UnityEngine;

public class SpatialComposition : U.MonoBehaviour
{
    private CollisionAgency3DUnity _agency;
    private CollisionSpace3D _space;
    private ContactSensor _sensor;

    private void Awake()
    {
        _agency = CollisionAgency3DUnity.Create();
        _space = new CollisionSpace3D();
        _space.Connect(_agency);
        _sensor = new ContactSensor(_space, this,
            info => U.Debug.Log(info.Subject), info => U.Debug.Log("Exited subject"));
        _space.CreateBoxCollider(new object(), N.Vector3.One * 2f,
            new Transform3D(new N.Vector3(3f, 0f, 0f), N.Quaternion.Identity), layers: 2U);
    }

    private void FixedUpdate()
    {
        var position = transform.position;
        var rotation = transform.rotation;
        _sensor.Shape.Pose = new Transform3D(
            new N.Vector3(position.x, position.y, position.z),
            new N.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
        _space.Update(U.Time.fixedDeltaTime);
    }

    private void OnDestroy()
    {
        _space?.Dispose();
        if (_agency) _agency.Dispose();
    }
}
```

조립부가 만든 Agency와 Space를 각각 해제한다. Agency 해제는 전용 Scene과 GameObject를 정리한다. 전용 물리 월드의 물체와 화면 객체의 자세를 조립부가 연결한다. 생성한 기본 형상에 필요한 내부 고정 강체와 ColliderObject3DUnity 중계는 엔진 연결 코드가 구성한다. 이 기능은 공개 강체 운동 API가 아니다.

## Rapier 조립

```csharp
using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;

using var agency = new CollisionAgency3DRapier();
using var space = new CollisionSpace3D();
space.Connect(agency);
using var sensor = new ContactSensor(space, "sensor",
    info => Console.WriteLine($"Entered {info.Subject}"), info => Console.WriteLine($"Exited {info.Subject}"));
space.CreateBoxCollider("wall", Vector3.One,
    new Transform3D(new Vector3(0.8f, 0f, 0f), Quaternion.Identity), layers: 2U);

space.Update(1f / 60f);
if (space.Raycast(new Vector3(0.8f, 5f, 0f), -Vector3.UnitY, out var hit))
    Console.WriteLine($"{hit.Collider.Subject} at {hit.Distance}");
```

Rapier 연결은 Unity 없이 같은 공통 소비자를 실행한다. using은 sensor, space, agency 순으로 해제하며, 네이티브 월드는 agency를 해제할 때 사라진다. Update는 시간을 진행하지 않고 충돌 판정만 갱신하므로, 형상을 만들거나 옮긴 뒤의 질의는 Update 다음에 정확하다. 네이티브 라이브러리는 Windows x64용이며 제약은 [Engine Binding](04.%20Engine%20Binding.md)의 Rapier 연결을 따른다.

## 관계·접촉점·View

```csharp
var view = handle.Filtered(layers: 1U, masks: 2U);
foreach (var other in view.Collisions)
{
    object subject = other.Subject;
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

handle은 ColliderHandle3D이다. CollisionInfo.ContactPoints는 모든 하위 점의 집계이다. Trigger의 점 목록은 비어 있다. 목록을 보관하면 후속 Update에서도 값이 유지된다. View는 원본 수명을 소유하지 않는다.

## 독립 월드와 논리 필터 질의

```csharp
using var firstAgency = CollisionAgency2DUnity.Create();
using var secondAgency = CollisionAgency2DUnity.Create();
using var first = new CollisionSpace2D();
using var second = new CollisionSpace2D();
first.Connect(firstAgency);
second.Connect(secondAgency);
first.CreateCircleCollider(new object(), 1f, layers: 2U | 4U, masks: 8U);
second.CreateCircleCollider(new object(), 2f);
first.Update(0.02f);
second.Update(0.01f);
var hits = first.OverlapCircle(System.Numerics.Vector2.Zero, 3f, new SpatialQueryFilter(4U));
```

Layers/Masks는 레이어 번호가 아닌 uint 비트 집합이다. 양쪽의 Layers와 상대 Masks가 모두 겹쳐야 충돌한다. 질의는 논리 Layers만 거르므로 Masks로 충돌이 차단된 형상도 찾을 수 있다. Enabled·IsTrigger·Layers·Masks 변경은 다음 Update에 적용한다.

## 태그로 질의 결과 고르기

```csharp
rock.SetTags(new[] { "stone", "decor" });
var stones = new List<ColliderHandle<Vector2>>();
foreach (var hit in space.OverlapCircle(center, radius))
{
    if (hit.Tags.Contains("stone")) stones.Add(hit);
}
```

rock은 ColliderHandle2D이고 Contains는 System.Linq의 확장 메서드이다. 태그는 즉시 반영되며 충돌·콜백·질의 필터를 바꾸지 않으므로, 소비자가 질의 결과에서 직접 고른다. 같은 Subject의 Collider마다 다른 태그를 붙일 수 있다.

## 기존 월드와 Collider 연결

코드에서 Unity Agency를 생성할 때는 정적 팩토리 `Create`를 사용한다. 매개변수가 없는 `CollisionAgency3DUnity.Create()`는 독립 월드를 만들고, Scene이나 PhysicsScene을 전달하면 해당 물리 월드를 사용한다. 팩토리가 만든 전용 GameObject는 Agency를 해제할 때 함께 제거된다.

```csharp
var agency = CollisionAgency3DUnity.Create(UnityEngine.Physics.defaultPhysicsScene);
var colliderObject = agency.CreateColliderObject(existingCollider, SpatialOwnership.Borrowed);
var space = new CollisionSpace3D();
space.Connect(agency);
var handle = space.BindCollider(colliderObject, domainObject,
    new ColliderCallbacks<Vector3>(collisionEnter: info => OnContact(info.Subject)));

IColliderHandle<Vector3> readOnly = handle;
var subject = readOnly.Subject;
var collisions = readOnly.Collisions;
```

Agency가 관리하는 엔진 객체는 `agency.ColliderObjects`에서 확인한다. 위의 `handle.ColliderObject`는 처음 생성한 `colliderObject`와 같은 객체다. existingCollider가 BoxCollider이면 handle은 BoxCollider3D이다. Handle을 해제해도 colliderObject는 남으므로, 원본 연결까지 끝내려면 colliderObject도 Dispose한다. 충돌 결과만 읽는 소비자에게는 `IColliderHandle<Vector3>`를 전달한다. 설정 변경과 해제는 구체 Handle을 보유한 조립부가 맡는다.

existingCollider는 기존 Unity Collider, domainObject는 도메인 객체, OnContact는 소비자 메서드이다. 기존 원본의 기본 소유권은 Owned이므로 원본을 유지하려면 Borrowed를 지정한다. 같은 원본을 중복 연결할 수 없다.

Handle을 먼저 만들어 두었다가 연결할 수도 있다. 형상별 Handle은 같은 형상의 Collider Object에만 연결되며, 다르면 ArgumentException이다.

```csharp
var box = new BoxCollider3D(space, domainObject);
box.Connect(colliderObject);
```

기본 PhysicsScene은 Borrowed·External이다. 기존 로컬 Scene은 소유권과 진행 방식을 명시할 수 있다.

```csharp
var agency = CollisionAgency3DUnity.Create(existingLocalScene,
    SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
var space = new CollisionSpace3D();
space.Connect(agency);
```

External에서도 설정·관계·콜백 처리를 위해 Space.Update를 호출한다. 새 물리 단계가 없으면 마지막 접촉점으로 Stay를 전달한다. 여러 일반 Scene이 같은 PhysicsScene을 공유하면 같은 Agency에 연결한다.

## Unity 고유 형상

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.PolygonCollider2D>();
var polygon = space.BindCollider(colliderObject, domainObject);
((UnityEngine.PolygonCollider2D)colliderObject.Source).SetPath(0, new[]
{
    new UnityEngine.Vector2(-1f, -1f),
    new UnityEngine.Vector2(1f, -1f),
    new UnityEngine.Vector2(0f, 1f),
});
space.Update(0.02f);
```

agency는 CollisionAgency2DUnity, space는 그 Agency에 연결한 CollisionSpace2D이다. polygon은 ColliderHandle2D이며, 공통 Handle이 다루지 않는 원본 값은 Collider Object의 Source로 편집한다. 형상 편집과 물리 관측 시점은 Unity의 동기화 규칙을 따른다. Subject 집계가 복수 Collider Trigger 배치의 식별 제한을 해제하지는 않는다.

## 위치 제네릭과 Snap

형상 생성·Pose가 필요 없는 소비자는 `CollisionSpace<Vector3>`를 받을 수 있다. 2D는 Vector2를 사용한다. 기존 Collider와 별도로 스냅용 Collider를 만들려면 Agency에서 미연결 Collider Object를 준비한다.

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.BoxCollider>();
using var snap = new SnapHandle<System.Numerics.Vector3>(space, domainObject,
    p => new System.Numerics.Vector3(p.X, 1f, p.Z));
snap.Connect(colliderObject);

CollisionSpace<System.Numerics.Vector3> queries = space;
if (queries.Raycast(origin, direction, out var hit) &&
    hit.Collider is ISnapHandle<System.Numerics.Vector3> target)
{
    var desiredPosition = target.GetDesiredPoint(hit.Point);
}
```

agency는 CollisionAgency3DUnity, space는 그 Agency에 연결한 CollisionSpace3D이다. origin·direction은 월드 좌표의 Vector3, domainObject는 소비자의 도메인 객체이다. snap을 해제해도 colliderObject는 남으므로 만든 쪽이 해제한다. 계산 결과 적용은 소비자가 맡는다. Snap은 자기 Collider Object와 충돌 상태를 가진다. Ray 질의는 `Collisions`를 변경하지 않는다. 읽기 인터페이스와 View는 IDisposable을 요구하지 않는다.

## 수명

Handle.Dispose는 관계를 정리하고 생성 시 전달한 disposed 콜백을 한 번 호출한다. Exit는 보장하지 않는다. 각 객체는 만든 쪽이 해제한다. Space 해제는 소속 Handle을 해제하지만 Agency는 남긴다. Handle 해제는 Space가 만든 Collider Object만 함께 해제한다. Agency 해제는 Collider Object를 모두 해제한다. Borrowed 원본은 유지하고 시스템이 바꾼 쌍별 차단과 계측 설정을 복구한다.

연결 상대가 사라지면 남은 쪽은 해제되지 않고 연결이 끊긴다.

```csharp
var callbacks = new ColliderCallbacks<Vector3>(
    disposed: () => Forget(domainObject), disconnected: () => Rebuild(domainObject));
space.Disconnected += RebuildWorld;
```

Forget·Rebuild·RebuildWorld는 소비자 메서드이다. Collider Object가 사라지면 그 Handle이 disconnected를, Agency가 사라지면 Space가 Disconnected를 받고 소속 Handle도 각각 disconnected를 받는다. 진행 중이던 관계는 다음 Update에 Exit로 끝난다. 끊긴 Handle·Space는 다시 연결할 수 없으므로 새로 만든다.

Collider만 외부에서 파괴하면 다음 접근·Update에서 발견한다. 연결 MonoBehaviour나 GameObject의 파괴, Scene 언로드도 원본 소멸로 이어진다. 기본 PhysicsScene의 일부 Scene 언로드는 다른 Scene의 연결을 끝내지 않는다.

[Spatial System](README.md) · [Engine Binding](04.%20Engine%20Binding.md)
