# CameraSystem 사용법

CameraSystem은 카메라를 만들고, 입력을 조작 요청으로 바꾸어 전달하고, 갱신을 마친 시점을 외부 카메라에 적용하는 순서로 사용한다.

별도 설명이 없으면 예제의 space2D와 space3D는 각각 CollisionSpace2D와 CollisionSpace3D이고, 화면 위치는 왼쪽 아래가 원점인 픽셀 좌표이다. 각 절의 예제는 앞 절에서 만든 객체와 함수를 이어서 사용한다.

세 카메라의 조작과 월드 경계를 직접 확인하려면 [CameraSystem 시각화 예제](../../../../samples/03-Services/CameraSystem/README.md)를 실행한다.

## 목차

1. 초기 설정

2. 카메라 만들기
    - 2-1. 2D 맵형
    - 2-2. 3D 플라이형과 자유형
    - 2-3. Space 선택

3. 입력 연결
    - 3-1. 이동
    - 3-2. 드래그
    - 3-3. 확대·축소
    - 3-4. 회전

4. 시점 바꾸기
    - 4-1. 화면 크기
    - 4-2. 확대 한도
    - 4-3. 대상을 화면에 맞추기
    - 4-4. 원근과 직교 전환
    - 4-5. 카메라 종류 전환

5. 시점 사용
    - 5-1. 외부 카메라에 적용
    - 5-2. 포인터 조회

## 1. 초기 설정

카메라는 충돌 공간을 갱신한 뒤, 포인터 아래의 대상을 조회하기 전에 갱신한다. 앱을 초기화할 때 EventStream.Main의 Camera 단계에 등록해 두면 이 순서가 지켜진다.

```csharp
using BlackThunder.UniEngine.Core;

EventStream.Main.ForOrder(TickPhase.Rendering).ForOrder(RenderingPhase.Camera)
    .Subscribe(UpdateCamera);

void UpdateCamera(float seconds)
{
    MoveByKeys(fly, keyDirection, seconds);
    fly.Update();
    ApplyView(fly.View);
}
```

fly는 2-2에서 만드는 카메라, keyDirection은 누르고 있는 키의 방향이다. MoveByKeys는 3-1에서, ApplyView는 5-1에서 만든다.

- 조작이 없어도 `fly.Update()`를 호출해야 그사이 바뀐 월드 범위가 시점에 반영된다.
- 드래그와 확대 같은 입력은 이 단계를 기다리지 않고 받은 즉시 카메라에 전달해도 된다.

단계를 나타내는 열거형과 전체 순서는 [Update Order](../../02-Core/04-Bootstrapper/02.%20Update%20Order.md)를 따른다.

## 2. 카메라 만들기

처음 보여 줄 시점을 만들어 카메라에 전달한다.

### 2-1. 2D 맵형

```csharp
using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;

space2D.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, new Vector2(100f, 80f)));

var viewport = new Viewport(Vector2.Zero, new Vector2(900f, 600f));
var map = new MapCameraSystem(new CameraView2D(new Vector2(50f, 40f), 40f, viewport), space2D);
```

중심점 (50, 40)에서 세로로 40만큼 보는 카메라이다. 화면의 가로세로 비율이 3:2이므로 `map.VisibleSize`는 (60, 40)이다.

### 2-2. 3D 플라이형과 자유형

3D 시점은 중심점, 보는 각도와 투영으로 만든다. 앱은 거리보다 화면에 보이는 세로 길이로 시점을 정하는 편이 쉽다. 다음 함수는 세로 길이를 받아 원근이나 직교 시점을 만든다.

```csharp
const float FieldOfView = 45f;

static CameraView3D CreateView(
    Vector3 center, float yaw, float pitch, float height, Viewport viewport, bool isOrthographic = false)
{
    // The distance of an orthographic view only has to leave the whole scene in front of the camera.
    if (isOrthographic)
        return new CameraView3D(center, yaw, pitch, distance: 1500f,
            CameraProjection.Orthographic(height), viewport, nearDepth: 1f, farDepth: 3000f);

    var distance = height / (2f * MathF.Tan(FieldOfView * MathF.PI / 360f));
    return new CameraView3D(center, yaw, pitch, distance,
        CameraProjection.Perspective(FieldOfView), viewport, nearDepth: 0.5f, farDepth: 1000f);
}

var view = CreateView(Vector3.Zero, yaw: 30f, pitch: 35f, height: 60f, viewport);
var fly = new FlyCameraSystem(view, space3D, groundHeight: 0f);
var free = new FreeCameraSystem(view, space3D);
```

