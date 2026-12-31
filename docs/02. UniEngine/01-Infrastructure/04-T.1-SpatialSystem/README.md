# Spatial System

Spatial System은 이미 검증된 외부 엔진을 UniEngine에 맞게 감싸, 공간 시스템의 기능을 일관된 방법으로 제공하는 Infrastructure의 공통 래퍼이다. 현재 구현 범위는 Collision System의 CollisionSpace 2D·3D와 Unity·Rapier·Simplex 연결, Physical System의 PhysicalSpace2D와 Rapier 연결이다.

시스템의 정의·목적·제공 기능과 전체 흐름은 [Overview](01.%20Overview.md)에, 설정 변경·알림·수명의 공통 동작 규칙은 [Rules](02.%20Rules.md)에 정리한다. 지연 설정·관계 전환·오류 후 객체 제외는 소스에 반영하였다.

## 목차

- 소개
- 구성과 책임
- 대표 흐름
- 구현 범위
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 외부 엔진의 독립된 월드·충돌 형상·공간 질의·접촉 및 Trigger 알림을 2D·3D 공통 API로 제공한다. |
| 목적 | 이미 검증된 외부 엔진을 UniEngine에 맞는 일관된 방법으로 사용하여, 소비자가 사용 중인 엔진을 몰라도 되게 한다. |
| 구현 | 공통 핸들에 C# 대리자를 주입하고 엔진별 래퍼가 객체 생성·값 변환·알림 연결을 맡는다. |

실제 공간 탐색과 충돌 판정은 외부 엔진이 수행한다. Spatial System은 독립적인 충돌 계산기나 별도의 형상 간 충돌 판정을 구현하지 않는다. Unity Agency는 PhysicsScene 단위이며 새 독립 월드 생성과 기존 물리 월드·Collider의 최초 주입을 지원한다. Rapier Agency는 자체 Rapier 월드 하나를 소유하며 Unity 없이 .NET에서 실제 엔진의 충돌 판정과 질의를 제공한다. Simplex Agency는 점·선분·삼각형을 다루는 [Simplex](../02-T.1-Simplex/README.md) 월드 하나를 소유한다.

## 구성과 책임

