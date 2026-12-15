# Selection System 사용법

Selection System은 선택 집합을 만들고, 선택기로 대상을 찾고, 찾은 대상을 집합에 적용하는 순서로 사용한다. 선택 대상은 공간에 등록한 ColliderHandle이며, 선택을 위해 별도의 핸들을 만들지 않는다.

별도 설명이 없으면 예제의 space는 Agency에 연결한 CollisionSpace3D, camera는 Unity 카메라, N은 System.Numerics의 별칭이다. 각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다.

## 목차

1. 선택 집합
    - 1-1. 만들기와 변경 알림
    - 1-2. 교체·추가·제거
    - 1-3. 해제

2. 선택기
    - 2-1. 공유 Pointer
    - 2-2. Unity 즉시 조회
    - 2-3. 화면 사각형
    - 2-4. 필터

3. 선택 적용
    - 3-1. Hub로 선택
    - 3-2. 재선택
    - 3-3. 클릭과 드래그 전환
    - 3-4. Hit와 Snap 위치

## 1. 선택 집합

SelectionSystem 하나가 선택 집합 하나를 관리한다. 서로 독립된 선택이 필요하면 SelectionSystem을 여러 개 만든다.

### 1-1. 만들기와 변경 알림

```csharp
using BlackThunder.UniEngine.SelectionSystem;

var selection = new SelectionSystem();
selection.Changed += change =>
{
    foreach (var added in change.Added) ShowSelection(added);
    foreach (var removed in change.Removed) HideSelection(removed);
};
```

ShowSelection·HideSelection은 앱의 표시 함수이다. Changed는 집합이 실제로 바뀌었을 때만 호출된다. 현재 집합은 `selection.Selections`에서 읽는다.

### 1-2. 교체·추가·제거

```csharp
selection.Select(new[] { bodyCollider });
selection.Select(new[] { wheelCollider }, SelectType.Additional);
selection.Select(new[] { bodyCollider }, SelectType.Subtractive);
selection.Clear();
```

bodyCollider·wheelCollider는 공간에 등록한 ColliderHandle이다.

| SelectType | 동작 | 빈 목록을 전달하면 |
| --- | --- | --- |
| Clean (기본값) | 집합을 전달한 대상으로 교체 | 전체 선택 해제 |
| Additional | 집합에 추가 | 변화 없음 |
| Subtractive | 집합에서 제거 | 변화 없음 |

Subject가 같아도 ColliderHandle이 다르면 따로 선택된다. Subject 단위로 표시하려면 앱이 집합에서 모은다.

### 1-3. 해제

```csharp
selection.Dispose();
```

선택 집합은 ColliderHandle을 빌려 사용한다. 한쪽을 해제했을 때의 결과는 다음과 같다.

| 해제한 것 | 결과 |
| --- | --- |
| SelectionSystem | 집합과 Changed 구독을 정리한다. ColliderHandle은 남는다. |
| ColliderHandle | 모든 선택 집합에서 제거되고 Changed로 알린다. |

## 2. 선택기

선택기는 조건에 맞는 대상을 찾아 반환한다. 선택 집합은 바꾸지 않으므로, 찾은 대상은 3절의 방법으로 적용한다.

| 목적 | 선택기 | 공간을 조회하는 시점 |
| --- | --- | --- |
| 포커스와 클릭처럼 한 포인터의 결과를 여러 곳에서 사용 | `SharedRaySelector<P>`와 `Pointer<P>` | `space.QueryManager.Update()` |
| 필요할 때 한 번 화면 위치의 대상 찾기 | RaySelector3DUnity | Select·SelectNext를 호출할 때마다 |
| 드래그한 영역의 대상을 한꺼번에 찾기 | RectangularSelector3DUnity | Select를 호출할 때마다 |

2D에서는 사용 방법이 같고 타입과 투영 함수만 다르다.

| 구분 | 3D | 2D |
| --- | --- | --- |
| 공간 | CollisionSpace3D | CollisionSpace2D |
| 월드 위치 P | N.Vector3 | N.Vector2 |
| Pointer의 투영 함수 | `UnityScreenProjection.Ray` | `UnityScreenProjection.Point` |
| 즉시 조회 | RaySelector3DUnity | RaySelector2DUnity |
| 화면 사각형 | RectangularSelector3DUnity | RectangularSelector2DUnity |

