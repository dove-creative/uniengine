# StateMachines.Scp 예시

Clip·TokenCondition·PlayCondition·Sequence를 조립하여 클립의 종료 결과로 분기하고 합류하는 재생과, 저장했다가 이어 가는 진행을 보여 주는 실행 예시이다.

## 실행

저장소 최상위에서 한 번 실행한다.

```powershell
dotnet run --project samples/UniEngine.Samples.csproj -- scp
```

대화형 프롬프트에서도 같은 명령을 사용할 수 있다.

```powershell
dotnet run --project samples/UniEngine.Samples.csproj
```

```text
sample> scp
sample> exit
```

all 명령에도 포함된다. 별도 인자는 받지 않는다.

## 내용

| 구간 | 보여 주는 동작 |
| --- | --- |
| Branch + Join | unlock이 남긴 Result에 따라 문을 여는 흐름과 거절을 알리는 흐름 중 하나를 재생한다. 문을 여는 흐름은 open과 chime으로 갈라졌다가 둘 다 끝나면 enter로 모인다. |
| CheckType | 같은 조건을 All과 Any로 재생하여 후속 클립이 시작하는 시점과 받는 토큰을 비교한다. |
| Blackboard | 한 실행의 클립들이 Blackboard로 값을 모은다. 끝난 시퀀스를 다시 갱신하면 새 Blackboard로 처음부터 재생한다. |
| Story | 싸움에 지면 다시 준비해서 또 싸우고, 두 번째 싸움 도중에 저장하여 새 시퀀스에서 이어 간다. 싸움과 심부름을 마친 뒤에는 당근이 모이기를 기다린다. |
| Schema | JSON으로 적은 구조를 읽고 Id로 코드를 연결하여 시퀀스를 만든다. 코드가 빠졌을 때 Build가 알리는 내용도 출력한다. |
| Stop | 재생 중에는 클립을 등록할 수 없다. 호스트가 정지하면 재생 중인 클립도 끝나고 후속 클립은 시작하지 않는다. |
| Failure | 갱신 중 예외를 던진 클립이 있으면 시퀀스 전체를 정지하고 예외를 보고한다. |

호스트의 갱신 간격은 0.25초로 고정한다. Trace는 이전 줄 뒤로 갱신이 끝날 때까지 일어난 시작과 종료를 한 줄로 출력하는 보조 객체이다. 클립은 두 방법으로 만든다. 간단한 클립은 OnStarted·OnUpdated·OnStopped에 동작을 등록하고, 이름과 값을 받는 Measure는 `Clip<TBlackboard>`를 상속한다. Story의 시퀀스는 [Scp 사용 예제](../../../../docs/02.%20UniEngine/03-Services/StateMachines/Scp/Usage.md)에 그래프로 그려져 있다.

## 출력

returned는 Update의 반환값이고 succeeded는 함께 받은 완료 여부이다. 들여 쓴 줄은 SampleEnvironment의 처리기가 출력한 보고이다.

