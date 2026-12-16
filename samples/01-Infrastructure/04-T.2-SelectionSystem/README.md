# Selection System 시각화 예제

겹친 유닛과 구조물을 클릭·드래그로 고르며, 선택기가 찾은 대상이 선택 집합에 적용되는 과정을 확인하는 2D 데스크톱 예제이다. 코드에서 사용하는 API는 [Selection System 사용법](../../../docs/02.%20UniEngine/01-Infrastructure/04-T.2-SelectionSystem/Usage.md)에서 설명한다.

## 실행

.NET 10 SDK와 Windows x64가 필요하다. 공간 엔진으로 저장소에 포함된 Rapier 2D를 사용하므로 Unity는 필요하지 않다. 명령은 저장소 최상위에서 실행한다.

```powershell
dotnet run --project samples/01-Infrastructure/04-T.2-SelectionSystem/UniEngine.SelectionSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release
```

인자 없이 실행하면 Avalonia 창을 연다. 필요한 NuGet 패키지는 [샘플 로컬 피드](../../packages/README.md)와 저장소 루트의 packages에서 복원하므로 인터넷 다운로드가 필요하지 않다. 다시 빌드할 때는 실행 중인 예제 창을 먼저 닫아 실행 파일의 잠금을 해제한다.

창을 열지 않고 시나리오를 검증한다.

```powershell
dotnet run --project samples/01-Infrastructure/04-T.2-SelectionSystem/UniEngine.SelectionSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release -- verify
```

| 명령 | 동작 |
| --- | --- |
| 인자 없음 | 시각화 창을 연다. |
| `help` 또는 `--help` | 실행 방법을 출력한다. |
| `verify` | 포커스·클릭·순환·드래그·마스크·Subject·해제 시나리오를 창 없이 검사한다. |

검증에 실패하거나 알 수 없는 명령을 지정하면 종료 코드 1을 반환한다.

## 살펴보기

장면에는 유닛과 구조물이 서로 다른 레이어로 놓여 있다. 보병들은 지휘소 위에 겹쳐 있고, 정찰병은 아래쪽을 왕복한다. 전차는 포탑과 차체가 별개의 핸들이지만 Subject는 하나이다.

| 조작 | 확인할 결과 |
| --- | --- |
| 포인터 이동 | 포인터 아래 대상을 흰 테두리로 강조한다. 포인터를 멈춰 두어도 정찰병이 지나가면 강조가 바뀐다. |
| 클릭 | 선택을 그 대상으로 교체한다. 빈 곳을 클릭하면 전체 선택이 해제된다. |
| Shift + 클릭 / Ctrl + 클릭 | 대상을 선택에 추가 / 선택에서 제거 |
| 같은 위치에서 오른쪽 클릭 반복 | 겹친 대상을 차례로 선택한다. 포인터를 옮기거나 화면을 확대하면 맨 위 대상부터 다시 시작한다. |
| 드래그 | 후보를 주황색 점선으로 미리 보여 주고, 버튼을 놓으면 적용한다. Shift·Ctrl은 클릭과 같은 뜻이다. |
| 드래그 중 `Esc` | 선택을 바꾸지 않고 드래그를 취소한다. |
| 유닛·구조물 체크 | 클릭과 드래그로 고를 대상을 제한한다. 포커스 강조와 이미 선택한 대상은 바뀌지 않는다. |
| `Delete` 또는 선택 삭제 | 선택한 핸들을 해제한다. 선택 집합은 해제된 핸들을 스스로 제거하고 변경 기록에 알린다. |
| 장면 복원 | 모든 핸들을 해제하고 처음 장면을 다시 만든다. |
| 휠 / 가운데 버튼 드래그 | 화면 확대·축소 / 이동 |
| `F` 또는 전체 보기 | 전체 장면을 화면에 맞춘다. |

오른쪽 패널에는 선택한 핸들, 같은 핸들을 Subject별로 묶은 목록, Changed가 알린 추가(+)·제거(−) 기록이 나타난다. 포탑과 차체를 함께 선택하면 핸들은 2개, Subject는 1개로 표시된다.

겹친 2D 대상은 Z가 같으면 먼저 만든 핸들이 우선한다. 예제는 Z를 지정하지 않고 위에 놓일 대상을 먼저 만들고 나중에 그려, 눈에 보이는 순서와 클릭되는 순서를 맞춘다.

## 드래그 영역의 판정

RectangularSelector2D는 월드 사각형만 받으므로, 예제가 드래그한 화면 위치를 월드 위치로 바꾸어 기록한다. 대상의 바운드가 아니라 실제 형상이 사각형과 겹쳐야 선택된다. 기울어진 창고의 모서리 바깥을 작게 드래그하면 바운드의 빈 부분만으로는 선택되지 않는 것을 확인할 수 있다.

드래그를 시작한 자리는 월드에 고정된다. 드래그하는 동안 화면을 확대하거나 옮기면 시작 모서리도 장면과 함께 움직인다.

## 구성

| 파일 | 책임 |
| --- | --- |
| [SelectionDemoScene.cs](SelectionDemoScene.cs) | UI 형식을 사용하지 않는 시나리오. 공간·선택기·선택 집합·Hub를 소유하고 순찰, 선택, 핸들 해제를 수행한다. |
| [SceneView.cs](SceneView.cs) | UI 형식을 사용하지 않는 화면·월드 좌표 변환과 확대·이동 |
| [SelectionViewport.cs](SelectionViewport.cs) | 장면을 그리고 마우스 입력을 시나리오 호출로 바꾼다. |
| [DemoWindow.cs](DemoWindow.cs) | 타이머로 장면을 진행하고, 패널·버튼·키 입력을 시나리오에 연결한다. |
| [SceneVerification.cs](SceneVerification.cs) | 창 없이 시나리오의 결과를 검사한다. |
| [Program.cs](Program.cs) · [DemoApp.cs](DemoApp.cs) | 명령을 처리하고 Avalonia 앱을 시작한다. |

매 틱 공간을 갱신하고, 공유 질의를 한 번 갱신한 뒤 화면을 다시 그린다. 포커스와 클릭 선택기는 같은 Pointer의 결과를 읽되 필터와 순환 위치는 따로 가진다. 드래그하는 동안에는 Hub의 선택기만 사각형 선택기로 바꾸고, 드래그를 적용하거나 취소하면 클릭 선택기로 되돌린다.

창·컨트롤·입력·그리기에는 MIT 라이선스인 [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.1.6을 사용한다. Selection System은 Core에 의존하지 않으므로 Bootstrapper를 초기화하지 않는다.

## 출력

장면은 메모리에만 있으며 결과 파일을 만들지 않는다. 빌드 산출물은 이 프로젝트의 `bin`·`obj`에 생성된다.
