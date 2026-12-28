# Selection System의 Unity 선택기

Unity 선택기는 카메라와 공간을 받아 화면 위치로 대상을 찾는 선택기이다. 선택 집합, SelectionHub, 공유 질의처럼 모든 엔진에 공통인 사용법은 본체의 Selection System 문서에 있다.

예제의 space는 Unity Agency에 연결한 CollisionSpace3D, camera는 Unity 카메라, N은 System.Numerics의 별칭이다.

## 목차

1. 구성
2. 화면 위치의 대상 찾기
3. 사각형 영역의 대상 찾기

## 1. 구성

| 목적 | 3D | 2D |
| --- | --- | --- |
| 화면 위치의 대상 찾기 | RaySelector3DUnity | RaySelector2DUnity |
| 사각형 영역의 대상을 한꺼번에 찾기 | RectangularSelector3DUnity | 본체의 RectangularSelector2D |

네임스페이스는 BlackThunder.UniEngine.SelectionSystem.Unity이다. space는 선택기를 만들기 전에 Unity Agency에 연결해 둔다.

화면 좌표는 두 차원 모두 N.Vector2이며, 왼쪽 아래가 원점인 픽셀 좌표이다. 2D는 화면 위치가 가리키는 Z = 0 평면의 점으로 대상을 찾으며 객체의 Z 위치는 사용하지 않는다. 겹친 대상의 앞뒤는 핸들의 Z로 정한다.

선택기는 Select를 호출할 때마다 공간을 조회한다. 포커스와 클릭처럼 한 질의의 결과를 여러 곳에서 쓰려면 본체의 공유 질의에 UnityScreenProjection으로 바꾼 값을 기록한다.

## 2. 화면 위치의 대상 찾기

```csharp
using BlackThunder.UniEngine.SelectionSystem.Unity;

var ray = new RaySelector3DUnity(space, camera);
ray.ScreenPosition = new N.Vector2(pointerX, pointerY);
var found = ray.Select();
```

공유 질의를 만들거나 QueryManager를 갱신하지 않아도 된다. found에는 가장 가까운 대상 하나가 들어 있으며, 대상이 없으면 비어 있다.

## 3. 사각형 영역의 대상 찾기

화면에서 드래그한 두 모서리를 지정한다.

```csharp
var rectangle = new RectangularSelector3DUnity(space, camera);
rectangle.Start = new N.Vector2(dragStartX, dragStartY);
rectangle.End = new N.Vector2(pointerX, pointerY);
var inside = rectangle.Select();
```

Start와 End의 순서는 결과에 영향을 주지 않는다. 대상의 바운드를 화면에 투영하여 사각형과 일부라도 겹치면 포함하며, 다른 객체에 가려진 대상도 함께 반환한다. 드래그하는 동안에는 inside로 선택될 대상을 미리 표시할 수 있다.

2D의 사각형은 화면 위치 대신 월드 위치로 지정하므로, `UnityScreenProjection.Point`로 바꾼 점을 RectangularSelector2D에 기록한다.
