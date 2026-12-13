# Spatial System 사용 예시

조립부가 엔진을 선택하고 소비자는 공통 CollisionSpace와 ColliderHandle을 사용한다. 아래 예제의 Subject는 애플리케이션 도메인 객체이며, 콜백은 생성할 때 한 번 전달한다.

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

## Unity 조립

### 매니저에 직접 부착

매니저의 Add Component 메뉴에서 UniEngine → Collision Agency 3D Unity를 선택한다. 2D에서는 Collision Agency 2D Unity를 선택한다. 같은 차원의 PhysicsScene 하나에는 Agency 하나만 둔다.

| 인스펙터 항목 | 기본값 | 적용 시점 |
| --- | --- | --- |
| Simulation Mode | External | Awake와 첫 연결 중 먼저 일어난 시점에 고정한다. 기본 PhysicsScene에서는 External만 지원한다. |
| Bounds Mode | None | Space를 연결할 때 None·Logical·Physical 중 하나를 적용한다. |
| Min·Max | 각 축 −1·1 | 월드 좌표로 입력한다. 2D는 Vector2, 3D는 Vector3이다. Physical은 모든 축의 길이가 양수여야 한다. |

```csharp
private CollisionSpace3D _space;

private void Awake()
{
    var agency = GetComponent<CollisionAgency3DUnity>();
    _space = new CollisionSpace3D(agency);
}

private void FixedUpdate() => _space.Update(UnityEngine.Time.fixedDeltaTime);
private void OnDestroy() => _space?.Dispose();
```

이 조립부는 매니저와 같은 Scene의 물리 월드를 Borrowed로 사용한다. Agency는 스스로 물리를 진행하지 않는다. 로컬 월드에 Manual을 지정하면 위의 Update 호출마다 물리를 한 번 진행한다.

예를 들어 Bounds Mode를 Physical로, Min을 (−100, 0, −100)으로, Max를 (100, 50, 100)으로 설정하면 연결 시 벽 여섯 개가 만들어진다. 플레이 중 값을 편집한 뒤 **Apply Bounds**를 눌러야 변경된다. 오류가 표시되면 값을 고쳐 다시 적용한다. 기존 범위와 벽은 유효한 설정을 적용할 때까지 유지한다. None을 적용하면 범위와 벽을 해제한다.

Agency를 비활성화해도 Space는 유지된다. Space 또는 Agency를 Dispose하면 양쪽과 소속 Collider의 연결이 종료된다. 매니저에는 설정과 함께 Disposed 상태의 컴포넌트가 남는다. 새 연결에는 새 컴포넌트를 사용한다.

### 독립 월드 생성

```csharp
#if UNITY_2022_3_OR_NEWER
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;
using U = UnityEngine;

public class SpatialComposition : U.MonoBehaviour
{
    private CollisionSpace3D _space;
    private ContactSensor _sensor;

    private void Awake()
    {
        _space = new CollisionSpace3DUnity();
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

    private void OnDestroy() => _space?.Dispose();
}
#endif
```

전용 물리 월드의 물체와 화면 객체의 자세를 조립부가 연결한다. 생성한 기본 형상에 필요한 내부 고정 강체와 ColliderObject3DUnity 중계는 엔진 연결 코드가 구성한다. 이 기능은 공개 강체 운동 API가 아니다.

## Rapier 조립

```csharp
using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;

using var space = new CollisionSpace3DRapier();
using var sensor = new ContactSensor(space, "sensor",
    info => Console.WriteLine($"Entered {info.Subject}"), info => Console.WriteLine($"Exited {info.Subject}"));
space.CreateBoxCollider("wall", Vector3.One,
    new Transform3D(new Vector3(0.8f, 0f, 0f), Quaternion.Identity), layers: 2U);

space.Update(1f / 60f);
if (space.Raycast(new Vector3(0.8f, 5f, 0f), -Vector3.UnitY, out var hit))
    Console.WriteLine($"{hit.Collider.Subject} at {hit.Distance}");
```

Rapier 연결은 Unity 없이 같은 공통 소비자를 실행한다. Update는 시간을 진행하지 않고 충돌 판정만 갱신하므로, 형상을 만들거나 옮긴 뒤의 질의는 Update 다음에 정확하다. 네이티브 라이브러리는 Windows x64용이며 제약은 [Engine Binding](04.%20Engine%20Binding.md)의 Rapier 연결을 따른다.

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
using var first = new CollisionSpace2DUnity();
using var second = new CollisionSpace2DUnity();
first.CreateCircleCollider(new object(), 1f, layers: 2U | 4U, masks: 8U);
second.CreateCircleCollider(new object(), 2f);
first.Update(0.02f);
second.Update(0.01f);
var hits = first.OverlapCircle(System.Numerics.Vector2.Zero, 3f, new SpatialQueryFilter(4U));
```

Layers/Masks는 레이어 번호가 아닌 uint 비트 집합이다. 양쪽의 Layers와 상대 Masks가 모두 겹쳐야 충돌한다. 질의는 논리 Layers만 거르므로 Masks로 충돌이 차단된 형상도 찾을 수 있다. Enabled·IsTrigger·Layers·Masks 변경은 다음 Update에 적용한다.

## 기존 월드와 Collider 연결

코드에서 Unity Agency를 생성할 때는 정적 팩토리 `Create`를 사용한다. 매개변수가 없는 `CollisionAgency3DUnity.Create()`는 독립 월드를 만들고, Scene이나 PhysicsScene을 전달하면 해당 물리 월드를 사용한다. 팩토리가 만든 전용 GameObject는 Agency를 해제할 때 함께 제거된다.

```csharp
var agency = CollisionAgency3DUnity.Create(UnityEngine.Physics.defaultPhysicsScene);
var colliderObject = agency.CreateColliderObject(existingCollider, SpatialOwnership.Borrowed);
var space = new CollisionSpace3D(agency);
var handle = space.BindCollider(colliderObject, domainObject,
    new ColliderCallbacks<Vector3>(collisionEnter: info => OnContact(info.Subject)));

