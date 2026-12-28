# Network Manipulator

Network Manipulator는 이미 있는 노드와 구간을 잡아서 누르거나 끄는 손동작을 다루는 도구이다.

## 목차

- 구성과 책임
- 상태와 전환
- 지켜지는 원칙
- 규칙 만들기
- GDL로 고르고 옮기기
- 실패와 수명

## 구성과 책임

[Network Creator](NetworkCreators.md)가 점을 찍어 새 구간을 잇는 도구라면, Network Manipulator는 있는 것을 고르고 옮기는 도구이다. 상태와 전환은 추상 클래스 하나에만 두고, 무엇을 잡고 무엇을 할지는 상속한 클래스가 정한다.

| 구성 | 책임 |
| --- | --- |
| `NetworkManipulator<P>` | 추상 클래스. 상태와 전환, 클릭과 드래그의 구분, 손동작이 끝나는 방법을 정한다. |
| `GdlManipulator<P>` | 기본 구현. [GDL](../GDL.md) 편집기의 점과 선을 고르고, 옮기고, 지운다. |
| 호출자 | 화면 위치를 망의 위치로 바꾸기, 그 자리에 있는 것 찾기, 버튼과 키 지정, 화면 표시 |

입력 장치와 화면은 알지 못한다. 위치 타입만 필요하므로 평면과 입체에서 똑같이 쓴다.

## 상태와 전환

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Holding : Press / TryHold
    Idle --> Idle : Press [refused] / TryHold
    Holding --> Holding : Move [near]
    Holding --> Dragging : Move [far] / BeginDrag, Drag
    Holding --> Idle : Move [gone]
    Holding --> Idle : Release / Click
    Holding --> Idle : Release [gone]
    Holding --> Idle : Cancel
    Dragging --> Dragging : Move / Drag
    Dragging --> Idle : Move [gone] / TakeBack
    Dragging --> Idle : Release / EndDrag
    Dragging --> Idle : Release [refused] / EndDrag, TakeBack
    Dragging --> Idle : Release [gone] / TakeBack
    Dragging --> Idle : Cancel / TakeBack