```text
[Branch + Join]
Answer: granted
Tick 1: unlock started, unlock stopped, open started after unlock, chime started after unlock | returned: True, succeeded: False
Tick 2: chime stopped | returned: True, succeeded: False
Tick 3: open stopped, enter started after open + chime | returned: True, succeeded: False
Tick 4: enter stopped | returned: True, succeeded: False
Tick 5: - | returned: False, succeeded: True
Answer: denied
Tick 1: unlock started, unlock stopped, notice started after unlock | returned: True, succeeded: False
Tick 2: notice stopped | returned: True, succeeded: False
Tick 3: - | returned: False, succeeded: True
[CheckType]
Check type: All
Tick 1: slow started, fast started, fast stopped | returned: True, succeeded: False
Tick 2: - | returned: True, succeeded: False
Tick 3: slow stopped, next started after slow + fast | returned: True, succeeded: False
Tick 4: next stopped | returned: True, succeeded: False
Tick 5: - | returned: False, succeeded: True
Check type: Any
Tick 1: slow started, fast started, fast stopped, next started after fast | returned: True, succeeded: False
Tick 2: next stopped | returned: True, succeeded: False
Tick 3: slow stopped | returned: True, succeeded: False
Tick 4: - | returned: False, succeeded: True
[Blackboard]
Report: width=3, height=2
Report: width=3, height=2
Same blackboard in both runs: False
[Story]
Tick 1: intro started, intro stopped, enter started, fight started after intro, errand started after intro | returned: True, succeeded: False
Tick 2: enter stopped, duel started after enter | returned: True, succeeded: False
Tick 3: duel stopped, errand stopped | returned: True, succeeded: False
Tick 4: fight stopped, retry started after fight | returned: True, succeeded: False
Tick 5: retry stopped, enter started, fight started after retry | returned: True, succeeded: False
Saved: ended [intro errand fight retry] running [fight], inside fight: ended [] running [enter]
Tick 1: enter started, fight started after retry, enter stopped, duel started after enter | returned: True, succeeded: False
Tick 2: duel stopped | returned: True, succeeded: False
Tick 3: fight stopped | returned: True, succeeded: False
Tick 4: - | returned: True, succeeded: False
Tick 5: feast started after fight + errand, feast stopped | returned: True, succeeded: False
Tick 6: - | returned: False, succeeded: True
[Schema]
The sequence 'story' needs code for:
- the condition 'won': carrots >= 3
- the clip 'feast': WAIT 0.25s
Tick 1: fight started, fight stopped, fight started after fight | returned: True, succeeded: False
Tick 2: fight stopped, feast started after fight | returned: True, succeeded: False
Tick 3: feast stopped | returned: True, succeeded: False
Tick 4: - | returned: False, succeeded: True
[Stop]
Tick 1: intro started | returned: True, succeeded: False
Adding a clip to an active sequence is rejected (expected).
Sequence stopped, succeeded: False
intro playing: False, ending playing: False
[Failure]
  [Reported] InvalidOperationException: The clip failed.
Tick 1: broken started, other started, broken stopped, other stopped | returned: False, succeeded: False
```

마지막 클립이 끝난 갱신도 true를 반환하고, 시퀀스의 완료는 그다음 갱신에서 확인된다. Answer가 denied일 때도 succeeded는 True이다. 이 값은 재생이 끝까지 진행되었다는 뜻이며 잠금 해제의 성공 여부가 아니다.

All에서는 next가 두 토큰을 끝난 순서가 아니라 조건에 적은 순서로 받는다. Any에서는 fast가 끝나자마자 next가 시작한다. next가 끝난 뒤 slow가 끝나도 next는 다시 시작하지 않는다. 다시 시작하려면 조건에 Replay를 지정한다.

Story에서 Saved 줄 앞의 갱신은 처음 만든 시퀀스의 것이고, 뒤의 갱신은 저장한 상태로 시작한 새 시퀀스의 것이다. 저장할 때 fight는 안쪽의 enter를 실행하고 있었으므로 새 시퀀스에서도 enter부터 이어 간다. 이어서 이긴 다음에는 예전에 진 결과가 남아 있어도 retry가 다시 시작하지 않는다. Tick 4에서는 당근이 모자라 실행 중인 클립이 없지만 IdlePolicy가 Wait이므로 끝나지 않는다. 당근을 채우고 Check를 호출하면 feast가 시작하고 다음 갱신에서 끝난다.

Schema의 처음 Build는 won의 Predicate와 feast의 Action에 연결한 코드가 없어 거부된다. 둘을 연결한 다음의 Build로 만든 시퀀스가 아래 갱신을 진행한다. 싸움에 한 번 지고 다시 싸워 이긴 다음 feast까지 끝나면 Exits의 조건으로 끝난다.

Failure에서는 broken이 먼저 갱신되어 예외를 던지므로 other는 갱신을 받지 못하고 정지한다. 예외는 Update 안에서 보고되므로 보고가 갱신 줄보다 먼저 출력된다.

결과 파일은 생성하지 않는다. 공통 SampleEnvironment 초기화에 따른 Configuration 경로는 [예시 목록](../../../README.md)의 실행 환경·출력 절을 따른다.

## 관련 문서

- [Scp 설계](../../../../docs/02.%20UniEngine/03-Services/StateMachines/Scp/README.md)
- [Scp 사용 예제](../../../../docs/02.%20UniEngine/03-Services/StateMachines/Scp/Usage.md)
- [예시 코드](ScpSample.cs)
