# Direct Mapping 사용법

Direct Mapping은 space에 텍스처와 모델을 만들어 서로 잇고, 놓을 자리의 번호로 모델이나 텍스처를 받는 순서로 사용한다. Unity에서는 Unity 어댑터 패키지의 컴포넌트가 4~6절과 10절의 일을 대신한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다. ShowPart, ShowWall, Clear, Ask, GetLevel처럼 앞에서 만들지 않은 함수와 windowPlaces, wallPlaces는 앱이 제공한다.

## 목차

1. 텍스처와 모델 만들기
2. 묶기
3. 고르기
4. 자리에 놓기
5. 코드가 만든 메시에 붙이기
6. 바꾸기
7. 저장하고 열기
8. 다른 space로 옮기기
9. 겹친 id 묻기
10. 단계별로 보여 주기
11. 정리하기

## 1. 텍스처와 모델 만들기

```csharp
using System.Collections.Generic;
using System.IO;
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

Seed를 정하지 않으면 무작위로 정해진다. 결과를 다음 실행에서도 그대로 보여 주려면 객체를 새로 만들지 않고 7절의 방법으로 저장했다가 연다. Seed와 함께 후보의 id도 같아야 하기 때문이다.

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

## 7. 저장하고 열기

객체마다 저장할 파일을 정하고 space를 폴더에 저장한다. 파일의 이름은 확장자 없이 적는다. 만들 때 file 인자로 정할 수도 있다.

```csharp
foreach (var each in space.Providers) each.File = each is ITexture ? "재료" : "집 A";
space.Assets = "../Assets"; // Where the paths of the pictures and models begin
space.Save("동네");         // space.json, 재료.json and 집 A.json

using var town = DirectMappingSpace.Open("동네");
var house = town.Find<SubjectModel>(window.Id);
house.Name = "창";
town.Save();                // Only 집 A.json has changed.
```

받은 경로는 AssetFolder를 기준으로 찾는다.

```csharp
string picture = Path.Combine(town.AssetFolder, house.Get(0)[0].Texture.TypeTextures["color"]);
```

폴더가 없는 곳에서는 파일의 이름과 내용을 직접 넘긴다. Write는 저장할 내용을 같은 모양으로 돌려준다.

```csharp
IReadOnlyDictionary<string, string> files = town.Write();
using var same = DirectMappingSpace.Open(files);
```

깨진 파일은 ArgumentException으로, 두 파일에 같은 id가 있으면 SameIdException으로 알린다. 복사본이 어느 파일인지 정했으면 copies에 그 이름을 넘겨 다시 연다. 저장하려는 파일을 다른 프로그램이 그사이에 바꾸었으면 IOException이며, 아무것도 쓰지 않는다.

## 8. 다른 space로 옮기기

Export는 넘긴 객체와 그 아래에 연결된 것을 모두 JSON 하나에 담고, Load는 그것을 다른 space의 파일 하나에 넣는다.

```csharp
string all = space.Export(new[] { window }); // Everything the window is made of

using var other = new DirectMappingSpace();
var loaded = other.Load(all, "받은 것");      // By the ids in the JSON
var copy = (SubjectModel)loaded[window.Id];
```

그림의 경로는 그대로 옮겨진다. 두 space의 AssetFolder가 다르면 앱이 경로를 고치거나 그림을 복사한다.

## 9. 겹친 id 묻기

불러오는 것에 id가 같고 내용이 다른 것이 있으면, Load는 둘 다 둔다. 사용자에게 물으려면 Read로 읽고, 정한 뒤에 Apply로 넣는다.

```csharp
clear.Source = NewTexture("frosted", Vector2.One).Source; // Now the JSON has another clear glass than the space.

var loading = space.Read(all);
foreach (var conflict in loading.Conflicts)
    conflict.Choice = Ask(conflict.Present, conflict.Loaded);
loading.Apply();
```

Loaded는 비교하기 위한 객체이다. 이름과 그림의 경로를 보여 주거나, 번호를 넘겨 무엇이 나오는지 미리 볼 수 있다. 취소하려면 Apply를 부르지 않는다.

## 10. 단계별로 보여 주기

먼 창을 간단한 모델 하나로 보여 주려면, 유리마다 먼 창에 맞는 그림을 LodTexture의 1단계에 넣는다.

```csharp
LodTexture NewGlass(SingleTexture near, string farName)
{
    var glassLevels = new LodTexture(space);
    glassLevels.Add(near.TextureStream, level: 0);
    glassLevels.Add(NewTexture(farName, Vector2.One).TextureStream, level: 1); // The whole window with this glass
    return glassLevels;
}

var leveledGlassKinds = new SubjectTexture(space, seed: 11);
leveledGlassKinds.Add(NewGlass(clear, "window_clear").TextureStream, 7f);
leveledGlassKinds.Add(NewGlass(dark, "window_dark").TextureStream, 3f);
```

가까운 유리와 먼 창을 같은 묶음에 연결하고, 두 모습을 LodModel에 넣는다. 자리마다 고른 유리는 단계가 달라져도 같다.

```csharp
glass.TextureStream = leveledGlassKinds.TextureStream;
var farWindow = new SingleModel(space, new SourceModel("window_far.fbx"), leveledGlassKinds.TextureStream);

var windowLevels = new LodModel(space);
windowLevels.Add(window.ModelStream, level: 0);
windowLevels.Add(farWindow.ModelStream, level: 1);

foreach (var place in windowPlaces)
    foreach (var part in windowLevels.Get(place.Number, GetLevel(place)))
        ShowPart(place, part.ModelPath, part.Texture);
```

GetLevel은 앱이 거리나 화면에서의 크기로 정한다. 단계를 넘기지 않으면 0단계가 나온다. 모델과 텍스처는 한 번의 요청으로 같은 단계의 것이 함께 나오므로 따로 맞추지 않는다.

## 11. 정리하기

space를 폐기하면 안에 있는 것이 모두 함께 끝난다.

```csharp
window.ModelStream.Unsubscribe(screen);
space.Dispose();
```
