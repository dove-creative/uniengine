# Geometry

Geometry는 Navigation 연결을 공간 구간으로 확장하고, Location을 실제 위치와 방향으로 해석한다.

## 목차

- 공통 계약과 Planar
- Hinge
- 3차원 구간
- Shaper와 항목
- OffsetShaper
- JoinShaper
- 영역
- Location
- 형상과 조회 실패
- 위치 기반 탐색

## 공통 계약과 Planar

공통 IReadOnlyNode·INode와 IReadOnlySegment는 Navigation 계약을 확장하며 서로의 참조 형식을 좁힌다. 그 위에 위치 타입 TPosition와 회전 타입 TRotation을 지정하는 계약을 둔다. 위치만 필요한 소비자는 회전 타입에 의존하지 않는다.

| 계약 | 책임과 관계 |
| --- | --- |
| `IPositioned<TPosition>` | TPosition 형식의 Position 조회 |
| `IReadOnlyNode<TPosition>` | 위치와 연결된 읽기 전용 구간 조회 |
| `INode<TPosition>` | 읽기 전용 노드 계약과 Navigation의 연결 편집 계약 결합 |
| `IReadOnlySegment<TPosition>` | 같은 TPosition를 사용하는 끝점·노드 조회와 TryGetPosition·TryGetLocation |
| `IReadOnlySegment<TPosition, TRotation>` | 구간을 이루는 점열 Hinges와 TryGetTransform 추가 |
| `IShaper<TPosition>` | 양끝점과 구간별 수치 설정·제어점으로 위치열 생성, 끝 노드를 옮기는지 여부 |
| `ISegmentSpace<TPosition, TRotation>` | 좌표 형식의 거리·회전·보간 계산 |

구간의 공간 계약은 읽기 전용뿐이다. 구간의 모양을 받아 쓰는 쪽은 그것이 직선인지, 곡선인지, Clip이나 Route인지 가리지 않고 `IReadOnlySegment<TPosition, TRotation>`로 받는다. 연결을 편집할 때는 Navigation의 INavSegment를, 모양을 편집할 때는 `Segment<TPosition, TRotation>`를 쓴다.

제네릭 TryGetTransform은 TPosition 위치와 TRotation 회전을 별도의 out 인자로 반환한다. 위치와 회전 형식에는 특정 벡터·행렬 라이브러리 제약을 두지 않으며, 인터페이스를 직접 구현할 수도 있다. 제네릭 없는 계약으로 참조해도 원래 노드·구간 객체와 연결을 유지한다.

`Node<TPosition>`는 위치 저장·변경 알림과 연결 관리를 제공한다. 동일한 위치를 다시 설정하면 알리지 않으며, 좌표 형식별 유효성 검사는 ValidatePosition을 재정의하여 추가한다.