가장 가까운 거리와 가장 먼 거리는 장면의 크기에 맞춘다. 플라이형의 내려다보는 각도는 10도에서 90도까지이며 `fly.SetPitchLimits(min, max)`로 바꾼다.

3D에서 잡을 수 없는 Collider가 있으면 AnchorFilter로 제외한다. 다음 예에서는 트리거를 통과해 그 뒤의 물체를 잡는다.

```csharp
fly.AnchorFilter = new SpatialQueryFilter(uint.MaxValue, includeTriggers: false);
```

### 2-3. Space 선택

| 필요한 기능 | 전달할 Space |
| --- | --- |
| 월드 경계도, Collider를 잡는 기능도 필요 없음 | 전달하지 않는다. |
| 월드 경계만 필요함 | Agency에 연결하지 않고 범위만 지정한다. |
| 3D에서 포인터 아래의 Collider를 잡아야 함 | Agency에 연결하고 물리를 갱신한다. 월드 경계는 범위를 지정했을 때만 적용된다. |

```csharp
var withoutSpace = new FlyCameraSystem(view);

var boundsOnly = new CollisionSpace3D();
boundsOnly.SetBounds(new SpatialBounds<Vector3>(new Vector3(-60f, -30f, -60f), new Vector3(60f, 30f, 60f)));
var withBounds = new FreeCameraSystem(view, boundsOnly);
```

자유형은 중심점의 높이도 월드 범위로 제한한다. 범위가 지면에서 끝나면 낮은 각도로 돌거나 이동할 때 중심점이 지면 아래로 내려가지 못해 잡은 지점이 밀릴 수 있으므로, 지면보다 아래까지 범위를 잡는다.

## 3. 입력 연결

이동·드래그·확대는 ICameraSystem으로 받으면 같은 코드를 세 카메라에 사용할 수 있다.

### 3-1. 이동

```csharp
// Right and up on the screen are positive.
static void MoveByKeys(ICameraSystem camera, Vector2 direction, float seconds)
{
    if (direction == Vector2.Zero) return;

    var speed = camera.VisibleSize.Y * 0.8f;
    camera.Move(Vector2.Normalize(direction) * (speed * seconds));
}
```

1초에 화면 세로 길이의 0.8배를 움직인다. 보이는 길이를 곱하므로 멀리서 볼수록 월드에서 더 빠르게 이동한다. 위쪽 이동은 맵형에서 Y축, 자유형에서 화면 위쪽, 플라이형에서 지면을 따라 앞으로 나아가는 이동이 된다.

### 3-2. 드래그

```csharp
static void OnPressed(ICameraSystem camera, Vector2 position) => camera.BeginDrag(position);
static void OnMoved(ICameraSystem camera, Vector2 position) => camera.Drag(position);
static void OnReleased(ICameraSystem camera) => camera.EndDrag();
```

드래그를 시작하지 않았을 때의 Drag는 아무 일도 하지 않으므로, 포인터가 움직일 때마다 호출해도 된다.

UI 환경의 좌표가 왼쪽 위에서 시작하면 세로를 뒤집어 전달한다. screenHeight는 전체 화면의 세로 픽셀 수이다.

```csharp
static Vector2 ToScreen(float x, float y, float screenHeight) => new(x, screenHeight - y);
```

### 3-3. 확대·축소

```csharp
// Rolling the wheel forward magnifies.
static void OnWheel(ICameraSystem camera, float notches, Vector2 position) =>
    camera.Zoom(MathF.Pow(1.2f, notches), position);
```

휠 한 칸에 1.2배 확대하고, 반대로 돌리면 같은 비율로 축소한다. 포인터 아래의 지점이 화면에 그대로 남는다. 버튼이나 키로 확대할 때는 화면 위치를 생략해 화면 중앙을 기준으로 삼는다.

### 3-4. 회전

회전은 3D 카메라만 제공하므로 CameraSystem3D로 받는다.

