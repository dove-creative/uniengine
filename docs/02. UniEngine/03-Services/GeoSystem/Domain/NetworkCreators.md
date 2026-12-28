# Network Creator

Network Creator는 외부에서 감지한 위치·노드·구간을 받아 노드와 구간을 단계적으로 생성하는 도구이다.

## 목차

- 계약과 책임
- 만드는 쪽
- 감지와 Factory
- Linear 생성 흐름
- 실패와 수명

## 계약과 책임

공통 `INetworkCreator<P>`는 감지 공급자, Node·Segment Factory, 생성 시작·확정·취소·종료와 생성을 알리는 이벤트를 제공한다. Geometry의 `IGeometricNetworkCreator<P>` 아래에 Linear와 Bezier 계약을 두고, RouteSystem의 `IRouteNetworkCreator<P>`는 공통 계약을 직접 확장한다. 위치 타입만 필요하며 회전 타입과 특정 입력 장치에 의존하지 않는다.

현재 구체 구현은 `LinearGeometricNetworkCreator<P>`이다. Linear는 노드를 하나씩 차례로 이어 간다는 뜻이며, Segment Factory가 만드는 구간의 모양은 제한하지 않는다. Bezier와 Route는 분류 인터페이스만 제공한다. 원본 그래프에서의 Route 생성 흐름은 이번 구현에 포함하지 않는다. 이미 있는 노드와 제어점을 옮기는 일은 [Network Manipulator](NetworkManipulators.md)가 맡는다.

입력 장치·히트 테스트·스냅·화면 표시와 그룹 등록은 호출자가 담당한다. Creator는 Update에서 그래프를 변경하지 않으며, TryConfirm으로 명시적으로 확정할 때만 변경한다. 확정한 내용은 [GDL](../GDL.md)의 문장이 되어 글 하나로 실행된다. 그래서 확정 하나는 전부 되거나 전혀 되지 않는다.

## 만드는 쪽

Linear Creator는 만들 때 무엇을 넘기는지에 따라 두 가지로 쓴다. 단계와 취소, 실패의 규칙은 같다.

| 넘기는 것 | 노드와 구간을 만드는 쪽 | 구간의 중간을 확정하면 | 되돌리기와 기록 |
| --- | --- | --- | --- |
| Node·Segment Factory | Factory | Node Factory가 정한다. | 없다. |
| GdlEditor | 편집기의 공간 | 구간을 그 자리에서 나눈다. IsAttaching이 켜져 있으면 나누지 않고 Pin만 붙인다. | 편집기가 맡는다. |

도메인이 노드와 구간의 생성을 직접 정해야 하고 되돌릴 필요가 없으면 Factory를 넘긴다. GDL의 문장과 같은 망을 고치고 되돌려야 하면 편집기를 넘긴다.

편집기의 공간에 도메인이 더한 선의 종류가 있으면 LineKind로 고른다. 그 뒤로 잇는 구간은 그 종류로 만들어지며, UniTraffic의 Brush가 이렇게 도로를 긋는다. 곧은 구간 대신 곡선으로 이으려면 Curve에 공간이 아는 곡선의 이름과 손잡이의 자리를 넣는다. 손잡이는 확정한 뒤에도 그 자리에 남으므로 구간마다 다시 정한다.

편집기를 넘기면 구간 위의 자리는 감지한 Position에서 가장 가까운 곳이다. 그곳이 구간의 끝이면 새로 만들지 않고 그 끝의 노드를 선택한 것으로 본다.

## 감지와 Factory

`Detection<P>`는 Position·Node·Segment·Handle을 가진 불변 값이다. Handle은 Segment의 손잡이를 옮기는 도구가 쓰며, Creator는 보지 않는다. GetCurrentDetections 공급자는 한 시점의 감지 결과 하나를 반환한다. 여러 후보의 우선순위와 스냅은 공급자가 결정하며 Position에는 최종 배치 위치를 넣는다. Node와 Segment가 함께 있으면 Node 선택을 우선한다. Node가 없으면 감지 결과 전체를 Node Factory에 전달한다.

아래의 Factory 규칙은 Factory를 넘겼을 때의 것이다. Detection은 Location을 저장하지 않는다. 구간 위의 앵커가 필요한 Factory는 Segment.TryGetLocation(Position, ...)으로 구간 내 위치를 얻는다. 구간 선택만으로 원본 구간을 분할하거나 원본 그래프에 새 연결을 추가하지 않는다. 이런 편집은 Factory와 호출자의 도메인 정책이다.

Node Factory는 감지 결과로 새 노드를 반환하고, Segment Factory는 전달받은 from·to 순서로 연결을 완료한 새 구간을 반환한다. 두 Factory의 bool은 도메인 조건에 따른 생성 가능 여부이다. 성공 시에는 살아 있는 객체가 필요하고 Linear 구간은 요청한 두 노드를 정확히 양끝으로 가져야 한다. 기존 노드의 선택은 Node Factory를 호출하지 않는다.

