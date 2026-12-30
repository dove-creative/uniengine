# Camera System 시각화 예제

도시를 끌고 확대하고 돌리며 세 카메라의 조작과 월드 경계를 확인하는 데스크톱 예제이다. 시점과 조작의 규칙은 [Camera System 문서](../../../docs/02.%20UniEngine/03-Services/CameraSystem/README.md)에서 설명한다.

## 실행

.NET 10 SDK가 필요하고 Unity는 필요하지 않다. 3D 화면은 건물을 잡기 위해 Rapier 3D를 사용하며, 네이티브 라이브러리는 Windows x64용만 들어 있다. 명령은 저장소 최상위에서 실행한다.

```powershell
dotnet run --project samples/03-Services/CameraSystem/UniEngine.CameraSystem.Sample.csproj -c Release
```

인자 없이 실행하면 Avalonia 창을 연다. Avalonia·Aura3D 등 외부 NuGet 패키지는 첫 빌드 때 nuget.org에서 [잠금 파일](packages.lock.json)에 고정된 버전으로 받는다. 다시 빌드할 때는 실행 중인 예제 창을 먼저 닫아 실행 파일의 잠금을 해제한다.

창을 열지 않고 시나리오를 검증한다.

```powershell
dotnet run --project samples/03-Services/CameraSystem/UniEngine.CameraSystem.Sample.csproj -c Release -- verify
```

| 명령 | 동작 |
| --- | --- |
| 인자 없음 | 시각화 창을 연다. |
| `help` 또는 `--help` | 실행 방법을 출력한다. |
| `verify` | 드래그·확대·회전·이동·카메라 전환·월드 범위·미니맵·해제 시나리오를 창 없이 검사한다. Windows x64에서 실행한다. |

검증에 실패하거나 알 수 없는 명령을 지정하면 종료 코드 1을 반환한다.

## 살펴보기

위쪽 버튼으로 카메라를 고른다. 2D 맵형은 도시를 평면 지도로 보여 주고, 3D 자유형과 3D 플라이형은 같은 도시를 높이가 있는 건물로 보여 준다. 잡거나 기준으로 삼은 지점은 노란 십자로, 월드 범위는 청록색 선으로 표시한다.

모든 카메라에서 다음 조작을 확인할 수 있다.

| 조작 | 확인할 결과 |
| --- | --- |
| 드래그 | 잡은 지점이 포인터를 따라온다. 월드 끝에 닿으면 멈추고, 포인터가 되돌아오면 잡은 지점과 다시 만난다. |
| 휠 | 포인터 아래의 지점을 남긴 채 확대·축소한다. |
| 방향키 또는 `W`·`A`·`S`·`D` | 시점을 이동한다. 멀리서 볼수록 월드에서 더 빠르게 움직인다. 패널을 조작한 뒤에는 화면을 한 번 클릭해야 키가 전달된다. |
| 확대 한도 | 보이는 세로 길이를 새 한도에 바로 맞춘다. 한도에 닿은 뒤에는 휠을 더 돌려도 화면이 밀리지 않는다. |
| 월드 크기 | 조작하지 않아도 다음 틱에 새 범위 안으로 들어온다. |
| 월드 경계로 제한 | 끄면 범위 밖까지 이동할 수 있다. 다시 켜면 범위 안으로 돌아온다. |
| `F` 또는 전체 보기 | 월드 전체를 화면에 맞춘다. 확대 한도를 넘지는 않는다. |
| 처음으로 | 공간과 카메라를 다시 만든다. |

### 2D 맵형

큰 지도와 오른쪽 아래의 미니맵은 같은 월드를 보는 두 카메라이다. 미니맵의 흰 사각형은 지도가 보여 주는 영역이며, 미니맵을 클릭하거나 드래그하면 지도가 그 위치로 옮겨 간다. 화면보다 월드가 좁은 축은 가운데에 고정된다.

### 3D 자유형과 플라이형

| 조작 | 3D 자유형 | 3D 플라이형 |
| --- | --- | --- |
| 우클릭 드래그 | 잡은 지점을 중심으로 돈다. 아래에서 올려다볼 수도 있다. | 화면 중앙의 지면을 중심으로 돈다. 항상 지면을 내려다본다. |
| `W`·`S` | 화면의 위아래로 이동한다. | 지면을 따라 앞뒤로 이동한다. |
| `Q`·`E` | 좌우로 돈다. | 좌우로 돈다. |
| 직교 투영 | 보이는 세로 길이를 유지한 채 투영을 바꾼다. | 보이는 세로 길이를 유지한 채 투영을 바꾼다. |