화면 좌표는 두 차원 모두 N.Vector2이며, Unity에서는 왼쪽 아래가 원점인 픽셀 좌표이다. 2D는 화면 위치가 가리키는 Z = 0 평면의 점으로 대상을 찾으며 객체의 Z 위치는 사용하지 않는다.

### 2-1. 공유 Pointer

Pointer를 하나 만들고 용도마다 선택기를 만들어 함께 전달한다.

```csharp
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;

var pointer = new Pointer<N.Vector3>(space.QueryManager, "mouse",
    position => UnityScreenProjection.Ray(camera, position));
var focus = new SharedRaySelector<N.Vector3>(pointer);
var click = new SharedRaySelector<N.Vector3>(pointer);

void UpdatePointer(N.Vector2 position, bool blocked)
{
    pointer.Enabled = !blocked;
    pointer.ScreenPosition = position;
    space.QueryManager.Update();
    focus.Select();
    ShowFocus(focus.Hit);
}
```

앱은 물리 갱신과 카메라 이동을 마친 뒤 매 틱 UpdatePointer를 호출한다. blocked는 UI가 입력을 가져간 상태이고, ShowFocus는 null을 받으면 강조를 해제하는 앱 함수이다.

- 두 선택기는 조회 결과만 공유하고 필터, Hit, 재선택 위치는 따로 가진다. 매 틱 새로 만들지 않고 계속 사용한다.
- 같은 공간에 Pointer가 여러 개이면 모든 위치를 먼저 기록한 뒤 `space.QueryManager.Update()`를 한 번만 호출한다.
- 카메라를 없애기 전에 `pointer.Dispose()`를 호출한다. 사라진 카메라의 Pointer가 남아 있으면 같은 공간의 다른 질의도 결과를 받지 못한다.

Pointer는 공간이 소유하므로, 참조를 전달받지 않은 곳에서도 이름으로 찾아 사용할 수 있다.

```csharp
if (space.QueryManager.TryFind("mouse", out var query))
    tooltip = new SharedRaySelector<N.Vector3>(query);
```

Unity를 사용하지 않으면 앱이 투영 함수를 제공한다. 다음은 2D의 예이며, IsOnScreen·ToWorld는 앱의 함수이다. 화면 밖에서는 null을 반환한다.

```csharp
var pointer2D = new Pointer<N.Vector2>(space2D.QueryManager, "mouse",
    position => IsOnScreen(position) ? ScreenProjection.Point(ToWorld(position)) : null);
```

3D에서는 `ScreenProjection.Ray(origin, direction, maxDistance)`를 반환한다. 화면이 아니라 공간 안에서 시작하는 광선은 Pointer 대신 `Ray<P>`를 만들어 같은 방법으로 전달한다.

### 2-2. Unity 즉시 조회

```csharp
using BlackThunder.UniEngine.SelectionSystem.Unity;

var ray = new RaySelector3DUnity(space, camera);
ray.ScreenPosition = new N.Vector2(pointerX, pointerY);
var found = ray.Select();
```

Pointer를 만들거나 QueryManager를 갱신하지 않아도 된다. found에는 가장 가까운 대상 하나가 들어 있으며, 대상이 없으면 비어 있다. space는 선택기를 만들기 전에 Unity Agency에 연결해 둔다.

### 2-3. 화면 사각형

```csharp
var rectangle = new RectangularSelector3DUnity(space, camera);
rectangle.Start = new N.Vector2(dragStartX, dragStartY);
rectangle.End = new N.Vector2(pointerX, pointerY);
var inside = rectangle.Select();
```

Start와 End의 순서는 결과에 영향을 주지 않는다. 대상의 바운드를 화면에 투영하여 사각형과 일부라도 겹치면 포함하며, 다른 객체에 가려진 대상도 함께 반환한다. 드래그하는 동안에는 inside로 선택될 대상을 미리 표시할 수 있다.

### 2-4. 필터

선택기의 Layers·Masks로 대상을 제한한다. 양쪽의 Layers와 상대 Masks가 모두 겹쳐야 선택된다.

```csharp
var unit = space.CreateBoxCollider(subject, N.Vector3.One, layers: 2U);
click.Masks = 2U;
```

