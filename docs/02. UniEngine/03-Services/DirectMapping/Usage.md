# Direct Mapping 사용법

Direct Mapping은 space에 텍스처와 모델을 만들어 서로 잇고, 놓을 자리의 번호로 모델이나 텍스처를 받는 순서로 사용한다. Unity에서는 [Unity 연결](Unity.md)의 컴포넌트가 4~6절의 일을 대신한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다. ShowPart, ShowWall, Clear, Ask처럼 앞에서 만들지 않은 함수와 windowPlaces, wallPlaces는 앱이 제공한다.

## 목차

1. 텍스처와 모델 만들기
2. 묶기
3. 고르기
4. 자리에 놓기
5. 코드가 만든 메시에 붙이기
6. 바꾸기
7. 저장하고 불러오기
8. 겹친 id 묻기
9. 정리하기

## 1. 텍스처와 모델 만들기

```csharp
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.DirectMapping;

var space = new DirectMappingSpace();

SingleTexture NewTexture(string name, Vector2 size) => new(space, new SourceTexture(
    new Dictionary<string, string> { ["color"] = $"{name}.png", ["normal"] = $"{name}_n.png" }, size));

var steel = NewTexture("steel", Vector2.One);
var frame = new SingleModel(space, new SourceModel("window.fbx#frame"), steel.TextureStream);
```

역할의 이름과 경로를 적는 방법은 앱이 정한다. 위의 예는 `#` 뒤에 파일 안의 부분을 적었다.

## 2. 묶기

텍스처가 다른 부분은 Single Model을 따로 만들어 Weight 없이 묶는다.

```csharp
var glass = new SingleModel(space, new SourceModel("window.fbx#glass"));

var window = new SubjectModel(space);
window.Add(frame.ModelStream);
window.Add(glass.ModelStream); // Every window has both of them.
```

## 3. 고르기

Weight를 함께 넣으면 자리마다 하나를 고른다. 텍스처와 모델 모두 같다.

```csharp
var clear = NewTexture("clear", Vector2.One);
var dark = NewTexture("dark", Vector2.One);

var glassKinds = new SubjectTexture(space, seed: 11);
glassKinds.Add(clear.TextureStream, 7f);
glassKinds.Add(dark.TextureStream, 3f);
glass.TextureStream = glassKinds.TextureStream;
```

Seed를 정하지 않으면 무작위로 정해진다. 결과를 다음 실행에서도 그대로 보여 주려면 객체를 새로 만들지 않고 7절의 방법으로 저장했다가 불러온다. Seed와 함께 후보의 id도 같아야 하기 때문이다.

## 4. 자리에 놓기

```csharp
void ShowWindows()
{
    foreach (var place in windowPlaces)
        foreach (var part in window.Get(place.Number))
            ShowPart(place, part.ModelPath, part.Texture);
}
```

자리의 번호는 자리가 생길 때 정해 자리와 함께 저장한다. 목록에서의 순서를 쓰면 중간에 하나를 더할 때 뒤의 창이 모두 바뀐다.

SourceModel은 경로와 텍스처가 같으면 같은 값이므로, 앞에서 받은 것과 비교하여 달라진 자리만 다시 놓을 수 있다.

## 5. 코드가 만든 메시에 붙이기

이미 모양이 있는 벽이나 노면은 텍스처만 받는다. UV가 실제 길이이면 그림의 크기로 나눈다.

```csharp
var red = NewTexture("red_brick", new Vector2(2f, 1f)); // One picture covers 2 m by 1 m.
var gray = NewTexture("gray_brick", new Vector2(1.5f, 1.5f));
var bricks = new SubjectTexture(space, seed: 12);
bricks.Add(red.TextureStream, 7f);
bricks.Add(gray.TextureStream, 3f);

foreach (var place in wallPlaces)
{
    var brick = bricks.Get(place.Number);
    ShowWall(place, brick, uvScale: Vector2.One / brick.Size);
}
```

## 6. 바꾸기

맨 위의 객체 하나만 구독하면 그 아래의 모든 변경을 듣는다.

```csharp
var screen = new object(); // Whoever shows the windows. The connection goes by this object.
window.ModelStream.Subscribe(screen).OnUpdated(ShowWindows).OnDisposed(Clear);

glassKinds.SetWeight(dark.TextureStream, 6f);       // Some windows turn dark, and no other changes.
steel.Source = NewTexture("gold", Vector2.One).Source;
window.TextureOverride = steel.TextureStream;       // Covers the frame and the glass.
window.TextureOverride = null;
```

알림은 변경마다 한 번씩 온다. 여러 가지를 이어서 바꾼다면 알림에서는 표시만 해 두고, 다음에 그릴 때 한 번만 다시 받는다.

## 7. 저장하고 불러오기

파일을 읽고 쓰는 일은 앱이 한다. 저장할 객체를 넘기면 그 아래에 연결된 것까지 글 하나가 된다. 아무것도 넘기지 않으면 space 전체를 저장한다.

```csharp
window.Name = "창";
string all = space.Save(new[] { window }); // Everything the window is made of

using var other = new DirectMappingSpace();
var loaded = other.Load(all);              // By the ids in the file
var copy = (SubjectModel)loaded[window.Id];
```

여러 건물이 함께 쓰는 재료는 따로 저장하고, 건물보다 먼저 불러온다.

```csharp
var materials = new IProvider[] { steel, glassKinds };
string materialFile = space.Save(materials);
string houseFile = space.Save(new[] { window }, shared: materials);

using var town = new DirectMappingSpace();
town.Load(materialFile);
town.Load(houseFile);
var house = town.Find<SubjectModel>(window.Id);
```

깨진 파일이나 빠진 재료는 ArgumentException으로 알린다.

## 8. 겹친 id 묻기

불러오는 파일에 id가 같고 내용이 다른 것이 있으면, Load는 둘 다 둔다. 사용자에게 물으려면 Read로 읽고, 정한 뒤에 Apply로 넣는다.

```csharp
clear.Source = NewTexture("frosted", Vector2.One).Source; // Now the file has another clear glass than the space.

var loading = space.Read(all);
foreach (var conflict in loading.Conflicts)
    conflict.Choice = Ask(conflict.Present, conflict.Loaded);
loading.Apply();
```

Loaded는 비교하기 위한 객체이다. 이름과 그림의 경로를 보여 주거나, 번호를 넘겨 무엇이 나오는지 미리 볼 수 있다. 취소하려면 Apply를 부르지 않는다.

## 9. 정리하기

space를 폐기하면 안에 있는 것이 모두 함께 끝난다.

```csharp
window.ModelStream.Unsubscribe(screen);
space.Dispose();
```