| 구성 | 현재 책임 |
| --- | --- |
| `CollisionSpace<P>` | Agency 연결, 월드 범위와 물리 경계, 공통 Handle 관리, Update, 관계 갱신, Ray·점 질의 |
| `QueryManager<P>` | 해당 공간의 공유 질의를 이름별로 소유, 이름으로 찾기, 명시적 일괄 갱신 |
| `SpatialQuery<P>` | 공유 질의의 공통 타입. 사용 여부, 필터, 거리순 결과 |
| `Ray<P>`·`Pointer<P>` | 월드 좌표로 지정한 광선의 질의와 점의 질의 |
| UnityScreenProjection | Unity 카메라의 화면 위치를 질의에 쓸 월드 광선이나 점으로 변환 |
| `SpatialBounds<P>` | 월드 범위의 최솟값·최댓값·중심·크기, 점의 포함 판정과 위치 제한 |
| CollisionSpace2D·CollisionSpace3D | 차원별 형상 생성·자세·Overlap. 2D는 타일 지형, 복합 형상, OverlapCollider와 Refresh 추가 |
| TileCollider2D | 같은 크기의 칸으로 이루어진 고정 지형을 Collider 하나로 제공 |
| CompositeCollider2D·CompositePart2D | 박스·원·캡슐·볼록 다각형 여러 개를 Collider 하나로 제공 |
| `ICollisionAgency<P>`·`CollisionAgency<P>` | 외부 물리 월드와 Collider Object 관리, 진행 방식·원본 소유권, 월드 범위 요청 |
| CollisionAgency2DUnity·CollisionAgency3DUnity | 매니저에 부착하거나 Create로 생성하는 MonoBehaviour, 인스펙터에서 진행 방식과 경계 요청 설정 |
| `ColliderHandle<P>` | 고정 Subject, Collider Object 연결, 태그, 설정·관계 스냅샷·생성 시 콜백·해제 |
| ColliderHandle2D·ColliderHandle3D | 차원별 Pose 접근, 2D에서 겹친 대상의 앞뒤를 정하는 Z와 이동 검사 CastMove·CastRotate |
| MoveResult2D | 이동 검사의 결과. 갈 수 있는 비율, 막은 Collider와 접점·법선 |
| `ISnapHandle<P>`·`SnapHandle<P>` | Collider 상속과 월드 기준점의 스냅 위치 계산 |
| `IColliderObject<P>` | 원본 Collider 하나의 수명과 연결한 Handle, 형상별 Bindings |
| `ICollisionSpace<P>` | 월드 범위·유효성의 읽기 계약. Agency가 연결한 Space를 보는 타입 |
| `IColliderHandle<P>`·`CollisionView<P>` | Subject·Tags·Layers·Masks·Collisions·유효성의 비소유 읽기 계약 |
| Unity 연결 | Collider Object와 원본 Collider 대응, PhysicsScene 연결, 자동 중계와 새 객체의 내부 고정 강체 |
| PhysicalSpace2D·RigidbodyHandle2D | 중력과 강체, 물리 시간의 진행. 3D는 없음 |
| IPhysicalAgency2D·IRigidbodyObject2D | 물리를 진행하는 엔진 연결의 계약 |
| Rapier 연결 | 자체 Rapier 월드의 몸체 없는 Collider, 충돌 이벤트·접촉점 변환과 질의, 2D 이동 검사. 물리는 PhysicalAgency2DRapier만 진행 |
| Simplex 연결 | 점·선분·삼각형 Collider의 생성과 질의, 통과하는 삼각형의 접촉. 3D만 지원하고 공통 형상은 만들지 않음 |

공통 네임스페이스는 BlackThunder.UniEngine.SpatialSystem, Unity 연결은 그 아래 Unity, Rapier 연결은 그 아래 Rapier, Simplex 연결은 그 아래 Simplex이다. 공통 계약에는 엔진 타입을 노출하지 않는다. 도메인 객체는 공통 핸들을 보유하여 사용하며 핸들 상속이나 인터페이스 구현을 요구받지 않는다.

