# Spatial System의 Unity 연결

Unity 연결은 Unity의 물리 월드와 Collider를 본체의 CollisionSpace와 ColliderHandle로 다루게 하는 기능이다. 콜백, 질의, 설정 변경처럼 모든 엔진에 공통인 사용법과 규칙은 본체의 Spatial System 문서에 있다.

별도 설명이 없으면 예제의 agency와 space는 서로 연결한 Agency와 Space이고, subject는 애플리케이션의 도메인 객체이다. 2D와 3D는 차원별 타입만 다르고 사용 방법은 같다.

## 목차

1. 구성

2. 월드 만들기
    - 2-1. 매니저에 부착
    - 2-2. 독립 월드
    - 2-3. 기존 물리 월드
    - 2-4. 월드 범위

3. Collider 등록
    - 3-1. 기존 Collider 연결
    - 3-2. Unity 고유 형상
    - 3-3. 원본과 핸들의 대응
    - 3-4. 자세 맞추기

4. 화면 위치의 변환
5. 물리 월드의 범위
6. 소유권과 해제
7. 진행 방식
8. Layers와 Masks
9. 점의 질의
10. 알림과 제한

## 1. 구성

| 타입 | 하는 일 |
| --- | --- |
| CollisionAgency2DUnity·3DUnity | PhysicsScene 하나를 맡는다. 매니저에 부착하거나 Create로 만든다. |
| ColliderObject2DUnity·3DUnity | 원본 Collider 하나를 맡는다. 원본과 같은 GameObject에 붙으며, 원본은 Source로 얻는다. |
| UnityScreenProjection | Unity 카메라의 화면 위치를 질의에 쓸 월드 광선이나 점으로 바꾼다. |

네임스페이스는 BlackThunder.UniEngine.SpatialSystem.Unity이다.

Agency와 Collider Object는 각각 차원별 ICollisionAgency와 IColliderObject를 구현하는 MonoBehaviour이다. Space와 각 Collider가 참조하는 Agency는 같은 Unity 컴포넌트이다. 공통 등록·수명 관리는 내부 C# 객체에 위임한다.

## 2. 월드 만들기

### 2-1. 매니저에 부착

매니저의 Add Component 메뉴에서 UniEngine → Collision Agency 3D Unity를 선택한다. 2D에서는 Collision Agency 2D Unity를 선택한다. 같은 차원의 PhysicsScene 하나에는 Agency 하나만 둔다.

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

Agency는 매니저와 같은 Scene의 물리 월드를 Borrowed로 사용한다. 인스펙터에서는 다음 항목을 설정한다.

| 인스펙터 항목 | 기본값 | 적용 시점 |
| --- | --- | --- |
| Simulation Mode | External | Awake와 첫 연결 중 먼저 일어난 시점에 고정한다. 기본 PhysicsScene에서는 External만 지원한다. |
| Bounds Mode | None | Space가 처음 연결할 때 읽는다. None은 요청 없음이며 Logical·Physical은 해당 범위를 요청한다. |
| Min·Max | 각 축 −1·1 | 월드 좌표로 입력한다. 2D는 Vector2, 3D는 Vector3이다. Physical은 모든 축의 길이가 양수여야 한다. |

### 2-2. 독립 월드

기존 Scene과 분리된 물리 월드가 필요하면 매개변수 없는 `Create`를 호출한다.

```csharp
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using UnityEngine;

public class SpatialComposition : MonoBehaviour
{
    private CollisionAgency3DUnity _agency;
    private CollisionSpace3D _space;

    private void Awake()
    {
        _agency = CollisionAgency3DUnity.Create();
        _space = new CollisionSpace3D();
        _space.Connect(_agency);
    }

    private void FixedUpdate() => _space.Update(Time.fixedDeltaTime);

    private void OnDestroy()
    {
        _space?.Dispose();
        if (_agency) _agency.Dispose();
    }
}
```

Create가 전용 Scene과 로컬 PhysicsScene, GameObject를 만들고, Agency를 해제할 때 함께 정리한다.

### 2-3. 기존 물리 월드

`Create`에 PhysicsScene이나 Scene을 전달하면 해당 물리 월드를 사용한다. 만든 Agency는 앞의 예제와 같이 Space에 연결한다.

```csharp
var defaultAgency = CollisionAgency3DUnity.Create(UnityEngine.Physics.defaultPhysicsScene);
var localAgency = CollisionAgency3DUnity.Create(existingLocalScene,
    SpatialOwnership.Borrowed, SpatialSimulationMode.Manual);
```

