# Selection System

Selection System은 공간에서 찾은 선택 대상을 독립적인 선택 집합으로 관리하는 Infrastructure의 기술 모듈이다.

## 목차

- 소개
- 구성과 역할
- 계층과 선택 대상
- 선택과 재선택
- Ray 위치와 Snap
- 필터와 조회 영역
- 수명과 알림
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 2D·3D 공간 검색 결과를 선택 대상으로 연결하고 교체·추가·제거를 제공한다. |
| 목적 | 객체를 찾는 방식과 선택 상태 관리를 분리하여 Ray·사각형·직접 지정에 같은 선택 기능을 사용한다. |
| 구현 | Selector가 ColliderHandle을 반환하고 SelectionHub가 결과를 SelectionSystem에 전달한다. |

입력 장치 처리와 선택 표시의 소유자는 소비자이다. 조회할 위치를 설정한 뒤 명시적으로 검색하며, 자체 Update 루프나 전역 SelectionHub를 만들지 않는다. Core·Services에는 의존하지 않는다.

## 구성과 역할

| 구성 | 책임 |
| --- | --- |
| ISelector | Layers·Masks와 일반 선택 결과 제공 |
| IRaySelector | 광선 결과의 최근접 선택과 SelectNext 재선택 |
| `IRaySelector<P>`·IRaySelector2D·3D | 위치 타입에 맞는 Hit와 공간을 사용하는 Ray 계약 |
| RectangularSelector2D | 월드 사각형과 겹치거나 그 안에 모두 들어온 2D 대상의 일괄 선택 |
| Selector·RaySelector | 필터·결과 정리와 Ray 순환 상태를 구현하는 확장 기반 |
| `SharedRaySelector<P>` | 공간이 소유한 `SpatialQuery<P>`의 최근 결과에서 선택기별 필터·거리순 재선택·Hit 관리 |
| Unity Selector 세 종류 | 주입된 카메라와 Unity 공간을 이용해 화면 위치로 검색. RaySelector2DUnity·RaySelector3DUnity는 ScreenPosition으로, RectangularSelector3DUnity는 Start·End로 지정 |
| ColliderHandle | Spatial이 소유하는 실제 선택 대상과 수명 |
| SelectionSystem | 자기 선택 집합과 변경 알림 |
| SelectionHub | 교체할 수 있는 ISelector와 SelectionSystem을 연결하며 결과 적용 경로 제공 |

공통 네임스페이스는 BlackThunder.UniEngine.SelectionSystem이며 Unity 구현은 그 아래 Unity이다. 공통 타입은 월드 좌표만 다루며 화면과 카메라를 알지 못한다. 화면 위치를 받는 선택기는 Unity 구현에만 있고, 이때 화면 값은 System.Numerics.Vector2이다.

SelectionHub는 Selector와 System을 빌려 사용한다. 두 객체의 수명은 조립부가 관리한다. System은 생성할 때 고정하고 Selector는 언제든 교체할 수 있으므로, Hub 하나로 Ray 선택과 사각형 선택을 오갈 수 있다. Selector를 교체해도 선택 집합과 각 선택기의 순환 위치·Hit는 바뀌지 않는다. 일반 선택은 Hub.Select로 수행하고, Ray 재선택 결과는 Hub.Apply로 같은 선택 적용 경로에 전달한다. 재선택은 IRaySelector의 사양이며 Hub와 사각형 선택기에는 SelectNext를 두지 않는다.

## 계층과 선택 대상

Selection은 Spatial의 공간 기능을 사용한다. 충돌·Snap 계약은 Spatial에 두며 Spatial에서 Selection 타입을 참조하지 않는다. 별도의 ISelectionHandle과 선택 대상 주입 속성은 제공하지 않는다.

Selector와 SelectionSystem은 차원에 무관한 ColliderHandle을 직접 받는다. 같은 Subject라도 다른 Collider는 별개 선택 대상이다. Subject 단위 표시·그룹 선택이 필요하면 소비자가 집계한다. CollisionView는 비소유 관측 모델이므로 선택 대상으로 전달하지 않는다.

## 선택과 재선택