```csharp
// The near side of the scene follows the pointer.
static void OnRotate(CameraSystem3D camera, Vector2 moved)
{
    const float degreesPerPixel = 0.3f;
    camera.Rotate(moved.X * degreesPerPixel, -moved.Y * degreesPerPixel);
}
```

moved는 직전 위치에서 움직인 픽셀이다. Rotate는 중심점을 기준으로 돈다.

자유형은 포인터로 잡은 물체를 기준으로 돌 수 있다. 회전을 시작할 때 위치를 한 번 구해 두고, 끝날 때까지 같은 위치를 전달한다.

```csharp
static Vector3? FindPivot(FreeCameraSystem camera, Vector2 position)
{
    if (camera.Space == null || !(camera.Project(position) is { } ray)) return null;

    return camera.Space.Raycast(ray.Origin, ray.Direction, out var hit, ray.MaxDistance, camera.AnchorFilter)
        ? hit.Point : null;
}

static void OnRotateAround(FreeCameraSystem camera, Vector2 moved, Vector3? pivot)
{
    const float degreesPerPixel = 0.3f;
    camera.Rotate(moved.X * degreesPerPixel, -moved.Y * degreesPerPixel, pivot ?? camera.View.Center);
}
```

## 4. 시점 바꾸기

### 4-1. 화면 크기

창의 크기가 바뀌면 새 화면 영역을 전달한다. 최소화한 창처럼 크기가 0인 동안에는 전달하지 않는다.

```csharp
static void OnResized<P>(CameraSystem<P> camera, Vector2 size) where P : struct
{
    if (size.X <= 0f || size.Y <= 0f) return;

    camera.SetViewport(new Viewport(Vector2.Zero, size));
}
```

보이는 세로 길이는 그대로이고 가로 길이만 새 비율에 맞게 바뀐다. 화면을 나누어 쓰면 Viewport의 첫 인자에 각 화면의 왼쪽 아래 위치를 전달한다.

### 4-2. 확대 한도

```csharp
map.SetVisibleHeightLimits(10f, 80f);
fly.SetVisibleHeightLimits(10f, 200f);
```

화면에 보이는 세로 길이를 제한한다. 현재 시점이 한도를 벗어나 있으면 바로 맞춰진다. 맵형에서 최댓값을 월드의 세로 길이인 80으로 정하면 세로로 월드보다 넓게 볼 수 없다.

3D의 원근 투영에서는 포인터로 잡은 지점에도 최솟값을 적용한다. 높은 건물의 지붕을 확대하면 지붕에서 보이는 세로 길이가 10이 될 때 멈추므로 카메라가 지붕 안으로 들어가지 않는다. 최솟값을 지정하지 않으면 잡은 지점이 시점에 지정한 가장 가까운 거리에 닿을 때 멈춘다.

### 4-3. 대상을 화면에 맞추기

대상의 가로와 세로가 모두 들어가는 세로 길이를 구해 새 시점을 지정한다. 다음은 맵형에서 대상 둘레에 여백을 20% 두는 예이다.

```csharp
static void ShowTarget(MapCameraSystem camera, Vector2 center, Vector2 size)
{
    var screen = camera.View.Viewport.Size;
    var height = MathF.Max(size.Y, size.X * screen.Y / screen.X) * 1.2f;
    camera.SetView(new CameraView2D(center, height, camera.View.Viewport));
}
```

3D에서는 대상을 감싸는 구의 지름을 세로 길이로 사용한다. 보는 방향이 달라져도 대상이 화면 안에 들어온다. 원근에서는 대상의 가까운 쪽이 더 크게 보이므로 여백을 넉넉히 둔다.

```csharp
static void ShowTarget3D(CameraSystem3D camera, Vector3 center, float radius)
{
    var view = camera.View;
    var screen = view.Viewport.Size;
    var height = radius * 2f * MathF.Max(1f, screen.Y / screen.X) * 1.5f;
    camera.SetView(CreateView(
        center, view.Yaw, view.Pitch, height, view.Viewport, view.Projection.IsOrthographic));
}
```

지정한 시점에도 확대 한도와 월드 경계가 적용된다. 플라이형은 중심점을 기준 높이에 두므로, 높은 곳에 있는 대상을 지정하면 화면 중앙과 지면이 만나는 점으로 중심점을 옮긴다. 보이는 모습은 유지된다.

