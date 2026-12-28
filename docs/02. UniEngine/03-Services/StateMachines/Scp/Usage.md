# Scp 사용 예제

클립의 종료 결과로 흐름을 나누고 모으는 예제이다. 앞의 두 절은 문을 여는 짧은 연출을, 뒤의 두 절은 다시 하기와 저장이 있는 긴 진행을 다룬다.

## 목차

- 클립과 조건 연결
- 시간 전달과 완료 확인
- 다시 하기와 중첩
- 저장하고 이어 가기

## 클립과 조건 연결

문이 잠금 해제 결과를 받으면 열림 동작과 효과음을 함께 시작하고, 둘 다 끝난 뒤 통과를 허용한다. 잠금 해제가 거부되면 안내 클립만 재생한다. 이 절과 다음 절의 코드 블록은 같은 C# 콘솔 프로그램에서 이어서 실행한다. accessGranted는 호스트가 내린 잠금 해제 판단이며, 이 예제에서는 true로 시작한다.

```csharp
using System;
using System.Linq;
using BlackThunder.UniEngine.StateMachines.Scp;

bool accessGranted = true;
var unlock = new Clip("unlock")
    .OnUpdated((clip, _) => clip.Stop(accessGranted ? "granted" : "denied"));

var motion = new Delay("open door", 0.5f);
var chime = new Clip("chime").OnUpdated((clip, _) => clip.Stop());
var enter = new Clip("enter")
    .OnStarted((_, tokens) => Console.WriteLine($"Door open ({tokens.Count()} clips finished)"))
    .OnUpdated((clip, _) => clip.Stop());
var denied = new Clip("denied")
    .OnStarted((_, _) => Console.WriteLine("Access denied"))
    .OnUpdated((clip, _) => clip.Stop());

var sequence = new Sequence()
    .Add(unlock)
    .Add(new CTC(unlock).WithPayload("granted"), motion)
    .Add(new CTC(unlock).WithPayload("granted"), chime)
    .Add(new PlayCondition(motion, chime), enter)
    .Add(new CTC(unlock).WithPayload("denied"), denied);
```

unlock만 시작 클립이다. 같은 'granted' 토큰을 두 조건이 참조하므로 motion과 chime이 함께 시작된다. enter의 PlayCondition은 기본값 All을 사용하며, 두 클립의 토큰이 모두 모인 시점에 시작 콜백이 호출된다.

먼저 끝난 쪽의 토큰 하나로도 시작하려면 `new PlayCondition(motion, chime).SetCheckType(CheckType.Any)`를 사용한다. 이때 enter까지 끝난 뒤 나머지 선행 클립이 끝나도 enter는 다시 시작하지 않는다. 그때마다 다시 시작해야 한다면 조건에 `SetReplay()`를 붙인다.

## 시간 전달과 완료 확인

호스트가 일정한 0.25초 간격으로 갱신한다고 가정한다. 게임 루프에서는 각 갱신에 실제 경과 시간을 넘긴다.

```csharp
bool succeeded;
while (sequence.Update(0.25f, out succeeded))
{
    // Advance one host tick per call.
}
Console.WriteLine($"Completed = {succeeded}");
```

| Update 호출 | accessGranted가 true일 때 일어나는 일 |
| --- | --- |
| 1 | 시퀀스가 자동으로 시작된다. unlock이 'granted'를 반환하고 motion과 chime이 시작된다. |
| 2 | motion은 0.25초를 더 기다려야 하고 chime은 끝난다. enter는 아직 시작하지 않는다. |
| 3 | motion이 끝나 두 토큰이 모인다. enter가 시작되며 'Door open (2 clips finished)'를 출력한다. |
| 4 | enter가 첫 갱신에서 끝난다. 이 호출은 true를 반환한다. |
| 5 | 실행 중인 클립이 없어 false를 반환한다. 반복문을 빠져나오며 'Completed = True'를 출력한다. |

accessGranted를 false로 바꿔 처음부터 실행하면 첫 호출에서 'Access denied'를 출력한다. 둘째 호출에서 denied가 끝나고 셋째 호출에서 시퀀스가 정상 완료된다. 여기서 succeeded는 시퀀스의 재생 완료를 뜻한다. 잠금 해제 성공 여부는 unlock의 Payload에 담긴 별개의 결과이다.