SelectionSystem은 Subject의 값 비교가 아니라 ColliderHandle의 참조 동일성으로 집합을 구성한다. 같은 Subject에 서로 다른 핸들을 만들면 별개 선택 대상이다. 선택 여부는 각 System에 속하며 핸들에 전역 선택 상태를 저장하지 않는다.

| SelectType | 결과 | 빈 입력 |
| --- | --- | --- |
| Clean | 현재 집합을 입력으로 교체 | 전체 선택 해제 |
| Additional | 입력을 현재 집합에 추가 | 변화 없음 |
| Subtractive | 입력을 현재 집합에서 제거 | 변화 없음 |

null 항목과 폐기된 핸들은 결과에서 제외한다. 입력 컬렉션 자체가 null이거나 SelectType이 정의되지 않았으면 예외이며, 입력 열거가 실패해도 기존 집합을 유지한다. 같은 집합을 다시 적용하면 변경 알림을 발생시키지 않는다. 목록 순서는 선택 우선순위를 뜻하지 않는다.

Ray의 Select는 필터를 통과한 가장 가까운 유효 선택 대상 하나를 반환한다. 선택 불가능한 앞쪽 Collider는 뒤쪽 선택 대상을 가리지 않는다. SelectNext는 현재 거리순 후보에서 직전 대상의 다음 대상을 반환하며 마지막 다음에는 처음으로 돌아간다. 같은 Collider의 hit가 여러 개이면 가장 가까운 hit를 사용하며 대상은 한 번만 나타난다.

조회 조건이나 선택기의 Layers·Masks가 바뀌거나 이전 대상이 후보에서 사라지면 처음부터 선택한다. Unity Ray 선택기의 조회 조건은 화면 위치와 카메라의 위치·투영·표시 영역·깊이 범위이다. 공유 질의의 조건은 월드 값이므로, 카메라가 바뀌어도 기록한 점이나 광선이 같으면 순서가 이어진다. 이전 결과가 없을 때의 SelectNext도 최근접 대상부터 시작한다. 순환 위치는 Ray Selector별로 독립적이며 선택 집합을 바꾸어도 자동으로 바뀌지 않는다. 거리가 같은 후보는 Collider Handle의 Z가 작은 것부터, Z도 같으면 만든 순서를 따른다.

### 즉시 조회와 공유 조회

| 선택기 | 공간을 질의하는 시점 | 결과 사용 |
| --- | --- | --- |
| RaySelector2DUnity·RaySelector3DUnity | Select·SelectNext를 호출할 때마다 | 기존 카메라와 공간만 연결해 즉시 선택 |
| `SharedRaySelector<P>` | 앱이 `space.QueryManager.Update()`를 호출할 때 | Select·SelectNext는 같은 질의의 최신 Hits에서 후보만 계산 |
| RectangularSelector2D | Select를 호출할 때마다 | 월드 사각형과 겹치는 형상을 즉시 선택 |
| RectangularSelector3DUnity | Select를 호출할 때마다 | 화면 사각형과 투영한 바운드의 겹침을 판정 |

포커스와 클릭에 `SharedRaySelector<P>`를 하나씩 두고 공간의 질의 하나를 함께 전달한다. 화면 위치로 선택할 때 2D는 점을 찾는 `Pointer<P>`를, 3D는 광선을 찾는 `Ray<P>`를 사용한다. 두 선택기는 질의를 공유하되 Layers·Masks·Hit·순환 위치는 따로 가진다. 조회할 위치는 선택기가 아니라 질의에서 바꾼다. 화면 위치를 월드 값으로 바꾸는 일은 앱이 맡는다. 한쪽에서 Select를 반복해도 다른 쪽의 SelectNext는 이어진다. 질의의 Filter가 제외한 대상은 어느 선택기에서도 복원할 수 없으므로 두 용도가 모두 필요한 후보를 포함하도록 설정한다.

같은 위치에서 물체가 움직여도 [QueryManager의 갱신](../04-T.1-SpatialSystem/03.1.%20Collision%20System.md)마다 후보가 바뀔 수 있다. 갱신만으로 순환 순서를 초기화하지 않는다. 공유 선택기의 Hit는 현재 결과에서 선택한 값으로 한정한다. 새 결과가 들어오거나 선택한 Handle이 무효화되면 다음 선택 전까지 null이다.

