# Selection System

Selection System은 공간에서 찾은 선택 대상을 독립적인 선택 집합으로 관리하는 Infrastructure의 기술 모듈이다.

## 목차

- 소개
- 구성과 역할
- 계층과 선택 대상
- 선택과 재선택
- Ray 위치와 Snap
- 필터와 화면 영역
- 수명과 알림
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 2D·3D 공간 검색 결과를 선택 대상으로 연결하고 교체·추가·제거를 제공한다. |
| 목적 | 객체를 찾는 방식과 선택 상태 관리를 분리하여 Ray·사각형·직접 지정에 같은 선택 기능을 사용한다. |
| 구현 | Selector가 ColliderHandle을 반환하고 SelectionHub가 결과를 SelectionSystem에 전달한다. |

입력 장치 처리와 선택 표시의 소유자는 소비자이다. 화면 좌표를 설정한 뒤 명시적으로 검색하며, 자체 Update 루프나 전역 SelectionHub를 만들지 않는다. Core·Services에는 의존하지 않는다.

## 구성과 역할

| 구성 | 책임 |
| --- | --- |
| ISelector | Layers·Masks와 일반 선택 결과 제공 |
| IRaySelector | 광선 결과의 최근접 선택과 SelectNext 재선택 |
| `IRaySelector<P>`·IRaySelector2D·3D | 위치 타입에 맞는 Hit와 공간을 사용하는 Ray 계약 |
| IScreenInput | 화면 위치 ScreenPosition. Spatial이 정의하며 Unity 즉시 조회 선택기와 `IPointer<P>`가 구현 |
| IRectangularSelector | 화면 사각형 영역의 일괄 선택 |
| IRectangularSelector2D·3D | 차원별 CollisionSpace를 사용하는 사각형 계약 |
| RaySelector·RectangularSelector | 공통 결과 정리와 Ray 순환 상태를 구현하는 확장 기반 |
| `SharedRaySelector<P>` | 등록된 `IRay<P>`나 `IPointer<P>`의 최근 교차 결과에서 선택기별 필터·거리순 재선택·Hit 관리 |
| Unity Selector 네 종류 | 주입된 카메라와 Unity 공간을 이용한 실제 검색 |
| ColliderHandle | Spatial이 소유하는 실제 선택 대상과 수명 |
| SelectionSystem | 자기 선택 집합과 변경 알림, 생성하거나 넘겨받은 Ray·Pointer의 등록과 수명 관리 |
| SelectionHub | ISelector와 SelectionSystem을 연결하며 결과 적용 경로 제공 |

공통 네임스페이스는 BlackThunder.UniEngine.SelectionSystem이며 Unity 구현은 그 아래 Unity이다. 공통 인터페이스의 화면 값은 System.Numerics.Vector2이다. Unity 타입은 Unity 구현의 카메라 연결에만 나타난다.

SelectionHub는 생성 시 받은 Selector와 System을 빌려 사용한다. 두 객체의 수명은 조립부가 관리한다. 일반 선택은 Hub.Select로 수행하고, Ray 재선택 결과는 Hub.Apply로 같은 선택 적용 경로에 전달한다. 재선택은 IRaySelector의 사양이며 Hub와 사각형 계약에 SelectNext를 추가하지 않는다.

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

화면 점·Layers·Masks·카메라 위치·투영·표시 영역·깊이 범위가 바뀌거나 이전 대상이 후보에서 사라지면 처음부터 선택한다. 이전 결과가 없을 때의 SelectNext도 최근접 대상부터 시작한다. 순환 위치는 Ray Selector별로 독립적이며 선택 집합을 바꾸어도 자동으로 바뀌지 않는다. 동거리 후보 간 순서는 보장하지 않는다.

### 즉시 조회와 공유 조회

| 선택기 | 공간을 질의하는 시점 | 결과 사용 |
| --- | --- | --- |
| RaySelector2DUnity·RaySelector3DUnity | Select·SelectNext를 호출할 때마다 | 기존 카메라와 공간만 연결해 즉시 선택 |
| `SharedRaySelector<P>` | 앱이 `space.RayManager.Update()`를 호출할 때 | Select·SelectNext는 같은 질의의 최신 Hits에서 후보만 계산 |
| IRectangularSelector | Select를 호출할 때 | 드래그 영역과 투영한 바운드의 겹침을 판정하며 Ray 등록을 요구하지 않음 |

