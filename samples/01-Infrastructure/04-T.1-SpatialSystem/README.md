# Spatial System 시각화 예제

도형을 끌어 옮기며 충돌 알림, 레이어 필터, 월드 범위와 공간 질의의 결과를 확인하는 2D 데스크톱 예제이다. Unity 없이 Rapier 2D 월드를 사용한다.

## 실행

.NET 10 SDK와 Windows x64 환경이 필요하다. 명령은 저장소 최상위에서 실행한다.

```powershell
dotnet run --project samples/01-Infrastructure/04-T.1-SpatialSystem/UniEngine.SpatialSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release
```

창을 열지 않고 시나리오를 검증한다.

```powershell
dotnet run --project samples/01-Infrastructure/04-T.1-SpatialSystem/UniEngine.SpatialSystem.Sample.csproj -p:RestoreConfigFile=samples/NuGet.config -c Release -- verify
```

| 명령 | 동작 |
| --- | --- |
| 인자 없음 | 시각화 창을 연다. |
| `help` 또는 `--help` | 실행 방법을 출력한다. |
| `verify` | 창 없이 같은 장면을 조작하여 결과를 검사한다. |

검증에 실패하거나 알 수 없는 명령을 지정하면 종료 코드 1을 반환한다. 다시 빌드할 때는 실행 중인 예제 창을 먼저 닫는다.

## 살펴보기

파란 Probe가 조작의 중심이다. 회색 도형 세 개는 장애물, 보라색 사각형은 Trigger 영역이며 모두 끌어서 옮길 수 있다.

| 조작 | 확인할 결과 |
| --- | --- |
| Probe를 장애물에 겹치기 | 접촉점과 법선이 빨갛게 표시되고 접촉 시작·종료가 기록된다. 법선은 상대에서 Probe를 향한다. |
| Probe를 영역에 겹치기 | 진입·이탈만 기록된다. Trigger에는 접촉점이 없다. |
| 장애물과 충돌·영역 감지 끄기 | Probe의 Masks에서 해당 레이어를 빼므로 관계가 끝난다. 광선과 주변 탐지는 Masks를 보지 않으므로 같은 도형을 계속 찾는다. |
| Probe 형상 바꾸기 | 핸들의 형상은 바꿀 수 없으므로 같은 Subject로 새 핸들을 만들고 이전 핸들을 해제한다. |
| 월드 범위 None | 도형을 어디로나 옮길 수 있다. 화면 밖으로 나간 도형은 범위를 다시 설정하면 안으로 돌아온다. |
| 월드 범위 Logical | 예제가 `Bounds.Clamp`로 도형의 중심을 범위 안에 둔다. 벽은 없다. |
| 월드 범위 Physical | 범위에 벽이 생겨, 가장자리로 옮긴 Probe가 벽과 접촉한다. 질의에는 벽이 나타나지 않는다. |
| 회전·최대 거리 슬라이더 | Probe가 향하는 쪽으로 광선을 보낸다. 닿은 순서대로 번호를 붙이며, Probe 자신은 질의의 레이어 필터로 제외한다. |
| 반경 슬라이더 | 원과 겹치는 도형을 초록색으로 강조한다. |
| 처음으로 | 월드를 해제하고 새 Agency와 새 Space를 연결한다. |

이 예제의 월드는 충돌을 판정할 뿐 도형을 밀어내지 않는다. 그래서 Probe를 장애물이나 벽 안으로 겹쳐 놓을 수 있고, 접촉의 간격은 겹친 깊이만큼 음수가 된다.

## 구성

| 파일 | 책임 |
| --- | --- |
| [SpatialDemoScene.cs](SpatialDemoScene.cs) | UI 형식을 사용하지 않는 일반 C# 시나리오. 월드 연결, 핸들 생성·교체, 설정 변경, 질의와 해제를 맡는다. |
| [SpatialViewport.cs](SpatialViewport.cs) | 좌표 변환과 그리기, 드래그 입력을 맡는다. |
| [DemoWindow.cs](DemoWindow.cs) | 버튼·슬라이더를 시나리오에 연결하고 타이머로 월드를 갱신한다. |
| [SceneVerification.cs](SceneVerification.cs) | 창 없이 시나리오의 결과를 검사한다. |

화면은 매 틱 `Advance`를 호출한다. 시나리오는 `space.Update`로 설정과 충돌을 반영한 뒤 광선의 위치를 옮기고 `QueryManager.Update`로 질의를 갱신한다. Rapier는 월드를 갱신해야 옮긴 도형을 질의에서 정확히 찾으므로 이 순서를 지킨다.

본체는 `ProjectReference`로, Rapier 2D 네이티브 라이브러리는 저장소의 [packages/rapier](../../../packages/rapier/README.md)에서 출력 폴더로 복사하여 사용한다. Avalonia 의존성은 이 실행 프로젝트에만 있으며 필요한 패키지는 [샘플 로컬 피드](../../packages/README.md)에서 복원한다.

## 출력

장면은 메모리에만 있으며 결과 파일을 만들지 않는다. 빌드 산출물은 이 프로젝트의 `bin`·`obj`에 생성된다.