두 카메라를 오가면 보던 시점이 그대로 이어진다. 자유형으로 올려다보던 시점만 플라이형이 허용하는 각도로 바뀐다.

원근 투영에서는 확대 한도를 포인터로 잡은 지점에서도 잰다. 높은 건물의 지붕을 계속 확대하면 지붕에서 보이는 세로 길이가 최솟값에 닿을 때 멈추므로, 카메라가 지붕 안으로 들어가지 않는다. 확대한 뒤 옆으로 이동하면 카메라보다 높은 건물 안으로 들어갈 수 있다.

## 구성

| 파일 | 책임 |
| --- | --- |
| [DemoScene.cs](DemoScene.cs) | 두 장면이 함께 쓰는 조작을 공통 카메라 요청으로 바꾼다. UI 형식을 사용하지 않는다. |
| [MapDemoScene.cs](MapDemoScene.cs) | 2D 공간, 지도와 미니맵 카메라를 소유한다. |
| [CityDemoScene.cs](CityDemoScene.cs) | 3D 공간, 건물의 Collider, 자유형과 플라이형 카메라를 소유하고 시점을 주고받는다. |
| [CityMap.cs](CityMap.cs) | 두 장면에 그릴 구획과 장소 |
| [SceneViewport.cs](SceneViewport.cs) | 마우스와 키 입력을 장면에 전달한다. |
| [MapViewport.cs](MapViewport.cs) | 2D 시점을 행렬로 바꾸어 지도와 미니맵을 그린다. |
| [CityViewport.cs](CityViewport.cs) | 3D 시점을 Aura3D 카메라로 옮겨 도시를 그린다. |
| [DemoWindow.cs](DemoWindow.cs) | 카메라를 고르고, 타이머로 장면을 진행하고, 패널의 설정을 장면에 연결한다. |
| [SceneVerification.cs](SceneVerification.cs) | 창 없이 장면의 결과를 검사한다. |
| [Program.cs](Program.cs) · [DemoApp.cs](DemoApp.cs) | 명령을 처리하고 Avalonia 앱을 시작한다. |

매 틱 누르고 있는 방향만큼 이동과 회전을 요청한 뒤, 카메라의 Update를 호출하여 바뀐 범위를 반영한다. 2D 공간은 공간 엔진에 연결하지 않고 월드 범위만 제공한다. 3D 공간은 Rapier에 연결하여 카메라가 건물 위의 지점을 찾게 한다. Windows x64가 아닌 환경에서는 연결하지 않으며, 카메라는 건물 대신 지면이나 중심점의 깊이에 있는 지점을 잡는다.

Camera System은 화면을 그리지 않으므로 각 Viewport가 시점을 그리기 도구의 좌표로 바꾼다.

| 차이 | 변환 |
| --- | --- |
| 화면 위치의 원점이 Camera System은 왼쪽 아래, Avalonia는 왼쪽 위이다. | 입력과 시점을 전달할 때 Y를 뒤집는다. |
| Camera System은 +Z, Aura3D는 −Z를 바라본다. | 위치의 Z와 두 회전각의 부호를 뒤집는다. |
| Aura3D는 색을 화면에 쓰면서 밝게 보정한다. | 보정을 되돌린 색을 전달한다. |

이 샘플에 직접 쓰는 외부 패키지는 다음과 같다.

| 패키지 | 버전 | 쓰임 | 라이선스 |
| --- | --- | --- | --- |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | 12.1.6 | 창·컨트롤·입력·2D 그리기 | [MIT](https://github.com/AvaloniaUI/Avalonia/blob/cf8e564674700348947e93ab19105f27afe859a9/licence.md) |
| [Aura3D](https://github.com/CeSun/Aura3D) | 0.0.5 | 3D 그리기 | [MIT](https://github.com/CeSun/Aura3D/blob/5ad18e6fbce1b70fcfcd58cbb7f9d2eb5d2099fc/LICENSE) |

Rapier 3D 네이티브 라이브러리는 저장소의 [packages/rapier](../../../packages/rapier/README.md)에서 출력 폴더로 복사한다.

## 출력

장면은 메모리에만 있으며 결과 파일을 만들지 않는다. 빌드 산출물은 이 프로젝트의 `bin`·`obj`에 생성된다.
