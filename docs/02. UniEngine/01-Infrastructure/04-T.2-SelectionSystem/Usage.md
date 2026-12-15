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

아래 예제에서 space는 미리 연결한 3D 공간이고 camera는 Unity 카메라이다. 포인터마다 `IPointer<P>`를 하나 만들고 포커스용과 클릭용 선택기에 함께 전달한다. 두 선택기를 한 번 만들어 두어야 클릭 순환 위치가 유지된다.

```csharp
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SelectionSystem.Unity;
using N = System.Numerics;

using var selection = new SelectionSystem();
var pointer = selection.CreatePointer(space, camera);
var focus = new SharedRaySelector<N.Vector3>(pointer);
var click = new SharedRaySelector<N.Vector3>(pointer);
var hub = new SelectionHub(click, selection);

void UpdatePointer(N.Vector2 position, bool blocked, bool clicked, bool cycle)
{
    pointer.Enabled = !blocked;
    pointer.ScreenPosition = position;
    space.RayManager.Update();
    focus.Select();
    ShowFocus(focus.Hit);
    if (blocked || !clicked) return;
    if (cycle) hub.Apply(click.SelectNext());
    else hub.Select();
}
```

앱은 물리 갱신과 카메라 이동을 마친 뒤 매 틱 UpdatePointer를 호출한다. ShowFocus는 null이면 강조를 해제하는 앱 함수이다. 입력 차단·클릭·순환 키는 앱이 결정한다. 같은 공간에서 여러 포인터를 쓰면 모든 Pointer에 위치를 먼저 기록하고 공간별로 한 번만 갱신한 뒤 각 선택기가 결과를 읽는다. 포인터를 먼저 없애거나 카메라를 소멸시킬 때는 그 전에 `selection.ReleaseQuery(pointer)`를 호출한다. 소멸한 카메라의 Pointer가 남아 있으면 같은 공간의 다른 질의도 결과를 받지 못한다.

Unity 2D는 같은 조립에서 공간과 선택기의 월드 좌표 타입을 Vector2로 바꾼다. Rapier 3D에서는 앱의 투영 함수를 `selection.CreatePointer(space, Project)`에 전달한다. Project는 Vector2 화면 위치로부터 `ScreenRayProjection?`을 반환하며 화면 밖에서는 null을 반환한다. 공간 안에서 시작하는 광선은 `selection.CreateRay(space, origin, direction)`로 생성하며 같은 방식으로 선택기에 전달한다. 직접 만든 Spatial 질의를 System에 맡길 때는 `selection.RegisterQuery(space, query)`를 사용한다.

### 소유자를 유지하며 공간 바꾸기

앞에서 만든 pointer는 selection이 소유한다. 포커스와 클릭을 다른 SelectionSystem에서 처리하더라도 같은 pointer를 선택기에 전달하면 된다. 이미 소유자가 있는 질의에 `RegisterQuery`를 다시 호출하면 같은 System에서도 InvalidOperationException이 발생한다.

같은 카메라로 다른 공간을 조회할 때는 아래처럼 공간 연결만 바꾼다. nextSpace는 같은 차원에서 화면 질의를 지원하는 공간이다. 이전 공간을 이미 폐기했다면 첫 줄은 생략한다.

```csharp
space.RayManager.Unregister(pointer);
nextSpace.RayManager.Register(pointer);
space = nextSpace;
```

다음 UpdatePointer 호출부터 새 공간에서 갱신한다. 포인터를 다 썼을 때는 원래 소유자인 selection에서 `ReleaseQuery(pointer)`를 호출한다. 이 호출은 질의를 폐기한다.

## Unity 즉시 조회와 Snap

space는 CollisionAgency3DUnity에 연결한 CollisionSpace3D, camera는 Unity Camera이다. Collider의 적용된 Masks에도 Selector.Layers를 허용해야 한다.

```csharp
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SelectionSystem.Unity;
using BlackThunder.UniEngine.SpatialSystem;
using N = System.Numerics;

var colliderObject = space.Agency.CreateUnityCollider<UnityEngine.BoxCollider>();
using var snap = new SnapHandle<N.Vector3>(space, colliderObject, domainObject,
    p => new N.Vector3(p.X, 1f, p.Z));
using var system = new SelectionSystem();
IRaySelector3D ray = new RaySelector3DUnity(space, camera)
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

domainObject는 소비자의 도메인 객체이고 ApplyPosition은 월드 위치를 적용하는 소비자 함수이다. SnapHandle은 주어진 미연결 Collider Object와 자체 충돌 상태를 가진다. 이미 연결된 Collider를 다시 감싸지 않는다. Ray 질의는 충돌 목록을 변경하지 않는다.

재선택할 때 일반 Select를 먼저 호출하면 순환이 처음부터 시작하므로 SelectNext 결과만 적용한다. 2D는 CollisionAgency2DUnity에 연결한 CollisionSpace2D와 RaySelector2DUnity·Vector2를 사용한다. 화면 값은 두 차원 모두 Vector2이다.

## 화면 사각형

```csharp
IRectangularSelector rectangle = new RectangularSelector3DUnity(space, camera)
{
    Start = new N.Vector2(dragStartX, dragStartY),
    End = new N.Vector2(pointerX, pointerY),
};
var hub = new SelectionHub(rectangle, system);
hub.Select(SelectType.Additional);
```

2D는 RectangularSelector2DUnity를 사용한다. 사각형은 RayManager 갱신 없이 투영한 바운드로 가려진 대상도 일괄 선택하며 SelectNext를 제공하지 않는다. 마우스 버튼·수정 키를 SelectType으로 바꾸는 작업과 카메라·공간 수명 관리는 소비자의 책임이다.

[Selection System](README.md)