그래프에 놓는 구간은 `Segment<TPosition, TRotation>` 하나이다. 그대로 두면 양끝 노드를 잇는 직선이고, [Shaper의 항목](#shaper와-항목)을 받으면 그 Shaper가 정한 모양이 된다. 그래서 직선과 곡선은 서로 다른 타입이 아니며, 같은 구간이 연결을 유지한 채 직선에서 곡선으로, 다시 직선으로 바뀔 수 있다. 다른 구간을 참조하는 [Clip과 Route](RouteSystem.md)는 읽기 전용 계약만 구현한다. 거리·회전·보간은 공간별 ISegmentSpace가 계산한다. 서로 다른 위치 타입의 연결과 순환 의존은 변경 전에 거부한다.

Planar.IPositioned는 `IPositioned<Vector2>`를, Planar의 노드·구간 인터페이스는 대응하는 Vector2·float 제네릭 계약을 확장한다. Planar.Node는 위치를 편집할 수 있고, Planar.Segment는 공통 구현에 평면의 좌표 형식을 지정한 것이다. Planar에는 Transform2D를 반환하는 TryGetTransform도 유지하며, 제네릭 조회는 같은 결과를 위치와 회전으로 나누어 반환한다. 회전은 도 단위이며 +X 방향이 0도이고 +Y 방향이 90도이다.

Planar 객체는 기존과 같이 Planar 노드·구간끼리 연결한다. 공통 제네릭 계약으로 조회할 수 있다는 사실이 서로 다른 공간 구현 사이의 연결 호환성을 보장하지는 않는다.

Planar.Segment와 Planar.Clip·Planar.Route를 함께 받는 소비자는 Planar.IReadOnlySegment를 사용한다.

## Hinge

구간은 Hinge의 점열이다. 이웃한 두 Hinge 사이는 항상 곧으므로 점열이 곧 구간의 모양 전체이다. 위치·회전·길이·역조회는 모두 이 점열에서 계산하고, 꺾이는 자리도 여기에서 바로 읽는다.

`Hinge<TPosition, TRotation>`는 구간의 끝이거나 구간이 꺾일 수 있는 자리이다. Position·Rotation·Distance를 가진 불변 값이다. Distance는 From부터 각 직선 조각의 실제 길이를 누적한 값이며, 첫 값은 0이고 마지막 값은 Length이다. Rotation은 다음 Hinge로 향하는 방향이며 마지막 Hinge는 직전 Hinge의 Rotation을 사용한다.

| 구간 | Hinges |
| --- | --- |
| Shaper의 항목이 없는 Segment | 양 끝 두 개 |
| Shaper의 항목이 있는 Segment | Shaper가 만든 점열 |
| Clip | 원본의 점열 중 두 Pin 사이에 있는 것과 양 끝 |
| Route | 각 View의 점열을 진행 방향대로 이은 것. 이음 자리에는 하나만 있다. |

Hinges는 읽기 전용 목록이며, 형상이 없으면 비어 있다. Segment는 항목을 바꾸어도 같은 목록의 내용을 갱신한다. Clip과 Route는 형상이 바뀐 뒤 처음 읽을 때 목록을 새로 만들고, 다시 바뀔 때까지 그 목록을 돌려준다. 어느 구간이든 Shape 알림을 받으면 Hinges를 다시 읽는다.

매끄러운 곡선은 IShaper가 점열로 바꾸어 구간이 된다. 식으로 정확히 계산하는 곡선은 GeoSystem의 구간이 아니라 수학 라이브러리의 대상이다. 그런 곡선을 쓰려면 점열로 바꾸는 Shaper로 연결한다.

조회는 누적 거리에서 해당 조각을 찾아 선형 보간한다. 정확한 내부 Hinge에서 정방향은 다음 조각의 Rotation을, 역방향은 이전 조각의 Rotation을 뒤집어 반환한다. 양끝에서는 유일한 인접 조각을 사용한다. 이 규칙은 곡선의 해석적 접선이 아니라 점열의 진행 방향을 뜻한다.

### 공간 계산

점열을 만들고 거기에서 답을 구하는 방법은 모든 좌표 형식이 같으므로 `Segment<TPosition, TRotation>`가 한 번만 구현한다. 좌표 형식마다 다른 계산은 `ISegmentSpace<TPosition, TRotation>`가 맡는다.

| 서비스 | 계산 |
| --- | --- |
| IsFinite | 위치가 유효한지 |
| GetDistanceSquared | 두 위치 사이 거리의 제곱 |
| GetRotation | 한 위치에서 다른 위치로 곧게 가는 방향의 회전 |
| Reverse | 같은 길을 되돌아가는 회전 |
| Lerp | 두 위치 사이를 비율로 나눈 위치 |
| GetNearestRate | 두 위치를 지나는 직선에서 다른 위치와 가장 가까운 자리의 비율 |

Planar.SegmentSpace는 도 단위 각도를 쓰고 180도를 더해 뒤집는다. Solid.SegmentSpace는 Up으로 회전을 정한다. Planar.SegmentSpace와 Shaper는 [UniMath](../../../01-Infrastructure/01-MT.1-Math/UniMath.md)의 벡터 유한성 검사와 보간·방향 각도 계산을 공유하며, 거리와 보간의 중간 계산은 double을 사용한다.

위치열은 다음 규칙으로 Hinge 목록이 된다. 연속 중복 위치는 합친다. 서로 다른 위치가 둘보다 적거나, 비유한 위치가 있거나, float 누적 거리가 증가하는 값을 표현할 수 없으면 목록은 비고 길이는 0이다.

새로운 좌표계는 ISegmentSpace를 구현하여 `Segment<TPosition, TRotation>`의 생성자로 넘기는 것으로 더한다. 다른 규칙으로 모양이 정해지는 구간은 Segment를 상속하지 않고 Shaper를 구현하여 만든다.

## 3차원 구간

Solid.Node는 Vector3 위치를 가진 노드이고, Solid.Segment는 두 노드를 잇는 구간이다. 길이·위치·역조회와 실패 규칙은 평면과 같다. 두 타입은 공통 제네릭 구현을 상속하므로 `Route<Vector3, Quaternion>`과 `SegmentPin<Vector3, Quaternion>`에 바로 쓸 수 있다. 내장 Shaper는 모두 평면용이므로, 3차원의 곡선에는 `IShaper<Vector3>`를 직접 구현한다. 이런 구간은 아직 World에 담거나 저장할 수 없다.

직선의 방향만으로는 그 둘레로 얼마나 돌아가 있는지 정해지지 않는다. Up이 이를 정한다.

| 회전의 축 | 방향 |
| --- | --- |
| X | 조회하는 진행 방향 |
| Y | 직선에 수직이면서 Up에 가장 가까운 방향 |
| Z | X와 Y의 외적 |

Up의 기본값은 +Y이다. 직선이 Up과 나란하면 +Z를, 그것과도 나란하면 +Y를 대신 쓴다. 역방향으로 조회하면 Y를 중심으로 반 바퀴 돌아가므로 X는 반대쪽을 보고 Y는 그대로이다. Up을 바꾸면 Shape를 알린다. 영벡터와 비유한 값은 거부한다.

TryGetTransform은 위치와 회전을 따로 받거나 Transform3D 하나로 받는다.

## Shaper와 항목

Shaper는 여러 구간의 모양을 함께 정하는 마스터이고, 항목 `ShaperEntry<TPosition>`은 그 Shaper가 구간 하나에만 쓰는 입력이다. Shaper의 CreateEntry가 항목을 만들고, 구간의 ShaperEntry에 넣으면 그때부터 구간이 그 모양을 따른다.

```csharp
var offset = new OffsetShaper(baseline);                // the master: every line beside the baseline
var entry = offset.CreateEntry();                       // the inputs of a single line
entry.Values[OffsetShaper.FromSide] = 1.5f;             // likewise ToSide, From and To
var border = new Segment(from, to, entry);

border.ShaperEntry = null;                              // a straight line again
```

| 바꾸는 것 | 모양이 바뀌는 구간 |
| --- | --- |
| Shaper의 입력, 예를 들어 OffsetShaper의 기준 구간 | 그 Shaper의 항목을 가진 모든 구간 |
| 항목의 Values·Handles | 그 항목을 가진 구간 하나 |
| 여러 항목이 함께 쓰는 Handle의 위치 | 그 Handle이 든 항목을 가진 모든 구간 |

항목 하나는 많아야 한 구간의 것이다. 다른 구간이 가진 항목을 넣으면 InvalidOperationException이며 두 구간 모두 바뀌지 않는다. 구간에서 빼거나 구간을 폐기하면 항목은 입력을 그대로 가진 채 풀려나므로 다른 구간에 다시 쓸 수 있다. 항목은 자기를 만든 Shaper를 바꾸지 않는다. 다른 Shaper의 모양으로 바꾸려면 그 Shaper로 항목을 새로 만든다.

구간이 없는 항목도 편집할 수 있다. 입력을 먼저 갖춘 뒤 구간에 넣으면 형상 계산과 알림이 한 번으로 끝난다. 구간에 들어간 항목의 편집은 그 구간의 편집이므로, 구간이 잠겨 있으면 거부한다.

Values는 `IDictionary<string, float>`, Handles는 `IList<ControlHandle<TPosition>>`이다. 구간은 사전 항목 추가·설정·제거·전체 해제, Handle 추가·삽입·교체·제거와 Position 변경을 감지한다. 입력·끝점·항목 변경은 동기 재계산을 수행하며, Length와 Hinges를 완성한 뒤 Shape를 알린다. 같은 값·같은 객체 재설정과 실제 변경이 없는 제거·비우기는 알리지 않는다.

`ControlHandle<TPosition>`는 Position과 EventHub를 가진 객체이며 그래프의 Node가 아니다. Planar.ControlHandle은 유한한 Vector2 절대 위치를 보유한다. 끝점 노드가 움직여도 중간 Handle은 이동하지 않는다. 한 Handle을 여러 항목이나 같은 항목의 여러 위치에서 공유할 수 있으며, 각 항목은 한 번만 구독한다. 마지막 참조 제거, 항목을 구간에서 빼는 일, 구간 폐기는 구독을 해제할 뿐 Handle을 폐기하지 않는다. Handle 폐기는 해당 입력을 사용하는 형상을 무효로 만들며, 그 Handle을 제거·교체하면 회복한다.

IShaper의 TryShape는 양끝점 위치·읽기 전용 Values·Handle 위치열과 출력 컬렉션을 받는다. 성공 시 양끝점을 포함한 위치열을 출력에 추가하고, 만들 수 없으면 false를 반환한다. 기본 Shaper들은 실패 시 출력 컬렉션을 변경하지 않는다. 구간은 결과의 양끝점을 확인한 뒤 Hinge를 계산한다. Shaper는 Position만 만들며, Rotation과 Distance는 [Hinge](#hinge)의 공간 계산으로 구한다.

끝점 누락, 필요한 Handle 수 불일치·폐기, 비유한 결과 또는 모든 점이 같은 위치인 경우 Hinges를 비우고 Length를 0으로 만든다. 연속 중복 위치를 합쳐도 원본 Handles는 유지한다. 입력이 유효해지면 다시 생성한다. 사용자 Shaper의 예외는 호출자에게 전달하며 기존 형상은 비우고 무효 상태를 알린다.

IShaper의 TrySplit은 모양을 시작에서 잰 거리에서 둘로 나누고, 나뉜 자리와 두 조각이 쓸 Handle 위치를 돌려준다. 나눌 수 없는 Shaper는 false를 반환하며 이것이 기본 구현이다. 이차·삼차 베지어 곡선은 나눌 수 있고, 두 조각을 이으면 나누기 전의 곡선과 같다. 구간을 실제로 나누는 일은 [GDL](../GDL.md#4-2-split)의 SPLIT이 한다.

Shaper 구현은 `BlackThunder.GeoSystem.Geometry.Planar` 네임스페이스에 둔다. `Shapers/`는 소스 폴더 분류이며 별도 네임스페이스를 만들지 않는다.

| Planar Shaper 구현 | 입력과 형상 |
| --- | --- |
| QuadraticBezierShaper | 양끝점과 Handle 1개로 이차 베지어 생성 |
| CubicBezierShaper | 양끝점과 Handle 2개로 삼차 베지어 생성. Handle은 순서대로 쓴다. |
| OffsetShaper | 다른 구간을 따라가며 그 옆으로 떨어진 선 생성. [OffsetShaper](#offsetshaper)에서 다룬다. |
| JoinShaper | 한 구간의 끝에서 다른 구간의 끝으로 매끄럽게 이어지는 곡선 생성. [JoinShaper](#joinshaper)에서 다룬다. |

모든 Shaper는 `ShaperValues.TargetSegmentLength`를 공통 키로 사용한다. 값은 인접 Hinge 사이의 목표 길이이며 미지정 기본값은 1이다. 0 이하·NaN·무한대 설정은 변경 전에 ArgumentOutOfRangeException으로 거부한다. 키를 제거하면 기본값으로 돌아간다. Bezier는 제어 다각형 길이를 기준으로 반복 이분할하며, 위치열을 직선으로 연결한 근사를 제공한다.

꺾은선에는 Shaper가 없다. 꺾이는 자리마다 노드를 두고 직선 구간을 이어 [Route](RouteSystem.md)로 묶으면 구간 하나처럼 조회할 수 있고, OffsetShaper의 기준 구간으로도 쓸 수 있다. 사용자가 직접 그린 선처럼 꺾이는 자리에 노드를 두지 않을 때는 그 점들을 가진 Shaper를 구현한다.

매우 작은 목표 길이에 대한 무한 분할과 과도한 할당을 방지하기 위해 기본 Shaper의 생성 점 수는 65,536개, Bezier 분할 깊이는 32까지이다. 한도를 넘거나 float 누적 거리가 증가하는 값을 표현할 수 없으면 형상 생성이 실패한다. 목표 길이를 늘리거나 좌표 크기를 조절하면 회복할 수 있다. Circular는 후속 범위이다.

## OffsetShaper

OffsetShaper는 기준이 되는 구간 하나를 받아, 그 구간의 한 자리에서 더 뒤의 자리까지 옆으로 떨어져 따라가는 선을 만든다. 얼마나 떨어지는지는 항목의 Values로 정하므로, Shaper 하나를 여러 선이 함께 쓴다.

```csharp
using var offset = new OffsetShaper(baseline);          // one for each baseline, shared by its borders
var entry = offset.CreateEntry();
entry.Values[OffsetShaper.From] = 30f;                  // along the baseline
entry.Values[OffsetShaper.To] = 35f;
entry.Values[OffsetShaper.FromSide] = 1.5f;             // to the right
entry.Values[OffsetShaper.ToSide] = 4.5f;
entry.Values[OffsetShaper.Smooth] = 1f;                 // 0: straight, 1: smoothstep
using var border = new Segment(from, to, entry);
```

| 키 | 뜻 |
| --- | --- |
| From, To | 기준 구간을 따라 잰 시작과 끝의 거리 |
| FromSide, ToSide | 시작과 끝에서 오른쪽으로 떨어진 거리. 왼쪽은 음수이다. |
| Smooth | 옆으로 옮겨가는 방법. 0이면 일정하게 옮겨가고, 1이면 기준 구간과 같은 방향으로 떠나고 닿는다. 없으면 0이다. |

앞의 네 값 중 하나라도 없거나, From이 To보다 앞이 아니거나, 기준 구간의 밖으로 나가거나, Handle이 있으면 형상이 없다. 기준 구간의 끝을 길이의 십만 분의 일 이하로 벗어난 값은 끝으로 본다.

점은 기준 구간의 Hinge마다 하나씩 두고, 그 사이를 목표 길이 이하로 고르게 나눈다. 꺾이는 Hinge에서는 양쪽 조각의 옆선이 만나는 자리로 옮기므로 떨어진 거리가 지켜진다. 아주 날카로운 꺾임에서 이 자리가 한없이 멀어지지 않도록, 옆 거리의 네 배까지만 옮긴다. 안쪽에서는 만나는 자리를 지나 되돌아가지 않는다. 꺾이는 자리 가까이에서는 점이 그 자리를 향해 조금씩 기울어진다. 그래서 옆으로 옮겨 가는 선도 꺾이는 자리에서 튀지 않고 양쪽 조각에 걸쳐 고르게 옮겨 간다. 기울어지는 범위는 모서리가 조각을 따라 밀린 거리의 두 배까지이며, 그보다 먼 점은 기준 구간의 바로 옆에 있다.

선을 만들지 않고 자리 하나만 필요하면 TryGetPosition에 기준 구간을 따라 잰 거리와 옆 거리를 넘긴다. 그 자리를 지나는 선과 같은 규칙으로 구하므로 꺾이는 자리에서도 선 위에 놓인다. 기준 구간의 밖이거나 기준 구간에 형상이 없으면 false를 반환한다.

```csharp
if (offset.TryGetPosition(30f, 1.5f, out var position)) { }   // where the border above starts
```

### 끝 노드

`IShaper<TPosition>.MovesEnds`가 true인 Shaper는 선의 시작과 끝도 정한다. OffsetShaper가 그렇다. 구간은 형상을 완성한 다음 양끝 노드를 그 자리로 옮기고, 마지막에 Shape를 한 번 알린다.

노드 하나를 여러 선이 함께 쓰면 다음 규칙을 따른다.

- 같은 자리를 정한 선들은 함께 형상을 가진다. 거리와 옆 거리가 같으면 위치도 정확히 같다.
- 다른 것이 옮긴 노드는 되돌리지 않는다. 자기가 정한 자리와 안 맞게 된 선은 형상을 비운다.
- 노드가 그 자리로 돌아오거나 선 자신의 입력이 바뀌면 다시 형상을 만든다. 자신의 입력이 바뀌면 노드를 다시 옮긴다.

SegmentPin이나 NodePin처럼 스스로 자리를 정하는 노드는 옮길 수 없다. 그런 노드는 이미 그 자리에 있어야 형상이 생긴다.

### 갱신과 수명

기준 구간의 Shape는 OffsetShaper가 받고, OffsetShaper가 자기 EventHub로 다시 알린다. 항목은 자기 구간을 대신하여 IEventSubject인 Shaper를 구독하므로 기준 구간을 옮기면 선이 따라온다. 직접 만든 Shaper도 같은 방법으로 알릴 수 있다.

OffsetShaper는 만든 쪽이 폐기한다. 폐기하거나 기준 구간이 폐기되면, 그것을 쓰던 선은 폐기되지 않고 형상만 잃는다. 기준 구간이 자기를 따라가는 선이나 그 선의 노드에 기대는 순환은 변경 전에 거부한다.

## JoinShaper

JoinShaper는 두 구간의 끝을 받아, 한쪽에서 그대로 나가 다른 쪽으로 그대로 들어가는 곡선을 만든다. 두 구간에서 읽는 것은 방향뿐이고, 곡선이 시작하고 끝나는 자리는 구간의 양끝 노드가 정한다. 그래서 나란한 여러 선이 Shaper 하나를 함께 쓴다.

```csharp
using var join = new JoinShaper(west, ConnectionSide.To, north, ConnectionSide.From);
using var curve = new Segment(from, to, join.CreateEntry());    // leaves west at its end and goes into north
```

곡선은 두 방향이 만나는 자리에 따라 정해진다. 만나는 자리는 시작에서 앞으로 곧게 나아간 선과, 끝에서 뒤로 곧게 되짚은 선이 만나는 점이다. TryGetCorner로 읽을 수 있다.

| 두 방향 | 곡선 |
| --- | --- |
| 한 직선 위에 있음 | 직선 |
| 앞에서 만남 | 두 방향에 닿는 원호. 양 끝이 만나는 점에서 떨어진 거리가 다르면 그만큼 늘인다. |
| 서로 반대이거나 그보다 더 돌아감 | 반원에 가까운 곡선 |
| 한쪽 끝에서만 앞에 있거나, 나란히 어긋남 | S자로 옮겨 가는 곡선 |

앞에서 만나는 곡선은 나란한 선들이 같은 중심을 돈다. 그래서 얼마나 꺾이든 양 끝에서의 간격이 곡선 위에서도 그대로이다. 원호는 3차 베지어 하나로 그리며, 반지름의 오차는 90°에서 0.03%, 150°에서 0.6%, 반원에서 1.8%쯤이다. 유턴처럼 만나는 점이 한없이 멀어져도 곡선은 양 끝 가까이에 머물고, 구간을 돌리는 동안 모양이 튀지 않는다.

두 구간 중 하나에 형상이 없거나 양 끝이 같은 자리이면 형상이 없다. Handle은 받지 않는다. JoinShaper는 OffsetShaper와 달리 끝 노드를 옮기지 않는다. 두 구간이 바뀌면 곡선을 다시 만들고, 두 구간 중 하나가 폐기되면 함께 폐기된다. 나머지 수명 규칙은 OffsetShaper와 같다.

## 영역

Area는 구간들이 두른 평면의 땅이다. 여러 Area를 서로 겹치게 놓고, 겹친 채로 하나처럼 볼 수 있다. 네임스페이스는 `BlackThunder.GeoSystem.Geometry.Planar`이다.

```csharp
// Two pieces of ground, each inside of four segments that go on into each other.
var road = new Area(CreateBox(0f, 0f, 10f, 4f));
var square = new Area(CreateBox(8f, -2f, 14f, 6f));

road.Contains(new Vector2(9f, 1f));                     // true
foreach (var edge in road.FindFreeEdges(new[] { square }))
    Console.WriteLine(edge);                            // what is left of its outline: a segment, from and to
var ground = Area.Unite(road, square);                  // triangles, with nothing twice

static Segment[] CreateBox(float left, float bottom, float right, float top)
{
    var corners = new Vector2[] { new(left, bottom), new(right, bottom), new(right, top), new(left, top) };
    return corners.Select((corner, i) =>
        new Segment(new Node(corner), new Node(corners[(i + 1) % 4]))).ToArray();
}
```

둘레의 구간은 차례로 적는다. 도는 방향은 어느 쪽이든 되고, 구간마다 앞뒤가 달라도 된다. 끊긴 곳이 있거나 처음으로 돌아오지 않으면 예외이다. Area는 만들 때의 형상을 읽어 두며, 구간을 소유하거나 따라가지 않는다. 구간이 바뀌면 새로 만든다.

| 조회 | 결과 |
| --- | --- |
| Contains | 둘레가 그 위치를 두르는지. 둘레가 스스로를 가로지르면 뒤집힌 쪽은 안으로 치지 않는다. |
| FindFreeEdges | 다른 영역들과 하나로 볼 때 여전히 가장자리인 부분. 어느 구간의 어느 거리부터 어느 거리까지인지로 답한다. |
| Unite | 여러 영역이 함께 덮는 땅의 삼각형. 겹친 곳도 한 번만 있다. |

FindFreeEdges는 가장자리의 바로 바깥이 다른 영역에 덮이는지를 본다. 그래서 다른 영역이 맞닿은 부분은 가장자리가 아니고, 두 영역의 가장자리가 같은 쪽으로 겹친 부분은 양쪽 모두에 남는다. 바깥으로 보는 거리는 기본 0.02이며 그보다 짧은 조각은 답하지 않는다. 원래의 구간으로 답하므로, 구간마다 뜻을 정해 둔 쪽은 남은 부분에 그 뜻을 그대로 쓸 수 있다.

Unite에 사각형을 주면 그 안의 땅만 답한다. 큰 땅을 나누어 만들 때 쓰며, 이웃한 사각형은 경계에서 같은 자리를 쓰므로 틈이 없다.

Unite는 모든 자리를 1/4096 단위의 격자에 맞추어 계산한다. 거의 겹치는 가장자리도 서로 어긋나는 판정이 나오지 않게 하기 위해서이며, 결과의 자리도 그만큼 반올림된다. 원점에서 4,096 단위보다 멀면 float가 격자보다 성겨져, 맞닿은 자리가 float의 간격만큼 어긋날 수 있다.

## Location

Location은 IsForward·Kind·Value를 갖는 불변 값이다. IsForward가 true이면 조회 대상 구간의 From에서 To를 향해 거리를 센다. false이면 To에서 From을 향해 센다. Kind가 Distance이면 Value는 실제 거리, Rate이면 전체 길이에 대한 비율이다. default(Location)은 정방향·Distance·0이다.

길이 10인 구간에서 Distance 2·정방향은 From으로부터 2, 역방향은 From으로부터 8인 위치이다. Rate 0.2도 같은 의미이다. 역방향 조회는 위치뿐 아니라 반환되는 회전도 180도 반전한다. ToDistance·ToRate는 From 기준 좌표로 환산하며, 범위 검사는 구간의 Try 조회에서 수행한다.

TryGetLocation은 실제 위치에서 구간 내 Location을 구한다. isForward의 기본값은 true, kind의 기본값은 Distance이다. 두 인자는 결과의 방향과 거리 표현만 지정하며 후보 선택 순서를 바꾸지 않는다. 입력 위치와 구간 형상의 공간 거리가 Epsilon 이내인 후보 중 가장 가까운 위치를 선택하고, 오차가 같으면 From 기준 누적 거리가 작은 위치를 선택한다. 위치만으로 원래 진행 방향이나 Distance·Rate 표현을 복원하지는 않는다.

범위 조회 오버로드는 startDistance·endDistance와 errorSquared 출력을 추가한다. 검색 경계는 결과 형식과 무관하게 From 기준 실제 거리이며 양 끝을 포함한다. 각각 유한한 0 이상 Length 이하의 값이어야 한다. 역순 범위는 허용하며, 오차가 같은 후보는 startDistance에서 endDistance로 검색할 때 먼저 만나는 위치를 선택한다. 두 경계가 같으면 해당 한 점만 검사한다. errorSquared는 입력 위치와 선택한 위치 사이 공간 거리의 제곱이며 double로 반환한다. Epsilon은 동률 판정 폭으로 사용하지 않는다.

역조회는 검색 범위 안에 있는 점열의 직선 조각마다 가장 가까운 점을 구하므로, TryGetPosition과 같은 형상을 사용한다. 무제한 최근접 투영 기능은 제공하지 않으며 공간 오차가 허용 범위를 넘으면 실패한다. 조회는 상태를 변경하거나 갱신 이벤트를 발생시키지 않는다.

`Segment<TPosition, TRotation>`는 두 오버로드를 모두 제공한다. 인터페이스를 직접 구현하는 타입은 두 오버로드를 직접 구현해야 하며, 지원하지 않는 조회를 기본 false 구현으로 숨기지 않는다. 사용자 정의 위치 타입의 공간 오차 계산은 구현체의 책임이다. 같은 공간의 구간들을 Clip·Route로 조합하려면 동일한 거리 단위와 오차 척도를 사용해야 한다.

## 형상과 조회 실패

노드 이동은 길이가 같더라도 Shape 변경이다. 계산 구간은 위치·길이·회전을 먼저 갱신한 뒤 알린다. Pin 같은 파생 위치의 간접 자기 참조는 변경 전에 거부한다.

끝점 누락, 영길이·허용 오차 이하 길이, 구간 밖 거리, NaN·무한대 조회 값은 Try 조회가 false와 기본 출력값을 반환한다. 경계에서 Epsilon 이내의 오차는 끝점으로 제한한다. Epsilon은 UniMath.Epsilon을 기본값으로 하며 객체별 또는 호출별로 지정할 수 있다. 음수·비유한 Epsilon은 ArgumentOutOfRangeException이다. Node의 비유한 위치 설정도 거부한다. 폐기 객체의 조회는 ObjectDisposedException이다.

TryGetLocation도 같은 형상·수명·허용 오차 규칙을 따른다. 실패 시 Location과 errorSquared는 기본값이다. 잘못된 LocationKind나 비유한·음수·Length 초과 검색 경계는 ArgumentOutOfRangeException이다. Planar의 비유한 입력 위치는 false를 반환한다. 반환값은 float 거리·비율로 표현하므로 왕복 위치 비교에도 부동소수점 허용 오차를 적용한다.

TraversalOptions와 CostPerUnit은 탐색에만 쓰이며 공간 조회와 연결 편집에 영향을 주지 않는다. Geometry 계약도 Navigation에서 IPropertySubject를 이어받고, 기반 클래스가 제공하는 객체별 Properties를 사용한다. 저장소 수명과 직접 구현자의 추가 계약은 [Navigation](Navigation.md)을 따른다.

## 위치 기반 탐색

`IPathfinder<TPosition>`은 위치 타입을 받는 독립 탐색 계약이다. `Path<TPosition>`과 `Arrow<TPosition>`은 Navigation 결과 타입을 확장한다. 탐색에는 회전 타입 TRotation이 필요하지 않다. `Geometry.AStarPathfinder<TPosition>`는 생성자로 `Func<TPosition, TPosition, float>`을 받고 여러 목표 중 최소 추정값을 사용한다. 최소 비용을 보장하려면 휴리스틱이 실제 남은 비용을 과대평가하지 않아야 한다. 알고리즘·결과·예외 계약은 [경로 탐색](Pathfinding.md)을 따른다.

## Unity에서 사용자 정의 노드와 구간 구현

각 인터페이스는 바로 상위의 읽기 전용 또는 변경 가능한 뷰에 접근자를 전달한다. 위치 타입이 있는 노드·구간을 직접 구현할 때는 해당 위치 타입의 읽기 전용 `Segments` 또는 `From`·`To`·`Nodes`도 같은 연결 정보로 구현한다. 기본 클래스 `Node<TPosition>`과 `Segment<TPosition, TRotation>`은 이 전달을 제공한다. Navigation 인터페이스만 직접 구현하는 경우에도 읽기 전용 뷰를 제공한다. 이렇게 하면 Unity Mono가 같은 getter에 대해 여러 기본 인터페이스 구현을 선택해야 하는 상황을 피할 수 있다.

[Network Creator](NetworkCreators.md)는 이 노드·구간 계약을 사용하여 외부 감지에서 노드와 구간을 차례로 만드는 흐름을 제공하고, [Network Manipulator](NetworkManipulators.md)는 있는 것을 고르고 옮기는 흐름을, [GDL](../GDL.md)은 만들고 고치는 일을 문장으로 제공한다.