### Spatial System과의 갱신 관계

Selection System에는 자체 갱신이 없다. Spatial System이 갱신한 공간과 질의 결과를 읽으므로, 앱은 매 틱 다음 순서를 지킨다.

1. `space.Update(deltaTime)`으로 바뀐 자세와 설정을 공간에 반영한다.
2. 공유 질의의 조건을 모두 기록한 뒤 `space.QueryManager.Update()`를 한 번 호출한다.
3. 선택기의 Select·SelectNext를 호출한다.

`space.Update` 전에는 옮긴 대상의 위치와 바뀐 Layers·Masks가 결과에 반영되지 않을 수 있다. 질의를 갱신하기 전에는 공유 선택기가 직전 결과에서 대상을 고르며, 조건을 바꾼 뒤라면 결과가 비어 있어 아무것도 선택하지 않는다. 즉시 조회하는 선택기는 호출할 때 공간을 직접 조회하므로 2번이 필요 없다.

## Ray 위치와 Snap

`IRaySelector<P>.Hit`는 마지막 성공한 선택의 `SpatialRaycastHit<P>?`이다. SelectNext로 대상이 바뀌면 Hit도 그 대상의 최근접 점으로 바뀐다. 후보 없음 또는 검색 실패 시 null로 비우며, 이후 원본 변화는 다음 검색에서 반영한다. 화면 좌표는 Vector2이고 hit의 Point·Normal은 해당 차원의 P이다.

선택된 Collider가 `ISnapHandle<P>`이면 `GetDesiredPoint(hit.Point)`로 스냅 위치를 구한다. Ray hit는 질의 결과이며 Collider의 `Collisions`에는 넣지 않는다. 계산 결과를 객체의 자세에 적용하는 작업은 소비자가 맡는다.

## 필터와 조회 영역

Selector의 Layers 기본값은 1U, Masks 기본값은 uint.MaxValue이다. Collider에 적용된 Layers·Masks와 아래 양방향 조건으로 비교한다.

```csharp
(selector.Layers & collider.Masks) != 0 && (collider.Layers & selector.Masks) != 0
```

Collider의 Layers·Masks 예약값은 Spatial.Update에서 반영된 뒤 검색에 사용한다. Selector 필터는 다음 검색부터 사용한다. 검색은 공간의 시간을 진행하지 않는다.

Unity Selector는 주입된 공간에 연결된 유효하고 활성인 Collider만 검색한다. 다른 PhysicsScene과 미연결 원본은 결과에 포함하지 않는다. 선택 대상은 Spatial의 Layers·Masks로 제한한다. Unity에서는 GameObject의 레이어가 곧 Layers이다.

Unity Selector의 화면 좌표는 픽셀 좌표이며 왼쪽 아래가 원점이다. 카메라의 pixelRect와 near·far 범위를 사용한다. 3D는 화면 위치에서 시작한 광선과 교차한 대상을, 2D는 화면 위치가 가리키는 Z = 0 평면의 점을 포함한 대상을 찾는다.

사각형은 Start·End의 입력 방향과 관계없이 같은 영역을 나타낸다. 대상이 영역과 일부라도 겹치면 포함하며 다른 객체에 가려진 대상도 함께 반환한다. RectangularSelector2D의 IsEnclosing을 켜면 형상 전체가 영역 안에 있는 대상만 포함하고, 경계에 닿은 대상은 뺀다. 영역의 좌표와 판정 방법은 차원마다 다르다.

| 구분 | RectangularSelector2D | RectangularSelector3DUnity |
| --- | --- | --- |
| Start·End | 월드 사각형의 마주 보는 모서리 | 화면 사각형의 모서리 |
| 변의 방향 | X·Y축에서 Rotation만큼 돌린 방향. 기본값은 0 | 화면의 가로와 세로 |
| 판정 | 실제 형상 | 카메라 깊이 범위에서 잘라 화면에 투영한 월드 축 정렬 바운드 |
| 사용하는 곳 | 모든 2D 공간 | Unity Agency에 연결한 3D 공간 |