기본 PhysicsScene은 Borrowed·External로만 사용한다. 기존 로컬 Scene은 소유권과 진행 방식을 지정할 수 있으며, 생략하면 Owned·External이다. Owned이면 Agency를 해제할 때 Scene도 언로드하므로, Scene을 유지하려면 Borrowed를 지정한다.

여러 일반 Scene이 하나의 PhysicsScene을 공유하면 같은 Agency에 연결한다.

### 2-4. 월드 범위

인스펙터의 Bounds Mode와 Min·Max는 Agency의 범위 요청이다. 예를 들어 3D에서 Bounds Mode를 Physical로, Min을 (−100, 0, −100)으로, Max를 (100, 50, 100)으로 설정하면 연결할 때 벽 여섯 개가 만들어진다.

Space는 처음 연결할 때 그 시점의 값을 읽는다. 이후에는 인스펙터의 값을 편집하고 Apply Bounds 버튼을 눌러 요청을 바꾸었을 때만 다시 적용한다. 연결 전에 Apply Bounds를 누르면 그 값을 보관했다가 연결할 때 적용한다.

- 처음 연결할 때의 None은 요청 없음으로 다루어 코드로 지정한 범위를 유지한다. Apply Bounds로 적용한 None은 범위와 벽을 해제한다.
- 좌표나 크기가 잘못되면 오류를 표시하고, 유효한 설정을 적용할 때까지 기존 범위와 벽을 유지한다.
- 코드에서 변경한 범위를 인스펙터가 자동으로 덮어쓰지 않는다.

## 3. Collider 등록

기본 형상은 본체의 `space.CreateBoxCollider` 같은 공통 API로 만든다. 이때 Agency가 새 Unity 원본을 만들며, 그 Collider Object는 핸들이 소유한다. 기본 형상에 필요한 내부 고정 강체와 ColliderObject3DUnity 중계는 엔진 연결 코드가 구성한다. 이 기능은 공개 강체 운동 API가 아니다.

그 밖의 Collider는 다음 방법으로 등록한다.

| 등록할 Collider | 방법 |
| --- | --- |
| 기존 Unity Collider | `agency.CreateColliderObject`로 감싼 뒤 `space.BindCollider` |
| 새 Unity 고유 형상 | `agency.CreateUnityCollider<T>`로 만든 뒤 `space.BindCollider` |

이렇게 만든 Collider Object는 핸들을 해제해도 남으므로 만든 쪽이 해제한다.

### 3-1. 기존 Collider 연결

```csharp
var colliderObject = agency.CreateColliderObject(existingCollider, SpatialOwnership.Borrowed);
var handle = space.BindCollider(colliderObject, subject,
    new ColliderCallbacks<Vector3>(collisionEnter: info => OnContact(info.Subject)));
```

agency는 CollisionAgency3DUnity, existingCollider는 그 물리 월드에 있는 Unity Collider, OnContact는 소비자 메서드이고 Vector3는 System.Numerics의 타입이다. Collider Object는 원본 Collider를 감싼 엔진 쪽 객체이며, space가 같은 Agency에 연결된 뒤에 핸들로 등록할 수 있다.

- 원본을 복제·이동하거나 자동으로 탐색하지 않는다.
- 기존 원본의 기본 소유권은 Owned이므로 원본을 유지하려면 Borrowed를 지정한다.
- 같은 원본에 Collider Object를 중복 생성하거나 다른 PhysicsScene의 원본을 연결하면 거부한다.
- `layers`를 생략하면 원본 GameObject의 레이어를 핸들의 Layers로 쓴다. 지정하면 GameObject의 레이어가 바뀐다.
- `handle.ColliderObject`는 연결한 colliderObject와 같은 객체이다. Agency가 관리하는 전체 목록은 `agency.ColliderObjects`에서 확인한다.
- 질의와 이벤트에는 핸들에 연결한 대상만 나온다. Unity 자체의 물리 충돌에는 이 필터가 적용되지 않는다.
- 여러 Collider를 같은 Subject에 연결해도 10절의 Trigger 식별 제한은 그대로 적용된다.