포커스와 클릭에 `SharedRaySelector<P>`를 하나씩 두고 같은 `IPointer<P>`를 전달한다. 두 선택기는 질의를 공유하되 Layers·Masks·Hit·순환 위치는 따로 가진다. 화면 위치는 선택기가 아니라 Pointer에서 바꾼다. 한쪽에서 Select를 반복해도 다른 쪽의 SelectNext는 이어진다. 공간 안에서 시작하는 광선은 `IRay<P>`를 같은 방식으로 전달한다. 질의의 Filter가 제외한 대상은 어느 선택기에서도 복원할 수 없으므로 두 용도가 모두 필요한 후보를 포함하도록 설정한다.

같은 위치에서 물체가 움직여도 [RayManager의 갱신](../04-T.1-SpatialSystem/03.1.%20Collision%20System.md)마다 후보가 바뀔 수 있다. 갱신만으로 순환 순서를 초기화하지 않는다. 공유 선택기의 Hit는 현재 결과에서 선택한 값으로 한정한다. 새 결과가 들어오거나 선택한 Handle이 무효화되면 다음 선택 전까지 null이다.

## Ray 위치와 Snap

`IRaySelector<P>.Hit`는 마지막 성공한 선택의 `SpatialRaycastHit<P>?`이다. SelectNext로 대상이 바뀌면 Hit도 그 대상의 최근접 점으로 바뀐다. 후보 없음 또는 검색 실패 시 null로 비우며, 이후 원본 변화는 다음 검색에서 반영한다. 화면 좌표는 Vector2이고 hit의 Point·Normal은 해당 차원의 P이다.

선택된 Collider가 `ISnapHandle<P>`이면 `GetDesiredPoint(hit.Point)`로 스냅 위치를 구한다. Ray hit는 질의 결과이며 Collider의 `Collisions`에는 넣지 않는다. 계산 결과를 객체의 자세에 적용하는 작업은 소비자가 맡는다.

## 필터와 화면 영역

Selector의 Layers 기본값은 1U, Masks 기본값은 uint.MaxValue이다. Collider에 적용된 논리 비트 집합과 아래 양방향 조건으로 비교한다.

```csharp
(selector.Layers & collider.Masks) != 0 && (collider.Layers & selector.Masks) != 0
```

Collider의 Layers·Masks 예약값은 Spatial.Update에서 반영된 뒤 검색에 사용한다. Selector 필터는 다음 검색부터 사용한다. 검색은 공간의 시간을 진행하지 않는다.

Unity Selector는 주입된 공간에 연결된 유효하고 활성인 Collider만 검색한다. 다른 PhysicsScene과 미연결 원본은 결과에 포함하지 않는다. Unity 게임 오브젝트의 Layer 대신 Spatial의 논리 Layers·Masks로 선택 대상을 제한한다.

화면 좌표는 Unity의 픽셀 좌표이며 왼쪽 아래가 원점이다. 카메라의 pixelRect와 near·far 범위를 사용한다. 3D Ray는 Spatial의 RaycastAll, 2D Ray는 해당 PhysicsScene2D의 3D Ray 교차를 사용한다. 2D Ray의 Trigger 포함 여부는 Unity Physics2D.queriesHitTriggers 설정을 따르며 Selector가 전역 설정을 변경하지 않는다.

사각형은 Start·End의 입력 방향과 관계없이 같은 영역을 나타낸다. native Collider의 월드 축 정렬 바운드를 카메라 깊이 범위에서 잘라 화면에 투영하고, 화면 바운드가 드래그 영역에 일부라도 겹치면 포함한다. 경계 접촉도 포함하며 다른 객체에 가려진 대상도 함께 반환한다. 정확한 메시 외곽·픽셀 가시성 검사는 하지 않으므로 바운드의 빈 부분과 겹쳐도 선택될 수 있다.

CollisionSpace의 Physical 범위에 속한 경계 Collider는 Ray·사각형 검색과 직접 선택에서 제외한다. 경계 뒤의 일반 Collider는 기존 필터와 깊이 조건에 따라 선택할 수 있다.

## 수명과 알림