화면에서 드래그한 사각형은 2D에서 월드 사각형 하나에 대응한다. 3D에서는 카메라에서 뻗어 나가는 입체 영역이 되어 모서리 두 점으로 나타낼 수 없으므로, 카메라를 아는 Unity 선택기가 화면에서 판정한다. 이때 정확한 메시 외곽·픽셀 가시성 검사는 하지 않으므로 바운드의 빈 부분과 겹쳐도 선택될 수 있다.

회전한 시야에서는 Rotation에 시야의 각도를 넣어 사각형을 화면과 나란하게 한다. 네 모서리의 위치는 Corners에서 읽는다. 기울어진 시야에서는 화면의 사각형이 평면에서 사각형이 되지 않는다. 이때 2D는 평면 위의 사각형으로 고르며, 화면의 사각형으로 골라야 하면 3D 공간을 사용한다. 한 방향으로만 드래그하여 넓이가 없는 2D 사각형은 매우 얇은 영역으로 다루어 닿은 대상을 찾는다.

CollisionSpace의 Physical 범위에 속한 경계 Collider는 Ray·사각형 검색과 직접 선택에서 제외한다. 경계 뒤의 일반 Collider는 기존 필터와 깊이 조건에 따라 선택할 수 있다.

## 수명과 알림

ColliderHandle.Dispose는 연결된 모든 선택 집합에서 해당 Collider를 제거한다. 공개 폐기·선택 변경 알림 전에 구조적인 연결 해제를 마치므로, 알림이 실패해도 다른 System에 폐기된 항목을 남기지 않는다. Subject는 폐기하지 않는다. 원본이 사라져 Collider Object와의 연결만 끊긴 Handle은 유효하므로 선택 집합에 남으며, 소유자가 그 Handle을 해제할 때 제거된다. 연결이 끊긴 Handle은 Selector의 검색 결과에 나타나지 않는다. 원본 소멸 감지는 Spatial의 접근·Update 규칙을 따른다.

**Ray와 Pointer는 공간의 QueryManager가 소유한다.** 선택기와 SelectionSystem은 질의를 빌려 읽기만 하므로 이들을 폐기하거나 교체해도 질의는 남는다. 여러 선택기와 카메라가 같은 질의를 읽어도 소유자는 바뀌지 않는다. 질의를 폐기하면 그 질의를 읽는 선택기의 결과와 Hit도 빈다. 질의의 이름과 수명 규칙은 [Spatial의 공유 질의](../04-T.1-SpatialSystem/03.1.%20Collision%20System.md)를 따른다.

질의는 카메라를 참조하지 않으므로 카메라가 소멸해도 마지막 조건으로 계속 조회한다. 조회를 멈추려면 앱이 질의를 폐기하거나 Enabled를 해제한다.

System.Dispose는 선택 집합과 구독을 정리하고 ColliderHandle은 유지한다. 폐기 중에는 새로운 Changed를 발행하지 않고 진행 중인 전파도 중단한다. 폐기된 System의 변경 호출은 ObjectDisposedException이다.

Changed는 상태 변경 후 Added·Removed·Selections의 읽기 전용 스냅샷을 전달한다. 과거 스냅샷의 구성은 이후 변경에 의해 바뀌지 않지만 안에 든 핸들은 폐기될 수 있다. 알림 중 발생한 재진입 변경은 즉시 상태에 반영하고, 알림은 현재 알림 뒤에 순서대로 전달한다. 이때 과거 변경 스냅샷과 최신 System 상태가 다를 수 있다.

이벤트 전파 중 추가한 수신자는 다음 전파부터 참여하고 해제한 수신자는 즉시 제외한다. 실패한 수신자는 연결을 끊고 ExceptionHandler에 보고한다. 보고가 반환하면 남은 수신자에게 계속 전달하며 보고가 예외를 던지면 현재 전파와 대기 알림을 중단하고 호출자에게 전달한다. 이미 반영한 선택 상태는 유지한다. 동일 객체를 여러 스레드에서 사용할 때의 동기화는 호출자가 책임진다.

## 상세 문서

- [사용법](Usage.md): Collider 선택, 선택 방식과 Ray 재선택
- [계층 기준](../../../01.%20Concepts/02.%20Hierarchy.md): Infrastructure와 의존 방향
- [설계 다이어그램](Selection%20System%20-%20TTC.ttd)
