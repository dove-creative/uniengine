# Scp 사용 예제

클립의 종료 결과로 흐름을 나누고 모으는 예제이다. 앞의 두 절은 문을 여는 짧은 연출을, 그다음 세 절은 다시 하기와 저장, 기록이 있는 긴 진행을, 마지막 절은 구조를 코드 밖에 적는 방법을 다룬다.

## 목차

- 클립과 조건 연결
- 시간 전달과 완료 확인
- 다시 하기와 중첩
- 저장하고 이어 가기
- 지나온 길 기록하기
- 스키마로 조립하기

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
    .Add(new TokenCondition(unlock).WithResult("granted"), motion)
    .Add(new TokenCondition(unlock).WithResult("granted"), chime)
    .Add(new PlayCondition(motion, chime), enter)
    .Add(new TokenCondition(unlock).WithResult("denied"), denied);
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

accessGranted를 false로 바꿔 처음부터 실행하면 첫 호출에서 'Access denied'를 출력한다. 둘째 호출에서 denied가 끝나고 셋째 호출에서 시퀀스가 정상 완료된다. 여기서 succeeded는 시퀀스의 재생 완료를 뜻한다. 잠금 해제 성공 여부는 unlock의 토큰에 담긴 별개의 결과이다.

## 다시 하기와 중첩

도입이 끝나면 싸움과 심부름을 함께 진행한다. 싸움에 지면 다시 준비해서 또 싸우고, 싸움에 이기고 심부름도 마친 데다 당근이 세 개 이상이면 잔치를 연다.

<img src="Images/Sample.svg" alt="Intro 뒤에 Fight와 Errand로 갈라지고, Fight에서 lose이면 Retry를 거쳐 다시 Fight로, win이면 Errand와 모여 Carrots &gt;= 3일 때 Feast로 이어지는 흐름과, Enter와 Duel을 지나 win이나 lose로 끝나는 Fight의 안쪽 흐름" width="960">

네모는 클립이다. 채운 동그라미에서 시작하고 빈 동그라미에서 끝난다. 막대에서는 길이 함께 갈라지거나 모두 모이고, 마름모에서는 결과에 따라 한 길로 간다. 가운데에 작은 네모가 있는 Fight는 SequenceClip이며, 그 안쪽 시퀀스를 아래에 따로 그렸다.

```csharp
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.StateMachines.Scp;

public static class Story
{
    public static int Carrots { get; set; }

    public static Sequence Create(Func<string> fight)
    {
        var enter = new Delay("enter", 0.25f) { Id = "enter" };
        var duel = new Clip("duel") { Id = "duel" }.OnUpdated((clip, _) => clip.Stop(fight()));
        var arena = new Sequence { Id = "arena" }
            .Add(enter)
            .AddAfter(enter, duel)
            .AddExit(new TokenCondition(duel));

        var intro = new Delay("intro", 0.25f) { Id = "intro" };
        var battle = new SequenceClip("fight", arena) { Id = "fight" };
        var retry = new Delay("retry", 0.25f) { Id = "retry" };
        var errand = new Delay("errand", 0.5f) { Id = "errand" };
        var feast = new Delay("feast", 0.25f) { Id = "feast" };

        var lost = new PlayCondition(new TokenCondition(battle).WithResult("lose")).SetReplay();
        var ready = new PlayCondition(new TokenCondition(battle).WithResult("win"), new TokenCondition(errand))
            .SetPredicate(() => Carrots >= 3);

        return new Sequence { Id = "story" }
            .SetIdlePolicy(IdlePolicy.Wait)
            .Add(intro)
            .AddAfter(intro, battle)
            .AddAfter(intro, errand)
            .Add(lost, retry)
            .Add(new PlayCondition(retry).SetReplay(), battle)
            .Add(ready, feast)
            .AddExit(new TokenCondition(feast));
    }
}
```

- 안쪽의 arena는 duel이 끝나면 AddExit에 따라 끝난다. duel의 Result인 'win'이나 'lose'가 arena의 Result가 되고, battle이 이를 자기 토큰의 Result로 남긴다.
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

story.Blackboard.Set("rival", "fox");
string json = story.Export().Write();

var restored = Story.Create(() => "win");
restored.Start(SequenceState.Read(json));
Console.WriteLine(restored.Blackboard.Get<string>("rival"));
```

내보낸 상태에는 intro의 토큰과 실행 중인 battle·errand가 있고, battle의 상태에는 다시 안쪽의 enter 토큰과 실행 중인 duel이 있다. 이어서 시작하면 duel과 errand는 처음부터 다시 실행된다. Create에 새 클립을 추가한 다음 버전에서도 이 상태로 시작할 수 있으며, 조건이 이미 맞는 새 클립은 바로 열린다.

Blackboard는 클립들이 이름으로 값을 주고받는 곳이며 상태와 함께 저장된다. battle의 안쪽 시퀀스도 같은 Blackboard를 쓰므로 json에는 한 번만 적힌다.

```json
{
  "Blackboard": { "rival": "fox" },
  "Sequence": {
    "SequenceId": "story",
    "RunningClips": [
      {
        "ClipId": "fight",
        "Befores": [1],
        "State": {
          "SequenceId": "arena",
          "RunningClips": [{ "ClipId": "duel", "Befores": [1] }],
          "Tokens": [{ "Id": 1, "ClipId": "enter" }]
        }
      },
      { "ClipId": "errand", "Befores": [1] }
    ],
    "Tokens": [{ "Id": 1, "ClipId": "intro" }],
    "EventCount": 7
  }
}
```

SequenceId는 이 상태가 어느 시퀀스의 것인지 나타내며, 다른 Id의 시퀀스는 이 상태로 시작하지 않는다. Befores는 클립이 시작할 때 받은 토큰의 Id이다. EventCount는 다음 절의 기록에서 이 상태까지의 일을 가려내는 데 쓴다.

'fox'라는 문자열 대신 여우 객체를 Blackboard에 두려면 객체와 id를 잇는 변환기를 Write와 Read에 함께 넘긴다. 파일에는 `{ "Id": "fox" }`로 적힌다.

```csharp
var converter = new PropertyBagJsonConverter(
    getId: value => characters.GetId(value),
    find: id => characters.Find(id));