ColliderHandle.Dispose는 연결된 모든 선택 집합에서 해당 Collider를 제거한다. 공개 폐기·선택 변경 알림 전에 구조적인 연결 해제를 마치므로, 알림이 실패해도 다른 System에 폐기된 항목을 남기지 않는다. Subject는 폐기하지 않는다. 원본이 사라져 Collider Object와의 연결만 끊긴 Handle은 유효하므로 선택 집합에 남으며, 소유자가 그 Handle을 해제할 때 제거된다. 연결이 끊긴 Handle은 Selector의 검색 결과에 나타나지 않는다. 원본 소멸 감지는 Spatial의 접근·Update 규칙을 따른다.

**하나의 Ray 또는 Pointer는 한 번에 하나의 SelectionSystem만 소유할 수 있다.** 같은 질의를 여러 선택기와 카메라가 빌려 읽어도 소유자는 바뀌지 않는다.

RegisterQuery는 소유자가 없고 공간에도 등록되지 않은 Spatial 질의를 등록한 뒤 소유한다. 이미 공간에 등록된 질의나 Spatial 밖의 구현은 거부한다. 등록이 실패하면 소유권도 바뀌지 않는다. CreateRay·CreatePointer는 새 `Ray<P>`·`Pointer<P>`를 만들어 이 절차를 수행한다. Unity의 `CreatePointer(space, camera)`도 `PointerUnity<P>`에 같은 규칙을 적용한다.

| 동작 | 소유권과 결과 |
| --- | --- |
| 소유자가 있는 질의로 RegisterQuery 호출 | 같은 System에서 재등록하거나 다른 System에서 등록하면 InvalidOperationException이 발생한다. 기존 소유자와 공간 연결은 유지한다. |
| RayManager.Unregister 또는 Space.Dispose | 공간 연결과 현재 결과만 지운다. 소유자는 유지된다. |
| 분리된 질의를 다른 공간의 RayManager.Register로 연결 | 새 공간에서 갱신하며 기존 소유자가 계속 수명을 관리한다. |
| ReleaseQuery | 소유한 질의를 폐기하고 true를 반환한다. 소유하지 않은 질의에는 영향을 주지 않고 false를 반환한다. |
| 질의를 직접 Dispose | 공간 등록과 소유 목록에서 제거한다. 폐기한 질의는 재사용할 수 없다. |

Unity 카메라로 만든 Pointer는 카메라가 소멸해도 자동으로 해제되지 않는다. 해제하지 않으면 [RayManager의 갱신](../04-T.1-SpatialSystem/03.1.%20Collision%20System.md)이 매번 ObjectDisposedException을 전달하고 같은 공간의 다른 질의 결과도 비우므로, 카메라를 없애기 전에 ReleaseQuery를 호출한다.

System.Dispose는 선택 집합·구독과 자신이 소유한 질의를 정리한다. RayManager에 직접 등록하고 선택기에만 빌려준 질의와 ColliderHandle은 유지한다. 폐기 중에는 새로운 Changed를 발행하지 않고 진행 중인 전파도 중단한다. 폐기된 System의 변경 호출은 ObjectDisposedException이다.

Changed는 상태 변경 후 Added·Removed·Selections의 읽기 전용 스냅샷을 전달한다. 과거 스냅샷의 구성은 이후 변경에 의해 바뀌지 않지만 안에 든 핸들은 폐기될 수 있다. 알림 중 발생한 재진입 변경은 즉시 상태에 반영하고, 알림은 현재 알림 뒤에 순서대로 전달한다. 이때 과거 변경 스냅샷과 최신 System 상태가 다를 수 있다.

이벤트 전파 중 추가한 수신자는 다음 전파부터 참여하고 해제한 수신자는 즉시 제외한다. 실패한 수신자는 연결을 끊고 ExceptionHandler에 보고한다. 보고가 반환하면 남은 수신자에게 계속 전달하며 보고가 예외를 던지면 현재 전파와 대기 알림을 중단하고 호출자에게 전달한다. 이미 반영한 선택 상태는 유지한다. 동일 객체를 여러 스레드에서 사용할 때의 동기화는 호출자가 책임진다.

## 상세 문서

- [사용법](Usage.md): Collider 선택, 선택 방식, Ray 재선택과 Unity 검색
- [계층 기준](../../../01.%20Concepts/02.%20Hierarchy.md): Infrastructure와 의존 방향
- [테스트 계획](../../../../tests/01-Infrastructure/04-T.2-SelectionSystem/docs/02.%20Plans.md)·[결과](../../../../tests/01-Infrastructure/04-T.2-SelectionSystem/docs/03.%20Results.md)
- [설계 다이어그램](Selection%20System%20-%20TTC.drawio)