```

한 줄이 전환 하나이며 `이전 상태 --> 다음 상태 : 호출 [조건] / 부르는 규칙`의 순서로 적는다. 적지 않은 호출은 상태를 바꾸지 않고 규칙도 부르지 않는다. 이 글이 전환의 기준이며, 코드와 다르면 둘 중 하나가 잘못된 것이다.

| 조건 | 뜻 |
| --- | --- |
| near, far | 누른 자리에서 DragDistance 이내인지, 그보다 먼지 |
| gone | 잡은 것이 그 사이에 폐기되거나 지워짐 |
| refused | 규칙이 false를 반환함 |

| 상태 | 뜻 |
| --- | --- |
| Idle | 아무것도 잡지 않았다. |
| Holding | 잡았지만 클릭이 될지 드래그가 될지 정해지지 않았다. |
| Dragging | 끌고 있다. |

## 지켜지는 원칙

상속한 클래스는 상태와 전환을 바꿀 수 없다. 그래서 어떤 규칙을 쓰더라도 다음이 성립한다.

- 손동작 하나는 클릭, 드래그, 취소 중 하나로만 끝난다. Release가 어느 것인지 ManipulatorResult로 알려 준다.
- 한번 시작한 드래그는 처음 자리로 돌아와도 클릭이 되지 않는다.
- 잡은 것이 사라지면 다음 Move나 Release에서 취소된다.
- 손동작은 한 번에 하나이다. 진행하는 동안 다른 버튼으로 누른 것은 false이며 아무 변화가 없다.
- BeginDrag를 부른 드래그는 EndDrag가 true를 반환하거나 TakeBack을 부르면서 끝난다.

사각형 선택처럼 빈 곳에서 시작하는 동작에도 새 상태는 필요 없다. 빈 곳을 잡은 것은 Held가 null인 손동작이다.

## 규칙 만들기

| 규칙 | 정하는 것 |
| --- | --- |
| TryHold | 감지한 것 가운데 무엇을 잡을지. 빈 곳을 잡으려면 null을 넘기고 true를 반환한다. |
| Measure | 두 위치의 거리. DragDistance와 비교한다. |
| IsGone | 폐기하지 않았지만 망에서 없어진 것을 알아보는 방법. 폐기한 것은 언제나 사라진 것으로 본다. |
| Click | 클릭하면 할 일 |
| BeginDrag, Drag | 드래그가 시작될 때와 움직일 때마다 할 일. 바로 망을 고쳐도 되고, 놓을 자리만 구해도 된다. |
| EndDrag | 놓을 때 할 일. 할 수 없으면 false를 반환한다. |
| TakeBack | 취소할 때 드래그 전으로 되돌리는 일 |

끄는 동안 바로 고치는 규칙은 BeginDrag에서 원래 값을 기억하고 TakeBack에서 되돌린다. 놓을 때만 고치는 규칙은 되돌릴 것이 없다.

DragDistance는 망의 거리이다. 클릭할 때에도 손이 조금 움직이므로, 호출자는 화면에서 허용할 거리를 지금 배율로 나누어 넣는다. 기본값 0에서는 조금만 움직여도 드래그이다.

Press에는 포인터의 위치와 감지 결과를 함께 넘긴다. 위치는 스냅하지 않은 값이다. 스냅한 값을 넣으면 작은 움직임에도 격자 한 칸을 옮긴 것이 되기 때문이다. 감지 결과는 Creator에 넘기는 것과 같은 `Detection<P>`이며, 곡선의 손잡이는 그 구간과 함께 Handle에 넣는다.

## GDL로 고르고 옮기기

`GdlManipulator<P>`는 드래그 하나를 문장 하나로 만든다. 끄는 동안에는 망을 고치지 않으며, Dragged와 Origin, Target으로 무엇이 어디로 갈지 알려 준다.

| 동작 | 결과 |
| --- | --- |
| 점이나 선을 클릭 | 그것만 고른다. IsAdding이 켜져 있으면 더 고르거나, 이미 고른 것이면 뺀다. |
| 빈 곳을 클릭 | 고른 것을 모두 놓는다. IsAdding이 켜져 있으면 그대로 둔다. |
| 고른 것을 드래그 | 고른 것을 모두 옮긴다. |
| 고르지 않은 것을 드래그 | 그것만 옮기고 고른다. IsAdding이 켜져 있으면 고른 것과 함께 옮긴다. |
| 손잡이를 드래그 | 손잡이만 옮긴다. 손잡이는 선의 일부이므로 따로 고를 수 없다. |
| 빈 곳을 드래그 | 아무것도 하지 않고 취소로 끝난다. |

점이나 손잡이 하나는 `MOVE p1 TO (3, 4)`가 되고, 선이나 여러 개는 `MOVE p1, l2 BY (1, 0)`이 된다. 잡은 곳과 포인터의 간격은 끝까지 유지된다. 제자리에 놓으면 문장을 만들지 않고 취소로 끝난다.

Snap은 옮긴 자리를 격자 같은 곳에 맞춘다. 하나만 옮길 때는 정확히 그 자리에 놓고, 여러 개나 선을 옮길 때는 잡은 곳을 기준으로 거리를 맞추어 서로의 간격을 지킨다.

도메인은 GdlManipulator를 상속하여 끄는 동안 망이 바로 따라오게 할 수 있다. 문장 없이 옮긴 것은 편집기의 Prepare에서 제자리에 돌려놓는다. 그래야 끄는 도중에 다른 글이나 되돌리기가 와도 기록이 어긋나지 않는다. 무엇이 함께 가는지는 FindMoving이 찾아 준다. 선이면 양 끝점과 손잡이이고, 옮길 수 없는 것이 섞여 있으면 null이다. Target과 Way를 갈 수 있는 자리로 당길 수 있으며, 놓으면 문장도 그 자리를 적는다. 점이나 손잡이 하나는 Target으로 가고, 나머지는 Way만큼 간다.

DropSelected는 고른 것을 DROP이나 SINGLE DROP으로 지운다. 편집기에서 없어진 것은 고른 것에서도 빠지며, 되돌려 다시 생겨도 저절로 고르지 않는다. 글에서 selected라고 쓰려면 편집기의 Selection에 Selected를 연결한다.

## 실패와 수명

GDL이 거부하면 망은 그대로이고 드래그는 취소로 끝나며, 이유가 Refusal에 남는다. 선에 붙은 점을 혼자 끌었을 때, 잠긴 것이나 다른 선을 따라가는 선을 끌었을 때가 그렇다. Refusal은 다음에 누르거나 지울 때 비워진다.

규칙이 예외를 던지면 손동작을 취소하고 예외를 호출자에게 전달한다. 클릭과 TryHold에서는 되돌릴 드래그가 없으므로 TakeBack을 부르지 않는다. 규칙 안에서, 또는 규칙이 일으킨 알림에서 같은 Manipulator의 손동작을 다시 부르면 InvalidOperationException이다.

Dispose는 진행하던 손동작을 취소한다. 망과 편집기는 폐기하지 않는다. 폐기한 뒤의 손동작은 ObjectDisposedException이고, 중복 Dispose는 아무 변화가 없다.