### 3-2. Unity 고유 형상

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.PolygonCollider2D>();
var polygon = space.BindCollider(colliderObject, subject);
((UnityEngine.PolygonCollider2D)colliderObject.Source).SetPath(0, new[]
{
    new UnityEngine.Vector2(-1f, -1f),
    new UnityEngine.Vector2(1f, -1f),
    new UnityEngine.Vector2(0f, 1f),
});
space.Update(deltaTime);
```

agency는 CollisionAgency2DUnity이다. polygon은 ColliderHandle2D이며, 공통 핸들이 다루지 않는 원본 값은 Collider Object의 Source로 편집한다. 형상 편집과 물리 관측 시점은 Unity의 동기화 규칙을 따른다.

`agency.CreateUnityCollider<T>(pose)`는 Space 없이도 Collider Object를 만든다. BindCollider 대신 미리 만든 핸들에 연결할 수도 있다. 다음은 스냅용 Collider를 만드는 예이다.

```csharp
var colliderObject = agency.CreateUnityCollider<UnityEngine.BoxCollider>();
var snap = new SnapHandle<Vector3>(space, subject, p => new Vector3(p.X, 1f, p.Z));
snap.Connect(colliderObject);
```

agency는 CollisionAgency3DUnity이고 Vector3는 System.Numerics의 타입이다.

### 3-3. 원본과 핸들의 대응

| Unity 원본 | Collider Object의 Bindings | BindCollider가 만드는 핸들 |
| --- | --- | --- |
| BoxCollider2D·CircleCollider2D·CapsuleCollider2D | Box·Circle·CapsuleColliderBindings2D | BoxCollider2D·CircleCollider2D·CapsuleCollider2D |
| BoxCollider·SphereCollider·CapsuleCollider | Box·Sphere·CapsuleColliderBindings3D | BoxCollider3D·SphereCollider3D·CapsuleCollider3D |
| 그 밖의 지원 Collider(Polygon·Edge·Mesh·Terrain 등) | ColliderBindings2D·ColliderBindings3D | ColliderHandle2D·ColliderHandle3D |

Unity 전용 핸들 타입은 없다. CompositeCollider2D는 생성과 최초 주입 모두 지원하지 않는다. 형상·강체 구성 제약은 Unity 규칙을 따른다.

### 3-4. 자세 맞추기

독립 월드의 물체는 화면 객체와 분리되어 있으므로 조립부가 자세를 전달한다.

```csharp
private void FixedUpdate()
{
    var position = transform.position;
    var rotation = transform.rotation;
    _sensor.Pose = new Transform3D(
        new System.Numerics.Vector3(position.x, position.y, position.z),
        new System.Numerics.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
    _space.Update(UnityEngine.Time.fixedDeltaTime);
}
```

_sensor는 _space에 등록한 핸들이다.

## 4. 화면 위치의 변환

공간의 질의는 월드 좌표만 받으므로, 화면 위치는 `UnityScreenProjection`으로 바꾸어 전달한다.

| 공간 | 함수 | 결과 | 질의 |
| --- | --- | --- | --- |
| 2D | `Point(camera, position)` | 카메라 광선이 Z = 0 평면과 만나는 점 | OverlapPoint, `Pointer<P>` |
| 3D | `Ray(camera, position)` | near에서 far까지의 카메라 광선. 시작점·방향·최대 거리 | Raycast·RaycastAll, `Ray<P>` |

카메라의 pixelRect 밖이면 결과가 없다. 카메라가 소멸했으면 ObjectDisposedException을 던진다.

Unity의 카메라는 2D 장면에서도 3차원에 있으므로 2D의 결과는 Z = 0 평면의 점이다. Z = 0 평면이 카메라의 깊이 범위 밖에 있거나 카메라 광선과 만나지 않으면 결과가 없다.

Unity 2D에서 GameObject의 Z 위치는 질의 결과에 영향을 주지 않으며 핸들의 Z에 자동으로 반영되지도 않는다. 그리는 위치로 겹친 대상의 앞뒤를 정하려면 앱이 GameObject의 Z 위치를 핸들의 Z에 기록한다.

Z가 0이 아닌 객체를 원근 카메라나 기울어진 카메라로 보면 화면에 그려진 위치와 2D 공간의 위치가 달라진다. 이런 화면에서 보이는 위치대로 선택해야 하면 3D 공간을 사용한다.

## 5. 물리 월드의 범위

Unity Agency 하나는 해당 차원의 PhysicsScene 하나를 다룬다. 일반 Scene 여러 개가 기본 PhysicsScene을 공유하면 그 Scene들의 Collider를 같은 Agency에 연결할 수 있다. 같은 PhysicsScene에 두 Agency를 동시에 연결하지 않는다. 2D와 3D는 별도 월드이다.

직접 부착한 컴포넌트는 Awake 또는 다른 조립부의 첫 접근에 소속 Scene의 물리 월드를 연결한다. 초기화 이후 진행 방식은 고정된다. 공간을 생성하고 Update를 호출하는 책임은 애플리케이션에 있다.

Create에 전달하는 Scene은 그 Scene의 PhysicsScene을 찾기 위한 진입점이며, 관리 범위를 그 Scene으로 제한하지 않는다. 팩토리의 기본 물리 월드용 GameObject는 일반 Scene 전환에도 유지한다.

Collider 소속은 GameObject의 Scene이 가진 PhysicsScene으로 확인한다. 같은 물리 월드 안의 Scene 이동은 소속 변경이 아니며, 다른 PhysicsScene으로 이동한 원본의 Collider Object는 무효화하고 핸들의 연결을 끊는다.

새 물리 객체의 배치 Scene은 로컬 물리 월드의 소유 Scene을 사용한다. 기본 PhysicsScene에서는 같은 물리 월드를 사용하는 활성 Scene을 우선하고, 없으면 그 물리 월드의 로드된 Scene을 사용한다.

Unity의 [로컬 물리 월드 수명](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/SceneManagement.LocalPhysicsMode.html)은 소유 Scene에 종속된다. 로컬 PhysicsScene을 소유한 Scene이 내려가면 Agency가 해제되고 연결된 Space는 연결이 끊긴다. 기본 물리 월드를 공유하는 Scene 하나가 내려가면 그 Scene에서 사라진 원본만 정리하며, 다른 Scene의 연결은 끝나지 않는다.

## 6. 소유권과 해제

| 원본 | 생략 시 소유권 | Owned | Borrowed |
| --- | --- | --- | --- |
| 기본 PhysicsScene | Borrowed | 지정하면 거부 | 연결과 소속 핸들만 정리하며 Scene들을 언로드하지 않음 |
| 팩토리에 주입한 기존 로컬 PhysicsScene | Owned | 소유 Scene 언로드 | 소유 Scene 유지 |
| 매니저에 직접 부착한 Agency의 물리 월드 | Borrowed | 선택 불가 | 소유 Scene 유지 |
| 기존 Collider | Owned | 해당 Collider 컴포넌트 제거 | 원본 유지 |
| 시스템이 만든 전용 Collider 객체 | Owned | 전용 GameObject와 내부 구성 제거 | 생성 경로에서 선택하지 않음 |

기본 PhysicsScene은 Unity가 관리하므로 소유권 인수를 허용하지 않는다. Owned인 로컬 Scene이 언로드되면 그 Scene의 모든 원본도 Unity 수명 규칙에 따라 소멸한다. 시스템이 생성하지 않은 GameObject·Rigidbody나 Mesh·TerrainData 자산을 Collider 해제만으로 제거하지 않는다.

Agency의 수명은 컴포넌트의 상태에 따라 다음과 같이 달라진다.

- Agency 컴포넌트를 비활성화해도 연결은 유지된다.
- Agency 컴포넌트를 파괴하거나 그 Scene을 언로드하면 Agency와 그 Collider Object가 해제되고, Space와 핸들은 해제되지 않고 연결이 끊긴다.
- 매니저에 부착한 Agency를 코드에서 Dispose하면 매니저와 컴포넌트의 설정은 유지하고 Disposed 상태를 표시한다. 폐기한 컴포넌트는 재사용하지 않으므로 새 연결에는 새 컴포넌트를 사용한다.
- 팩토리가 생성한 전용 GameObject는 Agency가 정리한다.

Agency를 해제하면 시스템이 바꾼 레이어 override와 계측 설정을 복구한다. GameObject의 레이어는 되돌리지 않는다.

원본 Collider만 외부에서 파괴하면 다음 접근이나 Update에서 발견한다. 중계 컴포넌트나 GameObject의 파괴, Scene 언로드도 원본 소멸로 이어진다.

논리적 해제는 즉시 적용하지만 Unity의 Destroy·씬 언로드는 지연될 수 있다. Unity가 언로드 등을 거부하면 기존 예외 정책으로 드러낸다.

## 7. 진행 방식

| 구성 | 기본 진행 방식 |
| --- | --- |
| 새 독립 Agency | Manual |
| 기존 PhysicsScene·Scene 주입 | External |
| 매니저에 직접 부착 | External |

`SpatialSimulationMode.Manual`의 Update는 해당 PhysicsScene을 한 번 진행한다. `External`에서 물리를 진행하는 쪽은 Unity 자동 시뮬레이션 또는 애플리케이션의 별도 시뮬레이션 루프일 수 있다. 로컬 PhysicsScene은 Unity가 자동으로 진행하지 않으므로 External을 선택한 호출자가 진행을 책임진다.

기본 PhysicsScene의 Manual 모드는 지원하지 않는다. 기본 물리 월드 진행은 Unity 또는 기존 애플리케이션 루프에 맡기며, Agency가 전역 simulationMode·중력·autoSyncTransforms를 변경하지 않는다. 질의도 Transform 동기화를 추가하지 않는다.

기존 원본을 연결하는 것만으로 Rigidbody의 중력·속도·제약·수면 설정을 덮어쓰지 않는다. 새로 만든 기본 형상에 필요한 내부 고정 강체만 시스템이 구성한다. 기존 형상에서 native 알림을 발생시킬 Rigidbody 구성은 원본 구성자의 책임이다.

## 8. Layers와 Masks

Layers와 Masks는 Unity의 레이어 설정으로 바꾸어 Collider마다 따로 적용한다. 두 Collider를 충돌시킬지는 Unity가 이 설정으로 판정하며, Unity 연결은 다른 Collider와의 쌍을 확인하지 않는다.

| 공통 값 | Unity 설정 |
| --- | --- |
| Layers | GameObject의 레이어. n번 비트는 n번 레이어이다. |
| Masks | Masks에 없는 레이어를 원본의 excludeLayers에 더한다. |
| 0인 Masks | 모든 레이어를 excludeLayers에 넣고 layerOverridePriority를 가장 높여 무엇과도 충돌하지 않게 한다. |
| 물리 경계 | includeLayers에 모든 레이어를 넣고 layerOverridePriority를 가장 높여 Masks가 0이 아닌 모든 Collider와 충돌하게 한다. |

어느 한쪽이라도 상대의 레이어를 제외하면 Unity는 두 Collider를 [충돌시키지 않으므로](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Collider-layerOverridePriority.html) 양방향 조건이 그대로 성립한다. 실제 접촉과 Trigger에 모두 적용된다.

GameObject의 레이어가 곧 핸들의 Layers이다. Layers를 생략하고 기존 원본을 연결하면 그 레이어를 그대로 읽는다. Layers를 지정하면 GameObject의 레이어를 바꾸며, 자세처럼 연결이 끝나도 되돌리지 않는다. 한 GameObject의 Collider들은 레이어를 공유하므로 Layers도 같다. 밖에서 GameObject의 레이어를 바꾸면 다음 Update부터 핸들의 Layers에 반영한다.

Masks는 레이어로 판정하므로 연결하지 않은 Unity 객체와의 충돌에도 적용된다. excludeLayers·includeLayers·layerOverridePriority는 연결이 끝나면 원래 값으로 되돌린다.

Unity 3D의 layerOverridePriority는 -64~64로 제한되며, 64로 지정한 Collider는 우선순위가 0인 상대보다도 앞서지 못한다. 따라서 3D에서는 63을 가장 높은 값으로 사용한다.

기존 Unity 레이어 행렬·Collider override·강체 제약·쌍별 차단은 추가 제약이며, Masks가 허용해도 강제로 해제하지 않는다. 물리 경계만 레이어 행렬보다 우선한다. IgnoreCollision으로 지정한 쌍별 차단은 바꾸거나 복원하지 않는다. 원본이 더 높은 우선순위의 includeLayers로 상대를 지정하면 Masks가 막은 쌍도 Unity에서는 충돌하지만, 공통 계층이 걸러 알림은 전달하지 않는다.

질의는 Unity에서 모든 레이어의 후보를 얻은 뒤 연결된 핸들의 Layers로 거른다. 질의 자체는 핸들의 Masks에 종속되지 않는다.

## 9. 점의 질의

점을 포함한 Collider는 Unity의 판정으로 찾는다.

| 공간 | 판정 |
| --- | --- |
| 2D | 연결된 PhysicsScene2D의 OverlapPoint |
| 3D | 연결된 PhysicsScene에서 반지름이 0인 OverlapSphere. Unity에는 3D 점 질의가 없다. |

## 10. 알림과 제한

3D 접촉은 Physics.ContactEvent의 Enter·Stay·Exit, 2D 접촉과 양쪽 Trigger는 연결 MonoBehaviour의 콜백으로 받는다. 3D의 providesContacts는 연결 중 활성화하고 해제 시 원래 값으로 복구한다.

- Trigger GameObject에 같은 차원 Collider가 여러 개이거나, Trigger가 강체와 같은 객체에 있으면서 그 강체의 다른 자식 Collider도 있는 모호한 구성은 거부한다.
- Subject 집계는 위 Trigger 식별 제한을 해제하지 않는다. 여러 Collider를 같은 Subject에 연결해도 원본 배치 제한을 지켜야 한다.
- 복잡한 정적 형상·convex·강체 조합과 native 접촉·Trigger 발생 조건은 Unity를 따른다.
- Edit Mode에서는 컴포넌트를 부착하고 초기 설정을 편집할 수 있다. 월드 연결과 팩토리 호출은 Play Mode 또는 실행 중인 Player의 메인 스레드에서 수행한다.