## 다시 하기와 중첩

[Scp - Sample](Scp%20-%20Sample.ttd)은 아래 시퀀스를 그래프로 그린 것이다. 도입이 끝나면 싸움과 심부름을 함께 진행한다. 싸움에 지면 다시 준비해서 또 싸우고, 싸움에 이기고 심부름도 마친 데다 당근이 세 개 이상이면 잔치를 연다.

```mermaid
flowchart LR
    begin((" ")) --> intro
    intro --> fight
    intro --> errand
    subgraph fight ["fight: SequenceClip"]
        enter --> duel
    end
    fight -- "lose, Replay" --> retry
    retry -- Replay --> fight
    fight -- win --> ready{" "}
    errand --> ready
    ready -- "carrots >= 3" --> feast
    feast --> finish(((" ")))
```

```csharp
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.StateMachines.Scp;

public static class Story
{
    public static int Carrots { get; set; }

    public static Sequence<object> Create(Func<string> fight)
    {
        var enter = new Delay("enter", 0.25f) { Id = "enter" };
        var duel = new Clip("duel") { Id = "duel" }.OnUpdated((clip, _) => clip.Stop(fight()));
        var arena = new Sequence()
            .Add(enter)
            .AddAfter(enter, duel)
            .AddExit(new CTC(duel));

        var intro = new Delay("intro", 0.25f) { Id = "intro" };
        var battle = new SequenceClip("fight", arena) { Id = "fight" };
        var retry = new Delay("retry", 0.25f) { Id = "retry" };
        var errand = new Delay("errand", 0.5f) { Id = "errand" };
        var feast = new Delay("feast", 0.25f) { Id = "feast" };

        var lost = new PlayCondition(new CTC(battle).WithPayload("lose")).SetReplay();
        var ready = new PlayCondition(new CTC(battle).WithPayload("win"), new CTC(errand))
            .SetPredicate(() => Carrots >= 3);

        return new Sequence()
            .SetIdlePolicy(IdlePolicy.Wait)
            .Add(intro)
            .AddAfter(intro, battle)
            .AddAfter(intro, errand)
            .Add(lost, retry)
            .Add(new PlayCondition(retry).SetReplay(), battle)
            .Add(ready, feast)
            .AddExit(new CTC(feast));
    }
}
```

- 안쪽의 arena는 duel이 끝나면 AddExit에 따라 끝난다. duel의 Payload인 'win'이나 'lose'가 arena의 Result가 되고, battle이 이를 자기 Payload로 남긴다.
- battle에는 조건이 둘 있다. intro 뒤에 처음 여는 조건과, retry 뒤에 다시 여는 조건이다. 두 번째 조건과 retry의 조건에만 Replay를 지정한다.
- 이기고 심부름을 마쳤는데 당근이 모자라면 실행 중인 클립이 없다. IdlePolicy가 Wait이므로 시퀀스는 끝나지 않고 기다린다.

당근 수는 토큰이 아니므로, 수가 바뀌면 도메인 코드가 검사를 요청한다.

```csharp
Story.Carrots += 3;
story.Check();
```

## 저장하고 이어 가기

앞 절의 Story를 진행하다가 상태를 내보내고, 새로 만든 시퀀스에서 이어 간다.

```csharp
var story = Story.Create(() => "win");
for (int i = 0; i < 2; i++) story.Update(0.25f);

SequenceState state = story.Export();

var restored = Story.Create(() => "win");
restored.Start(state);
```

내보낸 상태에는 intro의 토큰과 실행 중인 battle·errand가 있고, battle의 상태에는 다시 안쪽의 enter 토큰과 실행 중인 duel이 있다. 이어서 시작하면 duel과 errand는 처음부터 다시 실행된다. Create에 새 클립을 추가한 다음 버전에서도 이 상태로 시작할 수 있으며, 조건이 이미 맞는 새 클립은 바로 열린다.

상태를 파일로 옮기는 코드는 도메인에 둔다. Payload와 State는 object이므로 JSON으로 읽을 때 형식을 직접 되돌려야 한다. 예를 들어 System.Text.Json은 object 자리의 'win'을 문자열이 아닌 JsonElement로 읽어, 그대로 두면 `WithPayload("win")`과 일치하지 않는다. State에는 battle처럼 SequenceClip인 경우 SequenceState가 들어 있다.
