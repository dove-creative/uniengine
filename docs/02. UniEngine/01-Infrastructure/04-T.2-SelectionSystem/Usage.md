# Selection System 사용법

이미 생성한 ColliderHandle을 SelectionSystem에 직접 전달한다. 선택을 위해 별도 핸들을 만들거나 Collider에 주입하지 않는다.

## 공통 선택 집합

```csharp
using BlackThunder.UniEngine.SelectionSystem;

using var selection = new SelectionSystem();
selection.Changed += change =>
{
    foreach (var added in change.Added) ShowSelection(added);
    foreach (var removed in change.Removed) HideSelection(removed);
};
selection.Select(new[] { bodyCollider });
selection.Select(new[] { wheelCollider }, SelectType.Additional);
selection.Select(new[] { bodyCollider }, SelectType.Subtractive);
selection.Clear();
```

bodyCollider·wheelCollider는 생성된 ColliderHandle이고 ShowSelection·HideSelection은 소비자의 표시 함수이다. 두 Collider의 Subject가 같아도 독립적으로 선택된다. Subject 단위 표시가 필요하면 선택 집합에서 집계한다. System은 Collider를 빌려 사용하므로 System.Dispose가 Collider를 폐기하지 않는다. Collider가 폐기되면 모든 선택 집합에서 자동 제거된다.

## 포커스와 클릭의 공유 Pointer

아래 예제에서 space는 미리 연결한 3D 공간이고 camera는 Unity 카메라이다. 포인터마다 `Pointer<P>`를 하나 만들고 포커스용과 클릭용 선택기에 함께 전달한다. 두 선택기를 한 번 만들어 두어야 클릭 순환 위치가 유지된다.

```csharp
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;

using var selection = new SelectionSystem();
var pointer = new Pointer<N.Vector3>(space.QueryManager, "mouse",
    position => UnityScreenProjection.Ray(camera, position));
var focus = new SharedRaySelector<N.Vector3>(pointer);
var click = new SharedRaySelector<N.Vector3>(pointer);
var hub = new SelectionHub(click, selection);

void UpdatePointer(N.Vector2 position, bool blocked, bool clicked, bool cycle)
{
    pointer.Enabled = !blocked;
    pointer.ScreenPosition = position;
    space.QueryManager.Update();
    focus.Select();
    ShowFocus(focus.Hit);
    if (blocked || !clicked) return;
    if (cycle) hub.Apply(click.SelectNext());
    else hub.Select();
}
```

앱은 물리 갱신과 카메라 이동을 마친 뒤 매 틱 UpdatePointer를 호출한다. ShowFocus는 null이면 강조를 해제하는 앱 함수이다. 입력 차단·클릭·순환 키는 앱이 결정한다. 같은 공간에서 여러 포인터를 쓰면 모든 Pointer에 위치를 먼저 기록하고 공간별로 한 번만 갱신한 뒤 각 선택기가 결과를 읽는다. 포인터를 먼저 없애거나 카메라를 소멸시킬 때는 그 전에 `pointer.Dispose()`를 호출한다. 소멸한 카메라의 Pointer가 남아 있으면 같은 공간의 다른 질의도 결과를 받지 못한다.

Unity 2D는 같은 조립에서 공간과 선택기의 월드 좌표 타입을 Vector2로, 투영 함수를 `UnityScreenProjection.Point(camera, position)`으로 바꾼다. 화면 위치가 가리키는 Z = 0 평면의 점을 포함한 대상을 찾으며 객체의 Z 위치는 사용하지 않는다. 겹친 대상의 우선순위가 필요하면 선택기의 Masks로 후보를 나누거나 pointer.Hits를 앱의 기준으로 정렬한다.

Unity를 사용하지 않을 때는 앱의 투영 함수를 Pointer에 전달한다. 아래의 ToWorld는 화면 위치를 월드 점으로 바꾸는 앱 함수이며, 화면 밖에서는 투영 함수가 null을 반환한다. 3D에서는 `ScreenProjection.Ray(origin, direction, maxDistance)`를 반환한다.

