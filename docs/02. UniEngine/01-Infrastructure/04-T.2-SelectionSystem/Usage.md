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

## Unity Ray와 Snap

space는 준비된 CollisionSpace3DUnity, camera는 Unity Camera이다. Collider의 적용된 Masks에도 Selector.Layers를 허용해야 한다.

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

재선택할 때 일반 Select를 먼저 호출하면 순환이 처음부터 시작하므로 SelectNext 결과만 적용한다. 2D는 CollisionSpace2DUnity·RaySelector2DUnity·Vector2를 사용한다. 화면 값은 두 차원 모두 Vector2이다.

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

2D는 RectangularSelector2DUnity를 사용한다. 사각형은 가려진 대상도 일괄 선택하며 SelectNext를 제공하지 않는다. 마우스 버튼·수정 키를 SelectType으로 바꾸는 작업과 카메라·공간 수명 관리는 소비자의 책임이다.

[Selection System](README.md)
