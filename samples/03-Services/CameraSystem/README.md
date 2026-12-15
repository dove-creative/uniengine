# Camera System 시각화 예제

도시 지도를 끌고 확대하며 MapCameraSystem의 조작과 월드 경계를 확인하는 2D 데스크톱 예제이다. 시점과 조작의 규칙은 [MapCameraSystem 설계 문서](../../../docs/02.%20UniEngine/03-Services/CameraSystem/02.1.%20MapCameraSystem.md)에서 설명한다.

## 실행

.NET 10 SDK가 필요하다. 월드 범위만 사용하므로 물리 엔진과 Unity는 필요하지 않다. 명령은 저장소 최상위에서 실행한다.

```powershell
dotnet run --project samples/03-Services/CameraSystem/UniEngine.CameraSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release
```

인자 없이 실행하면 Avalonia 창을 연다. 필요한 NuGet 패키지는 [샘플 로컬 피드](../../packages/README.md)와 저장소 루트의 packages에서 복원하므로 인터넷 다운로드가 필요하지 않다. 다시 빌드할 때는 실행 중인 예제 창을 먼저 닫아 실행 파일의 잠금을 해제한다.

창을 열지 않고 시나리오를 검증한다.

```powershell
dotnet run --project samples/03-Services/CameraSystem/UniEngine.CameraSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release -- verify
```

| 명령 | 동작 |
| --- | --- |
| 인자 없음 | 시각화 창을 연다. |
| `help` 또는 `--help` | 실행 방법을 출력한다. |
| `verify` | 드래그·확대·이동·월드 범위·미니맵·해제 시나리오를 창 없이 검사한다. |

검증에 실패하거나 알 수 없는 명령을 지정하면 종료 코드 1을 반환한다.

## 살펴보기

큰 지도와 오른쪽 아래의 미니맵은 같은 월드를 보는 두 카메라이다. 청록색 선은 월드 범위이며, 미니맵의 흰 사각형은 지도가 보여 주는 영역이다.

| 조작 | 확인할 결과 |
| --- | --- |
| 지도 드래그 | 잡은 지점이 포인터를 따라온다. 월드 끝에 닿으면 지도가 멈추고, 포인터가 되돌아오면 잡은 지점과 다시 만난다. |
| 휠 | 포인터 아래의 지점을 남긴 채 확대·축소한다. 잡거나 기준으로 삼은 지점은 노란 십자로 표시한다. |
| 방향키 또는 `W`·`A`·`S`·`D` | 지도를 이동한다. 멀리서 볼수록 월드에서 더 빠르게 움직여 화면에서의 속도가 같다. 패널을 조작한 뒤에는 지도를 한 번 클릭해야 키가 지도로 전달된다. |
| 미니맵 클릭·드래그 | 지도를 그 위치로 옮긴다. |
| 확대 한도 | 보이는 세로 길이를 새 한도에 바로 맞춘다. 한도에 닿은 뒤에는 휠을 더 돌려도 지도가 밀리지 않는다. |
| 월드 크기 | 지도를 조작하지 않아도 다음 틱에 새 범위 안으로 들어온다. 화면보다 월드가 좁은 축은 가운데에 고정된다. |
| 월드 경계로 제한 | 끄면 범위 밖까지 이동할 수 있고 범위를 점선으로 표시한다. 다시 켜면 범위 안으로 돌아온다. |
| `F` 또는 전체 보기 | 월드 전체를 화면에 맞춘다. 확대 한도를 넘지는 않는다. |
| 처음으로 | 공간과 두 카메라를 다시 만든다. |

## 구성

| 파일 | 책임 |
| --- | --- |
| [CameraDemoScene.cs](CameraDemoScene.cs) | UI 형식을 사용하지 않는 시나리오. 공간과 두 카메라를 소유하고 조작을 카메라 요청으로 바꾼다. |
| [CityMap.cs](CityMap.cs) | 지도에 그릴 구획과 장소 |
| [MapViewport.cs](MapViewport.cs) | 시점 값을 행렬로 바꾸어 지도와 미니맵을 그리고, 마우스와 키 입력을 시나리오에 전달한다. |
| [DemoWindow.cs](DemoWindow.cs) | 타이머로 장면을 진행하고 패널의 설정을 시나리오에 연결한다. |
| [SceneVerification.cs](SceneVerification.cs) | 창 없이 시나리오의 결과를 검사한다. |
| [Program.cs](Program.cs) · [DemoApp.cs](DemoApp.cs) | 명령을 처리하고 Avalonia 앱을 시작한다. |

두 카메라는 Space 하나를 공유한다. 이 Space는 공간 엔진에 연결하지 않고 월드 범위만 제공한다. 매 틱 누르고 있는 방향만큼 이동을 요청한 뒤, 두 카메라의 Update를 호출하여 바뀐 범위를 반영한다.

Camera System은 화면을 그리지 않는다. 화면 위치의 원점은 왼쪽 아래이고 Avalonia의 원점은 왼쪽 위이므로, MapViewport가 입력과 시점을 전달할 때 Y를 뒤집는다.

창·컨트롤·입력·그리기에는 MIT 라이선스인 [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.1.6을 사용한다.

## 출력

장면은 메모리에만 있으며 결과 파일을 만들지 않는다. 빌드 산출물은 이 프로젝트의 `bin`·`obj`에 생성된다.