```csharp
var pointer = new Pointer<N.Vector2>(space.QueryManager, "mouse",
    position => IsOnScreen(position) ? ScreenProjection.Point(ToWorld(position)) : null);
```

공간 안에서 시작하는 광선은 `new Ray<P>(space.QueryManager, name, origin, direction)`으로 만들어 같은 방식으로 선택기에 전달한다.

### 이름으로 질의 공유하기

pointer는 공간이 소유하므로 포커스와 클릭을 다른 객체에서 처리할 때 참조를 전달하지 않아도 된다. 이름으로 찾은 질의를 선택기에 전달하면 추가 질의 없이 같은 결과를 읽는다.

```csharp
if (space.QueryManager.TryFind("mouse", out var query))
    tooltip = new SharedRaySelector<N.Vector3>(query);
```

다른 공간을 조회할 때는 그 공간에서 Pointer와 선택기를 새로 만든다. 질의는 공간을 옮길 수 없으며, 이전 공간을 폐기하면 그 공간의 질의도 함께 폐기된다.

## Unity 즉시 조회와 Snap

agency는 CollisionAgency3DUnity, space는 그 Agency에 연결한 CollisionSpace3D, camera는 Unity Camera이다. Collider의 적용된 Masks에도 Selector.Layers를 허용해야 한다.

```csharp
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SelectionSystem.Unity;
using BlackThunder.UniEngine.SpatialSystem;
using N = System.Numerics;

var colliderObject = agency.CreateUnityCollider<UnityEngine.BoxCollider>();
using var snap = new SnapHandle<N.Vector3>(space, domainObject, p => new N.Vector3(p.X, 1f, p.Z));
snap.Connect(colliderObject);
space.Update(deltaTime);
using var system = new SelectionSystem();
var ray = new RaySelector3DUnity(space, camera)
{
    ScreenPosition = new N.Vector2(pointerX, pointerY),
};
var hub = new SelectionHub(ray, system);
hub.Select(SelectType.Clean);

if (ray.Hit is SpatialRaycastHit<N.Vector3> hit && hit.Collider is ISnapHandle<N.Vector3> target)
{
    var desiredPosition = target.GetDesiredPoint(hit.Point);
    ApplyPosition(desiredPosition);
}

// Cycle to the next collider and retain that collider's hit point.
hub.Apply(ray.SelectNext(), SelectType.Clean);
```

domainObject는 소비자의 도메인 객체이고 ApplyPosition은 월드 위치를 적용하는 소비자 함수이다. SnapHandle은 미연결 Collider Object에 연결하여 자체 충돌 상태를 가진다. 이미 연결된 Collider를 다시 감싸지 않는다. Ray 질의는 충돌 목록을 변경하지 않는다.

재선택할 때 일반 Select를 먼저 호출하면 순환이 처음부터 시작하므로 SelectNext 결과만 적용한다. 2D는 CollisionAgency2DUnity에 연결한 CollisionSpace2D와 RaySelector2DUnity·Vector2를 사용한다. 화면 값은 두 차원 모두 Vector2이다.

## 화면 사각형

hub와 ray는 앞 절에서 만든 객체이다. Hub를 새로 만들지 않고 드래그하는 동안만 Selector를 사각형 선택기로 교체한다.

```csharp
IRectangularSelector rectangle = new RectangularSelector3DUnity(space, camera);

void OnDragStarted(N.Vector2 position)
{
    rectangle.Start = position;
    hub.Selector = rectangle;
}

void OnDragEnded(N.Vector2 position)
{
    rectangle.End = position;
    hub.Select(SelectType.Additional);
    hub.Selector = ray;
}
```

OnDragStarted·OnDragEnded는 앱의 입력 처리 함수이다. 교체해도 선택 집합은 그대로이므로, Ray로 고른 대상에 사각형으로 찾은 대상을 추가할 수 있다.

2D는 RectangularSelector2DUnity를 사용한다. 사각형은 QueryManager 갱신 없이 투영한 바운드로 가려진 대상도 일괄 선택하며 SelectNext를 제공하지 않는다. 마우스 버튼·수정 키를 SelectType으로 바꾸는 작업과 카메라·공간 수명 관리는 소비자의 책임이다.

[Selection System](README.md)