P는 기본 구현에서 System.Numerics.Vector2 또는 Vector3이다. 공통 관계·질의 계약은 위치 타입만 받으며 회전 타입 인자를 두지 않는다. 차원별 생성·Pose에는 기존 Transform2D·Transform3D를 사용한다. 자세는 월드 좌표, 형상 매개변수는 로컬 기준이다. 공개 각도는 도, 시간은 초이다. 자세의 기준은 [Objects](../02-O.1-Objects/README.md), 단위와 실패 처리 기준은 [수학](../../../01.%20Concepts/05.%20규칙.md#2-수학)을 따른다. Core·Services에는 의존하지 않는다.

## 대표 흐름

1. 애플리케이션 조립부가 CollisionAgency3DUnity·CollisionAgency3DRapier 같은 엔진별 Agency와 공통 CollisionSpace3D를 따로 만들고 `space.Connect(agency)`로 한 번 연결한다.
2. 소비자에게 공통 CollisionSpace3D를 전달한다. 엔진별 공간 타입은 없으며 Agency가 엔진을 대표한다.
3. 소비자가 CreateBoxCollider 등의 공통 API로 형상을 만들고 Subject·불변 콜백 묶음·Layers/Masks를 전달하고 자세·Trigger를 설정한다.
4. 호출자가 Update(deltaTime)으로 설정·알림을 갱신하며 Manual에서만 물리 시간을 진행한다. native 계산 후 접촉·Trigger 알림을 전달한다.
5. 질의로 같은 월드의 Collider 핸들과 공통 값을 얻는다. 질의가 시간을 진행하지는 않는다.
6. 각 객체는 만든 쪽이 Dispose한다. Space 해제는 소속 Handle 정리 후 Disposed를 통지하며 Agency는 해제하지 않는다. 연결 상대가 먼저 사라지면 남은 쪽은 Disconnected를 받는다.

Unity의 알림 발생 조건을 충족하는 내부 고정 강체는 연결 코드가 관리한다. Unity 연결은 강체를 공개하지 않으며, 공개 강체는 Rapier에 연결한 PhysicalSpace2D에서 사용한다. 물리 객체와 게임 화면 객체의 자세를 연결하는 작업은 애플리케이션이 맡는다.

## 구현 범위

공통 계층 [01-Common](../../../../src/01-Infrastructure/04-T.1-SpatialSystem/01-Common)과 Rapier 연결 [02.1-RapierWrappers](../../../../src/01-Infrastructure/04-T.1-SpatialSystem/02.1-RapierWrappers), Simplex 연결 [02.2-SimplexWrappers](../../../../src/01-Infrastructure/04-T.1-SpatialSystem/02.2-SimplexWrappers)는 본체에 둔다. Unity 연결은 Unity 어댑터 패키지의 Runtime/SpatialSystem에, Agency 인스펙터는 같은 패키지의 Editor에 둔다. 각 폴더 안에서 차원별 소스를 2D·3D로 나누고 공유 파일은 바로 아래에 둔다. Simplex 연결은 3D만 있으므로 나누지 않는다.

~~~text
src/01-Infrastructure/04-T.1-SpatialSystem/
├─ 01-Common/
│  ├─ 2D/
│  ├─ 3D/
│  ├─ SpatialEngineException.cs
│  ├─ SpatialHandle.cs
│  └─ SpatialValues.cs
├─ 02.1-RapierWrappers/
│  ├─ 2D/
│  ├─ 3D/
│  └─ RapierInterop.cs
└─ 02.2-SimplexWrappers/

unity/Runtime/SpatialSystem/
├─ 2D/
├─ 3D/
└─ UnityBindingUtility.cs
~~~

기존 게임 씬의 객체를 자동 복제·이동·탐색하지 않는다. 공통 비트 필터 정책과 명시적인 Update는 월드마다 독립적이다. 엔진 고유 전역 설정과 제약은 [Engine Binding](04.%20Engine%20Binding.md)을 따르며, Unity 연결의 기준은 Unity 어댑터 패키지의 문서에 있다. Rapier 네이티브 라이브러리의 출처와 빌드 구성은 [Rapier 패키지](../../../../packages/rapier/README.md)에 기록한다.

2D의 강체·중력·힘·속도는 [Physical System](03.2.%20Physical%20System.md)에서 다룬다. 3D 물리와 Unity의 공개 강체는 현재 소스에 두지 않는다.

아직 확인하지 못한 동작은 [이슈 기록](ISSUES.md)에 정리한다. 설계 기준의 문서화는 해당 동작의 구현이나 실행 검증 완료를 의미하지 않는다.

## 상세 문서

| 문서 | 설명 대상 |
| --- | --- |
| [Overview](01.%20Overview.md) | 시스템의 정체성·제공 기능·구조·대표 흐름 |
| [Rules](02.%20Rules.md) | 월드 조작의 경계·설정 적용·알림·수명·오류 처리의 규칙 |
| [Collision System](03.1.%20Collision%20System.md) | 공통 형상 생성·질의·알림·수명의 구조 |
| [Physical System](03.2.%20Physical%20System.md) | 2D 강체·중력·힘과 물리 시간의 진행 |
| [Engine Binding](04.%20Engine%20Binding.md) | 엔진 연결의 공통 기준과 Rapier·Simplex 연결 |
| [Usage](Usage.md) | 월드 설정, 핸들 등록·삭제, 질의의 사용 예시 |
| [ISSUES](ISSUES.md) | 미해결 항목과 범위 변경 상태 |
| [TODO](TODO.md) | 지금은 지원하지 않고 필요해지면 만들 기능 |