Factory의 out 인자로 전달한 객체는 이번 시도에서 새로 소유한 객체여야 한다. false 또는 예외를 반환하더라도 out에 전달한 임시 객체의 정리는 Creator가 맡는다. out에 전달하지 못한 할당과 기존 그래프에 가한 별도 변경의 복구는 Factory가 담당한다. 기존 객체를 Factory 결과로 재사용하거나 확정 전에 외부 그룹에 등록하지 않는다.

## Linear 생성 흐름

Begin은 감지를 한 번 읽고 Anchor 단계로 진입한다. 이미 생성 중이면 아무 변화가 없다. Update와 TryConfirm은 생성 중일 때마다 감지를 한 번 새로 읽는다. Idle에서 Update는 아무 작업을 하지 않고 TryConfirm은 false이다.

| 단계 | 감지 | 현재 상태 | 확정 결과 |
| --- | --- | --- | --- |
| Idle | 무관 | Idle | 생성 없음 |
| Anchor | Node 없음 | PutFirstNode | 새 노드를 만들고 연결 기준으로 지정 |
| Anchor | Node 있음 | SelectFirstNode | 기존 노드를 연결 기준으로 지정 |
| Connect | Node 없음 | PutNextNode | 새 노드와 직선 구간 생성 후 기준 노드 이동 |
| Connect | Node 있음 | SelectNextNode | 기존 노드에 직선 구간 생성 후 기준 노드 이동 |

TryConfirm은 성공한 결과를 `NetworkCreation<P>`로 반환한다. Node는 이번에 선택·생성한 노드이고, Segment는 이번에 생성한 구간이다. 첫 노드 확정에는 Segment가 없다. IsNewNode로 새 노드와 기존 노드 선택을 구분한다. 호출자는 이 결과를 사용하여 그룹에 등록하거나 표시한다.

확정이 성공할 때마다 Created가 같은 결과로 한 번 호출된다. 생성에 다른 작업을 덧붙이는 도구가 확정을 부르는 쪽과 따로 있을 때 쓴다. 이때 생성은 이미 끝나 있으므로 처리기에서 Cancel이나 Finish를 부를 수 있다. 처리기의 예외는 TryConfirm을 부른 쪽에 전달되며, 생성한 결과는 그대로 남는다. 만들 수 있는지를 정하는 일은 Created가 아니라 Factory가 맡는다.

Cancel은 Connect에서 현재 연결 기준을 비우고 Anchor로 돌아간다. Anchor에서 다시 취소하면 Idle이 된다. Finish는 어느 단계에서든 Idle로 돌아간다. 두 동작 모두 이미 확정한 생성 결과를 제거하지 않는다. 따라서 첫 노드를 확정한 직후 취소해도 그 노드는 호출자의 결과로 남는다.

같은 노드를 다음 노드로 선택하면 false이며 Factory를 호출하지 않는다. 연결 기준이 외부에서 폐기되면 다음 Update·TryConfirm의 감지 갱신에서 Anchor로 돌아간다. 폐기된 감지 대상의 확정은 false이다. 좌표의 유효성·위치 일치에 따른 중복 제거·겹치는 구간 허용 여부는 공간 구현과 Factory 정책을 따른다.

## 실패와 수명

Factory가 false를 반환하면 결과는 기본값이고 현재 연결 기준은 유지한다. 실패한 시도에서 반환받은 구간을 먼저 폐기하고 새 후보 노드를 정리한다. 선택한 기존 노드와 앞서 확정한 노드는 폐기하지 않는다. Factory 예외와 계약 위반은 호출자에게 전달하며 같은 임시 객체 정리를 수행한다. 구간 정리가 실패해도 새 노드 정리를 시도하며, 정리하다 난 예외는 원래 예외와 함께 AggregateException으로 전달한다.

편집기를 넘긴 Creator에서 확정을 되돌리면 연결 기준도 그 확정 전의 노드로 돌아간다. 그 사이에 취소하거나 종료했다면 돌아가지 않는다. 연결 기준인 노드를 문장으로 지우면 폐기한 것과 같이 다음 감지 갱신에서 Anchor로 돌아간다.

감지 공급자의 예외는 마지막 감지와 상태를 유지한다. Factory와 감지 콜백에서 동일 Creator의 편집·폐기를 다시 호출하면 InvalidOperationException이다. 여러 스레드에서 동시에 편집하는 사용은 지원하지 않는다.

성공한 생성 결과의 소유권은 호출자에게 있다. 편집기를 넘겼을 때 되돌리기로 없어지는 결과는 편집기가 폐기한다. Creator의 Dispose는 자신의 생성 상태와 참조만 비우며 확정한 객체와 감지 대상은 폐기하지 않는다. 중복 Dispose는 아무 변화가 없고 폐기 이후 편집은 ObjectDisposedException이다.