subject는 앱의 도메인 객체이다. 이제 click은 Layers에 2U 비트가 있는 대상만 찾는다. focus의 Masks는 바뀌지 않았으므로 계속 모든 Layers의 대상을 찾는다.

대상이 선택되지 않으면 다음을 확인한다.

- **대상의 Masks:** 선택기의 Layers 기본값은 1U이다. 대상의 Masks에 이 비트가 없으면 찾을 수 없으므로, 대상의 Masks에 1U를 추가하거나 선택기의 Layers를 바꾼다.
- **적용 시점:** 대상의 Layers·Masks 변경은 다음 `space.Update`부터 적용된다.
- **Pointer의 Filter:** `pointer.Filter`에서 제외한 대상은 어느 선택기로도 찾을 수 없다. 용도별 제한은 선택기에 둔다.

겹친 2D 대상은 거리가 모두 같으므로 먼저 만든 대상이 우선한다. 다른 우선순위가 필요하면 선택기의 Masks로 후보를 나누거나, `pointer.Hits`를 앱의 기준으로 정렬한다.

## 3. 선택 적용

SelectionHub는 선택기와 선택 집합을 연결한다. 선택기는 바꿀 수 있으므로 Hub 하나를 계속 사용한다.

### 3-1. Hub로 선택

```csharp
var hub = new SelectionHub(click, selection);

void OnClicked(bool additive) =>
    hub.Select(additive ? SelectType.Additional : SelectType.Clean);
```

OnClicked는 앱의 입력 처리 함수이며, 같은 틱의 UpdatePointer 뒤에 호출한다. 마우스 버튼과 수정 키를 SelectType으로 바꾸는 일은 앱이 맡는다. 빈 곳을 Clean으로 선택하면 전체 선택이 해제된다. UI가 입력을 가져간 동안에는 조회 결과가 비어 있어 마찬가지로 전체 선택이 해제되므로, 이때는 OnClicked를 호출하지 않는다.

### 3-2. 재선택

겹친 대상을 차례로 선택하려면 SelectNext의 결과를 Hub에 적용한다.

```csharp
void OnCycleClicked() => hub.Apply(click.SelectNext());
```

마지막 대상 다음에는 처음 대상으로 돌아간다. 이때 `hub.Select()`를 먼저 호출하면 순서가 처음부터 시작하므로 SelectNext만 호출한다. 화면 위치, 카메라, 필터가 바뀌어도 가장 가까운 대상부터 다시 시작한다.

### 3-3. 클릭과 드래그 전환

드래그하는 동안만 Hub의 선택기를 사각형 선택기로 바꾼다.

```csharp
void OnDragStarted(N.Vector2 position)
{
    rectangle.Start = position;
    hub.Selector = rectangle;
}

void OnDragEnded(N.Vector2 position)
{
    rectangle.End = position;
    hub.Select(SelectType.Additional);
    hub.Selector = click;
}

void OnDragCanceled() => hub.Selector = click;
```

선택기를 바꾸어도 선택 집합은 그대로이므로, 클릭으로 고른 대상에 드래그로 찾은 대상을 추가할 수 있다. 드래그가 취소될 때도 선택기를 되돌려야 다음 클릭이 사각형 선택으로 처리되지 않는다.

### 3-4. Hit와 Snap 위치

Ray 선택기의 Hit에서 마지막으로 선택한 대상의 교차점을 읽는다. 대상이 `ISnapHandle<P>`이면 그 점으로 스냅할 위치를 구한다.

```csharp
hub.Select();
if (click.Hit is SpatialRaycastHit<N.Vector3> hit && hit.Collider is ISnapHandle<N.Vector3> target)
    ApplyPosition(target.GetDesiredPoint(hit.Point));
```

ApplyPosition은 월드 위치를 적용하는 앱 함수이다. SnapHandle을 만드는 방법은 [Spatial System 사용 예시](../04-T.1-SpatialSystem/Usage.md)의 Snap 절을 따른다.

- SelectNext로 대상이 바뀌면 Hit도 그 대상의 교차점으로 바뀐다.
- 찾은 대상이 없으면 Hit는 null이다.
- 공유 Pointer를 사용하는 선택기의 Hit는 Pointer의 위치를 바꾸거나 `space.QueryManager.Update()`를 호출하면 null이 된다. 다시 선택하면 새 결과의 값을 갖는다.

[Selection System](README.md)