### 4-4. 원근과 직교 전환

보이는 세로 길이를 유지한 채 투영만 바꾸면 중심점에 있는 물체가 같은 크기로 보인다.

```csharp
static void SetOrthographic(CameraSystem3D camera, bool isOrthographic)
{
    var view = camera.View;
    camera.SetView(CreateView(
        view.Center, view.Yaw, view.Pitch, view.VisibleSize.Y, view.Viewport, isOrthographic));
}
```

### 4-5. 카메라 종류 전환

플라이형과 자유형은 같은 시점 값을 사용하므로 한쪽의 시점을 다른 쪽에 전달한다.

```csharp
static void Switch(CameraSystem3D from, CameraSystem3D to)
{
    from.EndDrag();
    to.SetVisibleHeightLimits(from.MinVisibleHeight, from.MaxVisibleHeight);
    to.SetView(from.View);
}
```

확대 한도와 드래그는 카메라마다 따로 가지므로 함께 정리한다. 자유형에서 플라이형으로 바꿀 때 올려다보던 시점은 플라이형이 허용하는 각도로 바뀐다.

## 5. 시점 사용

### 5-1. 외부 카메라에 적용

ApplyView는 시점 값을 사용 중인 엔진의 카메라에 옮기는 앱의 함수이다.

| 외부 카메라의 설정 | 3D 시점의 값 |
| --- | --- |
| 위치 | Position |
| 방향 | Direction과 Up, 또는 Yaw와 Pitch |
| 원근의 시야각 | `Projection.FieldOfView`. 세로 방향의 각도이며 단위는 도이다. |
| 직교의 크기 | `Projection.Height`. 화면에 보이는 세로 길이 전체이다. |
| 깊이 범위 | NearDepth와 FarDepth |
| 화면 영역 | Viewport의 Position과 Size |

2D에서는 중심점인 Center와 세로 길이인 Height를 사용한다.

엔진마다 다음 항목의 기준이 다르므로 옮기기 전에 확인한다.

- 직교의 크기: 세로 길이의 절반을 받는 엔진에는 Height를 2로 나누어 전달한다.
- 시야각: 라디안이나 가로 시야각을 받는 엔진에는 변환하여 전달한다.
- 좌표축: 시점은 X가 오른쪽, Y가 위쪽, Z가 앞쪽인 왼손 좌표계를 사용한다. 오른손 좌표계를 쓰는 엔진에서는 축 하나를 뒤집으며, 장면의 위치도 같은 방법으로 변환한다.

시점이 바뀌었을 때만 화면을 다시 그리려면 마지막으로 적용한 시점을 보관해 `Equals`로 비교한다.

### 5-2. 포인터 조회

공간의 질의는 월드 좌표만 받으므로 카메라의 화면 변환으로 구한 값을 기록한다. 3D의 화면 위치는 광선에 대응하므로 Ray를 사용한다.

```csharp
var aim = new Ray<Vector3>(space3D.QueryManager, "mouse", Vector3.Zero, Vector3.UnitZ);

void Aim(CameraSystem3D camera, Vector2 position)
{
    var ray = camera.Project(position);
    aim.Enabled = ray.HasValue;
    if (ray.HasValue) (aim.Origin, aim.Direction, aim.MaxDistance) = ray.Value;
}
```

2D의 화면 위치는 점에 대응하므로 Pointer를 사용한다.

```csharp
var pointer = new Pointer<Vector2>(space2D.QueryManager, "mouse");

void PointAt(MapCameraSystem camera, Vector2 position)
{
    var point = camera.Project(position);
    pointer.Enabled = point.HasValue;
    if (point.HasValue) pointer.Position = point.Value;
}
```

화면 밖에서는 변환 결과가 없으므로 질의를 멈춘다. 질의는 한 번 만들어 계속 사용하고, 매 틱 Query 단계에서 공간의 `QueryManager.Update()` 앞에 Aim이나 PointAt을 호출한다. 마우스가 정지해 있어도 카메라가 움직이면 가리키는 위치가 달라지므로 생략하지 않는다. 카메라를 전환하는 앱은 지금 조작하는 카메라를 전달한다.