IColliderHandle<Vector3> readOnly = handle;
var subject = readOnly.Subject;
var collisions = readOnly.Collisions;
```

Agency가 관리하는 엔진 객체는 `agency.ColliderObjects`에서 확인한다. 위의 `handle.ColliderObject`는 처음 생성한 `colliderObject`와 같은 객체다. 충돌 결과만 읽는 소비자에게는 `IColliderHandle<Vector3>`를 전달한다. 설정 변경과 해제는 구체 Handle을 보유한 조립부가 맡는다.

existingCollider는 기존 Unity Collider, domainObject는 도메인 객체, OnContact는 소비자 메서드이다. Unity 편의 공간에서는 `space.BindCollider(existingCollider, domainObject, SpatialOwnership.Borrowed, callbacks)`로 연결할 수 있다. 기존 원본의 기본 소유권은 Owned이므로 원본을 유지하려면 Borrowed를 지정한다. 같은 원본을 중복 연결할 수 없다.

기본 PhysicsScene은 Borrowed·External이다. 기존 로컬 Scene은 소유권과 진행 방식을 명시할 수 있다.

```csharp
var agency = CollisionAgency3DUnity.Create(existingLocalScene,
    SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
var space = new CollisionSpace3D(agency);
```

External에서도 설정·관계·콜백 처리를 위해 Space.Update를 호출한다. 새 물리 단계가 없으면 마지막 접촉점으로 Stay를 전달한다. 여러 일반 Scene이 같은 PhysicsScene을 공유하면 같은 Agency에 연결한다.

## Unity 고유 형상

```csharp
var polygon = (PolygonCollider2DUnity)binding.CreateUnityCollider<UnityEngine.PolygonCollider2D>(domainObject);
polygon.Source.SetPath(0, new[]
{
    new UnityEngine.Vector2(-1f, -1f),
    new UnityEngine.Vector2(1f, -1f),
    new UnityEngine.Vector2(0f, 1f),
});
binding.Update(0.02f);
```

binding은 CollisionSpace2DUnity이다. 형상 편집과 물리 관측 시점은 Unity의 동기화 규칙을 따른다. Subject 집계가 복수 Collider Trigger 배치의 식별 제한을 해제하지는 않는다.

## 위치 제네릭과 Snap

형상 생성·Pose가 필요 없는 소비자는 `CollisionSpace<Vector3>`를 받을 수 있다. 2D는 Vector2를 사용한다. 기존 Collider와 별도로 스냅용 Collider를 만들려면 Agency에서 미연결 Collider Object를 준비한다.

```csharp
using var space = new CollisionSpace3DUnity();
var colliderObject = space.Agency.CreateUnityCollider<UnityEngine.BoxCollider>();
using var snap = new SnapHandle<System.Numerics.Vector3>(space, colliderObject, domainObject,
    p => new System.Numerics.Vector3(p.X, 1f, p.Z));

CollisionSpace<System.Numerics.Vector3> queries = space;
if (queries.Raycast(origin, direction, out var hit) &&
    hit.Collider is ISnapHandle<System.Numerics.Vector3> target)
{
    var desiredPosition = target.GetDesiredPoint(hit.Point);
}
```

origin·direction은 월드 좌표의 Vector3, domainObject는 소비자의 도메인 객체이다. 계산 결과 적용은 소비자가 맡는다. Snap은 자기 Collider Object와 충돌 상태를 가진다. Ray 질의는 `Collisions`를 변경하지 않는다. 읽기 인터페이스와 View는 IDisposable을 요구하지 않는다.

## 수명

Handle.Dispose는 관계를 정리하고 생성 시 전달한 disposed 콜백을 한 번 호출한다. Exit는 보장하지 않는다. Space 해제는 Handle과 Agency를, Agency 해제는 아직 연결하지 않은 Collider Object까지 정리한다. Borrowed 원본은 유지하고 시스템이 바꾼 쌍별 차단과 계측 설정을 복구한다.

Collider만 외부에서 파괴하면 다음 접근·Update에서 발견한다. 연결 MonoBehaviour나 GameObject의 파괴, Scene 언로드도 수명 종료로 이어진다. 기본 PhysicsScene의 일부 Scene 언로드는 다른 Scene의 연결을 끝내지 않는다.

[Spatial System](README.md) · [Engine Binding](04.%20Engine%20Binding.md)
