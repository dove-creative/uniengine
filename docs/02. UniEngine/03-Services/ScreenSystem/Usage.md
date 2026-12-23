# ScreenSystem 사용법

ScreenSystem은 ScreenStack을 하나 만들고, 화면을 열 때 받은 ScreenLayer로 닫기와 입력을 확인하는 순서로 사용한다.

각 절의 예제는 앞 절에서 만든 객체를 이어서 사용한다. Show, Hide, MoveWorld처럼 앞에서 만들지 않은 함수는 앱이 제공한다.

## 목차

1. 화면 열고 닫기
2. 뒤로 가기
3. 게임 세계의 입력
4. 화면 없이 입력 막기
5. 어두운 배경

## 1. 화면 열고 닫기

```csharp
using BlackThunder.UniEngine.ScreenSystem;

var screens = new ScreenStack();

var menu = screens.Open(ScreenMode.Cover);
menu.Closed += () => Hide("menu");
Show("menu");

var page = screens.Open(ScreenMode.Cover);
page.Closed += () => Hide("page");
Show("page");

menu.Close(); // Hides the page, then the menu.
```

화면을 숨기는 일은 Closed에 연결한다. 닫기 버튼, 뒤로 가기, 아래 화면의 닫기 가운데 무엇으로 닫혀도 같은 곳을 지난다.

화면의 버튼은 `page.AcceptsInput`이 참일 때만 누를 수 있게 한다.

## 2. 뒤로 가기

뒤로 가기 키는 앱의 한 곳에서만 읽는다.

```csharp
if (backPressed) screens.Back();
```

닫을 화면이 없거나 입력을 막아 두었으면 거짓을 반환한다. 닫을 화면이 없을 때 종료를 묻는 앱은 반환값과 `screens.IsBlocked`를 함께 확인한다.

덮는 화면의 밖을 눌렀을 때도 Back을 호출한다.

## 3. 게임 세계의 입력

```csharp
var isPressing = false;

void UpdateWorldInput()
{
    // The press that closes a screen must not reach the world, so it counts from where it began.
    if (pressedThisFrame) isPressing = screens.AcceptsInputBelow;
    if (!screens.AcceptsInputBelow) isPressing = false;

    if (isPressing && releasedThisFrame) SelectInWorld(pointer);
    if (screens.AcceptsInputBelow) MoveWorld(keyDirection);
}
```

## 4. 화면 없이 입력 막기

```csharp
var block = screens.Block();
ChangeScene(completed: block.Dispose);
```

## 5. 어두운 배경

```csharp
if (screens.TopCover == null) HideBackdrop();
else ShowBackdropBehind(screens.TopCover);
```

배경 하나를 매 갱신마다 옮긴다. 덮는 화면이 여럿 쌓여도 맨 위의 화면만 밝게 남는다.