string json = story.Export().Write(converter);
SequenceState state = SequenceState.Read(json, converter);
```

## 지나온 길 기록하기

상태에는 끝난 싸움의 안쪽에서 무엇을 지나왔는지가 남지 않는다. 일어난 일을 모두 남기려면 Occurred를 듣고 파일의 끝에 적는다.

```csharp
var story = Story.Create(() => "win");
story.Occurred += each => File.AppendAllText("1.log", each.Write());
for (int i = 0; i < 2; i++) story.Update(0.25f);
```

이때 1.log의 내용은 다음과 같다. arena에서 일어난 일도 함께 적힌다.

```text
{"No":1,"Kind":"Opened","SequenceId":"story","ClipId":"intro"}
{"No":2,"Kind":"Ended","SequenceId":"story","ClipId":"intro"}
{"No":3,"Kind":"Opened","SequenceId":"story","ClipId":"fight"}
{"No":4,"Kind":"Opened","SequenceId":"arena","ClipId":"enter"}
{"No":5,"Kind":"Opened","SequenceId":"story","ClipId":"errand"}
{"No":6,"Kind":"Ended","SequenceId":"arena","ClipId":"enter"}
{"No":7,"Kind":"Opened","SequenceId":"arena","ClipId":"duel"}
```

조건에 Id를 정하면 어느 조건이 열었는지도 ConditionId로 적힌다. 스키마로 조립한 시퀀스는 조건의 Id를 저절로 쓴다.

```csharp
var lost = new PlayCondition(new TokenCondition(battle).WithResult("lose")) { Id = "lost" }.SetReplay();
```

저장한 상태에서 이어 갈 때는 저장한 뒤에 일어난 일을 먼저 버린다. 기록이 없거나 깨졌어도 진행은 상태에서 이어 가며, 깨진 파일은 다른 이름으로 남겨 둔다. 이야기를 처음부터 다시 시작할 때는 2.log처럼 새 파일에 적는다.

```csharp
var state = SequenceState.Read(json);
if (File.Exists("1.log"))
{
    try
    {
        var log = SequenceLog.Read(File.ReadAllText("1.log"));
        log.CutAfter(state.EventCount);
        File.WriteAllText("1.log", log.Write());
    }
    catch (ArgumentException)
    {
        File.Move("1.log", "1.broken.log", true);
    }
}

var restored = Story.Create(() => "win");
restored.Occurred += each => File.AppendAllText("1.log", each.Write());
restored.Start(state);
```

## 스키마로 조립하기

싸움에 지면 다시 싸우고, 이기면 당근이 모이기를 기다렸다가 잔치를 여는 이야기를 스키마로 적는다.

```json
{
  "Sequences": [
    { "Id": "story", "IdlePolicy": "Wait", "Conditions": ["start", "lost", "ready"], "Exits": ["done"] }
  ],
  "Conditions": [
    { "Id": "start", "Open": ["fight"] },
    { "Id": "lost", "Open": ["fight"], "Tokens": [{ "Clip": "fight", "Result": "패배" }], "Replay": true },
    { "Id": "ready", "Open": ["feast"], "Tokens": [{ "Clip": "fight", "Result": "승리" }], "Predicate": "당근 >= 3" },
    { "Id": "done", "Tokens": [{ "Clip": "feast" }] }
  ],
  "Clips": [
    { "Id": "fight", "Action": "싸움(플레이어, 여우) IF 플레이어가 이김 THEN \"승리\" ELSE \"패배\"" },
    { "Id": "feast", "Action": "WAIT 0.25초" }
  ]
}
```

Action과 Predicate에 적은 일을 하는 코드를 Id로 연결하고, 실행할 시퀀스를 고른다.

```csharp
public static Sequence Create(string json, Func<bool> winsFight, Func<int> countCarrots) =>
    new SequenceBuilder(SequenceSchema.Read(json))
        .SetAction("fight", clip => clip.OnUpdated((self, _) => self.Stop(winsFight() ? "승리" : "패배")))
        .SetClip("feast", data => new Delay(data.Id, 0.25f) { Id = data.Id })
        .SetPredicate("ready", () => countCarrots() >= 3)
        .Build("story");
```

SetPredicate를 빠뜨리면 Build가 다음과 같이 알린다.

```text
The sequence 'story' needs code for:
- the condition 'ready': 당근 >= 3
```
